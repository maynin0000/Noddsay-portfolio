"""카메라 인식률 리포트(S15P31A206-257).

영상 없이 운영 경기를 보고 인식률을 잰다. 게임이 요청한 동작을 정답으로 보고(요청한 순간 플레이어는 그 동작을 하려 했다),
창 안에 잡았는지를 동작 · 자리 · 버전 · 날짜 · 맵별로 모은다. 정답 대비 정확도가 아니라 '요청 성공률'이다(docs/api/camera-logs.md).
원본 로그가 있는 경기는 시간 초과 원인(카메라가 못 봄 · 한 명만 함 · 신호는 있었음 · 동작 신호 없음)과
요청 없는 동작(탈출 X · 독수리)을 혼자 하고 끝난 횟수도 센다. 표준 라이브러리만 쓴다.

  # 운영 서버에서 새 경기만 받아(읽기 전용) 리포트를 만든다. 키 파일은 직접 지정(저장소에 두지 않는다)
  python ai/reports/camera-recognition-report.py --key C:/경로/키.pem
  # 받아 둔 것만으로 다시 만들기, 개발 경기 기록(#meta가 있는 경기 CSV와 race-*.json) 더하기
  python ai/reports/camera-recognition-report.py --local unity/Logs/camera

받은 요약 · 원본은 --cache(기본 Logs/camera-report, git 제외)에 경기 ID 이름으로 둔다. 계정 ID는 받지도 저장하지도 않는다.
리포트 기본 위치는 --cache/report.html.
"""
from __future__ import annotations

import argparse
import gzip
import hashlib
import html
import json
import os
import re
import subprocess
import sys
from collections import defaultdict
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_HOST = 'ubuntu@k15a206.p.ssafy.io'
DATE = re.compile(r'^\d{4}-\d{2}-\d{2}$')
UUID = r'[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'
LOG_KEY = re.compile(rf'^{UUID}/{UUID}/[0-9a-f]{{64}}\.csv\.gz$')
EVENT_ID = re.compile(rf'^{UUID}$')

MOTION_KO = {
    'EscapeX': '탈출 X', 'CrocClap': '악어박수', 'DodgeLeft': '왼쪽 피하기', 'DodgeRight': '오른쪽 피하기', 'Bow': '숙이기',
    'CircleO': 'O', 'Eagle': '독수리', 'Peek': '눈 가리기', 'Hula': '울라울라', 'Surprise': '상상도 못한 정체',
    'Patmat': '패트와매트', 'Fusion': '퓨전', 'Tada': '짜란',
}
# 요청 동작 → 로그 F 줄 moves 칸 이름(혼자 하는 동작). 짝 동작(Hula · Patmat · Fusion · Tada)은 F 줄에 없다.
SOLO_MOVE = {
    'EscapeX': 'EscapeX', 'CrocClap': 'Croc', 'DodgeLeft': 'DodgeLeft', 'DodgeRight': 'DodgeRight', 'Bow': 'Bow',
    'CircleO': 'O', 'Eagle': 'Eagle', 'Peek': 'Peek', 'Surprise': 'Surprise',
}
CAUSES = [
    ('lost', '카메라가 못 봄', '창의 절반 넘게 대상이 안 잡힘(팀은 둘 다 잡혀야 봄)'),
    ('one', '한 명만 함', '팀 요청에서 한 사람만 그 동작이 켜짐'),
    ('signal', '신호는 있었음', '대상의 동작이 켜졌지만 요청 판정까지 못 감(악어박수 순서 · 잡힘 끊김 등)'),
    ('none', '동작 신호 없음', '창 안에서 그 동작이 한 번도 안 켜짐 — 안 했거나 기준에 못 미침'),
    ('pair', '짝 동작', '두 사람 동작은 장면별 판정을 로그에 안 남겨 원인을 못 나눔'),
]
ALWAYS_ON = [('EscapeX', 'TEAMX', '탈출 X'), ('Eagle', 'TEAM', '독수리')]
# NEAR 줄 조건 이름(MoveThresholds 필드) → 뜻. Unity 재생 벤치(CameraReplayBench)와 같다.
COND_KO = {
    'OAbove': 'O: 손목이 코보다 위', 'OStill': 'O: 손 멈춤',
    'EagleSpread': '독수리: 두 손목 사이(어깨너비)', 'EagleLow': '독수리: 손 높이(어깨선 아래)', 'EagleStill': '독수리: 손 멈춤',
    'PeekX': '눈 가리기: 손이 가운데', 'PeekLow': '눈 가리기: 손 높이', 'PeekAbove': '눈 가리기: 손이 코 근처', 'PeekSpread': '눈 가리기: 두 손 좌우', 'PeekStill': '눈 가리기: 손 멈춤',
    'Lean': '피하기: 몸 기울기', 'BowTorso': '몸통/어깨 비율', 'BowNose': '숙이기: 코 높이',
    'UpHigh': '정체: 위 손 높이', 'UpOut': '정체: 위 손 바깥', 'DownLow0': '정체: 아래 손 높이(위쪽 한계)', 'DownLow1': '정체: 아래 손 높이(아래쪽 한계)',
    'DownOut': '정체: 아래 손 바깥', 'UpSide': '정체: 두 손 반대쪽', 'UpStill': '정체: 손 멈춤',
    'CrocGap': '악어박수: 입 벌림', 'CrocDx': '악어박수: 두 손 좌우 차이', 'CrocHigh': '악어박수: 위 손 높이', 'CrocLow0': '악어박수: 아래 손 높이(위)', 'CrocLow1': '악어박수: 아래 손 높이(아래)',
    'EscapeWristUp': '탈출 X: 손목이 팔꿈치 위', 'EscapeCross': '탈출 X: 손목 엇갈림', 'EscapeEye': '탈출 X: 검지가 눈에서 떨어짐', 'EscapeGather': '탈출 X: 손이 가운데', 'EscapeGap': '탈출 X: 두 손 사이',
}
# 정답이 아닌 '대기 창': S15P31A206-250 전 버전은 아이템을 든 팀이 0.5초 쉬면 3초 동안 독수리를 기다리는 팀 요청을 열었다.
# 플레이어가 독수리를 하려던 때가 아니라서(노를 젓는 중이 대부분) 성공률에서 빼고 따로 보여 준다.
LISTENING = {('Eagle', 'team')}
JOIN_S = 0.3        # 같은 동작 덩어리로 잇는 끊김
CANCEL_AS_TIMEOUT_MS = 250  # 창이 끝나기 이만큼 안에 게임이 거두면 시간 초과(Unity CameraRaceStats와 같음)
MATCH_AFTER_S = 4.0  # 혼자 한 덩어리가 끝난 뒤 이만큼 안에 팀 동작이 나가면 '짝이 맞음'


