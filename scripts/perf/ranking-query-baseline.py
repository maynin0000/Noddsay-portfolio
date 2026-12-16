#!/usr/bin/env python3
"""Compare the ranking query on synthetic records in a dedicated local database."""

import argparse
import hashlib
import json
import math
import os
from pathlib import Path
import re
import statistics
import subprocess
from time import perf_counter, sleep
from urllib.error import HTTPError
from urllib.request import urlopen


ROOT = Path(__file__).resolve().parents[2]
JAVA = ROOT / "backend/src/main/java/com/noddsay/backend/game/RankingService.java"
MIGRATION = ROOT / "backend/src/main/resources/db/migration/V31__ranking_camera_map_index.sql"
DATABASE = "noddsay_ranking_perf"
MAPS = ("tropical-river", "desert-oasis")
INDEX = "gameplay_logs_camera_map_version_idx"
EXPERIMENT = "perf_ranking_camera_map_version_idx"
STATISTICS = "gameplay_logs_ranking_filter_stats"
EXPERIMENT_STATS = "perf_gameplay_logs_ranking_filter_stats"


def psql(args, sql):
    return subprocess.run(
        [args.psql, "-X", "-w", "-qAt", "-v", "ON_ERROR_STOP=1",
         "-h", "127.0.0.1", "-p", str(args.db_port), "-d", DATABASE],
        input=sql.encode("utf-8"), stdout=subprocess.PIPE,
        env={**os.environ, "PGCLIENTENCODING": "UTF8"},
        check=True,
    ).stdout.decode("utf-8").strip()


def seed(args, old_size, size):
    psql(args, f"""
        INSERT INTO noddsay.accounts (user_id, email, display_name, enabled)
        SELECT md5('perf-account-' || id)::uuid, 'ranking-perf-' || id || '@example.test',
               'Ranking perf', id % 100 <> 0
        FROM generate_series(1, 10000) id
        ON CONFLICT (user_id) DO NOTHING;
        INSERT INTO noddsay.gameplay_logs (user_id, event_id, body_hash, received_at, body)
        SELECT md5('perf-account-' || ((id::bigint * 7919 + id / 10000 * 97) % 10000 + 1))::uuid,
               md5('perf-event-' || id)::uuid, repeat('0', 64),
               timestamptz '2026-11-15 00:00:00Z' + id * interval '1 second',
               jsonb_build_object(
                 'schema', 1, 'clientVersion', 'perf', 'mapId', map_id, 'mapName', map_id,
                 'mapVersion', CASE WHEN id % 20 BETWEEN 10 AND 13 THEN '0.9.0' ELSE '1.0.0' END,
                 'rulesVersion', '1.0.0', 'inputMode', CASE WHEN id % 20 >= 14 THEN 'KEYBOARD' ELSE 'CAMERA' END,
                 'startedAt', '2026-11-15T00:00:00Z', 'endedAt', '2026-11-15T00:02:40Z',
                 'playDurationMs', 160000, 'pausedDurationMs', 0, 'endReason', 'COMPLETED',
                 'winnerTeam', 1, 'rules', jsonb_build_object('wingsDurationMs', 4000),
                 'teams', jsonb_build_array(
                   jsonb_build_object('teamId', 1, 'teamName', 'Team ' || id % 23, 'completed', true,
                       'finishTimeMs', 138000 + id % 997, 'result', 'WIN', 'characterIds', '[null,null]'::jsonb),
                   jsonb_build_object('teamId', 2, 'teamName', 'Team ' || (id + 11) % 23, 'completed', true,
                       'finishTimeMs', 146000 + id % 701, 'result', 'LOSS', 'characterIds', '[null,null]'::jsonb)),
                 'itemEvents', '[]'::jsonb, 'collisionEvents', '[]'::jsonb)
        FROM generate_series({old_size + 1}, {size}) id
        CROSS JOIN LATERAL (
            SELECT CASE WHEN id % 20 BETWEEN 1 AND 9 THEN 'desert-oasis' ELSE 'tropical-river' END AS map_id
        ) map;
        ANALYZE noddsay.gameplay_logs;
        ANALYZE noddsay.accounts;
    """)


def query_for(map_id):
    query = JAVA.read_text(encoding="utf-8").split('RANKING_SQL = """', 1)[1].split('"""', 1)[0]
    values = iter((f"'{map_id}'", "'1.0.0'", "'1.0.0'", "10"))
    if query.count("?") != 4:
        raise ValueError("Expected map, map version, rules version and limit parameters")
    return re.sub(r"\?", lambda _: next(values), query).strip()


def scan_nodes(node):
    if node.get("Relation Name") == "gameplay_logs" or node.get("Index Name") == EXPERIMENT:
        yield {
            "node": node["Node Type"], "index": node.get("Index Name"),
            "actual_rows": node["Actual Rows"], "actual_loops": node["Actual Loops"],
            "rows_removed_by_filter": node.get("Rows Removed by Filter", 0),
        }
    for child in node.get("Plans", []):
        yield from scan_nodes(child)


def measure_db(args, map_id, samples):
    query = query_for(map_id)
    explain = f"EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) {query};"
    # Run one warm-up and parse consecutive JSON documents from the same psql session.
    raw = psql(args, (explain + "\n") * (samples + 1))
    decoder = json.JSONDecoder()
    reports = []
    while raw:
        result, end = decoder.raw_decode(raw)
        reports.append(result[0])
        raw = raw[end:].lstrip()
    measured = reports[1:]
    representative = measured[-1]["Plan"]
    return {
        "execution_samples_ms": [run["Execution Time"] for run in measured],
        "execution_median_ms": statistics.median(run["Execution Time"] for run in measured),
        "shared_blocks_median": statistics.median(
            run["Plan"]["Shared Hit Blocks"] + run["Plan"]["Shared Read Blocks"] for run in measured),
        "gameplay_scans": list(scan_nodes(representative)),
    }


