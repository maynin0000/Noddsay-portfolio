#!/usr/bin/env python3
"""Measure synchronized web logins against a Noddsay instance.

By default it targets a local API over loopback HTTP. With --base-url it can target any instance, e.g. a
temporary EC2 test API directly or through its HTTPS proxy. With --metrics-url it scrapes the API's
Prometheus endpoint before and after each round, so the client-side login time can be split into
password-slot wait, PBKDF2 hashing, the rest of the server's request handling, and what lies outside the
server (proxy, TLS and network).
"""

import argparse
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
import hashlib
import http.client
from http.cookies import SimpleCookie
import json
import math
import os
from pathlib import Path
import re
import ssl
import secrets
import subprocess
from threading import Barrier
from time import perf_counter, sleep
from urllib.parse import urlsplit
from urllib.request import urlopen
from uuid import uuid4


WEB_AUTH = "/api/v1/web/auth"
HOST = "127.0.0.1"
DATABASE = "noddsay_perf"
LOGIN_P95_TARGET_MS = 10_000


def seed_accounts(args):
    """Create independent synthetic users outside the measured window."""
    password = secrets.token_urlsafe(24)
    run_id = uuid4().hex
    emails = [f"perf-{run_id}-{i}@example.test" for i in range(args.clients)]
    rows = []
    for email in emails:
        salt = secrets.token_bytes(16)
        digest = hashlib.pbkdf2_hmac("sha256", password.encode(), salt, 600_000)
        password_hash = "{pbkdf2-sha256-600k}" + (salt + digest).hex()
        rows.append(f"('{uuid4()}', '{email}', '{password_hash}', 'Perf Player')")

    sql = "INSERT INTO noddsay.accounts (user_id, email, password_hash, display_name) VALUES\n"
    sql += ",\n".join(rows) + ";\n"
    command = [
        args.psql, "-X", "-w", "-q", "-v", "ON_ERROR_STOP=1",
        "-h", args.db_host, "-p", str(args.db_port), "-d", args.database,
    ]
    env = {key: value for key, value in os.environ.items() if key not in {"PGSERVICE", "PGSERVICEFILE"}}
    subprocess.run(command, input=sql, text=True, check=True, env=env)
    return emails, password


def connection(args):
    url = urlsplit(args.base_url)
    if url.scheme == "https":
        # Certificates are verified, as a browser would.
        return http.client.HTTPSConnection(url.hostname, url.port or 443, timeout=args.timeout,
                                           context=ssl.create_default_context())
    return http.client.HTTPConnection(url.hostname, url.port or 80, timeout=args.timeout)


METRIC = re.compile(r'^([a-zA-Z_:][a-zA-Z0-9_:]*)(\{[^}]*\})?\s+([-+0-9.eEInfNa]+)$')


def scrape(args):
    """Sum the login-related Prometheus series. Returns None when no metrics URL is configured."""
    if not args.metrics_url:
        return None
    with urlopen(args.metrics_url, timeout=10) as response:
        text = response.read().decode("utf-8")
    totals = Counter()
    for line in text.splitlines():
        match = METRIC.match(line)
        if not match:
            continue
        name, labels, value = match.group(1), match.group(2) or "", float(match.group(3))
        if name.startswith("noddsay_login_password_") and (name.endswith("_sum") or name.endswith("_count")
                                                          or name.endswith("_total")):
            key = name + (re.search(r'reason="([^"]+)"', labels).group(0) if "reason=" in labels else "")
            totals[key] += value
        elif name.startswith("http_server_requests_seconds_") and 'uri="' + WEB_AUTH + '/login"' in labels \
                and (name.endswith("_sum") or name.endswith("_count")):
            totals[name] += value
        elif name == "process_cpu_usage" or name == "system_cpu_usage":
            totals[name] = value
    return totals


def breakdown(before, after, client_login_ms):
    """Average per-login milliseconds between two scrapes."""
    if before is None or after is None:
        return None
    delta = {key: after.get(key, 0) - before.get(key, 0) for key in set(before) | set(after)}

    def avg(prefix):
        count = delta.get(prefix + "_count", 0)
        return round(delta.get(prefix + "_sum", 0) / count * 1000, 3) if count else None

    queue, hashing = avg("noddsay_login_password_queue_seconds"), avg("noddsay_login_password_hash_seconds")
    server = avg("http_server_requests_seconds")
    client = round(sum(client_login_ms) / len(client_login_ms), 3) if client_login_ms else None
    result = {
        "password_checks": delta.get("noddsay_login_password_hash_seconds_count", 0),
        "queue_wait_avg_ms": queue, "hash_avg_ms": hashing,
        "server_login_avg_ms": server, "client_login_avg_ms": client,
        "rejected": {k: v for k, v in delta.items() if k.startswith("noddsay_login_password_rejected") and v},
    }
    if None not in (queue, hashing, server):
        result["server_other_avg_ms"] = round(server - queue - hashing, 3)
    if None not in (server, client):
        # Proxy, TLS, network and client-side queueing; everything the API did not see.
        result["outside_server_avg_ms"] = round(client - server, 3)
    return result


def request(args, path, body=None, headers=None):
    client = connection(args)
    started = perf_counter()
    try:
        if body is None:
            client.request("GET", WEB_AUTH + path, headers=headers or {})
        else:
            client.request("POST", WEB_AUTH + path, json.dumps(body), headers)
        response = client.getresponse()
        raw = response.read()
        elapsed = (perf_counter() - started) * 1000
        if response.status != 200:
            return f"HTTP_{response.status}", elapsed, {}, None
        cookies = SimpleCookie()
        for name, value in response.getheaders():
            if name.lower() == "set-cookie":
                cookies.load(value)
        cookie = cookies.get("noddsay-web-dev") or cookies.get("__Host-noddsay-web")
        try:
            payload = json.loads(raw)
        except ValueError:
            payload = None
        if not isinstance(payload, dict) or cookie is None or not cookie.value:
            return "INVALID_RESPONSE", elapsed, {}, None
        return "HTTP_200", elapsed, payload, f"{cookie.key}={cookie.coded_value}"
    except TimeoutError:
        return "TIMEOUT", (perf_counter() - started) * 1000, {}, None
    except (OSError, http.client.HTTPException):
        return "CONNECTION_ERROR", (perf_counter() - started) * 1000, {}, None
    finally:
        client.close()