# ---------------------------------------------------------------- 받기(SSH, 읽기 전용)

def ssh(host: str, key: str, command: str, stdin: bytes | None = None) -> bytes:
    args = ['ssh', '-i', key, '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=20', host, command]
    done = subprocess.run(args, input=stdin, capture_output=True)
    if done.returncode != 0:
        raise SystemExit('SSH 실패: ' + done.stderr.decode('utf-8', 'replace').strip())
    return done.stdout


def fetch(args) -> None:
    sfx = '-dev' if args.stack == 'dev' else ''
    where = "created_at >= '%s'" % args.since if args.since else 'true'
    sql = ("SELECT json_build_object('createdAt', created_at, 'logKey', log_key, 'logSha256', log_sha256, 'summary', summary)::text "
           f"FROM noddsay.camera_log_summaries WHERE {where} ORDER BY created_at;\n")
    psql = (f"docker exec -i -e 'PGOPTIONS=-c default_transaction_read_only=on' noddsay-db{sfx} "
            "sh -c 'exec psql -X -At -v ON_ERROR_STOP=1 -U \"$POSTGRES_USER\" -d \"$POSTGRES_DB\"'")
    rows = [json.loads(line) for line in ssh(args.host, args.key, psql, sql.encode()).decode('utf-8').splitlines() if line.strip()]
    out = cache_dir(args)
    out.mkdir(parents=True, exist_ok=True)
    got = 0
    for row in rows:
        summary = row['summary']
        event = str(summary.get('eventId', ''))
        if not EVENT_ID.match(event):
            continue
        (out / f'{event}.json').write_text(json.dumps({'createdAt': row['createdAt'], 'summary': summary}, ensure_ascii=False), encoding='utf-8')
        key, sha = row.get('logKey'), row.get('logSha256')
        raw = out / f'{event}.csv.gz'
        if not key or not LOG_KEY.match(key) or (raw.exists() and hashlib.sha256(raw.read_bytes()).hexdigest() == sha):
            continue
        data = ssh(args.host, args.key, f'docker exec noddsay-api{sfx} cat /var/lib/noddsay/camera-logs/{key}')
        if hashlib.sha256(data).hexdigest() != sha:
            print(f'  {event[:8]} 원본 해시가 달라 건너뜀', file=sys.stderr)
            continue
        raw.write_bytes(data)
        got += 1
    print(f'요약 {len(rows)}판, 새 원본 {got}개 → {out}')


def cache_dir(args) -> Path:
    return Path(args.cache) / args.stack


# ---------------------------------------------------------------- 읽기

class Game:
    def __init__(self, event: str):
        self.event = event
        self.summary: dict | None = None
        self.meta: dict = {}
        self.log: dict | None = None
        self.source = ''

    def _get(self, key, default=''):
        if self.summary and self.summary.get(key) is not None:
            return self.summary[key]
        return self.meta.get(key, default)

    @property
    def version(self): return str(self._get('clientVersion', '?'))
    @property
    def map(self): return str(self._get('mapId', '?'))
    @property
    def started(self): return str(self._get('startedAt', ''))
    @property
    def date(self): return self.started[:10] or '?'

    @property
    def minutes(self) -> float:
        if self.summary and self.summary.get('durationMs') is not None:
            return self.summary['durationMs'] / 60000
        return (self.log['end'] / 60) if self.log else 0


def read_text(path: Path) -> str:
    data = path.read_bytes()
    if path.suffix == '.gz':
        data = gzip.decompress(data)
    return data.decode('utf-8', 'replace')


def parse_log(text: str) -> dict | None:
    lines = text.splitlines()
    if not lines or not lines[0].startswith('#meta '):
        return None
    meta = json.loads(lines[0][6:])
    frames = defaultdict(list)          # slot → [(t, tracking, row, present, moves)]
    reqs, ges, cancels, team_fires = [], {}, {}, []
    near = defaultdict(list)            # 요청 번호 → [{slot, code, share, slack, cond, value, above, thr}] (S15P31A206-258 NEAR 줄)
    joints = False
    end = 0.0
    for line in lines[2:]:
        head = line.split(',', 2)
        if len(head) < 3:
            continue
        try:
            t = float(head[0])
        except ValueError:
            continue
        end = max(end, t)
        kind = head[1]
        if kind in ('J', 'P'):  # 관절 좌표는 재생 벤치(Unity)가 쓴다
            joints = True
            continue
        c = line.split(',')
        if kind == 'NEAR' and len(c) >= 11:
            try:
                near[c[2]].append({'slot': int(c[3]), 'code': c[4], 'share': float(c[5]), 'slack': float(c[6]) if c[6] else None,
                                   'cond': c[7] or None, 'value': float(c[8]) if c[8] else None, 'above': c[9] == '>', 'thr': float(c[10]) if c[10] else None})
            except ValueError:
                pass
        elif kind == 'F' and len(c) >= 13:
            moves = frozenset() if c[12] in ('', '-') else frozenset(c[12].split('|'))
            frames[int(c[2])].append((t, c[5], c[6], c[3] == '1', moves))
        elif kind == 'REQ' and len(c) >= 7:
            reqs.append({'id': c[2], 't': t, 'slot': int(c[3]), 'team': c[4], 'codes': c[5].split('|'), 'window': float(c[6])})
        elif kind == 'GES' and len(c) >= 5:
            ges.setdefault(c[2], t)
        elif kind == 'CANCEL' and len(c) >= 4:
            cancels.setdefault(c[2], (t, float(c[3])))
        elif kind == 'TEAMX' and len(c) >= 3:
            team_fires.append((t, int(c[2]), 'EscapeX'))
        elif kind == 'TEAM' and len(c) >= 4:
            team_fires.append((t, int(c[2]), c[3]))
    return {'meta': meta, 'frames': frames, 'reqs': reqs, 'ges': ges, 'cancels': cancels, 'team_fires': team_fires, 'end': end,
            'near': near, 'joints': joints}


