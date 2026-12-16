#!/usr/bin/env python3
"""Compare the pre-V32 ranking query with the V32 ranking_best_records read model on one dataset.

Both queries run against the same database, alternating A/B so that cache state and machine drift affect
both sides equally. The database must be migrated to V32 (the read model exists) and is seeded with the
same synthetic generator as ranking-query-baseline.py.
"""

import argparse
import hashlib
import importlib.util
import json
import math
import random
import re
import statistics
from pathlib import Path
from time import perf_counter, sleep
from urllib.error import HTTPError
from urllib.request import urlopen

ROOT = Path(__file__).resolve().parents[2]
SERVICE = ROOT / "backend/src/main/java/com/noddsay/backend/game/RankingService.java"
LEGACY = ROOT / "backend/src/test/java/com/noddsay/backend/game/LegacyRankingQuery.java"
MAPS = ("tropical-river", "desert-oasis")

_spec = importlib.util.spec_from_file_location("baseline", Path(__file__).with_name("ranking-query-baseline.py"))
baseline = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(baseline)


def text_block(path, marker):
    return path.read_text(encoding="utf-8").split(marker + ' = """', 1)[1].split('"""', 1)[0]


def bind(query, map_id, limit):
    values = iter((f"'{map_id}'", "'1.0.0'", "'1.0.0'", str(limit)))
    if query.count("?") != 4:
        raise ValueError("Expected map, map version, rules version and limit parameters")
    return re.sub(r"\?", lambda _: next(values), query).strip()


def psql(args, sql):
    return baseline.psql(args, sql)


def explain_many(args, statements):
    raw = psql(args, "".join(f"EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) {s};\n" for s in statements))
    decoder, reports = json.JSONDecoder(), []
    while raw:
        result, end = decoder.raw_decode(raw)
        reports.append(result[0])
        raw = raw[end:].lstrip()
    return reports


def summary(samples):
    ordered = sorted(samples)
    q = statistics.quantiles(ordered, n=4) if len(ordered) >= 2 else [ordered[0]] * 3
    return {"n": len(ordered), "median": round(statistics.median(ordered), 3), "p25": round(q[0], 3),
            "p75": round(q[2], 3), "min": round(ordered[0], 3), "max": round(ordered[-1], 3)}


def bootstrap_ratio_ci(before, after, rounds=2000, seed=7):
    """95% bootstrap interval of median(after) / median(before)."""
    rng, ratios = random.Random(seed), []
    for _ in range(rounds):
        b = statistics.median(rng.choices(before, k=len(before)))
        a = statistics.median(rng.choices(after, k=len(after)))
        ratios.append(a / b)
    ratios.sort()
    return [round(ratios[int(0.025 * rounds)], 4), round(ratios[int(0.975 * rounds) - 1], 4)]


def compare_db(args, legacy_sql, read_sql):
    result = {}
    for map_id in MAPS:
        legacy, read = bind(legacy_sql, map_id, 10), bind(read_sql, map_id, 10)
        # One warm-up each, then strictly alternating samples in one session.
        reports = explain_many(args, [legacy, read] * (args.samples + 1))[2:]
        sides = {"legacy": reports[0::2], "read_model": reports[1::2]}
        result[map_id] = {}
        for name, runs in sides.items():
            times = [r["Execution Time"] for r in runs]
            result[map_id][name] = {
                "execution_ms": summary(times), "execution_samples_ms": times,
                "shared_blocks_median": statistics.median(
                    r["Plan"]["Shared Hit Blocks"] + r["Plan"]["Shared Read Blocks"] for r in runs)}
        before = result[map_id]["legacy"]["execution_samples_ms"]
        after = result[map_id]["read_model"]["execution_samples_ms"]
        result[map_id]["median_ratio_95ci"] = bootstrap_ratio_ci(before, after)
        # Same top 100 rows in the same order.
        rows = [psql(args, f"SELECT json_agg(t)::text FROM ({bind(sql, map_id, 100)}) t;") for sql in (legacy_sql, read_sql)]
        result[map_id]["top100_identical"] = rows[0] == rows[1]
        result[map_id]["top100_sha256"] = hashlib.sha256(rows[0].encode()).hexdigest()
    return result


