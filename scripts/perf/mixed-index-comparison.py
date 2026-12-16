#!/usr/bin/env python3
"""Replay the same mixed workload on isolated V30 and V31 local instances."""

import argparse
from datetime import datetime
import json
from pathlib import Path
import runpy
from statistics import median
from time import sleep, time


MIXED = runpy.run_path(str(Path(__file__).with_name("mixed-baseline.py")))
SCHEMAS = ("V30", "V31")
WRITE_PROBE = """
BEGIN;
EXPLAIN (ANALYZE, BUFFERS, WAL, FORMAT JSON)
INSERT INTO noddsay.gameplay_logs (user_id, event_id, body_hash, received_at, body)
SELECT user_id, md5('write-probe-' || event_id)::uuid, body_hash, received_at, body
FROM noddsay.gameplay_logs
ORDER BY user_id, event_id
LIMIT 1000;
ROLLBACK;
"""


def target(args, index):
    version = 30 + index
    return argparse.Namespace(
        psql=args.psql, db_port=args.db_port, db_name=f"noddsay_mixed_v{version}",
        api_port=args.api_ports[index], management_port=args.management_ports[index],
        duration=args.duration,
    )


def verify_fixture(config, index):
    sql = """
        SELECT (SELECT max(version::int) FROM public.flyway_schema_history WHERE success),
               to_regclass('noddsay.gameplay_logs_camera_map_version_idx') IS NOT NULL,
               (SELECT count(*) FROM noddsay.gameplay_logs),
               (SELECT count(*) FROM noddsay.accounts);
    """
    actual = MIXED["sql"](config, sql)
    expected = "30|f|0|0" if index == 0 else "31|t|0|0"
    if actual != expected:
        raise RuntimeError(f"{config.db_name} must be a fresh fixture ({expected}). Found {actual}.")
    MIXED["scrape"](config)


def run_pair(configs, players, password, order):
    workload = MIXED["build_workload"](players, password)
    sleep(61 - time() % 60)
    results = {
        SCHEMAS[index]: MIXED["run_workload"](configs[index], len(players), workload)
        for index in order
    }
    before, after = (results[schema] for schema in SCHEMAS)
    minute = lambda result: int(datetime.fromisoformat(result["started_at_utc"]).timestamp()) // 60
    expected_ranking = {"HTTP_200": min(600, len(players))}
    if len(players) > 600:
        expected_ranking["HTTP_429"] = len(players) - 600
    comparable = (
        minute(before) == minute(after)
        and before["initial_gameplay_logs"] == after["initial_gameplay_logs"]
        and all(r["endpoints"]["upload"]["outcomes"] == {"HTTP_200": len(players)} for r in results.values())
        and all(r["endpoints"]["ranking"]["outcomes"] == expected_ranking for r in results.values())
        and all(r["endpoints"]["login"]["outcomes"] == {"HTTP_200": (len(players) + 9) // 10}
                for r in results.values())
    )
    upload = [results[schema]["endpoints"]["upload"]["successful_p95_ms"] for schema in SCHEMAS]
    return {
        "players": len(players), "order": [SCHEMAS[index] for index in order], "comparable": comparable,
        "upload_p95_change_ms": round(upload[1] - upload[0], 3) if None not in upload else None,
        "schemas": results,
    }


def write_probe(config):
    result = json.loads(MIXED["sql"](config, WRITE_PROBE))[0]
    plan = result["Plan"]
    if plan["Plans"][0]["Actual Rows"] != 1000:
        raise RuntimeError("The write probe requires 1,000 fixture rows")
    return {
        "execution_ms": result["Execution Time"],
        "wal_records": plan["WAL Records"], "wal_bytes": plan["WAL Bytes"],
    }


def compare_writes(configs):
    samples = {schema: [] for schema in SCHEMAS}
    for config in configs:
        write_probe(config)
    for iteration in range(5):
        for index in ([0, 1] if iteration % 2 == 0 else [1, 0]):
            samples[SCHEMAS[index]].append(write_probe(configs[index]))
    return {
        schema: {"samples": results,
                 "execution_median_ms": median(result["execution_ms"] for result in results),
                 "wal_records_median": median(result["wal_records"] for result in results),
                 "wal_bytes_median": median(result["wal_bytes"] for result in results)}
        for schema, results in samples.items()
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--psql", default="psql")
    parser.add_argument("--db-port", type=int, default=5432)
    parser.add_argument("--api-ports", type=int, nargs=2, default=[18080, 18081])
    parser.add_argument("--management-ports", type=int, nargs=2, default=[19090, 19091])
    parser.add_argument("--players", type=int, nargs="+", default=[50, 500, 1000, 1000])
    parser.add_argument("--duration", type=int, default=25)
    parser.add_argument("--revision", required=True, help="Git revision of the shared API binary")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if min(args.players) < 1 or not 1 <= args.duration <= 25:
        parser.error("Player counts must be positive and duration must be 1–25 seconds.")
    configs = [target(args, index) for index in range(2)]
    players, password, sql = MIXED["build_fixture"](max(20, *args.players))
    for index, config in enumerate(configs):
        verify_fixture(config, index)
        MIXED["sql"](config, sql)

    warmup = MIXED["build_workload"](players[:20], password)
    for config in configs:
        config.duration = 4
        result = MIXED["run_workload"](config, 20, warmup)
        if any(endpoint["error_rate"] != 0.0 for endpoint in result["endpoints"].values()):
            parser.exit(1, f"Warm-up failed for {config.db_name}: {result['endpoints']}\n")
        config.duration = args.duration

    report = {"revision": args.revision, "stage_duration_seconds": args.duration, "pairs": []}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    for index, count in enumerate(args.players):
        for config in configs:
            MIXED["sql"](config, "ANALYZE noddsay.gameplay_logs;")
        order = [0, 1] if index % 2 == 0 else [1, 0]
        pair = run_pair(configs, players[:count], password, order)
        report["pairs"].append(pair)
        args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
        print(f"{count} players: upload p95 delta {pair['upload_p95_change_ms']} ms "
              f"(comparable: {pair['comparable']})", flush=True)
        if not pair["comparable"]:
            parser.exit(1, "Paired stage conditions differed. See the report.\n")

    if sum(args.players) + 20 >= 1000:
        report["postgres_1000_row_insert_rollback"] = compare_writes(configs)
        args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