def load(args) -> list[Game]:
    games: dict[str, Game] = {}

    def game(event: str) -> Game:
        return games.setdefault(event, Game(event))

    folders = [cache_dir(args)] + [Path(p) for p in args.local]
    for folder in folders:
        if not folder.exists():
            continue
        for path in sorted(folder.rglob('*')):
            name = path.name
            try:
                if name.endswith('.json'):
                    data = json.loads(path.read_text(encoding='utf-8'))
                    summary = data.get('summary', data)
                    if isinstance(summary, dict) and summary.get('schema') == 1 and EVENT_ID.match(str(summary.get('eventId', ''))):
                        g = game(summary['eventId'])
                        g.summary = summary
                        g.source = g.source or str(folder)
                elif name.endswith('.csv') or name.endswith('.csv.gz'):
                    log = parse_log(read_text(path))
                    if log and EVENT_ID.match(str(log['meta'].get('eventId', ''))):
                        g = game(log['meta']['eventId'])
                        g.log, g.meta = log, log['meta']
                        g.source = g.source or str(folder)
            except (OSError, ValueError, json.JSONDecodeError) as e:
                print(f'  읽지 못함 {path}: {e}', file=sys.stderr)
    picked = []
    for g in games.values():
        if args.since and g.date < args.since:
            continue
        if args.until and g.date > args.until:
            continue
        if args.version and g.version != args.version:
            continue
        picked.append(g)
    return sorted(picked, key=lambda g: g.started)


# ---------------------------------------------------------------- 계산

def targets(req: dict) -> list[int]:
    if req['slot'] > 0:
        return [req['slot']]
    return [1, 2] if req['team'] in ('A', '0', 'Team1') else [3, 4]


def window_frames(log: dict, slot: int, t0: float, t1: float):
    return [f for f in log['frames'].get(slot, []) if t0 <= f[0] <= t1]


def raw_requests(log: dict) -> list[dict]:
    """원본 로그에서 요청마다 결과 · 걸린 시간 · 시간 초과 원인(CameraRaceStats와 같은 규칙)."""
    out = []
    for r in log['reqs']:
        t0, win = r['t'], r['window'] / 1000
        g, c = log['ges'].get(r['id']), log['cancels'].get(r['id'])
        tg = targets(r)
        item = {'motion': '|'.join(r['codes']), 'target': 'slot' if r['slot'] > 0 else 'team',
                'targetId': r['slot'] if r['slot'] > 0 else (1 if tg[0] == 1 else 2), 'latencyMs': None, 'cause': None,
                'near': log.get('near', {}).get(r['id'], [])}
        if g is not None and (c is None or g <= c[0]):
            item['outcome'] = 'recognized'
            item['latencyMs'] = round((g - t0) * 1000)
        elif c is not None:  # 창이 끝나기 0.25초 안에 거둔 것도 시간 초과(번개 방어, CameraRaceStats.CancelAsTimeoutMs)
            item['outcome'] = 'timedOut' if c[1] >= r['window'] - CANCEL_AS_TIMEOUT_MS else 'cancelled'
        else:
            item['outcome'] = 'timedOut' if log['end'] - t0 >= win else 'cancelled'
        if item['outcome'] == 'timedOut':
            item['cause'] = timeout_cause(log, r, tg, t0, t0 + win)
        out.append(item)
    return out


def timeout_cause(log: dict, r: dict, tg: list[int], t0: float, t1: float) -> str:
    seats = {s: window_frames(log, s, t0, t1) for s in tg}
    times = sorted({f[0] for fs in seats.values() for f in fs})
    if times:
        tracked = {s: {f[0] for f in fs if f[1] == 'Tracked'} for s, fs in seats.items()}
        seen = sum(1 for t in times if all(t in tracked[s] for s in tg))
        if seen / len(times) < 0.5:
            return 'lost'
    else:
        return 'lost'
    names = [SOLO_MOVE[c] for c in r['codes'] if c in SOLO_MOVE]
    if not names:
        return 'pair'
    did = [s for s, fs in seats.items() if any(f[1] == 'Tracked' and any(n in f[4] for n in names) for f in fs)]
    if len(tg) == 2 and len(did) == 1:
        return 'one'
    return 'signal' if did else 'none'


def episodes(frames, name: str, busy) -> list[tuple[float, float]]:
    eps, start, last = [], None, None
    for t, tracking, _row, _present, moves in frames:
        on = tracking == 'Tracked' and name in moves and not busy(t)
        if on:
            if start is None or t - last > JOIN_S:
                if start is not None:
                    eps.append((start, last))
                start = t
            last = t
    if start is not None:
        eps.append((start, last))
    return eps


def old_eagle(log: dict) -> bool:
    """독수리를 대기 창(팀 요청)으로만 받던 버전의 경기인가(그 경기의 독수리는 상시 동작으로 세지 않는다)."""
    return any(r['slot'] == 0 and r['codes'] == ['Eagle'] for r in log['reqs'])


def always_on(log: dict) -> dict:
    """요청 없는 팀 동작: 팀마다 나간 횟수, 자리마다 그 동작을 한 덩어리 수 · 짝 없이 끝난 덩어리 수."""
    spans = defaultdict(list)  # slot → 요청이 걸린 구간(그 동안은 요청 답이라 상시 동작으로 안 셈)
    for r in log['reqs']:
        t0 = r['t']
        ends = [t0 + r['window'] / 1000]
        if r['id'] in log['ges']:
            ends.append(log['ges'][r['id']])
        if r['id'] in log['cancels']:
            ends.append(log['cancels'][r['id']][0])
        for s in targets(r):
            spans[s].append((t0, min(ends) + 1.0))
    out = {}
    for code, _kind, _label in ALWAYS_ON:
        fires = [(t, team) for t, team, c in log['team_fires'] if c == code]
        seat = {}
        for slot in (1, 2, 3, 4):
            team = 1 if slot <= 2 else 2
            busy = lambda t, s=slot: any(a <= t <= b for a, b in spans[s])
            eps = episodes(log['frames'].get(slot, []), code, busy)
            alone = sum(1 for a, b in eps if not any(tm == team and a - 0.5 <= t <= b + MATCH_AFTER_S for t, tm in fires))
            seat[slot] = (len(eps), alone)
        out[code] = {'fires': {1: sum(1 for _, tm in fires if tm == 1), 2: sum(1 for _, tm in fires if tm == 2)}, 'seat': seat}
    return out