def bootstrap(args):
    status, ms, payload, cookie = request(args, "/session")
    csrf = payload.get("csrfToken")
    if status == "HTTP_200" and (payload.get("status") != "ANONYMOUS" or not csrf):
        status = "INVALID_RESPONSE"
    return (status, ms), cookie, csrf


def login(args, start, email, password, cookie, csrf):
    headers = {"Content-Type": "application/json", "Cookie": cookie,
               "Origin": args.origin, "X-CSRF-Token": csrf}
    start.wait()
    status, ms, payload, new_cookie = request(
        args, "/login", {"email": email, "password": password}, headers,
    )
    if status == "HTTP_200" and (payload.get("status") != "AUTHENTICATED" or new_cookie == cookie):
        status = "INVALID_RESPONSE"
    return status, ms


def summarize(samples):
    counts = Counter(status for status, _ in samples)
    successful = sorted(ms for status, ms in samples if status == "HTTP_200")
    p95 = successful[math.ceil(0.95 * len(successful)) - 1] if successful else None
    return {
        "requests": len(samples),
        "outcomes": dict(sorted(counts.items())),
        "error_rate": (len(samples) - len(successful)) / len(samples) if samples else None,
        "successful_p95_ms": round(p95, 3) if p95 is not None else None,
    }


def run(args, emails, password):
    rounds = []
    all_logins = []
    with ThreadPoolExecutor(max_workers=args.clients) as pool:
        for index in range(args.rounds):
            if index:
                sleep(args.round_pause)
            sessions = list(pool.map(bootstrap, [args] * args.clients))
            bootstraps = [result for result, _, _ in sessions]
            logins = []
            metrics_before = scrape(args)
            if all(status == "HTTP_200" for status, _ in bootstraps):
                barrier = Barrier(args.clients)
                futures = [
                    pool.submit(login, args, barrier, email, password, cookie, csrf)
                    for email, (_, cookie, csrf) in zip(emails, sessions, strict=True)
                ]
                logins = [future.result() for future in futures]
            summary = {"bootstrap": summarize(bootstraps), "login": summarize(logins)}
            split = breakdown(metrics_before, scrape(args), [ms for status, ms in logins if status == "HTTP_200"])
            if split is not None:
                summary["breakdown"] = split
            rounds.append(summary)
            all_logins.extend(logins)
            print(f"Round {index + 1}/{args.rounds}: {summary}", flush=True)
    aggregate = summarize(all_logins)
    return rounds, aggregate


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--psql", default="psql")
    parser.add_argument("--db-host", default=HOST)
    parser.add_argument("--db-port", type=int, default=5432)
    parser.add_argument("--database", default=DATABASE)
    parser.add_argument("--api-port", type=int, default=8080)
    parser.add_argument("--base-url", help="API origin to call, e.g. https://perf.example.test. "
                        "Defaults to http://127.0.0.1:<api-port>")
    parser.add_argument("--origin", help="Origin header; must equal the API's WEB_ORIGIN. Defaults to --base-url")
    parser.add_argument("--metrics-url", help="Prometheus endpoint of the same API, e.g. "
                        "http://127.0.0.1:19090/actuator/prometheus (perf profile)")
    parser.add_argument("--path-label", default="local-loopback",
                        help="Free text recorded in the report, e.g. ec2-direct or ec2-https-proxy")
    parser.add_argument("--environment", default="", help="Free text: host, vCPU, limits, JVM, DB")
    parser.add_argument("--clients", type=int, default=50)
    parser.add_argument("--rounds", type=int, default=3)
    parser.add_argument("--round-pause", type=float, default=60,
                        help="Seconds between rounds, outside the measured window")
    parser.add_argument("--timeout", type=float, default=40)
    parser.add_argument("--revision", required=True, help="Git revision of the running API")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if min(args.clients, args.rounds, args.timeout) <= 0:
        parser.error("--clients, --rounds and --timeout must be positive")
    if args.round_pause < 0:
        parser.error("--round-pause must be nonnegative")
    args.base_url = (args.base_url or f"http://{HOST}:{args.api_port}").rstrip("/")
    args.origin = args.origin or args.base_url

    emails, password = seed_accounts(args)
    started_at = datetime.now(timezone.utc)
    rounds, aggregate = run(args, emails, password)
    p95 = aggregate["successful_p95_ms"]
    all_successful = aggregate["outcomes"].get("HTTP_200") == args.clients * args.rounds
    passed = all_successful and p95 is not None and p95 <= LOGIN_P95_TARGET_MS
    report = {
        "revision": args.revision,
        "started_at_utc": started_at.isoformat(),
        "path": args.path_label,
        "base_url_scheme": urlsplit(args.base_url).scheme,
        "environment": args.environment,
        "clients_per_round": args.clients,
        "request_timeout_seconds": args.timeout,
        "round_pause_seconds": args.round_pause,
        "login_p95_target_ms": LOGIN_P95_TARGET_MS,
        "rounds": rounds,
        "login": aggregate,
        "passed": passed,
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(f"{args.output}: {aggregate} (target {'met' if passed else 'missed'})")
    return 0 if passed else 1


if __name__ == "__main__":
    raise SystemExit(main())