def measure_http(args, map_id):
    url = f"http://127.0.0.1:{args.api_port}/api/v1/rankings?mapId={map_id}"
    timings, statuses, entry_hashes = [], {}, set()
    for index in range(args.http_samples + 1):
        started = perf_counter()
        try:
            with urlopen(url, timeout=10) as response:
                result = json.load(response)
                status = response.status
                entries = json.dumps(result["entries"], sort_keys=True, ensure_ascii=True)
            if index:
                timings.append(round((perf_counter() - started) * 1000, 3))
                entry_hashes.add(hashlib.sha256(entries.encode()).hexdigest())
        except HTTPError as error:
            status = error.code
        if index:
            statuses[str(status)] = statuses.get(str(status), 0) + 1
        # Stay below the per-IP ranking budget during the database comparison.
        sleep(max(0, 0.2 - (perf_counter() - started)))
    return {
        "statuses": statuses,
        "successful_p95_ms": sorted(timings)[math.ceil(0.95 * len(timings)) - 1] if timings else None,
        "success_samples_ms": timings,
        "entry_sha256": sorted(entry_hashes),
    }


def compare(args, records, ddl, with_statistics):
    compare_http = records == args.records[-1]
    result = {}
    for map_id in MAPS:
        result[map_id] = {"before": measure_db(args, map_id, args.samples)}
        if compare_http:
            result[map_id]["before"]["http"] = measure_http(args, map_id)
    psql(args, ddl)
    try:
        for map_id in MAPS:
            result[map_id]["after"] = measure_db(args, map_id, args.samples)
            if compare_http:
                result[map_id]["after"]["http"] = measure_http(args, map_id)
        size_bytes = int(psql(args, f"SELECT pg_relation_size('noddsay.{EXPERIMENT}');"))
    finally:
        psql(args, f"DROP INDEX noddsay.{EXPERIMENT};")
        if with_statistics:
            psql(args, f"DROP STATISTICS noddsay.{EXPERIMENT_STATS}; ANALYZE noddsay.gameplay_logs;")
    report = {"records": records, "index_bytes": size_bytes, "maps": result}
    if compare_http:
        expected = {"200": args.http_samples}
        report["http_comparable"] = all(
            sides["before"]["http"]["statuses"] == sides["after"]["http"]["statuses"] == expected
            and len(sides["before"]["http"]["entry_sha256"]) == 1
            and sides["before"]["http"]["entry_sha256"] == sides["after"]["http"]["entry_sha256"]
            for sides in result.values()
        )
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--psql", default="psql")
    parser.add_argument("--db-port", type=int, default=5432)
    parser.add_argument("--api-port", type=int, default=8080)
    parser.add_argument("--records", nargs="+", type=int, default=[20000, 100000, 300000])
    parser.add_argument("--samples", type=int, default=5)
    parser.add_argument("--http-samples", type=int, default=25)
    parser.add_argument("--revision", required=True)
    parser.add_argument("--migration", type=Path, default=MIGRATION)
    parser.add_argument("--reuse-fixture", action="store_true",
                        help="Measure a single existing synthetic dataset of the requested size")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if args.records != sorted(set(args.records)) or min(args.records) < 1:
        parser.error("Record counts must be positive and strictly increasing")
    if args.samples < 1 or not 1 <= args.http_samples <= 100:
        parser.error("Sample counts must be positive. HTTP samples are capped at 100 per map.")
    fixture_size = int(psql(args, "SELECT count(*) FROM noddsay.gameplay_logs;"))
    if args.reuse_fixture:
        if args.records != [fixture_size]:
            parser.error("--reuse-fixture requires one record count matching the existing fixture")
    elif fixture_size:
        parser.error(f"Use an empty {DATABASE} database")
    if psql(args, f"SELECT to_regclass('noddsay.{INDEX}') IS NULL AND "
                 f"to_regclass('noddsay.{EXPERIMENT}') IS NULL AND NOT EXISTS ("
                 "SELECT FROM pg_stats_ext WHERE schemaname = 'noddsay' AND "
                 f"statistics_name IN ('{STATISTICS}', '{EXPERIMENT_STATS}'));") != "t":
        parser.error("Start with the schema before the ranking index migration")

    ddl = args.migration.read_text(encoding="utf-8")
    with_statistics = STATISTICS in ddl
    ddl = ddl.replace(INDEX, EXPERIMENT, 1).replace(STATISTICS, EXPERIMENT_STATS, 1)
    report = {"revision": args.revision, "postgres_version": psql(args, "SHOW server_version;"),
              "before": "no index or extended statistics",
              "after": [INDEX, STATISTICS] if with_statistics else [INDEX], "stages": []}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    old_size = 0
    for size in args.records:
        if not args.reuse_fixture:
            seed(args, old_size, size)
        report["stages"].append(compare(args, size, ddl, with_statistics))
        args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
        print(f"Completed comparison with {size} records", flush=True)
        old_size = size
    if not report["stages"][-1]["http_comparable"]:
        parser.exit(1, "HTTP comparison had errors or different ranking entries. See the report.\n")


if __name__ == "__main__":
    main()