def raw_seats(log: dict) -> list[dict]:
    """요약이 없는 경기(개발 기록)의 자리별 잡힘 · 노 젓기 시간(장면 간격, 0.5초 넘는 틈은 0.5초로)."""
    out = []
    for slot in (1, 2, 3, 4):
        fs = log['frames'].get(slot, [])
        row = defaultdict(float)
        present = 0
        for i, f in enumerate(fs):
            dt = min((fs[i + 1][0] - f[0]) if i + 1 < len(fs) else 0, 0.5)
            row[f[2].lower()] += dt
            present += f[3]
        out.append({'slot': slot, 'presentRatio': present / len(fs) if fs else None, 'lostCount': None,
                    'rowSeconds': {'forward': row['forward'], 'backward': row['backward'], 'none': row['none']},
                    'forwardToBackwardFlips': None})
    return out


def request_counts(g: Game) -> list[dict]:
    """경기 하나의 요청 집계. 원본이 있으면 원본으로 다시 센다(번개 방어처럼 창 끝 직전에 거둔 요청을 시간 초과로 — 예전 빌드 요약은 취소로 셌다).
    원본이 없으면(만료) Unity가 낸 요약 값."""
    if g.log is None:
        return [dict(r) for r in (g.summary or {}).get('requests', [])]
    acc = {}
    for r in raw_requests(g.log):
        k = (r['motion'], r['target'], r['targetId'])
        a = acc.setdefault(k, {'motion': k[0], 'target': k[1], 'targetId': k[2], 'asked': 0, 'recognized': 0, 'timedOut': 0, 'cancelled': 0,
                                'trackingLostTimeouts': 0})
        a['asked'] += 1
        a[r['outcome']] += 1
        a['trackingLostTimeouts'] += r['cause'] == 'lost'
    return list(acc.values())


def check_summary(g: Game) -> bool | None:
    """요약 숫자를 원본으로 다시 셌을 때 같은가(둘 다 있을 때만)."""
    if g.summary is None or g.log is None:
        return None
    mine = defaultdict(lambda: [0, 0, 0])
    for r in raw_requests(g.log):
        k = (r['motion'], r['target'], int(r['targetId']))
        mine[k][['recognized', 'timedOut', 'cancelled'].index(r['outcome'])] += 1
    theirs = {(r['motion'], r['target'], int(r['targetId'])): [r['recognized'], r['timedOut'], r['cancelled']] for r in g.summary.get('requests', [])}
    return dict(mine) == theirs


def percentile(xs: list[float], q: float) -> float | None:
    if not xs:
        return None
    xs = sorted(xs)
    pos = (len(xs) - 1) * q
    lo = int(pos)
    hi = min(lo + 1, len(xs) - 1)
    return xs[lo] + (xs[hi] - xs[lo]) * (pos - lo)


def motion_label(motion: str, target: str) -> str:
    parts = [MOTION_KO.get(m, m) for m in motion.split('|')]
    name = ' / '.join(parts) + (' (퀴즈)' if len(parts) > 1 else '')
    return f'{name} · {"팀" if target == "team" else "한 사람"}'


def rate(rec: int, to: int) -> float | None:
    return rec / (rec + to) if rec + to else None


# ---------------------------------------------------------------- HTML

CSS = """
:root{--bg:#f7f7f5;--card:#fff;--ink:#1d1d1b;--soft:#6b6b66;--line:#e3e2dc;--good:#2f7d4f;--warn:#b7791f;--bad:#c0392b;--bar:#d9e8df;--accent:#2f6fb0}
@media (prefers-color-scheme:dark){:root{--bg:#161615;--card:#1f1f1d;--ink:#ecebe6;--soft:#a3a29c;--line:#34332f;--good:#5cbf86;--warn:#e0a84a;--bad:#ef6f61;--bar:#2b3d33;--accent:#6aa5e0}}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--ink);font:14px/1.55 -apple-system,'Segoe UI','Malgun Gothic',sans-serif}
main{max-width:1100px;margin:0 auto;padding:24px 16px 64px}h1{font-size:22px;margin:0 0 4px}h2{font-size:17px;margin:36px 0 8px}
p.lead,.note{color:var(--soft);margin:4px 0 12px}.cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:10px;margin:16px 0}
.card{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:12px}.card b{display:block;font-size:20px}.card span{color:var(--soft);font-size:12px}
.wrap{overflow-x:auto;background:var(--card);border:1px solid var(--line);border-radius:10px}table{border-collapse:collapse;width:100%;min-width:560px}
th,td{padding:7px 10px;border-bottom:1px solid var(--line);text-align:right;white-space:nowrap}th{font-weight:600;color:var(--soft);font-size:12px;background:var(--card);position:sticky;top:0}
td:first-child,th:first-child{text-align:left}tr:last-child td{border-bottom:0}.r{position:relative}.r i{position:absolute;left:0;top:4px;bottom:4px;background:var(--bar);border-radius:3px;z-index:0}
.r em{position:relative;font-style:normal;z-index:1}.good{color:var(--good)}.warn{color:var(--warn)}.bad{color:var(--bad)}.dim{color:var(--soft)}
code{font-size:12px}details{margin-top:8px}summary{cursor:pointer;color:var(--accent)}
"""


def esc(v) -> str:
    return html.escape(str(v))


def pct(x: float | None) -> str:
    return '–' if x is None else f'{x * 100:.0f}%'


