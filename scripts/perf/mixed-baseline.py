#!/usr/bin/env python3
"""Replay a paced mix of native login, gameplay upload and ranking on a local API."""

import argparse
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
from datetime import datetime, timedelta, timezone
import hashlib
import http.client
import json
import math
from pathlib import Path
import secrets
import subprocess
from time import perf_counter, sleep, time
from urllib.request import urlopen
from uuid import uuid4


HOST = "127.0.0.1"
MAP = "tropical-river"
LOGIN = "/api/v1/auth/login"
UPLOAD = "/api/v1/users/me/gameplay-logs"
RANKING = f"/api/v1/rankings?mapId={MAP}"


def sql(args, statement):
    command = [args.psql, "-X", "-w", "-qAt", "-v", "ON_ERROR_STOP=1",
               "-h", HOST, "-p", str(args.db_port), "-d", args.db_name]
    return subprocess.run(command, text=True, input=statement, stdout=subprocess.PIPE,
                          check=True).stdout.strip()


def build_fixture(count):
    password = secrets.token_urlsafe(24)
    salt = secrets.token_bytes(16)
    digest = hashlib.pbkdf2_hmac("sha256", password.encode(), salt, 600_000)
    encoded = "{pbkdf2-sha256-600k}" + (salt + digest).hex()
    players, accounts, sessions, access = [], [], [], []
    for _ in range(count):
        user_id, session_id = uuid4(), uuid4()
        email = f"perf-{user_id.hex}@example.test"
        token = "a_" + secrets.token_urlsafe(32)
        token_hash = hashlib.sha256(token.encode()).hexdigest()
        players.append((email, token))
        accounts.append(f"('{user_id}','{email}','{encoded}','Perf Player')")
        sessions.append(f"('{session_id}','{user_id}',now(),now()+interval '15 minutes')")
        access.append(f"('{token_hash}','{session_id}',now()+interval '15 minutes')")
    statements = (
        "BEGIN;INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES "
        + ",".join(accounts) + ";"
        "INSERT INTO noddsay.auth_sessions(session_id,user_id,created_at,expires_at) VALUES "
        + ",".join(sessions) + ";"
        "INSERT INTO noddsay.access_tokens(token_hash,session_id,expires_at) VALUES "
        + ",".join(access) + ";COMMIT;"
    )
    return players, password, statements


def seed(args):
    players, password, statements = build_fixture(max(args.players))
    sql(args, statements)
    return players, password


def gameplay_log():
    now = datetime.now(timezone.utc)
    return {
        "schema": 1, "clientVersion": "perf", "mapId": MAP, "mapName": "Tropical River",
        "mapVersion": "1.0.0", "rulesVersion": "1.0.0",
        "startedAt": (now - timedelta(seconds=160)).isoformat(), "endedAt": now.isoformat(),
        "inputMode": "CAMERA", "playDurationMs": 160_000, "pausedDurationMs": 0,
        "endReason": "COMPLETED", "winnerTeam": 1, "rules": {"wingsDurationMs": 4000},
        "teams": [
            {"teamId": 1, "teamName": "Perf One", "characterIds": [None, None],
             "completed": True, "finishTimeMs": 140_000, "result": "WIN"},
            {"teamId": 2, "teamName": "Perf Two", "characterIds": [None, None],
             "completed": True, "finishTimeMs": 150_000, "result": "LOSS"},
        ],
        "itemEvents": [], "collisionEvents": [],
    }


def send(args, due_at, method, path, expected_key, body=None, token=None):
    started = perf_counter()
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    with closing(http.client.HTTPConnection(HOST, args.api_port, timeout=40)) as client:
        try:
            client.request(method, path, json.dumps(body) if body is not None else None, headers)
            response = client.getresponse()
            raw = response.read()
            outcome = f"HTTP_{response.status}"
            if response.status == 200:
                try:
                    payload = json.loads(raw)
                    if not isinstance(payload, dict) or expected_key not in payload:
                        outcome = "INVALID_RESPONSE"
                    elif expected_key == "stored" and payload[expected_key] is not True:
                        outcome = "INVALID_RESPONSE"
                except ValueError:
                    outcome = "INVALID_RESPONSE"
        except TimeoutError:
            outcome = "TIMEOUT"
        except (OSError, http.client.HTTPException):
            outcome = "CONNECTION_ERROR"
    return outcome, (perf_counter() - started) * 1000, (started - due_at) * 1000