def write_cost(args):
    keys = psql(args, f"""
        SELECT user_id || ',' || map_id FROM (
          SELECT DISTINCT user_id, body->>'mapId' AS map_id FROM noddsay.gameplay_logs
          WHERE body->>'inputMode' = 'CAMERA') k ORDER BY md5(user_id::text || map_id) LIMIT {args.refresh_keys};""").splitlines()
    statements = [f"SELECT noddsay.refresh_ranking_best('{u}', '{m}')" for u, m in (k.split(",") for k in keys)]
    # Every refresh is rolled back so the dataset does not change.
    raw = psql(args, "".join(f"BEGIN; EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) {s}; ROLLBACK;\n" for s in statements))
    decoder, times = json.JSONDecoder(), []
    while raw:
        result, end = decoder.raw_decode(raw)
        times.append(result[0]["Execution Time"])
        raw = raw[end:].lstrip()
    logs_per_key = psql(args, """SELECT round(avg(c), 1) FROM (SELECT count(*) c FROM noddsay.gameplay_logs
        WHERE body->>'inputMode' = 'CAMERA' GROUP BY user_id, body->>'mapId') x;""")
    started = perf_counter()
    rows = int(psql(args, "SELECT noddsay.rebuild_ranking_best();"))
    rebuild_ms = (perf_counter() - started) * 1000
    psql(args, "ANALYZE noddsay.ranking_best_records;")
    return {"refresh_per_upload_ms": summary(times), "refresh_samples_ms": times,
            "camera_logs_per_account_map_avg": float(logs_per_key),
            "full_rebuild_ms_including_psql_start": round(rebuild_ms, 1), "read_model_rows": rows,
            "read_model_bytes": int(psql(args, "SELECT pg_total_relation_size('noddsay.ranking_best_records');"))}


def http_ab(args):
    out = {}
    for map_id in MAPS:
        sides = {"legacy": args.legacy_api_port, "read_model": args.api_port}
        timings, statuses, hashes = {k: [] for k in sides}, {k: {} for k in sides}, {k: set() for k in sides}
        for index in range(args.http_samples + 1):
            for name, port in sides.items():
                started = perf_counter()
                try:
                    with urlopen(f"http://127.0.0.1:{port}/api/v1/rankings?mapId={map_id}", timeout=10) as response:
                        entries = json.load(response)["entries"]
                        status = response.status
                    elapsed = round((perf_counter() - started) * 1000, 3)
                    if index:
                        timings[name].append(elapsed)
                        hashes[name].add(hashlib.sha256(json.dumps(entries, sort_keys=True).encode()).hexdigest())
                except HTTPError as error:
                    status = error.code
                if index:
                    statuses[name][str(status)] = statuses[name].get(str(status), 0) + 1
                # 5 requests per second per instance keeps both well below the 600/min per-IP ranking limit.
                sleep(max(0, 0.2 - (perf_counter() - started)))
        out[map_id] = {name: {"statuses": statuses[name], "latency_ms": summary(timings[name]) if timings[name] else None,
                              "p95_ms": sorted(timings[name])[math.ceil(0.95 * len(timings[name])) - 1] if timings[name] else None,
                              "entry_sha256": sorted(hashes[name])} for name in sides}
        out[map_id]["identical_entries"] = (len(hashes["legacy"]) == 1 and hashes["legacy"] == hashes["read_model"])
    return out


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--psql", default="psql")
    parser.add_argument("--db-port", type=int, default=5432)
    parser.add_argument("--records", nargs="+", type=int, default=[20000, 100000, 300000])
    parser.add_argument("--samples", type=int, default=30)
    parser.add_argument("--refresh-keys", type=int, default=200)
    parser.add_argument("--api-port", type=int, help="API running this revision (read model)")
    parser.add_argument("--legacy-api-port", type=int, help="API running the pre-V32 revision on the same DB")
    parser.add_argument("--http-samples", type=int, default=50)
    parser.add_argument("--reuse-fixture", action="store_true")
    parser.add_argument("--environment", default="", help="Free text: OS, CPU, memory, how API and DB run")
    parser.add_argument("--revision", required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if psql(args, "SELECT to_regclass('noddsay.ranking_best_records') IS NOT NULL;") != "t":
        parser.error("Migrate the database to V32 first")
    size = int(psql(args, "SELECT count(*) FROM noddsay.gameplay_logs;"))
    if args.reuse_fixture:
        if args.records != [size]:
            parser.error("--reuse-fixture requires one record count matching the existing fixture")
    elif size:
        parser.error(f"Use an empty {baseline.DATABASE} database")
    legacy_sql, read_sql = text_block(LEGACY, "SQL"), text_block(SERVICE, "RANKING_SQL")
    report = {"revision": args.revision, "environment": args.environment,
              "postgres_version": psql(args, "SHOW server_version;"), "samples_per_side": args.samples, "stages": []}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    old = 0
    for records in args.records:
        if not args.reuse_fixture:
            baseline.seed(args, old, records)
        stage = {"records": records, "write": write_cost(args)}
        stage["db"] = compare_db(args, legacy_sql, read_sql)
        if records == args.records[-1] and args.api_port and args.legacy_api_port:
            stage["http"] = http_ab(args)
        report["stages"].append(stage)
        args.output.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        print(f"Completed {records} records", flush=True)
        old = records
    ok = all(m["top100_identical"] for s in report["stages"] for m in s["db"].values())
    ok = ok and all(v["identical_entries"] for s in report["stages"] if "http" in s for v in s["http"].values())
    if not ok:
        parser.exit(1, "Ranking results differ between the legacy query and the read model. See the report.\n")


if __name__ == "__main__":
    main()