def tone(x: float | None) -> str:
    if x is None:
        return 'dim'
    return 'good' if x >= 0.85 else 'warn' if x >= 0.6 else 'bad'


def rate_cell(rec: int, to: int, with_n=True) -> str:
    x = rate(rec, to)
    n = f' <span class="dim">({rec}/{rec + to})</span>' if with_n and rec + to else ''
    return f'<td class="{tone(x)}">{pct(x)}{n}</td>'


def bar_cell(x: float | None, text: str) -> str:
    w = 0 if x is None else max(0.0, min(1.0, x)) * 100
    return f'<td class="r"><i style="width:{w:.0f}%"></i><em class="{tone(x)}">{esc(text)}</em></td>'


def table(head: list[str], rows: list[str]) -> str:
    th = ''.join(f'<th>{esc(h)}</th>' for h in head)
    return f'<div class="wrap"><table><thead><tr>{th}</tr></thead><tbody>{"".join(rows)}</tbody></table></div>'


def ms(x) -> str:
    return '–' if x is None else f'{x / 1000:.1f}초'


def build(games: list[Game], out: Path) -> None:
    # Keep tutorials in the download/cache for model training, not race denominators.
    games = [g for g in games if g.map != 'Tutorial']
    raw_games = [g for g in games if g.log is not None]
    all_counts = {g.event: request_counts(g) for g in games}
    counts = {e: [r for r in rs if (r['motion'], r['target']) not in LISTENING] for e, rs in all_counts.items()}
    raws = {g.event: [r for r in raw_requests(g.log) if (r['motion'], r['target']) not in LISTENING] for g in raw_games}

    # 대기 창(정답 아님)
    listen = defaultdict(lambda: defaultdict(int))
    for g in games:
        for r in all_counts[g.event]:
            if (r['motion'], r['target']) in LISTENING:
                l = listen[g.version]
                l['games'] += 1
                for k in ('asked', 'recognized', 'timedOut', 'cancelled'):
                    l[k] += int(r.get(k) or 0)
    rows = [f'<tr><td>{esc(v)}</td><td>{l["asked"]}</td><td>{l["recognized"]}</td><td>{l["timedOut"]}</td><td>{l["cancelled"]}</td></tr>'
            for v, l in sorted(listen.items())]
    sec_listen = ('<h2>독수리 아이템 대기 창 (성공률에서 뺌)</h2><p class="note">S15P31A206-250 전 버전은 아이템을 든 팀이 잠깐 쉬면 3초 동안 독수리를 기다렸어요. '
                  '플레이어가 독수리를 하려던 때가 아니라서 정답으로 쓰지 않아요. 시간 초과는 \'그때 독수리를 안 했다\'는 뜻이고, 그 동안 노 젓기가 막혔어요.</p>'
                  + table(['버전', '창 열림', '독수리로 씀', '그냥 닫힘', '취소'], rows)) if rows else ''

    # 동작별(전체)
    motion = defaultdict(lambda: defaultdict(int))
    lat = defaultdict(list)
    causes = defaultdict(lambda: defaultdict(int))
    for g in games:
        for r in counts[g.event]:
            m = motion[(r['motion'], r['target'])]
            for k in ('asked', 'recognized', 'timedOut', 'cancelled', 'trackingLostTimeouts'):
                m[k] += int(r.get(k) or 0)
    for g in raw_games:
        for r in raws[g.event]:
            key = (r['motion'], r['target'])
            if r['latencyMs'] is not None:
                lat[key].append(r['latencyMs'])
            if r['cause']:
                causes[key][r['cause']] += 1
    order = sorted(motion, key=lambda k: (-motion[k]['asked'], k))

    rows = []
    for k in order:
        m = motion[k]
        x = rate(m['recognized'], m['timedOut'])
        rows.append(f'<tr><td>{esc(motion_label(*k))}</td><td>{m["asked"]}</td>'
                    + bar_cell(x, f'{pct(x)} ({m["recognized"]}/{m["recognized"] + m["timedOut"]})')
                    + f'<td>{m["timedOut"]}</td><td>{m["cancelled"]}</td><td>{m["trackingLostTimeouts"]}</td>'
                    + f'<td>{ms(percentile(lat[k], 0.5))}</td><td>{ms(percentile(lat[k], 0.9))}</td></tr>')
    sec_motion = table(['동작 · 대상', '요청', '성공률', '시간 초과', '취소', '그중 카메라가 못 봄', '걸린 시간 중앙값', 'p90'], rows)

    # 시간 초과 원인
    rows = []
    for k in order:
        total = sum(causes[k].values())
        if not total:
            continue
        cells = ''.join(f'<td>{causes[k][c] or ""}{f" <span class=dim>({causes[k][c] / total * 100:.0f}%)</span>" if causes[k][c] else ""}</td>' for c, _, _ in CAUSES)
        rows.append(f'<tr><td>{esc(motion_label(*k))}</td><td>{total}</td>{cells}</tr>')
    sec_cause = table(['동작 · 대상', '시간 초과'] + [c[1] for c in CAUSES], rows) if rows else '<p class="note">원본이 있는 경기의 시간 초과가 없어요.</p>'
    cause_help = ''.join(f'<li><b>{esc(n)}</b>: {esc(d)}</li>' for _, n, d in CAUSES)

    # 근접 점수(NEAR 줄, S15P31A206-258 이후 버전): 놓친 요청에서 대상 자리가 동작에 얼마나 가까웠나
    near_rows, near_games = [], sum(1 for g in raw_games if any(g.log['near'].values()))
    for k in order:
        seats = [n for g in raw_games for r in raws[g.event] if (r['motion'], r['target']) == k and r['cause'] for n in r['near']]
        if not seats:
            continue
        tried = sum(1 for n in seats if n['share'] > 0)
        conds = defaultdict(list)
        for n in seats:
            if n['cond'] and n['value'] is not None:
                conds[n['cond']].append(n)
        top = sorted(conds.items(), key=lambda kv: -len(kv[1]))[:3]
        parts = []
        for cond, ns in top:
            vals = sorted(n['value'] for n in ns)
            med = vals[len(vals) // 2]
            close = sum(1 for n in ns if n['slack'] is not None and n['slack'] > -0.1)
            parts.append(f'{esc(COND_KO.get(cond, cond))} {len(ns)}번 <span class="dim">(가운데 값 {med:.2f}, 기준 {"&gt;" if ns[0]["above"] else "&lt;"} {ns[0]["thr"]:g}, '
                         f'0.1 안으로 모자람 {close}번)</span>')
        near_rows.append(f'<tr><td>{esc(motion_label(*k))}</td><td>{len(seats)}</td><td>{tried}</td><td style="text-align:left">{"<br>".join(parts)}</td></tr>')
    sec_near = (table(['동작 · 대상', '놓친 요청의 대상 자리', '잠깐이라도 그 동작이 잡힘', '가장 많이 모자란 조건'], near_rows) if near_rows
                else f'<p class="note">근접 점수가 있는 놓친 요청이 없어요(근접 점수는 S15P31A206-258 이후 버전 경기부터 남아요. 지금 {near_games}판).</p>')

    # 자리 · 팀별
    who = defaultdict(lambda: [0, 0])
    for g in games:
        for r in counts[g.event]:
            k = (r['target'], int(r['targetId']))
            who[k][0] += int(r.get('recognized') or 0)
            who[k][1] += int(r.get('timedOut') or 0)
    rows = [f'<tr><td>{f"{k[1]}P" if k[0] == "slot" else f"{k[1]}팀"}</td>' + rate_cell(*who[k]) + '</tr>' for k in sorted(who)]
    sec_who = table(['자리 · 팀', '성공률(취소 제외)'], rows)

    # 버전 · 날짜 · 맵 비교
    def compare(label: str, key) -> str:
        groups = sorted({key(g) for g in games})
        acc = defaultdict(lambda: [0, 0])
        for g in games:
            for r in counts[g.event]:
                a = acc[(r['motion'], r['target'], key(g))]
                a[0] += int(r.get('recognized') or 0)
                a[1] += int(r.get('timedOut') or 0)
        rows = []
        for k in order:
            cells = ''.join(rate_cell(*acc[(k[0], k[1], grp)]) if sum(acc[(k[0], k[1], grp)]) else '<td class="dim">–</td>' for grp in groups)
            rows.append(f'<tr><td>{esc(motion_label(*k))}</td>{cells}</tr>')
        n = defaultdict(int)
        for g in games:
            n[key(g)] += 1
        return table([label] + [f'{grp} ({n[grp]}판)' for grp in groups], rows)

    # 요청 없는 동작
    rows = []
    for code, _kind, name in ALWAYS_ON:
        fires, eps, alone = [0, 0], defaultdict(int), defaultdict(int)
        counted = [g for g in raw_games if not (code == 'Eagle' and old_eagle(g.log))]
        for g in counted:
            a = always_on(g.log)[code]
            fires[0] += a['fires'][1]
            fires[1] += a['fires'][2]
            for s, (e, al) in a['seat'].items():
                eps[s] += e
                alone[s] += al
        for team in (1, 2):
            seats = (1, 2) if team == 1 else (3, 4)
            seat_txt = ' · '.join(f'{s}P {eps[s]}번(혼자 끝남 {alone[s]})' for s in seats) if counted else '–'
            rows.append(f'<tr><td>{esc(name)} · {team}팀</td><td>{len(counted)}판</td><td>{fires[team - 1] if counted else "–"}</td><td>{esc(seat_txt)}</td></tr>')
    sec_always = table(['동작 · 팀', '센 경기', '팀 동작 나감', '자리별 그 동작을 한 덩어리(짝 없이 끝난 것)'], rows) if raw_games else '<p class="note">원본 로그가 있는 경기가 없어요.</p>'

    # 자리별 잡힘 · 노 젓기
    seat_acc = defaultdict(lambda: defaultdict(float))
    for g in games:
        seats = g.summary.get('seats') if g.summary else (raw_seats(g.log) if g.log else [])
        minutes = g.minutes
        for s in seats or []:
            a = seat_acc[int(s['slot'])]
            a['minutes'] += minutes
            if s.get('presentRatio') is not None:
                a['present'] += s['presentRatio'] * minutes
                a['presentMin'] += minutes
            if s.get('lostCount') is not None:
                a['lost'] += s['lostCount']
                a['lostMin'] += minutes
            rs = s.get('rowSeconds') or {}
            for k in ('forward', 'backward', 'none'):
                a[k] += float(rs.get(k) or 0)
            if s.get('forwardToBackwardFlips') is not None:
                a['flips'] += s['forwardToBackwardFlips']
                a['flipsMin'] += minutes
    rows = []
    for slot in sorted(seat_acc):
        a = seat_acc[slot]
        sec = a['minutes'] * 60 or 1
        rows.append(f'<tr><td>{slot}P</td>' + bar_cell(a['present'] / a['presentMin'] if a['presentMin'] else None, pct(a['present'] / a['presentMin'] if a['presentMin'] else None))
                    + f'<td>{(a["lost"] / a["lostMin"]) if a["lostMin"] else 0:.2f}</td>'
                    + f'<td>{pct(a["forward"] / sec)}</td><td>{pct(a["backward"] / sec)}</td><td>{pct(a["none"] / sec)}</td>'
                    + f'<td>{(a["flips"] / a["flipsMin"]) if a["flipsMin"] else 0:.2f}</td></tr>')
    sec_seat = table(['자리', '잡힌 비율', '놓침 / 분', '전진', '후진', '안 저음', '앞→뒤 뒤집힘 / 분'], rows)

    # 성능(요약이 있는 경기만, 경기 길이로 가중)
    perf = defaultdict(lambda: defaultdict(float))
    for g in games:
        if not g.summary:
            continue
        p = perf[(g.version, g.date)]
        w = g.minutes
        p['w'] += w
        p['games'] += 1
        p['cam'] += float((g.summary.get('camera') or {}).get('fps') or 0) * w
        p['infer'] += float((g.summary.get('perf') or {}).get('inferMsAvg') or 0) * w
        p['game'] += float((g.summary.get('perf') or {}).get('gameFpsAvg') or 0) * w
    rows = [f'<tr><td>{esc(v)} · {esc(d)}</td><td>{int(p["games"])}</td><td>{p["cam"] / p["w"]:.1f}</td><td>{p["infer"] / p["w"]:.1f}</td><td>{p["game"] / p["w"]:.1f}</td></tr>'
            for (v, d), p in sorted(perf.items()) if p['w']]
    sec_perf = table(['버전 · 날짜', '경기', '카메라 fps', '추론 ms', '게임 fps'], rows) if rows else '<p class="note">요약이 있는 경기가 없어요.</p>'

    # 그림자 판정(S15P31A206-259): 경기 요약의 "shadow" — 같은 경기에서 후보 기준이었으면
    shadow = {}
    for g in games:
        for s in (g.summary or {}).get('shadow') or []:
            key = (s.get('name', '?'), s.get('thresholds', ''))
            a = shadow.setdefault(key, {'games': 0, 'minutes': 0.0, 'req': defaultdict(lambda: [0, 0]), 'off': defaultdict(float), 'fwd': 0.0, 'x': 0, 'eagle': 0})
            a['games'] += 1
            a['minutes'] += g.minutes
            for r in s.get('requests') or []:
                if (r.get('motion'), r.get('target')) in LISTENING:
                    continue
                a['req'][(r.get('motion'), r.get('target'))][0] += int(r.get('recognized') or 0)
                a['req'][(r.get('motion'), r.get('target'))][1] += int(r.get('timedOut') or 0)
            for k, v in (s.get('offRequestOnSec') or {}).items():
                a['off'][k] += float(v)
            a['fwd'] += sum(float(v) for v in s.get('forwardSec') or [])
            a['x'] += int(s.get('teamEscapes') or 0)
            a['eagle'] += int(s.get('teamEagles') or 0)
    if shadow:
        keys = sorted(shadow, key=lambda k: (k[1] != '', k))
        motions = sorted({m for a in shadow.values() for m in a['req']}, key=lambda m: (-sum(a['req'][m][0] + a['req'][m][1] for a in shadow.values()), m))
        rows = []
        for key in keys:
            a = shadow[key]
            rec = sum(v[0] for v in a['req'].values())
            to = sum(v[1] for v in a['req'].values())
            off = ' · '.join(f'{esc(k)} {v / a["minutes"]:.1f}' for k, v in sorted(a['off'].items(), key=lambda kv: -kv[1]) if a['minutes']) or '–'
            cells = ''.join(rate_cell(*a['req'][m]) if sum(a['req'][m]) else '<td class="dim">–</td>' for m in motions)
            rows.append(f'<tr><td>{esc(key[0])}<br><code class="dim">{esc(key[1] or "기본값")}</code></td><td>{a["games"]}</td>' + rate_cell(rec, to) + cells
                        + f'<td style="text-align:left">{off}</td><td>{(a["fwd"] / a["minutes"] if a["minutes"] else 0):.1f}</td><td>{a["x"]}</td><td>{a["eagle"]}</td></tr>')
        sec_shadow = table(['기준', '경기', '요청 성공률'] + [motion_label(*m) for m in motions] + ['요청 없을 때 켜짐(분당 초)', '노 젓기 전진(분당 초)', '팀 X', '팀 독수리'], rows)
    else:
        sec_shadow = '<p class="note">그림자 판정 결과가 있는 경기가 없어요. 후보는 <code>Assets/_Project/Resources/camera-shadow.txt</code>에 적고 빌드해야 운영 경기에서 돌아요(S15P31A206-259).</p>'

    # 경기 목록
    rows = []
    for g in games:
        rec = sum(int(r.get('recognized') or 0) for r in counts[g.event])
        to = sum(int(r.get('timedOut') or 0) for r in counts[g.event])
        same = check_summary(g)
        check = '–' if same is None else ('같음' if same else '<span class="warn">다름</span>')
        cam = (g.summary or {}).get('camera') or {}
        perf_g = (g.summary or {}).get('perf') or {}
        rows.append(f'<tr><td>{esc(g.started[:16].replace("T", " "))}</td><td>{esc(g.version)}</td><td>{esc(g.map)}</td><td>{g.minutes:.1f}분</td>'
                    f'<td>{esc((g.summary or {}).get("endReason", "–"))}</td><td>{cam.get("fps", "–")}</td><td>{perf_g.get("gameFpsAvg", "–")}</td>'
                    + rate_cell(rec, to) + f'<td>{"있음" if g.log else "–"}</td><td>{check}</td><td><code>{esc(g.event[:8])}</code></td></tr>')
    sec_games = table(['출발', '버전', '맵', '길이', '끝', '카메라 fps', '게임 fps', '요청 성공률', '원본', '요약 ↔ 원본', '경기 ID'], rows)

    total_req = sum(m['recognized'] + m['timedOut'] for m in motion.values())
    total_rec = sum(m['recognized'] for m in motion.values())
    dates = sorted({g.date for g in games})
    cards = [
        (f'{len(games)}판', f'경기(원본 있음 {len(raw_games)})'),
        (f'{sum(g.minutes for g in games):.0f}분', '경기 시간 합'),
        (pct(rate(total_rec, total_req - total_rec)), f'전체 요청 성공률 ({total_rec}/{total_req})'),
        (f'{dates[0]} ~ {dates[-1]}' if dates else '–', '기간'),
        (', '.join(sorted({g.version for g in games})) or '–', '버전'),
    ]
    card_html = ''.join(f'<div class="card"><b>{esc(v)}</b><span>{esc(t)}</span></div>' for v, t in cards)
    made = datetime.now(timezone.utc).astimezone().strftime('%Y-%m-%d %H:%M')

    page = f"""<!doctype html><html lang="ko"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>카메라 인식률 리포트</title><style>{CSS}</style></head><body><main>
<h1>카메라 인식률 리포트</h1>
<p class="lead">게임이 요청한 동작을 정답으로 본 요청 성공률이에요. 성공률 = 성공 ÷ (성공 + 시간 초과), 취소는 뺐어요. 영상이 없어서 '사람이 정말 했는지'는 모르고, 시간 초과 원인으로 짐작해요. 만든 때 {esc(made)}.</p>
<div class="cards">{card_html}</div>

<h2>동작별 요청 성공률</h2>
<p class="note">성공 · 시간 초과 · 취소 횟수는 원본 로그로 다시 셌어요(원본이 만료된 경기만 경기 요약 값). 창이 끝나기 0.25초 안에 게임이 거둔 요청(번개 방어 실패 등)은 시간 초과로 세요. 걸린 시간은 원본의 요청을 모두 모아 계산해요(경기별 중앙값을 평균하지 않음).</p>
{sec_motion}

<h2>시간 초과 원인 (원본 로그가 있는 경기)</h2>
{sec_cause}
<details><summary>원인 나누는 기준</summary><ul>{cause_help}</ul></details>

<h2>놓친 요청은 동작에 얼마나 가까웠나 (근접 점수)</h2>
<p class="note">요청 동안 그 동작 장면 비율이 가장 높았던 값(30% 넘으면 켜짐)과, 가장 가까웠던 장면에서 가장 모자란 조건이에요. 기준 바로 아래(0.1 안)에 몰려 있으면 그 기준을 조금 바꿔 볼 만하고,
많이 모자라면 사람이 안 했거나 안내 문제일 가능성이 커요. 바꿨을 때 다른 동작이 잘못 잡히는지는 Unity <code>noddsay &gt; Motion &gt; Replay Camera Logs</code>(재생 벤치)로 확인해요.</p>
{sec_near}
{sec_listen}

<h2>버전별 비교</h2>
<p class="note">배포 버전이 바뀌면 같은 동작의 성공률이 오르내리는지 봐요. 판 수가 적으면 차이가 우연일 수 있어요.</p>
{compare('동작 · 대상', lambda g: g.version)}

<h2>날짜별 비교</h2>
{compare('동작 · 대상', lambda g: g.date)}

<h2>맵별 비교</h2>
{compare('동작 · 대상', lambda g: g.map)}

<h2>자리 · 팀별 성공률</h2>
<p class="note">화면 가장자리 자리가 계속 낮으면 카메라 위치 · 거리 문제일 수 있어요.</p>
{sec_who}

<h2>요청 없는 팀 동작 (원본 로그가 있는 경기)</h2>
<p class="note">탈출 X · 독수리는 요청 없이 늘 봐요. 한 사람이 그 동작을 했는데 {MATCH_AFTER_S:.0f}초 안에 팀 동작이 안 나갔으면 '짝 없이 끝남'으로 세요. 요청이 걸린 동안(퀴즈 답 · 번개 방어 등)은 빼요. 독수리는 상시 인식 버전(S15P31A206-250부터) 경기만 세요.</p>
{sec_always}

<h2>자리별 잡힘 · 노 젓기</h2>
<p class="note">비율은 경기 시간 대비예요. 앞→뒤 뒤집힘은 전진 직후 1초 안에 짧은 후진이 나온 횟수로, 오판 의심 지표예요.</p>
{sec_seat}

<h2>그림자 판정 (후보 기준을 운영 경기에서 같이 돌린 결과)</h2>
<p class="note">게임에는 영향 없이, 같은 장면 · 같은 요청을 후보 기준으로도 판정해 본 결과예요. '지금 기준'은 비교용으로 같이 돌린 기본값이에요(실제 판정과 같아야 해요).
성공률이 오르면서 '요청 없을 때 켜짐'(잘못 잡을 위험, 켜져 있으면 그 자리 노 젓기도 멈춤)과 노 젓기 전진이 지금 기준과 비슷하면 바꿔도 좋은 후보예요.</p>
{sec_shadow}

<h2>버전 · 날짜별 성능</h2>
{sec_perf}

<h2>경기 목록</h2>
<p class="note">'요약 ↔ 원본'은 원본 로그로 다시 센 요청 결과가 경기 요약과 같은지예요. 번개 방어 실패를 취소로 세던 예전 빌드는 '다름'으로 나와요. 계정 정보는 받지도 넣지도 않았어요.</p>
{sec_games}
</main></body></html>
"""
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(page, encoding='utf-8')
    print(f'리포트: {out} ({len(games)}판, 원본 {len(raw_games)}판)')


def main(argv=None) -> None:
    ap = argparse.ArgumentParser(description='카메라 인식률 리포트(요청 성공률 · 시간 초과 원인 · 버전/날짜/맵 비교)')
    ap.add_argument('--key', default=os.environ.get('NODDSAY_SSH_KEY'), help='EC2 SSH 키 파일(주면 운영 서버에서 새 경기를 받음, 환경 변수 NODDSAY_SSH_KEY)')
    ap.add_argument('--host', default=DEFAULT_HOST)
    ap.add_argument('--stack', choices=['prod', 'dev'], default='prod', help='운영(prod) 또는 테스트(dev) 컨테이너')
    ap.add_argument('--since', help='이 날짜(YYYY-MM-DD)부터')
    ap.add_argument('--until', help='이 날짜(YYYY-MM-DD)까지')
    ap.add_argument('--version', help='이 클라이언트 버전만')
    ap.add_argument('--cache', default=str(ROOT / 'Logs' / 'camera-report'), help='받은 요약 · 원본을 두는 곳(기본 Logs/camera-report)')
    ap.add_argument('--local', nargs='*', default=[], help='더 읽을 폴더(개발 경기 CSV · race-*.json)')
    ap.add_argument('--out', help='리포트 HTML(기본 <cache>/report.html)')
    args = ap.parse_args(argv)
    for stream in (sys.stdout, sys.stderr):  # Windows 콘솔 · 파이프에서도 한글이 깨지지 않게
        if hasattr(stream, 'reconfigure'):
            stream.reconfigure(encoding='utf-8', errors='replace')
    for d in (args.since, args.until):
        if d and not DATE.match(d):
            ap.error('날짜는 YYYY-MM-DD')
    if args.key:
        fetch(args)
    games = load(args)
    if not games:
        raise SystemExit('읽은 경기가 없어요. --key로 받거나 --local 폴더를 확인하세요.')
    build(games, Path(args.out) if args.out else Path(args.cache) / 'report.html')


if __name__ == '__main__':
    main()