def p95(samples):
    return round(sorted(samples)[math.ceil(0.95 * len(samples)) - 1], 3) if samples else None


def summarize(samples):
    outcomes = Counter(outcome for outcome, _, _ in samples)
    return {
        "requests": len(samples),
        "outcomes": dict(sorted(outcomes.items())),
        "error_rate": (len(samples) - outcomes["HTTP_200"]) / len(samples),
        "successful_p95_ms": p95([elapsed for outcome, elapsed, _ in samples if outcome == "HTTP_200"]),
        "dispatch_delay_p95_ms": p95([delay for _, _, delay in samples]),
    }


def scrape(args):
    with urlopen(f"http://{HOST}:{args.management_port}/actuator/prometheus", timeout=5) as response:
        lines = response.read().decode().splitlines()
    return {
        name: float(value)
        for line in lines if line.startswith("noddsay_login_password_")
        for name, value in [line.rsplit(maxsplit=1)]
    }


def login_metrics(before, after):
    metrics = {}
    for kind in ("queue", "hash"):
        prefix = f"noddsay_login_password_{kind}_seconds"
        count = int(after[prefix + "_count"] - before[prefix + "_count"])
        seconds = after[prefix + "_sum"] - before[prefix + "_sum"]
        metrics[kind] = {"samples": count, "mean_ms": round(seconds * 1000 / count, 3) if count else None}
    metrics["rejections"] = {
        reason: int(after[key] - before[key])
        for reason in ("queue_full", "queue_timeout", "interrupted")
        for key in [f'noddsay_login_password_rejected_total{{reason="{reason}"}}']
    }
    return metrics


def build_workload(players, password):
    requests = []
    login_stride = 10
    for index, (email, token) in enumerate(players):
        requests.append(((index + 0.25) / len(players), "upload", "PUT",
                         f"{UPLOAD}/{uuid4()}", "stored", gameplay_log(), token))
        requests.append(((index + 0.75) / len(players), "ranking", "GET",
                         RANKING, "entries", None, None))
        if index % login_stride == 0:
            requests.append((index / len(players), "login", "POST", LOGIN,
                             "accessToken", {"email": email, "password": password}, None))

    return sorted(requests)


def run_workload(args, player_count, requests):
    initial_logs = int(sql(args, "SELECT count(*) FROM noddsay.gameplay_logs;"))
    before = scrape(args)
    started_at = datetime.now(timezone.utc)
    origin = perf_counter()
    jobs = defaultdict(list)
    with ThreadPoolExecutor(max_workers=32) as pool:
        for fraction, name, *request in requests:
            due_at = origin + fraction * args.duration
            sleep(max(0, due_at - perf_counter()))
            jobs[name].append(pool.submit(send, args, due_at, *request))
    elapsed = perf_counter() - origin
    after = scrape(args)
    results = {name: summarize([future.result() for future in futures]) for name, futures in jobs.items()}
    return {
        "players": player_count, "started_at_utc": started_at.isoformat(),
        "initial_gameplay_logs": initial_logs,
        "elapsed_seconds": round(elapsed, 3), "requested_rps": round(len(requests) / args.duration, 3),
        "observed_rps": round(len(requests) / elapsed, 3), "endpoints": results,
        "password_verification": login_metrics(before, after),
    }


def stage(args, players, password):
    requests = build_workload(players, password)
    # Give each stage its own fixed-minute request-limit window.
    sleep(61 - time() % 60)
    return run_workload(args, len(players), requests)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--psql", default="psql")
    parser.add_argument("--db-port", type=int, default=5432)
    parser.add_argument("--api-port", type=int, default=8080)
    parser.add_argument("--management-port", type=int, default=19090)
    parser.add_argument("--players", nargs="+", type=int, default=[50, 500, 1000])
    parser.add_argument("--duration", type=int, default=25)
    parser.add_argument("--revision", required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.set_defaults(db_name="noddsay_perf")
    args = parser.parse_args()
    if min(args.players) < 1 or not 1 <= args.duration <= 50:
        parser.error("Player counts must be positive and duration must be 1–50 seconds")

    scrape(args)
    players, password = seed(args)
    report = {"revision": args.revision, "stage_duration_seconds": args.duration, "stages": []}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    for count in args.players:
        result = stage(args, players[:count], password)
        report["stages"].append(result)
        args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
        print(f"{count} players: {result['endpoints']}", flush=True)


if __name__ == "__main__":
    main()
