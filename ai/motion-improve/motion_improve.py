#!/usr/bin/env python3
"""모션 인식 자동 개선 파이프라인 1차(docs/development/motion-auto-improve-plan.md). 표준 라이브러리만 쓴다.

게임이 지시한 것(요청 REQ)을 정답으로 보고, 운영 경기 관절 로그를 Unity 재생 벤치(CameraReplayBench)에 다시 넣어
한 사람 동작 기준값(MoveRules 상수 = MoveThresholds) 후보를 시험한다. 채택 규칙을 다 통과한 후보만 승인 대기에 올리고,
사람이 승인하면 브랜치와 GitLab MR을 만든다. 자동 배포 · 자동 머지는 없다.
승인 원본: config.json server.url이 있으면 노드세이 서버(웹 대시보드에서 개발자가 승인 · 거절, MR 예약 · 링크 기록 —
docs/development/motion-improve-api.md), 없으면 이 PC의 approvals.json(approve · reject 명령).

  python -I -X utf8 ai/motion-improve/motion_improve.py nightly              밤 작업 전체
  python -I -X utf8 ai/motion-improve/motion_improve.py propose             기준 벤치 → 근접 점수로 후보 → candidates.txt
  python -I -X utf8 ai/motion-improve/motion_improve.py bench               후보 벤치(Unity 배치)
  python -I -X utf8 ai/motion-improve/motion_improve.py judge               채택 규칙 → result.json · report.md · 승인 대기 등록
  python -I -X utf8 ai/motion-improve/motion_improve.py list                승인 파일 보기
  python -I -X utf8 ai/motion-improve/motion_improve.py approve ID [--by 이름]
  python -I -X utf8 ai/motion-improve/motion_improve.py reject ID --reason 사유
  python -I -X utf8 ai/motion-improve/motion_improve.py mr [--create]       승인된 후보 → 브랜치 + MR(기본은 미리 보기 파일만)
  python -I -X utf8 ai/motion-improve/motion_improve.py rowing             노 젓기 모델 재학습(튜토리얼 지시 로그가 충분할 때만)

노 젓기: 튜토리얼 노 젓기 지시(카메라 로그 RREQ · RREQEND 줄)를 정답으로, 기존 9명 견본(ideas-room-lab, lab-rowing.mjs export-legacy) +
학습 날짜의 지시 구간 창으로 같은 랜덤포레스트(rowing_forest.py = learn.mjs)를 다시 학습하고, 학습에 안 쓴 날짜의 지시를 게임 판정 그대로 채점해 비교한다.

작업 폴더: Logs/motion-improve(git 제외, 환경 변수 MOTION_IMPROVE_HOME로 바꿈). 설정: <작업 폴더>/config.json(config.example.json 참고).
비밀값은 환경 변수로만: GITLAB_TOKEN(MR 만들기), NODDSAY_SSH_KEY(운영 로그 받기, 키 파일 경로),
MOTION_IMPROVE_PC_TOKEN(서버 PC API 기계 토큰). 저장소 · 작업 폴더 · 로그에 쓰지 않는다.
"""
from __future__ import annotations

import argparse
import hashlib
import importlib.util
import json
import math
import os
import re
import shutil
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid
from datetime import date, datetime, timedelta
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MOVE_RULES = 'unity/Assets/_Project/Scripts/Motion/Camera/MoveRules.cs'
BENCH_METHOD = 'Noddsay.Editor.CameraReplayBench.RunBatch'
APPROVAL_SCHEMA = 1

DEFAULTS: dict = {
    'unity': '',                          # Unity.exe(빈 칸 = 환경 변수 UNITY_EXE → ProjectVersion.txt의 Hub 기본 경로)
    'project': '',                        # 벤치를 돌릴 Unity 프로젝트(빈 칸 = 이 저장소의 unity/). 에디터를 켜 둔 채 돌리려면 따로 둔 작업 폴더
    'updateProject': False,               # project가 이 저장소가 아닐 때 벤치 전에 origin/develop으로 맞춤
    'logDirs': ['Logs/camera-report/prod'],  # 이 저장소 기준 상대 경로 가능
    'fixedDirs': [],                      # 고정 시험지(날짜 범위와 상관없이 늘 넣음)
    'days': 14,                           # 최근 며칠 로그(0 = 전부)
    'holdout': {'minMisses': 3},          # 동작마다 가장 최근 날짜부터, 그 동작의 놓친 요청이 이만큼 찰 때까지 검증 날짜(그 동작 후보를 만들 때 안 씀)
    'propose': {
        'minNear': 3,                     # 이 조건에서 모자란 실패가 이만큼은 있어야 후보를 만듦
        'maxRelax': 0.3,                  # 지금 값에서 최대 이만큼(비율, |값|이 0.1보다 작으면 0.1 기준)만 바꿈
        'steps': [0.3333, 0.6667, 1.0],   # 범위 안 실패 중 이 비율을 통과시키는 값들
        'condsPerMotion': 2,
        'maxCandidates': 12,
        # 자동으로 느슨하게 하지 않을 조건. BowHip은 동작 모양이 아니라 뼈대 타당성 필터라(뒷사람에게 넘어간 자리의 쓰레기 뼈대가
        # 가짜 숙이기를 만듦, 2026-11-12) 풀면 가짜 성공이 '개선'으로 보인다.
        'excludeConds': ['BowHip'],
    },
    'gate': {
        'minGainPp': 5.0,                 # 탐색 날짜에서 대상 동작 성공률 +5%p 이상
        'minTargetRequests': 10,          # 탐색 날짜에 대상 동작 요청이 이만큼은 있어야 판단
        'holdoutMinGainPp': 0.0,          # 검증 날짜에서 이것보다 커야 함(0 = 조금이라도 나아짐)
        'offTolerancePerMin': 0.0,        # 요청 없을 때 켜진 시간(분당 초) 증가 허용치
        'rowForwardDropPct': 1.0,         # 노 젓기 전진 시간 감소 허용(%)
    },
    'rowing': {
        'lab': '',                         # ideas-room-lab 폴더(빈 칸 = 이 저장소의 unity/ 옆 ideas-room-lab). 기존 견본 파일이 없으면 여기서 만든다
        'legacySamples': 'Logs/motion-improve/rowing-legacy.json',  # 기존 9명 견본(lab-rowing.mjs export-legacy)
        'minSearchInstructions': 20,       # 학습 날짜의 지시 수(전진 · 후진 합)가 이만큼은 있어야 재학습
        'minPerDir': 5,                    # 학습 날짜에 방향마다 이만큼
        'holdoutMinInstructions': 6,       # 가장 최근 날짜부터 지시가 이만큼 찰 때까지 검증 날짜(학습에 안 씀)
        'minSdy': 0.3,                     # 손 위아래 움직임이 이보다 작은 창은 뺌(게임도 안 함으로 봄 — RowingLive.MinMoveSdy)
        'dropOpposite': 0.9,               # 지금 모델이 반대 방향을 이 확률 이상으로 본 창은 뺌(지시와 반대로 저었을 수 있음)
        'maxPerGameDir': 400,              # 경기 · 방향마다 최대 창 수(한 경기가 너무 많이 차지하지 않게 고르게 솎음)
    },
    'rowingGate': {
        'minGainPp': 2.0,                  # 검증 날짜 지시 맞음 비율(전진 · 후진 평균)이 이만큼 이상 오름
        'maxDirDropPp': 1.0,               # 전진 · 후진 중 하나라도 이만큼 넘게 떨어지면 탈락
        'maxOppositeIncreasePp': 0.0,      # 검증 날짜에서 반대 방향으로 판정한 비율이 늘면 탈락(앞으로 젓는데 뒤로 가는 게 가장 치명적)
        'legacyMaxDropPp': 1.0,            # 기존 9명 창 정답률이 이만큼 넘게 떨어지면 탈락
        'raceBackwardTolerancePerMin': 0.0,  # 경기 중(지시 구간 밖) 후진 시간(분당 초) 증가 허용
        'rowForwardDropPct': 1.0,          # 경기 중 전진 시간 감소 허용(%)
    },
    # 승인 원본. url이 있으면 서버(웹 대시보드 /dev-dashboard?tab=motion-candidates에서 승인 · 거절, PC 파일 approvals.json은 안 씀).
    # 예: https://k15a206.p.ssafy.io(운영 API) · https://k15a206.p.ssafy.io/dev(develop 시험 API). 기계 토큰은 환경 변수로만.
    'server': {'url': '', 'tokenEnv': 'MOTION_IMPROVE_PC_TOKEN', 'timeoutSec': 30},
    'gitlab': {'url': 'https://lab.ssafy.com', 'project': 1455334, 'target': 'develop', 'remote': 'origin', 'jiraKey': '', 'tokenEnv': 'GITLAB_TOKEN'},
    'fetch': {'sshKeyEnv': 'NODDSAY_SSH_KEY', 'since': ''},
}

MOTION_KO = {
    'EscapeX': '탈출 X', 'CrocClap': '악어박수', 'DodgeLeft': '왼쪽 피하기', 'DodgeRight': '오른쪽 피하기', 'Bow': '숙이기',
    'CircleO': 'O', 'Eagle': '독수리', 'Peek': '눈 가리기', 'Hula': '울라울라', 'Surprise': '상상도 못한 정체',
    'Patmat': '패트와매트', 'Fusion': '퓨전', 'Tada': '짜란',
}
COND_KO = {
    'OAbove': 'O: 손목이 코보다 위', 'OStill': 'O: 손 멈춤',
    'EagleSpread': '독수리: 두 손목 사이(어깨너비)', 'EagleLow': '독수리: 손 높이(어깨선 아래)', 'EagleStill': '독수리: 손 멈춤',
    'PeekX': '눈 가리기: 손이 가운데', 'PeekLow': '눈 가리기: 손 높이', 'PeekAbove': '눈 가리기: 손이 코 근처', 'PeekStill': '눈 가리기: 손 멈춤',
    'Lean': '피하기: 몸 기울기', 'BowTorso': '몸통/어깨 비율', 'BowNose': '숙이기: 코 높이', 'BowHip': '숙이기: 엉덩이 높이(뼈대 타당성)',
    'UpHigh': '정체: 위 손 높이', 'UpOut': '정체: 위 손 바깥', 'DownLow0': '정체: 아래 손 높이(위쪽 한계)', 'DownLow1': '정체: 아래 손 높이(아래쪽 한계)',
    'DownOut': '정체: 아래 손 바깥', 'UpStill': '정체: 손 멈춤',
    'CrocGap': '악어박수: 입 벌림', 'CrocDx': '악어박수: 두 손 좌우 차이', 'CrocHigh': '악어박수: 위 손 높이', 'CrocLow0': '악어박수: 아래 손 높이(위)', 'CrocLow1': '악어박수: 아래 손 높이(아래)',
    'EscapeCross': '탈출 X: 손목 엇갈림', 'EscapeEye': '탈출 X: 검지가 눈에서 떨어짐', 'EscapeGather': '탈출 X: 손이 가운데', 'EscapeGap': '탈출 X: 두 손 사이',
}
# 근접 점수 조건 → 그 조건이 막는 동작(요청 코드). BowTorso는 숙이기(작아야 함)와 피하기(커야 함)가 같이 써서 요청 코드로 고른다.
# 기준값 칸이 없는 조건(PeekSpread · UpSide · EscapeWristUp은 0과 비교)과 모든 동작에 걸리는 WinMs · Share · StillMs는 자동 후보에서 뺀다.
COND_TARGET = {
    'OAbove': ('CircleO',), 'OStill': ('CircleO',),
    'EagleSpread': ('Eagle',), 'EagleLow': ('Eagle',), 'EagleStill': ('Eagle',),
    'PeekX': ('Peek',), 'PeekLow': ('Peek',), 'PeekAbove': ('Peek',), 'PeekStill': ('Peek',),
    'Lean': ('DodgeLeft', 'DodgeRight'),
    'BowNose': ('Bow',), 'BowHip': ('Bow',),
    'UpHigh': ('Surprise',), 'UpOut': ('Surprise',), 'DownLow0': ('Surprise',), 'DownLow1': ('Surprise',), 'DownOut': ('Surprise',), 'UpStill': ('Surprise',),
    'CrocGap': ('CrocClap',), 'CrocDx': ('CrocClap',), 'CrocHigh': ('CrocClap',), 'CrocLow0': ('CrocClap',), 'CrocLow1': ('CrocClap',),
    'EscapeCross': ('EscapeX',), 'EscapeEye': ('EscapeX',), 'EscapeGather': ('EscapeX',), 'EscapeGap': ('EscapeX',),
}
TARGET_SLUG = {'CircleO': 'o', 'Eagle': 'eagle', 'Peek': 'peek', 'DodgeLeft+DodgeRight': 'dodge', 'Bow': 'bow', 'Surprise': 'surprise',
               'CrocClap': 'croc', 'EscapeX': 'escape-x', 'Rowing': 'rowing'}
MODEL_ASSET = 'Assets/_Project/Models/Motion/rowing-model.json'
MODEL_PATH = f'unity/{MODEL_ASSET}'
# 요청 코드 → 벤치 '요청 없을 때 켜짐' 칸(MoveKind 이름 + EscapeX)
OFF_KIND = {'CircleO': 'O', 'Eagle': 'Eagle', 'Peek': 'Peek', 'DodgeLeft': 'DodgeLeft', 'DodgeRight': 'DodgeRight', 'Surprise': 'Surprise',
            'Bow': 'Bow', 'CrocClap': 'Croc', 'EscapeX': 'EscapeX'}
STATUS_KO = {'pending': '대기', 'approved': '승인', 'rejected': '거절', 'mr_pending': 'MR 예약', 'mr_created': 'MR 생성됨'}


# ---------------------------------------------------------------- 공통

LOG_FILE: Path | None = None  # nightly가 정함(작업 스케줄러는 화면이 없어 파일에 남김)


class keep_awake:
    """도는 동안 Windows가 절전 · 대기 모드로 들어가지 않게 한다(끝나면 원래대로). 2026-11-16 밤 작업이 PC가 잠든 사이 멈춰
    실제 계산 1~2분이 101분 걸렸다(작업이 시작되고 2초 뒤 절전, 깨어난 뒤 2분 만에 다시 대기 모드)."""
    ES_CONTINUOUS, ES_SYSTEM_REQUIRED = 0x80000000, 0x00000001

    def __enter__(self):
        self.on = False
        if os.name == 'nt':
            try:
                import ctypes
                self.k = ctypes.windll.kernel32
                self.on = bool(self.k.SetThreadExecutionState(self.ES_CONTINUOUS | self.ES_SYSTEM_REQUIRED))
            except (AttributeError, OSError):
                pass
        return self

    def __exit__(self, *exc):
        if self.on:
            self.k.SetThreadExecutionState(self.ES_CONTINUOUS)
        return False


def say(*parts) -> None:
    text = ' '.join(str(p) for p in parts)
    print(text, flush=True)
    if LOG_FILE:
        with open(LOG_FILE, 'a', encoding='utf-8') as f:
            f.write(text + chr(10))


def work_dir() -> Path:
    return Path(os.environ.get('MOTION_IMPROVE_HOME') or ROOT / 'Logs' / 'motion-improve')


def merge(base: dict, over: dict) -> dict:
    out = dict(base)
    for k, v in over.items():
        out[k] = merge(out[k], v) if isinstance(v, dict) and isinstance(out.get(k), dict) else v
    return out


def load_config(path: Path | None = None) -> dict:
    path = path or work_dir() / 'config.json'
    if path.exists():
        return merge(DEFAULTS, json.loads(path.read_text(encoding='utf-8')))
    return json.loads(json.dumps(DEFAULTS))


def read_json(path: Path):
    return json.loads(Path(path).read_text(encoding='utf-8'))


def write_json(path: Path, data) -> None:
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(path.suffix + '.tmp')
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    os.replace(tmp, path)


def fmt(v: float) -> str:
    s = f'{v:.4f}'.rstrip('0').rstrip('.')
    return '0' if s in ('-0', '') else s


def pct(h: int, n: int) -> str:
    return '–' if n == 0 else f'{100 * h / n:.1f}% ({h}/{n})'


def rate(h: int, n: int) -> float | None:
    return None if n == 0 else 100.0 * h / n


def abs_path(p: str | Path) -> Path:
    p = Path(p)
    return p if p.is_absolute() else (ROOT / p).resolve()


def target_key(codes) -> str:
    return '+'.join(codes)


def target_label(key: str) -> str:
    if key == 'DodgeLeft+DodgeRight':
        return '피하기(왼쪽 · 오른쪽)'
    return ' · '.join(MOTION_KO.get(c, c) for c in key.split('+'))


def new_run_dir() -> Path:
    d = work_dir() / 'runs' / datetime.now().strftime('%Y%m%d-%H%M%S')
    d.mkdir(parents=True, exist_ok=True)
    return d


def latest_run_dir() -> Path:
    runs = sorted((work_dir() / 'runs').glob('*/plan.json'))
    if not runs:
        raise SystemExit('실행 기록이 없어요. 먼저 propose를 돌리세요.')
    return runs[-1].parent


# ---------------------------------------------------------------- Unity 벤치

def project_dir(cfg: dict) -> Path:
    checkout = abs_path(cfg['project']) if cfg.get('project') else ROOT
    nested = checkout / 'unity'
    return nested if (nested / 'ProjectSettings' / 'ProjectVersion.txt').is_file() else checkout


def find_unity(cfg: dict, project: Path) -> Path:
    for cand in (cfg.get('unity'), os.environ.get('UNITY_EXE')):
        if cand:
            if Path(cand).exists():
                return Path(cand)
            raise SystemExit(f'Unity.exe를 못 찾았어요: {cand}')
    m = re.search(r'm_EditorVersion:\s*(\S+)', (project / 'ProjectSettings' / 'ProjectVersion.txt').read_text(encoding='utf-8'))
    exe = Path(r'C:\Program Files\Unity\Hub\Editor') / (m.group(1) if m else '?') / 'Editor' / 'Unity.exe'
    if not exe.exists():
        raise SystemExit(f'Unity.exe를 못 찾았어요({exe}). config.json의 "unity"나 환경 변수 UNITY_EXE로 알려 주세요.')
    return exe


def unity_locked(project: Path) -> bool:
    lock = project / 'Temp' / 'UnityLockfile'
    if not lock.exists():
        return False
    try:
        with open(lock, 'a'):
            return False
    except OSError:
        return True  # 에디터가 프로젝트를 열고 있으면 잠겨 있다


def update_project(cfg: dict, project: Path) -> None:
    if not cfg.get('updateProject'):
        return
    checkout = Path(git('rev-parse', '--show-toplevel', cwd=project)).resolve()
    if checkout == ROOT:
        return
    remote, target = cfg['gitlab']['remote'], cfg['gitlab']['target']
    git('fetch', remote, target, cwd=checkout)
    git('checkout', '--detach', '--force', f'{remote}/{target}', cwd=checkout)
    say(f'  벤치 프로젝트를 {remote}/{target}으로 맞췄어요: {project}')


def log_window(cfg: dict) -> tuple[str | None, list[str], list[str]]:
    days = int(cfg.get('days') or 0)
    since = (date.today() - timedelta(days=days)).isoformat() if days > 0 else None
    return since, [str(abs_path(p)) for p in cfg.get('logDirs') or []], [str(abs_path(p)) for p in cfg.get('fixedDirs') or []]


def run_bench(cfg: dict, candidates: Path, out_dir: Path) -> dict:
    """Unity 배치로 재생 벤치를 돌려 out_dir/replay.json을 만든다. 돌아온 값: replay.json 내용 + _wallSec."""
    if cfg.get('updateProject'):
        update_project(cfg, project_dir(cfg))
    project = project_dir(cfg)
    if unity_locked(project):
        raise SystemExit(f'Unity 에디터가 이 프로젝트를 열고 있어 배치 벤치를 못 돌려요: {project}\n'
                         '  에디터를 닫거나, config.json "project"에 벤치 전용 작업 폴더(git worktree)를 두세요.')
    unity = find_unity(cfg, project)
    out_dir.mkdir(parents=True, exist_ok=True)
    out = out_dir / 'replay.json'
    if out.exists():
        out.unlink()
    since, logs, fixed = log_window(cfg)
    log = out_dir / 'unity.log'
    args = [str(unity), '-batchmode', '-quit', '-nographics', '-projectPath', str(project), '-executeMethod', BENCH_METHOD,
            '-candidates', str(candidates), '-out', str(out_dir), '-logs', ';'.join(logs), '-logFile', str(log)]
    if fixed:
        args += ['-fixed', ';'.join(fixed)]
    if since:
        args += ['-since', since]
    say(f'  Unity 배치 벤치 시작(후보 {count_candidates(candidates)}개, 로그 {since or "전체"}~) …')
    t0 = time.time()
    for attempt in range(2):
        done = subprocess.run(args, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)  # Unity 출력은 -logFile에
        if done.returncode == 0 and out.exists():
            break
        text = log.read_text(encoding='utf-8', errors='replace') if log.exists() else ''
        if attempt == 0 and 'Crash!!!' in text and 'CameraReplayBench' not in text:
            say('  Unity가 시작하다 멈췄어요(벤치 전) — 한 번 더 돌려요.')
            continue
        break
    wall = time.time() - t0
    if done.returncode != 0 or not out.exists():
        tail = ''
        if log.exists():
            lines = [l for l in log.read_text(encoding='utf-8', errors='replace').splitlines() if 'CameraReplayBench' in l or 'error' in l.lower()]
            tail = '\n    '.join(lines[-8:])
        raise SystemExit(f'벤치 실패(종료 코드 {done.returncode}, {wall:.0f}초). 로그: {log}\n    {tail}')
    data = read_json(out)
    data['_wallSec'] = wall
    write_json(out_dir / 'wall.json', {'wallSec': round(wall, 1), 'unity': str(unity), 'project': str(project)})
    t = data.get('timing', {})
    say(f'  벤치 끝: {wall:.0f}초(Unity 안 {t.get("elapsedSec", 0):.1f}초, 재생 {t.get("replays")}번 {t.get("replaySec", 0):.1f}초, 캐시 {t.get("cacheHits")}번), 경기 {len(data["games"])}판')
    if wall - t.get('elapsedSec', 0) > 300:
        say(f'  주의: 배치 {wall:.0f}초 중 Unity 안 계산은 {t.get("elapsedSec", 0):.0f}초뿐이에요 — PC가 절전 · 대기 모드였던 것 같아요'
            '(시스템 이벤트 기록 Kernel-Power 42 · 506 확인).')
    return data


def count_candidates(path: Path) -> int:
    return sum(1 for l in Path(path).read_text(encoding='utf-8').splitlines() if l.strip() and not l.strip().startswith('#'))


# ---------------------------------------------------------------- 날짜 나누기 · 후보 만들기

def split_dates(dates: list[str], misses: dict[str, int], min_misses: int) -> tuple[list[str], list[str]]:
    """동작 하나의 탐색 / 검증 날짜. 가장 최근 날짜부터 그 동작의 놓친 요청이 min_misses 이상 찰 때까지 검증 날짜로 떼고(탐색에 안 씀),
    나머지가 탐색 날짜다. 탐색 날짜는 하나 이상 남긴다. 다 떼도 모자라면 검증 날짜 없음(그 동작 후보는 채택 규칙을 통과 못 함)."""
    dates = sorted(dates)
    hold, count = [], 0
    for d in reversed(dates):
        if len(hold) == len(dates) - 1:
            break
        hold.insert(0, d)
        count += misses.get(d, 0)
        if count >= min_misses:
            return [d for d in dates if d not in hold], hold
    return dates, []


def target_misses(base_entry: dict, target: str) -> dict[str, int]:
    """기준 결과에서 날짜별로 그 동작(대상 코드가 들어간 요청)의 놓친 요청 수."""
    codes = set(target.split('+'))
    out: dict[str, int] = {}
    for b in base_entry['byDate']:
        out[b['date']] = sum(m['n'] - m['hit'] for m in b['motions'] if codes & set(m['codes'].split('|')))
    return out


def near_target(cond: str | None, codes: str) -> tuple | None:
    if not cond:
        return None
    if cond == 'BowTorso':
        return ('Bow',) if 'Bow' in codes.split('|') else ('DodgeLeft', 'DodgeRight')
    return COND_TARGET.get(cond)


def grid(*vals: float) -> float:
    return 0.01 if max(abs(v) for v in vals) < 5 else 1.0


def needed_value(n: dict, current: float) -> float | None:
    """근접 실패 하나를 이 조건에서 통과시키는 기준값(필드 값). 근접 점수의 기준이 필드 값과 다르면(0 비교 등) None."""
    t, v, above = n['threshold'], n['value'], n['above']
    if abs(t - current) < 1e-9:
        sign = 1
    elif abs(t + current) < 1e-9 and current != 0:
        sign = -1  # PeekAbove: 근접 점수 기준 = -필드 값
    else:
        return None
    g = grid(t, v)
    new_t = math.floor(v / g - 1e-9) * g if above else math.ceil(v / g + 1e-9) * g  # 값 v가 통과하도록 바깥으로 반올림
    return round(sign * new_t, 4)


def rejected_blocks(approvals: dict, cond: str, current: float, value: float) -> dict | None:
    """거절된 값과 같거나 그보다 더 많이 바꾼 값이면 그 거절 기록."""
    s = math.copysign(1, value - current)
    for c in approvals.get('candidates', []):
        if c.get('status') != 'rejected' or list(c.get('changes', {})) != [cond]:
            continue
        to, frm = c['changes'][cond], c.get('current', {}).get(cond, current)
        if math.copysign(1, to - frm) == s and s * (value - to) >= -1e-9:
            return c
    return None


def propose_candidates(base: dict, approvals: dict, opt: dict, min_misses: int) -> tuple[list[dict], list[str], dict]:
    thresholds = base['thresholds']
    base_entry = next(c for c in base['candidates'] if c['isBase'])
    notes = []
    skipped: dict[str, int] = {}
    groups: dict[tuple, list[dict]] = {}
    for n in base.get('nearMisses', []):
        if not n.get('cond') or n.get('slack', 0) >= 0:
            continue
        tgt = near_target(n['cond'], n['codes'])
        if tgt is None or n['cond'] not in thresholds:
            continue
        if n['cond'] in opt.get('excludeConds', []):
            skipped[n['cond']] = skipped.get(n['cond'], 0) + 1
            continue
        groups.setdefault((target_key(tgt), n['cond']), []).append(n)

    for cond, k in skipped.items():
        notes.append(f'{cond}: 모자란 실패 {k}개가 있지만 자동 후보에서 빼는 조건이에요(excludeConds)')
    splits = {}
    for tgt in sorted({t for t, _ in groups}):
        search, hold = split_dates(base['dates'], target_misses(base_entry, tgt), min_misses)
        splits[tgt] = {'search': search, 'holdout': hold}
        if not hold:
            notes.append(f'{target_label(tgt)}: 놓친 요청이 {min_misses}개 이상인 검증 날짜를 따로 뗄 수 없어 채택 규칙을 통과할 수 없어요')
    per_target: dict[str, list[tuple]] = {}
    for (tgt, cond), all_items in groups.items():
        items = [n for n in all_items if n['date'] in splits[tgt]['search']]
        current = thresholds[cond]
        limit = opt['maxRelax'] * max(abs(current), 0.1)
        needs = sorted((abs(v - current), v) for v in (needed_value(n, current) for n in items) if v is not None)
        within = [(d, v) for d, v in needs if 0 < d <= limit + 1e-9]
        if len(within) < opt['minNear']:
            notes.append(f'{target_label(tgt)} · {cond}: 탐색 날짜에서 모자란 실패 {len(items)}개 중 범위(±{fmt(limit)}) 안 {len(within)}개라 후보 없음')
            continue
        per_target.setdefault(tgt, []).append((len(within), cond, current, within, len(items)))

    out = []
    for tgt, conds in per_target.items():
        conds.sort(key=lambda x: -x[0])
        for n_within, cond, current, within, n_all in conds[:opt['condsPerMotion']]:
            seen = set()
            for q in opt['steps']:
                idx = min(len(within) - 1, max(0, round(q * len(within)) - 1))
                d, value = within[idx]
                if value in seen:
                    continue
                seen.add(value)
                cid = f'{cond}={fmt(value)}'
                blocked = rejected_blocks(approvals, cond, current, value)
                if blocked:
                    notes.append(f'{cid}: 거절된 {blocked["id"]}({blocked.get("reason") or "사유 없음"})와 같거나 더 많이 바꿔서 빼요')
                    continue
                if any(c['id'] == cid and c.get('status') in ('approved', 'mr_created') for c in approvals.get('candidates', [])):
                    notes.append(f'{cid}: 이미 승인 · MR 단계라 빼요')
                    continue
                out.append({'id': cid, 'target': tgt, 'cond': cond, 'from': current, 'to': value, **splits[tgt],
                            'nearMisses': n_all, 'withinLimit': n_within, 'covers': sum(1 for dd, _ in within if dd <= d + 1e-9), 'step': q})
    out.sort(key=lambda c: (-c['withinLimit'], c['target'], c['cond'], abs(c['to'] - c['from'])))
    if len(out) > opt['maxCandidates']:
        notes.append(f'후보 {len(out)}개 중 {opt["maxCandidates"]}개만 시험해요(근접 실패가 많은 조건 순)')
        out = out[:opt['maxCandidates']]
    return out, notes, splits


def write_candidates(path: Path, cands: list[dict], header: str) -> None:
    lines = [f'# {header}', '# 한 줄에 하나: 이름: 기준=값 (CameraReplayBench가 읽음)']
    lines += [f'{c["id"]}: {c["cond"]}={fmt(c["to"])}' for c in cands]
    path.write_text('\n'.join(lines) + '\n', encoding='utf-8')


# ---------------------------------------------------------------- 채택 규칙

def blocks(entry: dict, dates: list[str]) -> list[dict]:
    return [b for b in entry['byDate'] if b['date'] in dates]


def target_hits(entry: dict, dates: list[str], target: str) -> tuple[int, int]:
    codes = set(target.split('+'))
    h = n = 0
    for b in blocks(entry, dates):
        for m in b['motions']:
            if codes & set(m['codes'].split('|')):
                h += m['hit']
                n += m['n']
    return h, n


def motion_hits(entry: dict, dates: list[str]) -> dict[str, tuple[int, int, str]]:
    out: dict[str, list] = {}
    for b in blocks(entry, dates):
        for m in b['motions']:
            cur = out.setdefault(m['id'], [0, 0, m['label']])
            cur[0] += m['hit']
            cur[1] += m['n']
    return {k: (v[0], v[1], v[2]) for k, v in out.items()}


def sums(entry: dict, dates: list[str]) -> dict:
    bs = blocks(entry, dates)
    minutes = sum(b['minutes'] for b in bs)
    off = sum(b['offSecTotal'] for b in bs)
    kinds: dict[str, float] = {}
    for b in bs:
        for k, v in b['offSec'].items():
            kinds[k] = kinds.get(k, 0.0) + v
    return {'minutes': minutes, 'offSec': off, 'offPerMin': off / minutes if minutes else 0.0,
            'offPerMinByKind': {k: (v / minutes if minutes else 0.0) for k, v in kinds.items()}, 'forwardSec': sum(b['forwardSec'] for b in bs),
            'backwardSec': sum(b['backwardSec'] for b in bs), 'rowFlips': sum(b['rowFlips'] for b in bs), 'games': sum(b['games'] for b in bs)}


def judge_candidate(base: dict, cand: dict, meta: dict, search: list[str], hold: list[str], gate: dict) -> dict:
    target = meta['target']
    every = search + hold
    sb, sc = target_hits(base, search, target), target_hits(cand, search, target)
    hb, hc = target_hits(base, hold, target), target_hits(cand, hold, target)
    gain_s = (rate(*sc) or 0) - (rate(*sb) or 0)
    gain_h = (rate(*hc) or 0) - (rate(*hb) or 0) if hb[1] else None
    tcodes = set(target.split('+'))
    mb, mc = motion_hits(base, every), motion_hits(cand, every)
    drops = [(k, mb[k], mc.get(k, (0, 0, ''))) for k in sorted(mb) if not tcodes & set(k.split(':')[0].split('|')) and mc.get(k, (0, 0))[0] < mb[k][0]]
    ob, oc = sums(base, every), sums(cand, every)
    off_delta = oc['offPerMin'] - ob['offPerMin']
    fwd_drop = 100 * (ob['forwardSec'] - oc['forwardSec']) / ob['forwardSec'] if ob['forwardSec'] else 0.0
    rules = [
        {'key': 'searchGain', 'ok': sb[1] >= gate['minTargetRequests'] and gain_s >= gate['minGainPp'],
         'text': f'탐색 날짜 {target_label(target)} 성공률 +{gate["minGainPp"]:g}%p 이상 (요청 {gate["minTargetRequests"]}개 이상)',
         'value': f'{pct(*sb)} → {pct(*sc)}, {gain_s:+.1f}%p'},
        {'key': 'othersNoDrop', 'ok': not drops, 'text': '다른 동작 성공 수가 하나도 줄지 않음(전체 날짜)',
         'value': '하락 없음' if not drops else ', '.join(f'{v[2]} {v[0]}→{w[0]}' for k, v, w in drops)},
        {'key': 'offNoIncrease', 'ok': off_delta <= gate['offTolerancePerMin'] + 1e-9,
         'text': f'요청 없을 때 켜진 시간(오인식 의심)이 늘지 않음(허용 +{gate["offTolerancePerMin"]:g}초/분)',
         'value': f'{ob["offPerMin"]:.2f} → {oc["offPerMin"]:.2f}초/분 ({off_delta:+.2f})'},
        {'key': 'holdoutGain', 'ok': gain_h is not None and gain_h > gate['holdoutMinGainPp'],
         'text': '탐색에 안 쓴 날짜에서도 나아짐', 'value': '검증 날짜에 대상 요청 없음' if gain_h is None else f'{pct(*hb)} → {pct(*hc)}, {gain_h:+.1f}%p'},
        {'key': 'rowing', 'ok': fwd_drop <= gate['rowForwardDropPct'] + 1e-9 and oc['rowFlips'] <= ob['rowFlips'],
         'text': f'노 젓기 전진 시간이 {gate["rowForwardDropPct"]:g}% 넘게 줄지 않고 뒤집힘이 늘지 않음',
         'value': f'전진 {ob["forwardSec"]:.0f} → {oc["forwardSec"]:.0f}초, 뒤집힘 {ob["rowFlips"]} → {oc["rowFlips"]}'},
    ]
    return {
        **meta, 'name': cand['name'], 'diff': cand['diff'], 'pass': all(r['ok'] for r in rules), 'rules': rules,
        'search': {'dates': search, 'base': list(sb), 'cand': list(sc), 'gainPp': gain_s},
        'holdout': {'dates': hold, 'base': list(hb), 'cand': list(hc), 'gainPp': gain_h},
        'all': {'base': ob, 'cand': oc, 'offDeltaPerMin': off_delta, 'forwardDropPct': fwd_drop, 'gained': cand['gained'], 'lost': cand['lost']},
        'otherDrops': [{'motion': k, 'label': v[2], 'base': v[0], 'cand': w[0]} for k, v, w in drops],
    }


def before_after_rows(r: dict) -> list[list[str]]:
    """전후 표의 줄(항목 · 지금 기준 · 후보 · 차이). MR 본문 표와 서버 후보 table이 같은 줄을 쓴다."""
    t, s, h, a = target_label(r['target']), r['search'], r['holdout'], r['all']
    sd = ', '.join(d[5:] for d in s['dates']) or '–'
    hd = ', '.join(d[5:] for d in h['dates']) or '–'
    return [[f'{t} 성공률 — 탐색 날짜({sd})', pct(*s['base']), pct(*s['cand']), f'{s["gainPp"]:+.1f}%p'],
            [f'{t} 성공률 — 검증 날짜({hd}, 탐색에 안 씀)', pct(*h['base']), pct(*h['cand']), '–' if h['gainPp'] is None else f'{h["gainPp"]:+.1f}%p'],
            ['다른 동작 성공 수(전체)', '–', '하락 없음' if not r['otherDrops'] else f'{len(r["otherDrops"])}개 동작 하락', '–'],
            ['요청 없을 때 켜짐(분당 초, 모든 동작)', f'{a["base"]["offPerMin"]:.2f}', f'{a["cand"]["offPerMin"]:.2f}', f'{a["offDeltaPerMin"]:+.2f}'],
            *[[f'　└ {MOTION_KO.get(code, code)}만', f'{ob:.2f}', f'{oc:.2f}', f'{oc - ob:+.2f}' + (f' ({100 * (oc - ob) / ob:+.0f}%)' if ob > 0 else '')]
              for code in r['target'].split('+') if OFF_KIND.get(code)
              for ob, oc in [(a['base']['offPerMinByKind'].get(OFF_KIND[code], 0.0), a['cand']['offPerMinByKind'].get(OFF_KIND[code], 0.0))]],
            ['노 젓기 전진 시간(전체)', f'{a["base"]["forwardSec"]:.0f}초', f'{a["cand"]["forwardSec"]:.0f}초', f'{-a["forwardDropPct"]:+.1f}%'],
            ['노 젓기 뒤집힘(전체)', str(a['base']['rowFlips']), str(a['cand']['rowFlips']), f'{a["cand"]["rowFlips"] - a["base"]["rowFlips"]:+d}'],
            ['지금보다 더 잡은 요청 / 놓친 요청(전체)', '–', f'+{a["gained"]} / -{a["lost"]}', '–']]


def md_table(head: list[str], rows: list[list[str]]) -> str:
    return '\n'.join(['| ' + ' | '.join(head) + ' |', '| ' + ' | '.join('---' for _ in head) + ' |'] + ['| ' + ' | '.join(x) + ' |' for x in rows])


def before_after_table(r: dict) -> str:
    return md_table(['항목', '지금 기준', '후보', '차이'], before_after_rows(r))


def rules_list(r: dict) -> str:
    return '\n'.join(f'- {"✅" if x["ok"] else "❌"} {x["text"]}: {x["value"]}' for x in r['rules'])


def report_md(run: Path, plan: dict, data: dict, results: list[dict], notes: list[str]) -> str:
    t = data.get('timing', {})
    out = [f'# 모션 인식 자동 개선 — {run.name}', '',
           f'- 경기 {len(data["games"])}판 · 날짜 {", ".join(data["dates"])} · 판정기 `{data["judgeVersion"]}`',
           *[f'- {target_label(t)}: 탐색 날짜(후보 값을 찾은 날짜) {", ".join(sp["search"]) or "–"} / 검증 날짜(안 씀) {", ".join(sp["holdout"]) or "없음"}'
             for t, sp in plan['splits'].items()],
           f'- 벤치: Unity 안 {t.get("elapsedSec", 0):.1f}초(재생 {t.get("replays")}번 {t.get("replaySec", 0):.1f}초, 캐시 {t.get("cacheHits")}번)'
           + (f', 배치 전체 {data["_wallSec"]:.0f}초' if '_wallSec' in data else ''),
           '- 성공률은 영상 정답 대비 정확도가 아니라 게임 요청 성공률이에요(장난 · 못 한 동작도 실패로 셈).', '',
           '## 후보 요약', '', '| 후보 | 대상 | 탐색 날짜 | 검증 날짜 | 오인식(분당 초) | 채택 규칙 |', '| --- | --- | --- | --- | --- | --- |']
    for r in results:
        hg = '–' if r['holdout']['gainPp'] is None else f'{r["holdout"]["gainPp"]:+.1f}%p'
        out.append(f'| `{r["id"]}` | {target_label(r["target"])} | {r["search"]["gainPp"]:+.1f}%p | {hg} | {r["all"]["offDeltaPerMin"]:+.2f} | '
                   + ('**통과**' if r['pass'] else '탈락: ' + ', '.join(x['key'] for x in r['rules'] if not x['ok'])) + ' |')
    if not results:
        out.append('| (후보 없음) | | | | | |')
    for r in results:
        out += ['', f'## `{r["id"]}` — {COND_KO.get(r["cond"], r["cond"])} {fmt(r["from"])} → {fmt(r["to"])}', '',
                f'탐색 날짜에서 놓친 {target_label(r["target"])} 요청 자리 중 이 조건이 가장 모자랐던 {r["nearMisses"]}개, 그중 바꿀 범위 안 {r["withinLimit"]}개, 이 값이면 {r["covers"]}개가 이 조건을 넘어요.', '',
                before_after_table(r), '', rules_list(r)]
    if notes:
        out += ['', '## 참고', ''] + [f'- {n}' for n in notes]
    return '\n'.join(out) + '\n'


# ---------------------------------------------------------------- 승인 파일

def approvals_path() -> Path:
    return work_dir() / 'approvals.json'


def load_approvals() -> dict:
    p = approvals_path()
    return read_json(p) if p.exists() else {'schema': APPROVAL_SCHEMA, 'candidates': []}


def save_approvals(a: dict) -> None:
    a['schema'] = APPROVAL_SCHEMA
    a['updatedAt'] = datetime.now().astimezone().isoformat(timespec='seconds')
    write_json(approvals_path(), a)


def rel_run(run: Path) -> str:
    try:
        return str(run.relative_to(work_dir())).replace('\\', '/')
    except ValueError:
        return run.name


def rule_items(r: dict) -> list[dict]:
    return [{'key': x['key'], 'ok': bool(x['ok']), 'text': x['text'], 'value': x['value'] or '–'} for x in r['rules']]


def threshold_payload(r: dict, run: Path) -> dict:
    """기준값 후보 하나(승인 원본에 올리는 모양 = 서버 PUT 본문, docs/development/motion-improve-api.md)."""
    return {
        'id': r['id'], 'kind': 'threshold', 'target': r['target'], 'targetLabel': target_label(r['target']),
        'changes': {r['cond']: r['to']}, 'current': {r['cond']: r['from']}, 'run': rel_run(run), 'judgeVersion': r.get('judgeVersion') or '?',
        'summary': {'searchGainPp': r['search']['gainPp'], 'holdoutGainPp': r['holdout']['gainPp'], 'offDeltaPerMin': r['all']['offDeltaPerMin'],
                    'search': r['search'], 'holdout': r['holdout']},
        'rules': rule_items(r), 'table': before_after_rows(r), 'failures': r.get('failures', []),
    }


def target_failures(base: dict, cand: dict, limit: int = 60) -> list[dict]:
    """후보가 노린 놓친 요청(그 조건이 가장 모자랐던 자리). 웹 검토 화면의 '놓친 요청'."""
    keys = ('game', 'date', 'request', 'slot', 'motion', 'cond', 'value', 'threshold')
    out = [{k: n.get(k) for k in keys} for n in base.get('nearMisses', [])
           if n.get('cond') == cand['cond'] and n.get('slack', 0) < 0 and target_key(near_target(n['cond'], n['codes']) or ()) == cand['target']]
    return sorted(out, key=lambda n: (n['date'], n['game'], n['request'], n['slot']))[:limit]


def fit_payload(p: dict, max_bytes: int = 60 * 1024) -> dict:
    """서버 한도(요청 64 KiB) 안으로: 넘으면 놓친 요청 목록부터 줄인다."""
    p = dict(p)
    while len(json.dumps(p, ensure_ascii=False).encode('utf-8')) > max_bytes and p.get('failures'):
        p['failures'] = p['failures'][:len(p['failures']) // 2]
    return p


def register_local(approvals: dict, payloads: list[dict]) -> list[str]:
    """PC 파일 모드: 승인 대기로 올린다(이미 승인 · 거절 · MR 단계면 그대로 둠)."""
    added = []
    now = datetime.now().astimezone().isoformat(timespec='seconds')
    for p in payloads:
        old = next((c for c in approvals['candidates'] if c['id'] == p['id']), None)
        if old and old['status'] != 'pending':
            continue
        entry = {**p, 'status': 'pending', 'reason': '', 'proposedAt': old['proposedAt'] if old else now, 'updatedAt': now,
                 'decidedAt': None, 'decidedBy': None, 'mr': None}
        if old:
            old.update(entry)
        else:
            approvals['candidates'].append(entry)
        added.append(p['id'])
    return added


def register_pending(approvals: dict, results: list[dict], run: Path) -> list[str]:
    return register_local(approvals, [threshold_payload(r, run) for r in results if r['pass']])


# ---------------------------------------------------------------- 승인 원본: 서버(웹 대시보드에서 승인)

PC_API = '/api/v1/motion-improve/pc/candidates'
SERVER_STATES = ('pending', 'approved', 'rejected', 'mr_pending', 'mr_created')


class ServerError(Exception):
    def __init__(self, status: int, code: str, message: str = ''):
        super().__init__(message if status == 0 and code != 'NETWORK' else f'서버 {status or "연결 실패"} {code}{": " + message if message else ""}')
        self.status, self.code = status, code


class Server:
    """노드세이 서버 PC API(docs/development/motion-improve-api.md). 기계 토큰은 환경 변수로만 받고 어디에도 쓰지 않는다."""

    def __init__(self, url: str, token: str, timeout: float = 30):
        self.url, self.token, self.timeout = url.rstrip('/'), token, timeout

    def call(self, method: str, path: str = '', body: dict | None = None, query: dict | None = None) -> dict:
        url = self.url + PC_API + path + ('?' + urllib.parse.urlencode(query) if query else '')
        data = None if body is None else json.dumps(body, ensure_ascii=False).encode('utf-8')
        headers = {'X-Motion-Improve-Token': self.token, 'Accept': 'application/json'}
        if data is not None:
            headers['Content-Type'] = 'application/json'
        req = urllib.request.Request(url, data=data, headers=headers, method=method)
        try:
            with urllib.request.urlopen(req, timeout=self.timeout) as res:
                text = res.read().decode('utf-8')
                return json.loads(text) if text else {}
        except urllib.error.HTTPError as e:
            raw = e.read().decode('utf-8', 'replace')
            try:
                err = json.loads(raw)
            except ValueError:
                err = {}
            raise ServerError(e.code, err.get('code') or 'HTTP_ERROR', err.get('message') or raw[:200]) from None
        except (urllib.error.URLError, TimeoutError, OSError) as e:
            raise ServerError(0, 'NETWORK', str(getattr(e, 'reason', e))) from None

    @staticmethod
    def path(key: str) -> str:
        return '/' + urllib.parse.quote(key, safe='=:')

    def items(self, status: str) -> list[dict]:
        """한 상태의 후보 전부(페이지를 다 모은 뒤 처리 — 처리 중 상태가 바뀌어 건너뛰는 일이 없게)."""
        out, page = [], 0
        while True:
            res = self.call('GET', query={'status': status, 'page': page})
            got = res.get('items') or []
            out += got
            if not got or len(got) < (res.get('limit') or 20) or len(out) >= (res.get('total') or 0):
                return out
            page += 1

    def all(self) -> list[dict]:
        return [it for s in SERVER_STATES for it in self.items(s)]

    def put(self, key: str, payload: dict, expected: int) -> dict:
        return self.call('PUT', self.path(key), {**payload, 'expectedRevision': expected})

    def claim(self, key: str, expected: int, claim_id: str) -> dict:
        return self.call('POST', self.path(key) + '/mr-claim', {'expectedRevision': expected, 'claimId': claim_id})

    def record_mr(self, key: str, claim_id: str, url: str, iid: int, branch: str) -> dict:
        return self.call('POST', self.path(key) + '/mr', {'claimId': claim_id, 'url': url, 'iid': iid, 'branch': branch})


def server_from(cfg: dict) -> Server | None:
    """config.json server.url이 있으면 서버가 승인 원본(PC 파일 approvals.json은 안 씀). 토큰이 없으면 PC 파일로 돌아가지 않고 멈춘다."""
    s = cfg.get('server') or {}
    url = (s.get('url') or '').strip()
    if not url:
        return None
    env = s.get('tokenEnv') or 'MOTION_IMPROVE_PC_TOKEN'
    token = os.environ.get(env, '')
    if not token:
        raise ServerError(0, 'NO_TOKEN', f'config.json server.url은 있는데 환경 변수 {env}가 없어요')
    return Server(url, token, float(s.get('timeoutSec') or 30))


def server_view(items: list[dict]) -> dict:
    """서버 목록을 PC 파일과 같은 모양으로(id = PC 후보 키, uuid = 서버 ID, decidedBy = 이름)."""
    return {'candidates': [{**it, 'id': it['candidateKey'], 'uuid': it['id'], 'decidedBy': it.get('decidedByName') or it.get('decidedBy')} for it in items],
            'server': True}


def approvals_view(cfg: dict) -> dict:
    """후보 만들기 · 노 젓기가 보는 승인 기록(거절된 값은 다시 제안하지 않음). 서버를 못 읽으면 빈 기록 + 경고(올리기 전에 다시 확인함)."""
    try:
        srv = server_from(cfg)
        return load_approvals() if srv is None else server_view(srv.all())
    except ServerError as e:
        say(f'  승인 기록을 못 읽었어요({e}) — 후보는 만들고, 올리기 전에 다시 확인해요.')
        return {'candidates': [], 'server': True, 'unavailable': True}


def upload_candidates(srv: Server, payloads: list[dict]) -> list[str]:
    """서버 모드: 통과한 후보를 승인 대기로 올린다. 새 후보는 revision 0, 대기 중인 같은 후보는 지금 revision으로 고침,
    승인 · 거절 · MR 단계면 올리지 않음. 거절된 값과 같거나 더 많이 바꾼 값도 올리지 않는다."""
    existing = {it['candidateKey']: it for it in srv.all()}
    view = server_view(list(existing.values()))
    done = []
    for p in payloads:
        it = existing.get(p['id'])
        if it and it['status'] != 'pending':
            say(f'  {p["id"]}: 서버에서 이미 {STATUS_KO.get(it["status"], it["status"])} — 다시 올리지 않아요.')
            continue
        if p.get('kind', 'threshold') == 'threshold':
            (cond, to), = p['changes'].items()
            blocked = rejected_blocks(view, cond, p['current'][cond], to)
            if blocked:
                say(f'  {p["id"]}: 거절된 {blocked["id"]}({blocked.get("reason") or "사유 없음"})와 같거나 더 많이 바꿔서 올리지 않아요.')
                continue
        try:
            res = srv.put(p['id'], fit_payload(p), it['revision'] if it else 0)
        except ServerError as e:
            say(f'  {p["id"]}: 서버에 못 올렸어요({e}) — 다음 밤에 다시 올려요.')
            continue
        done.append(p['id'])
        say(f'  서버 승인 대기: {p["id"]} (revision {res.get("revision")})')
    return done


def register_results(cfg: dict, payloads: list[dict]) -> list[str]:
    """채택 규칙을 통과한 후보를 승인 대기로: 서버 모드면 서버, 아니면 PC 파일."""
    if not payloads:
        return []
    try:
        srv = server_from(cfg)
        if srv is not None:
            return upload_candidates(srv, payloads)
    except ServerError as e:
        say(f'  승인 대기를 서버에 못 올렸어요({e}) — 결과 파일은 남겼고 다음 밤에 다시 올려요.')
        return []
    a = load_approvals()
    added = register_local(a, payloads)
    save_approvals(a)
    return added


def decide(cid: str, status: str, reason: str = '', by: str = '') -> dict:
    a = load_approvals()
    c = next((x for x in a['candidates'] if x['id'] == cid), None)
    if c is None:
        raise SystemExit(f'승인 파일에 {cid}가 없어요. list로 확인하세요.')
    if c['status'] not in ('pending', 'approved', 'rejected'):
        raise SystemExit(f'{cid}는 이미 {STATUS_KO.get(c["status"], c["status"])} 상태라 바꿀 수 없어요.')
    if status == 'rejected' and not reason.strip():
        raise SystemExit('거절할 때는 --reason으로 사유를 적어 주세요(다시 제안하지 않는 근거로 남아요).')
    c.update(status=status, reason=reason.strip(), decidedAt=datetime.now().astimezone().isoformat(timespec='seconds'), decidedBy=by or os.environ.get('USERNAME', ''))
    save_approvals(a)
    return c


# ---------------------------------------------------------------- MR 만들기

def git(*args: str, cwd: Path = ROOT, check: bool = True) -> str:
    done = subprocess.run(['git', *args], cwd=cwd, capture_output=True, text=True, encoding='utf-8', errors='replace')
    if check and done.returncode != 0:
        raise SystemExit(f'git {" ".join(args)} 실패: {done.stderr.strip()}')
    return done.stdout.strip()


CONST_LINE = r'(public\s+const\s+double\b[^;]*?\b{name}\s*=\s*)(-?\d+(?:\.\d+)?)'


def set_const(text: str, name: str, old: float, new: float) -> str:
    pat = re.compile(CONST_LINE.format(name=re.escape(name)))
    found = pat.findall(text)
    if len(found) != 1:
        raise ValueError(f'MoveRules.{name} 상수를 {len(found)}개 찾았어요(1개여야 함)')
    if abs(float(found[0][1]) - old) > 1e-9:
        raise ValueError(f'MoveRules.{name}이 지금 {found[0][1]}이라 후보를 만든 값 {fmt(old)}과 달라요 — 다시 시험한 뒤 승인하세요')
    return pat.sub(lambda m: m.group(1) + fmt(new), text, count=1)


def mr_texts(c: dict, branch: str, key: str, run_result: dict | None) -> tuple[str, str, str]:
    (cond, new), = c['changes'].items()
    old = c['current'][cond]
    label = c['targetLabel']
    subject = f'{label} 인식 기준 자동 조정 {cond} {fmt(old)} → {fmt(new)}'
    commit = f'fix(motion): {subject} ({key})' if key else f'fix(motion): {subject}'
    title = f'[{key}] fix: {subject}' if key else f'fix: {subject}'
    table = before_after_table(run_result) if run_result else '(실행 결과를 못 찾았어요)'
    rules = rules_list(run_result) if run_result else ''
    body = f'''## 관련 Jira 이슈
- 대표 Story: {key or '(config.json gitlab.jiraKey를 채워 주세요)'}

## 병합 정보
- 소스 브랜치: {branch}
- 대상 브랜치: develop

## 작업 내용
- 변경한 내용:
  - `MoveRules.{cond}` {fmt(old)} → {fmt(new)} ({COND_KO.get(cond, cond)})
  - 모션 인식 자동 개선 파이프라인이 제안하고 {c.get('decidedBy') or '담당자'}가 승인({(c.get('decidedAt') or '')[:10]})했어요. 숫자 하나만 바뀌어요.
- 변경한 이유:
  - 운영 경기 관절 로그를 재생 벤치에 다시 넣었을 때, 놓친 {label} 요청 중 이 조건이 가장 모자랐던 경우가 가장 많았어요(근접 점수).

## 테스트
- 확인한 방법과 결과:
  - 카메라 로그 재생 벤치(`CameraReplayBench`, 판정기 `{(run_result or {}).get('judgeVersion', '?')}`)로 같은 경기를 지금 기준 / 후보로 다시 채점했어요.

{indent(table)}

  - 채택 규칙:
{indent(rules)}
- 미확인 항목:
  - 실제 카메라 경기는 아직이에요. 요청 성공률은 영상 정답 대비 정확도가 아니에요(장난 · 못 한 동작도 실패로 셈).
  - 배포 뒤 카메라 인식률 리포트(`ai/reports/camera-recognition-report.py`)로 다시 확인해 주세요.

## 스크린샷 및 참고 사항
- 화면 변경 시 스크린샷: 화면 변경 없음
- 리뷰어가 확인해야 할 사항:
  - `unity/tests/MotionSignal` 결과, 같은 기준을 쓰는 다른 동작에 영향이 없는지

## 배포 및 추가 반영
- Feature 작업이므로 해당 없음
'''
    return commit, title, body


def indent(text: str) -> str:
    return '\n'.join(('  ' + l) if l else l for l in text.splitlines())


def find_result(c: dict) -> dict | None:
    for p in (work_dir() / c.get('run', '') / 'result.json', work_dir() / c.get('run', '') / 'rowing' / 'result.json'):
        if not p.exists():
            continue
        for r in read_json(p).get('results', []):
            if r['id'] == c['id']:
                return r
    return None


def branch_name(c: dict, cwd: Path) -> str:
    base = f'auto/motion-{TARGET_SLUG.get(c["target"], c["target"].lower())}-{date.today():%Y%m%d}'
    name, k = base, 2
    while git('rev-parse', '--verify', '--quiet', f'refs/heads/{name}', cwd=cwd, check=False) or git('ls-remote', '--heads', 'origin', name, cwd=cwd, check=False):
        name, k = f'{base}-{k}', k + 1
    return name


def gitlab_call(cfg: dict, token: str, method: str, path: str, payload: dict | None = None, query: dict | None = None):
    g = cfg['gitlab']
    url = f'{g["url"].rstrip("/")}/api/v4/projects/{g["project"]}{path}' + ('?' + urllib.parse.urlencode(query) if query else '')
    headers = {'PRIVATE-TOKEN': token}
    data = None
    if payload is not None:
        data = json.dumps(payload).encode('utf-8')
        headers['Content-Type'] = 'application/json'
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=30) as res:
            return json.loads(res.read().decode('utf-8'))
    except urllib.error.HTTPError as e:
        raise SystemExit(f'GitLab {path} 실패: HTTP {e.code} {e.read().decode("utf-8", "replace")[:300]}')
    except (urllib.error.URLError, TimeoutError, OSError) as e:
        raise SystemExit(f'GitLab {path} 연결 실패: {getattr(e, "reason", e)}')


def gitlab_post(cfg: dict, token: str, path: str, payload: dict) -> dict:
    return gitlab_call(cfg, token, 'POST', path, payload)


def find_mr(cfg: dict, token: str, branch: str) -> dict | None:
    """이 소스 브랜치로 이미 있는 MR(열림 · 닫힘 · 병합 모두). 있으면 새로 만들지 않고 그 링크를 쓴다."""
    mrs = gitlab_call(cfg, token, 'GET', '/merge_requests', query={'source_branch': branch, 'state': 'all'})
    return mrs[0] if mrs else None


def change_problem(cfg: dict, c: dict) -> str | None:
    """develop이 후보를 만들 때와 달라져 그대로 바꿀 수 없으면 그 까닭(예약 · MR 전에 확인 — 예약 뒤엔 웹에서 거절을 못 함)."""
    g = cfg['gitlab']
    ref = f'{g["remote"]}/{g["target"]}'
    git('fetch', g['remote'], g['target'])
    if c.get('kind') == 'rowingModel':
        blob = subprocess.run(['git', 'show', f'{ref}:{MODEL_PATH}'], cwd=ROOT, capture_output=True).stdout
        if hashlib.sha256(blob).hexdigest() != c['current']['rowingModelSha']:
            return 'develop의 노 젓기 모델이 후보를 만들 때와 달라요 — 다시 학습 · 시험해야 해요'
        if not (work_dir() / c['changes']['rowingModel']).exists():
            return f'후보 모델 파일이 이 PC에 없어요: {c["changes"]["rowingModel"]}'
        return None
    (cond, new), = c['changes'].items()
    try:
        set_const(git('show', f'{ref}:{MOVE_RULES}'), cond, c['current'][cond], new)
    except ValueError as e:
        return str(e)
    return None


def open_mr(cfg: dict, c: dict, branch: str, token: str, key: str) -> dict:
    """후보 하나를 develop 위 브랜치 커밋 + MR로. 브랜치가 이미 원격에 있으면(중간에 끊긴 뒤) 커밋 · 푸시는 건너뛴다."""
    g = cfg['gitlab']
    remote, target = g['remote'], g['target']
    texts = rowing_mr_texts if c.get('kind') == 'rowingModel' else mr_texts
    commit, title, body = texts(c, branch, key, find_result(c))
    git('fetch', remote, target)
    if not git('ls-remote', '--heads', remote, branch, check=False):
        wt = work_dir() / 'worktrees' / branch.replace('/', '_')
        if wt.exists():
            shutil.rmtree(wt, ignore_errors=True)
        git('worktree', 'prune', check=False)
        git('worktree', 'add', '-B', branch, str(wt), f'{remote}/{target}')
        try:
            if c.get('kind') == 'rowingModel':
                target_file = wt / MODEL_PATH
                if hashlib.sha256(target_file.read_bytes()).hexdigest() != c['current']['rowingModelSha']:
                    raise SystemExit(f'{c["id"]}: develop의 노 젓기 모델이 후보를 만들 때와 달라요 — 다시 학습 · 시험한 뒤 승인하세요')
                shutil.copyfile(work_dir() / c['changes']['rowingModel'], target_file)
                changed = MODEL_PATH
            else:
                (cond, new), = c['changes'].items()
                rules = wt / MOVE_RULES
                text = rules.read_bytes().decode('utf-8')  # 줄 끝 · BOM 그대로
                rules.write_bytes(set_const(text, cond, c['current'][cond], new).encode('utf-8'))
                changed = MOVE_RULES
            git('add', changed, cwd=wt)
            git('commit', '-m', commit, cwd=wt)
            git('push', '-u', remote, branch, cwd=wt)
        finally:
            git('worktree', 'remove', '--force', str(wt), check=False)
    return gitlab_post(cfg, token, '/merge_requests', {'source_branch': branch, 'target_branch': target, 'title': title, 'description': body})


def mr_preview(c: dict, key: str, branch: str) -> str:
    texts = rowing_mr_texts if c.get('kind') == 'rowingModel' else mr_texts
    commit, title, body = texts(c, branch, key, find_result(c))
    preview = work_dir() / 'mr-preview' / f'{re.sub(r"[^0-9A-Za-z.@_-]", "_", c["id"])}.md'
    preview.parent.mkdir(parents=True, exist_ok=True)
    preview.write_text(f'커밋: {commit}\n제목: {title}\n\n{body}', encoding='utf-8')
    say(f'  미리 보기만(--create 없음): {c["id"]} → {preview}')
    return str(preview)


def make_mrs(cfg: dict, create: bool) -> list[str]:
    """승인된 후보 → 브랜치 + MR. 서버 모드면 서버 승인 목록(웹 대시보드에서 승인), 아니면 PC 파일."""
    try:
        srv = server_from(cfg)
    except ServerError as e:
        say(f'  {e} — MR 단계를 건너뛰어요.')
        return []
    return make_mrs_local(cfg, create) if srv is None else make_mrs_server(cfg, srv, create)


def mr_settings(cfg: dict, create: bool) -> tuple[str, str]:
    g = cfg['gitlab']
    key, token = g.get('jiraKey', ''), os.environ.get(g['tokenEnv'], '')
    if create and (not token or not key):
        raise SystemExit(f'MR을 만들려면 환경 변수 {g["tokenEnv"]}와 config.json gitlab.jiraKey가 필요해요.')
    return key, token


def make_mrs_local(cfg: dict, create: bool) -> list[str]:
    a = load_approvals()
    todo = [c for c in a['candidates'] if c['status'] == 'approved' and not c.get('mr')]
    if not todo:
        say('  승인됐는데 MR이 없는 후보가 없어요.')
        return []
    key, token = mr_settings(cfg, create)
    out = []
    for c in todo:
        if not create:
            out.append(mr_preview(c, key, f'auto/motion-{TARGET_SLUG.get(c["target"], "x")}-{date.today():%Y%m%d}'))
            continue
        problem = change_problem(cfg, c)
        if problem:
            say(f'  {c["id"]}: MR을 만들지 않아요 — {problem}')
            continue
        branch = branch_name(c, ROOT)
        mr = open_mr(cfg, c, branch, token, key)
        c.update(status='mr_created', mr={'url': mr.get('web_url'), 'iid': mr.get('iid'), 'branch': branch, 'createdAt': datetime.now().astimezone().isoformat(timespec='seconds')})
        save_approvals(a)
        say(f'  MR을 만들었어요: {c["id"]} → {mr.get("web_url")}')
        out.append(mr.get('web_url') or '')
    return out


def claims_path() -> Path:
    return work_dir() / 'mr-claims.json'


def auto_branch(key: str, it: dict) -> str:
    """서버 후보 하나의 고정 브랜치(같은 후보는 몇 번을 다시 돌아도 같은 이름 → 이미 있는 MR을 찾을 수 있음)."""
    return f'feature/{key}-auto-{TARGET_SLUG.get(it["target"], "motion")}-{it["id"][:8]}'


def make_mrs_server(cfg: dict, srv: Server, create: bool) -> list[str]:
    """서버 승인 목록 → MR 예약(claimId를 먼저 이 PC에 저장) → 같은 브랜치 MR이 있으면 그것, 없으면 새로 → 서버에 링크 기록.
    끊겨도 다음 밤에 mr_pending 목록과 이 PC의 예약 기록(mr-claims.json)으로 같은 MR을 이어서 기록한다."""
    try:
        approved, claimed = srv.items('approved'), srv.items('mr_pending')
    except ServerError as e:
        say(f'  서버 승인 목록을 못 읽었어요({e}) — MR은 다음 밤에.')
        return []
    if not approved and not claimed:
        say('  서버에 승인됐는데 MR이 없는 후보가 없어요.')
        return []
    view = {c['id']: c for c in server_view(approved + claimed)['candidates']}
    key, token = mr_settings(cfg, create)
    if not create:
        for it in claimed:
            say(f'  {it["candidateKey"]}: MR 예약 중(이어서 만들려면 --create).')
        return [mr_preview(view[it['candidateKey']], key, auto_branch(key or 'KEY', it)) for it in approved]
    claims = read_json(claims_path()) if claims_path().exists() else {}
    out = []
    for it in claimed:
        cl = claims.get(it['candidateKey'])
        if not cl or cl.get('claimId') != it.get('claimId'):
            say(f'  {it["candidateKey"]}: 이 PC 기록에 없는 MR 예약이에요(다른 PC?) — 건드리지 않아요. GitLab과 대조해 주세요.')
            continue
        out.append(finish_mr(cfg, srv, view[it['candidateKey']], cl, claims, token, key))
    for it in approved:
        k = it['candidateKey']
        c = view[k]
        problem = change_problem(cfg, c)
        if problem:
            say(f'  {k}: MR 예약을 안 해요 — {problem}. 웹 대시보드에서 거절해 주세요.')
            continue
        cl = claims.get(k)
        if not cl or cl.get('candidateId') != it['id']:
            cl = claims[k] = {'candidateId': it['id'], 'claimId': str(uuid.uuid4()), 'branch': auto_branch(key, it),
                              'createdAt': datetime.now().astimezone().isoformat(timespec='seconds')}
            write_json(claims_path(), claims)  # 예약 전에 먼저 디스크에(응답이 유실돼도 같은 claimId로 다시 예약)
        try:
            srv.claim(k, it['revision'], cl['claimId'])
        except ServerError as e:
            say(f'  {k}: MR 예약 실패({e}) — 다른 쪽에서 바꿨을 수 있어요. 다음 밤에 목록을 다시 봐요.')
            continue
        out.append(finish_mr(cfg, srv, c, cl, claims, token, key))
    return [u for u in out if u]


def finish_mr(cfg: dict, srv: Server, c: dict, cl: dict, claims: dict, token: str, key: str) -> str:
    try:
        mr = find_mr(cfg, token, cl['branch']) or open_mr(cfg, c, cl['branch'], token, key)
    except (SystemExit, ValueError) as e:
        say(f'  {c["id"]}: MR을 못 만들었어요({e}) — 예약은 남아 있고 다음 밤에 이어서 해요.')
        return ''
    cl['mr'] = {'url': mr.get('web_url'), 'iid': mr.get('iid')}
    write_json(claims_path(), claims)
    try:
        srv.record_mr(c['id'], cl['claimId'], mr['web_url'], int(mr['iid']), cl['branch'])
    except ServerError as e:
        say(f'  {c["id"]}: MR은 있는데 서버에 링크를 못 남겼어요({e}) — 다음 밤에 같은 링크로 다시 남겨요. {mr.get("web_url")}')
        return mr.get('web_url') or ''
    say(f'  MR을 만들고 서버에 남겼어요: {c["id"]} → {mr.get("web_url")}')
    return mr.get('web_url') or ''


# ---------------------------------------------------------------- 노 젓기 모델 재학습

def forest_module():
    spec = importlib.util.spec_from_file_location('rowing_forest', Path(__file__).with_name('rowing_forest.py'))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def file_sha(path: Path) -> str:
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def ensure_legacy(cfg: dict) -> Path | None:
    """기존 9명 견본 파일. 없으면 실험실 코드로 만든다(node ai/motion-improve/lab-rowing.mjs export-legacy)."""
    path = abs_path(cfg['rowing']['legacySamples'])
    if path.exists():
        return path
    lab = abs_path(cfg['rowing']['lab']) if cfg['rowing'].get('lab') else ROOT.parent / 'ideas-room-lab'
    node = shutil.which('node')
    if not (lab / 'outputs' / 'rowing-recorder' / 'learn.mjs').exists() or not node:
        say(f'  기존 9명 견본({path})이 없고 만들 수도 없어요(실험실 {lab}, node {"있음" if node else "없음"}) — 노 젓기 재학습을 건너뛰어요.')
        return None
    done = subprocess.run([node, str(Path(__file__).with_name('lab-rowing.mjs')), 'export-legacy', '--lab', str(lab), '--out', str(path)],
                          capture_output=True, text=True, encoding='utf-8', errors='replace')
    if done.returncode != 0 or not path.exists():
        say(f'  기존 9명 견본 만들기 실패: {(done.stderr or "").strip()[-300:]}')
        return None
    say('  ' + done.stdout.strip())
    return path


def instruction_counts(entry: dict, dirs=('Forward', 'Backward')) -> dict[str, int]:
    return {b['date']: sum(((b.get('tutorial') or {}).get(d) or {}).get('n', 0) for d in dirs) for b in entry['byDate']}


def tutorial_rates(entry: dict, dates: list[str]) -> dict:
    """지시 채점 합: 방향마다 맞음 · 반대 비율(카메라가 못 본 시간 뺌)과 두 방향 평균."""
    out = {}
    for d in ('Forward', 'Backward'):
        agg = {'n': 0, 'sec': 0.0, 'correctSec': 0.0, 'oppositeSec': 0.0, 'noneSec': 0.0, 'lostSec': 0.0}
        for b in blocks(entry, dates):
            t = (b.get('tutorial') or {}).get(d) or {}
            for k in agg:
                agg[k] += t.get(k, 0)
        seen = agg['sec'] - agg['lostSec']
        agg['correct'] = 100 * agg['correctSec'] / seen if seen > 0 else None
        agg['opposite'] = 100 * agg['oppositeSec'] / seen if seen > 0 else None
        out[d] = agg
    vals = [out[d]['correct'] for d in ('Forward', 'Backward') if out[d]['correct'] is not None]
    seen = sum(out[d]['sec'] - out[d]['lostSec'] for d in out)
    out['macro'] = sum(vals) / len(vals) if vals else None
    out['oppositeAll'] = 100 * sum(out[d]['oppositeSec'] for d in ('Forward', 'Backward')) / seen if seen > 0 else None
    return out


def select_windows(windows: list[dict], search: list[str], o: dict) -> tuple[list[dict], dict]:
    """학습 날짜의 지시 창을 고른다: 움직임이 거의 없는 창 · 지금 모델이 반대로 확신하는 창을 빼고, 경기 · 방향마다 고르게 솎는다."""
    pool = [w for w in windows if w['date'] in search]
    low = [w for w in pool if not w['sdy'] > o['minSdy']]
    pool = [w for w in pool if w['sdy'] > o['minSdy']]
    opposite = [w for w in pool if (w['pBack'] if w['dir'] == 'fwd' else w['pFwd']) >= o['dropOpposite']]
    pool = [w for w in pool if (w['pBack'] if w['dir'] == 'fwd' else w['pFwd']) < o['dropOpposite']]
    groups: dict[tuple, list[dict]] = {}
    for w in pool:
        groups.setdefault((w['game'], w['date'], w['dir']), []).append(w)
    used = []
    cap = o['maxPerGameDir']
    for key in sorted(groups):
        g = sorted(groups[key], key=lambda w: (w['slot'], w['t']))
        if len(g) > cap:
            step = len(g) / cap
            g = [g[int(i * step)] for i in range(cap)]
        used += g
    stats = {'searchWindows': sum(1 for w in windows if w['date'] in search), 'lowMotion': len(low), 'oppositeDropped': len(opposite),
             'thinned': len(pool) - len(used), 'used': len(used), 'fwd': sum(w['dir'] == 'fwd' for w in used), 'back': sum(w['dir'] == 'back' for w in used),
             'games': len({(w['game'], w['date']) for w in used})}
    return used, stats


def legacy_accuracy(rf, model: dict, samples: list[dict]) -> float:
    """기존 9명 견본 중 전진 · 후진 창에서 모델 1등이 라벨과 같은 비율(%). 두 모델 다 이 견본으로 학습해 참고용 '잊지 않았나' 확인."""
    classes = model['classes']
    rows = [s for s in samples if s['y'] in ('fwd', 'back')]
    ok = 0
    for s in rows:
        pr = rf.probs(model, s['x'])
        ok += classes[max(range(len(pr)), key=lambda i: pr[i])] == s['y']
    return 100 * ok / len(rows) if rows else 0.0


def rowing_rows(r: dict) -> list[list[str]]:
    def v(x, unit='%'):
        return '–' if x is None else f'{x:.1f}{unit}'

    def d(a, b, unit='%p'):
        return '–' if a is None or b is None else f'{b - a:+.1f}{unit}'
    hb, hc, sb, sc, rb, rc = r['holdout']['base'], r['holdout']['cand'], r['search']['base'], r['search']['cand'], r['race']['base'], r['race']['cand']
    hd = ', '.join(x[5:] for x in r['holdout']['dates']) or '–'
    sd = ', '.join(x[5:] for x in r['search']['dates']) or '–'
    rows = [[f'{name}, 검증 날짜({hd}, 학습에 안 씀)', v(hb[key]['correct']), v(hc[key]['correct']), d(hb[key]['correct'], hc[key]['correct'])]
            for name, key in (('앞으로 지시 — 맞음', 'Forward'), ('뒤로 지시 — 맞음', 'Backward'))]
    rows.append(['반대 방향으로 판정, 검증 날짜', v(hb['oppositeAll']), v(hc['oppositeAll']), d(hb['oppositeAll'], hc['oppositeAll'])])
    rows.append([f'지시 맞음 평균, 학습 날짜({sd}, 참고)', v(sb['macro']), v(sc['macro']), d(sb['macro'], sc['macro'])])
    rows.append(['기존 9명 창 정답률(둘 다 학습에 씀, 참고)', v(r['legacy']['base']), v(r['legacy']['cand']), d(r['legacy']['base'], r['legacy']['cand'])])
    rows.append(['경기 중 후진(분당 초, 지시 구간 밖)', f'{rb["backPerMin"]:.2f}', f'{rc["backPerMin"]:.2f}', f'{rc["backPerMin"] - rb["backPerMin"]:+.2f}'])
    rows.append(['경기 중 전진 시간', f'{rb["forwardSec"]:.0f}초', f'{rc["forwardSec"]:.0f}초', f'{-r["race"]["forwardDropPct"]:+.1f}%'])
    rows.append(['경기 중 노 젓기 뒤집힘', str(rb['rowFlips']), str(rc['rowFlips']), f'{rc["rowFlips"] - rb["rowFlips"]:+d}'])
    return rows


def rowing_table(r: dict) -> str:
    return md_table(['항목', '지금 모델', '후보 모델', '차이'], rowing_rows(r))


def judge_rowing(base_e: dict, cand_e: dict, search: list[str], hold: list[str], every: list[str], legacy: dict, gate: dict) -> dict:
    hb, hc = tutorial_rates(base_e, hold), tutorial_rates(cand_e, hold)
    sb, sc = tutorial_rates(base_e, search), tutorial_rates(cand_e, search)
    ob, oc = sums(base_e, every), sums(cand_e, every)
    rb = {'backPerMin': ob['backwardSec'] / ob['minutes'] if ob['minutes'] else 0.0, 'forwardSec': ob['forwardSec'], 'rowFlips': ob['rowFlips']}
    rc = {'backPerMin': oc['backwardSec'] / oc['minutes'] if oc['minutes'] else 0.0, 'forwardSec': oc['forwardSec'], 'rowFlips': oc['rowFlips']}
    fwd_drop = 100 * (ob['forwardSec'] - oc['forwardSec']) / ob['forwardSec'] if ob['forwardSec'] else 0.0
    gain = None if hb['macro'] is None or hc['macro'] is None else hc['macro'] - hb['macro']
    drops = {d: (hb[d]['correct'] or 0) - (hc[d]['correct'] or 0) for d in ('Forward', 'Backward') if hb[d]['correct'] is not None}
    opp = None if hb['oppositeAll'] is None or hc['oppositeAll'] is None else hc['oppositeAll'] - hb['oppositeAll']
    lb, lc = legacy['base'], legacy['cand']
    rules = [
        {'key': 'holdoutGain', 'ok': gain is not None and gain >= gate['minGainPp'],
         'text': f'검증 날짜(학습에 안 씀) 지시 맞음 비율 평균이 +{gate["minGainPp"]:g}%p 이상', 'value': '검증 날짜 지시 없음' if gain is None else f'{hb["macro"]:.1f} → {hc["macro"]:.1f}%, {gain:+.1f}%p'},
        {'key': 'holdoutNoDirDrop', 'ok': bool(drops) and all(x <= gate['maxDirDropPp'] + 1e-9 for x in drops.values()),
         'text': f'전진 · 후진 어느 쪽도 {gate["maxDirDropPp"]:g}%p 넘게 떨어지지 않음', 'value': ', '.join(f'{"전진" if k == "Forward" else "후진"} {-x:+.1f}%p' for k, x in drops.items()) or '–'},
        {'key': 'holdoutOpposite', 'ok': opp is not None and opp <= gate['maxOppositeIncreasePp'] + 1e-9,
         'text': '검증 날짜에서 반대 방향으로 판정한 비율이 늘지 않음', 'value': '–' if opp is None else f'{hb["oppositeAll"]:.1f} → {hc["oppositeAll"]:.1f}%, {opp:+.1f}%p'},
        {'key': 'legacy', 'ok': lc >= lb - gate['legacyMaxDropPp'] - 1e-9, 'text': f'기존 9명 창 정답률이 {gate["legacyMaxDropPp"]:g}%p 넘게 떨어지지 않음',
         'value': f'{lb:.1f} → {lc:.1f}%'},
        {'key': 'race', 'ok': rc['backPerMin'] - rb['backPerMin'] <= gate['raceBackwardTolerancePerMin'] + 1e-9 and rc['rowFlips'] <= rb['rowFlips'] and fwd_drop <= gate['rowForwardDropPct'] + 1e-9,
         'text': f'경기 중(지시 구간 밖) 후진 시간 · 뒤집힘이 늘지 않고 전진 시간이 {gate["rowForwardDropPct"]:g}% 넘게 줄지 않음',
         'value': f'후진 {rb["backPerMin"]:.2f} → {rc["backPerMin"]:.2f}초/분, 뒤집힘 {rb["rowFlips"]} → {rc["rowFlips"]}, 전진 {-fwd_drop:+.1f}%'},
    ]
    return {'pass': all(x['ok'] for x in rules), 'rules': rules, 'holdout': {'dates': hold, 'base': hb, 'cand': hc, 'gainPp': gain},
            'search': {'dates': search, 'base': sb, 'cand': sc}, 'race': {'base': rb, 'cand': rc, 'forwardDropPct': fwd_drop}, 'legacy': legacy}


def cmd_rowing(cfg: dict, run: Path, base: dict | None = None, windows_path: Path | None = None, replay_json: Path | None = None) -> dict | None:
    """노 젓기 모델 재학습 → Unity 벤치(학습에 안 쓴 날짜의 지시를 게임 판정 그대로 채점) → 채택 규칙 → 승인 대기."""
    rdir = run / 'rowing'
    rdir.mkdir(parents=True, exist_ok=True)
    base = base or read_json(run / 'base' / 'replay.json')
    windows_path = windows_path or run / 'base' / 'rowing-windows.json'
    base_e = next(c for c in base['candidates'] if c['isBase'])
    o, gate = cfg['rowing'], cfg['rowingGate']
    counts = instruction_counts(base_e)
    total = sum(counts.values())
    if total == 0 or not Path(windows_path).exists():
        say('  튜토리얼 노 젓기 지시(RREQ 줄)가 있는 로그가 아직 없어 노 젓기 재학습은 건너뛰어요.')
        write_json(rdir / 'plan.json', {'status': 'no-tutorial', 'instructions': 0})
        return None
    search, hold = split_dates(base['dates'], counts, o['holdoutMinInstructions'])
    n_search, n_hold = sum(counts.get(d, 0) for d in search), sum(counts.get(d, 0) for d in hold)
    per_dir = {d: sum(instruction_counts(base_e, (d,)).get(x, 0) for x in search) for d in ('Forward', 'Backward')}
    plan = {'status': 'insufficient', 'search': search, 'holdout': hold, 'instructions': {'total': total, 'search': n_search, 'holdout': n_hold, 'searchPerDir': per_dir}}
    if not hold or n_search < o['minSearchInstructions'] or min(per_dir.values()) < o['minPerDir']:
        say(f'  튜토리얼 지시 {total}개(학습 날짜 {n_search}개 · 전진 {per_dir["Forward"]} · 후진 {per_dir["Backward"]}, 검증 날짜 {n_hold}개) — 아직 모자라 재학습은 건너뛰어요'
            f'(학습 {o["minSearchInstructions"]}개 · 방향마다 {o["minPerDir"]}개 · 검증 {o["holdoutMinInstructions"]}개 필요).')
        write_json(rdir / 'plan.json', plan)
        return None
    legacy_path = ensure_legacy(cfg)
    if legacy_path is None:
        return None
    rf = forest_module()
    legacy = read_json(legacy_path)
    used, wstats = select_windows(read_json(windows_path)['windows'], search, o)
    current_path = project_dir(cfg) / MODEL_ASSET
    current_text = current_path.read_text(encoding='utf-8')
    current = json.loads(current_text)
    cols = current['model']['cols']
    fp = hashlib.sha256((file_sha(legacy_path) + file_sha(current_path) + json.dumps([[w['game'], w['slot'], w['t'], w['dir']] for w in used])).encode()).hexdigest()[:8]
    cid = f'rowing-model:{fp}'  # 서버 후보 키 규칙([A-Za-z0-9_.=+:-])
    approvals = approvals_view(cfg)
    old = next((c for c in approvals['candidates'] if c['id'] == cid), None)
    if old and old['status'] != 'pending':
        say(f'  같은 데이터로 만든 모델 {cid}는 이미 {STATUS_KO.get(old["status"], old["status"])} — 다시 제안하지 않아요.')
        write_json(rdir / 'plan.json', {**plan, 'status': 'already-' + old['status'], 'id': cid})
        return None
    t0 = time.time()
    xs = [s['x'] for s in legacy['samples']] + [w['x'] for w in used]
    ys = [s['y'] for s in legacy['samples']] + [w['dir'] for w in used]
    model = rf.round_like_train_model(rf.train_forest(xs, ys, cols=cols))
    train_sec = time.time() - t0
    out = {}
    for k, v in current.items():
        if k == 'model':
            out['tutorial'] = {'dates': search, 'games': wstats['games'], 'windows': {'fwd': wstats['fwd'], 'back': wstats['back']}, 'run': run.name,
                               'by': 'ai/motion-improve(기존 9명 견본 + 튜토리얼 지시 창, rowing_forest.py = learn.mjs trainForest)'}
        out[k] = v
    out['createdAt'] = datetime.now().astimezone().isoformat(timespec='seconds')
    out['windows'] = {c: ys.count(c) for c in ('fwd', 'back', 'none')}
    out['model'] = model
    model_file = rdir / 'rowing-model.json'
    model_file.write_text(rf.js_dumps(out), encoding='utf-8')
    say(f'  재학습: 기존 견본 {len(legacy["samples"])}개 + 튜토리얼 창 {wstats["used"]}개(전진 {wstats["fwd"]} · 후진 {wstats["back"]}, 경기 {wstats["games"]}판), {train_sec:.0f}초')
    lacc = {'base': legacy_accuracy(rf, current['model'], legacy['samples']), 'cand': legacy_accuracy(rf, model, legacy['samples'])}
    cands = rdir / 'candidates.txt'
    cands.write_text(f'# 노 젓기 모델 후보 {run.name}\n{cid}: model={model_file}\n', encoding='utf-8')
    if replay_json:
        data = read_json(replay_json)
        write_json(rdir / 'replay.json', data)
    else:
        data = run_bench(cfg, cands, rdir)
    base2 = next(c for c in data['candidates'] if c['isBase'])
    cand = next(c for c in data['candidates'] if c['name'] == cid)
    r = judge_rowing(base2, cand, search, hold, data['dates'], lacc, gate)
    r.update(id=cid, kind='rowingModel', target='Rowing', modelFile=str(model_file.relative_to(work_dir())).replace('\\', '/'),
             currentSha=hashlib.sha256(current_path.read_bytes()).hexdigest(), judgeVersion=data['judgeVersion'], windows=wstats, trainSec=train_sec,
             instructions=plan['instructions'], fake=any(g.get('version') == 'fake' for g in data['games']))
    write_json(rdir / 'result.json', {'run': run.name, 'gate': gate, 'results': [r]})
    write_json(rdir / 'plan.json', {**plan, 'status': 'tested', 'id': cid})
    lines = [f'# 노 젓기 모델 재학습 — {run.name}', '',
             f'- 후보 `{cid}`: 기존 9명 견본 {len(legacy["samples"])}개 + 튜토리얼 지시 창 {wstats["used"]}개(전진 {wstats["fwd"]} · 후진 {wstats["back"]}, {wstats["games"]}판)',
             f'- 지시 창 고르기: 학습 날짜 창 {wstats["searchWindows"]}개 중 움직임 거의 없음 {wstats["lowMotion"]} · 지금 모델이 반대로 확신 {wstats["oppositeDropped"]} 빼고, 경기 · 방향마다 솎음 {wstats["thinned"]}',
             f'- 학습 날짜 {", ".join(search)} / 검증 날짜(학습에 안 씀) {", ".join(hold)} · 판정기 `{data["judgeVersion"]}`',
             '- 지시 맞음 = 지시 1초 뒤부터 끝까지 게임 판정기(직전 확률과 섞기 · 후진 0.9 세 번 연속 등 그대로)가 지시한 방향이었던 시간 비율(카메라가 못 본 시간 뺌)']
    if r['fake']:
        lines.append('- **시험용 가짜 로그(clientVersion fake)로 돈 결과예요. 성능 숫자로 쓰면 안 돼요.**')
    lines += ['', rowing_table(r), '', rules_list(r), '', f'결과: **{"통과 — 승인 대기" if r["pass"] else "탈락"}**']
    (rdir / 'report.md').write_text('\n'.join(lines) + '\n', encoding='utf-8')
    if r['pass']:
        register_results(cfg, [{
            'id': cid, 'kind': 'rowingModel', 'target': 'Rowing', 'targetLabel': '노 젓기', 'changes': {'rowingModel': r['modelFile']},
            'current': {'rowingModelSha': r['currentSha']}, 'run': rel_run(run), 'judgeVersion': data['judgeVersion'],
            'summary': {'holdoutGainPp': r['holdout']['gainPp'], 'searchGainPp': None, 'legacy': lacc, 'windows': wstats, 'instructions': plan['instructions']},
            'rules': rule_items(r), 'table': rowing_rows(r), 'failures': []}])
    say(f'  노 젓기 후보 {cid}: {"통과 → 승인 대기" if r["pass"] else "탈락(" + ", ".join(x["key"] for x in r["rules"] if not x["ok"]) + ")"} · 표: {rdir / "report.md"}')
    return r


def rowing_mr_texts(c: dict, branch: str, key: str, r: dict | None) -> tuple[str, str, str]:
    w = (r or {}).get('windows', {})
    subject = f'노 젓기 모델 자동 재학습(튜토리얼 지시 창 {w.get("used", "?")}개 추가)'
    commit = f'feat(motion): {subject} ({key})' if key else f'feat(motion): {subject}'
    title = f'[{key}] feat: {subject}' if key else f'feat: {subject}'
    table = rowing_table(r) if r else '(실행 결과를 못 찾았어요)'
    rules = rules_list(r) if r else ''
    body = f"""## 관련 Jira 이슈
- 대표 Story: {key or '(config.json gitlab.jiraKey를 채워 주세요)'}

## 병합 정보
- 소스 브랜치: {branch}
- 대상 브랜치: develop

## 작업 내용
- 변경한 내용:
  - `{MODEL_PATH}` 교체: 기존 9명 견본 + 튜토리얼 노 젓기 지시 창 {w.get('used', '?')}개(전진 {w.get('fwd', '?')} · 후진 {w.get('back', '?')}, {w.get('games', '?')}판)로 같은 랜덤포레스트를 다시 학습했어요(나무 40그루 · 특징 20개 · 설정 그대로).
  - 모션 인식 자동 개선 파이프라인이 제안하고 {c.get('decidedBy') or '담당자'}가 승인({(c.get('decidedAt') or '')[:10]})했어요. 판정 코드는 그대로예요.
- 변경한 이유:
  - 튜토리얼에서 게임이 "앞으로 · 뒤로 저어 보세요"라고 지시한 구간을 정답으로, 실제 카메라 · 실제 사람 데이터를 학습에 더했어요.

## 테스트
- 확인한 방법과 결과:
  - 카메라 로그 재생 벤치(`CameraReplayBench`, 판정기 `{(r or {}).get('judgeVersion', '?')}`)로 학습에 안 쓴 날짜의 지시 구간을 지금 모델 / 새 모델로 게임 판정 그대로 다시 채점했어요.

{indent(table)}

  - 채택 규칙:
{indent(rules)}
- 미확인 항목:
  - 실제 카메라 경기는 아직이에요. 배포 뒤 카메라 로그(경기 중 후진 · 뒤집힘)로 다시 확인해 주세요.

## 스크린샷 및 참고 사항
- 화면 변경 시 스크린샷: 화면 변경 없음
- 리뷰어가 확인해야 할 사항:
  - `unity/tests/MotionSignal`(노 젓기 판정 검사) 결과

## 배포 및 추가 반영
- Feature 작업이므로 해당 없음
"""
    return commit, title, body


# ---------------------------------------------------------------- 명령

def cmd_propose(cfg: dict, run: Path | None = None, base_json: Path | None = None) -> Path:
    run = run or new_run_dir()
    if base_json:
        base = read_json(base_json)
        say(f'  기준 결과는 받은 파일을 써요: {base_json}')
    else:
        empty = run / 'base-candidates.txt'
        empty.write_text('# 기준만(후보 없음)\n', encoding='utf-8')
        base = run_bench(cfg, empty, run / 'base')
    approvals = approvals_view(cfg)
    cands, notes, splits = propose_candidates(base, approvals, cfg['propose'], cfg['holdout']['minMisses'])
    write_candidates(run / 'candidates.txt', cands, f'자동 후보 {run.name}')
    plan = {'run': run.name, 'createdAt': datetime.now().astimezone().isoformat(timespec='seconds'), 'dates': base['dates'], 'splits': splits,
            'judgeVersion': base['judgeVersion'], 'baseGames': len(base['games']), 'candidates': cands, 'notes': notes,
            'baseTiming': base.get('timing'), 'baseWallSec': base.get('_wallSec')}
    write_json(run / 'plan.json', plan)
    for tgt, sp in splits.items():
        say(f'  {target_label(tgt)}: 탐색 날짜 {sp["search"]} / 검증 날짜 {sp["holdout"] or "없음"}')
    say(f'  후보 {len(cands)}개: {run / "candidates.txt"}')
    for n in notes:
        say('   · ' + n)
    return run


def cmd_bench(cfg: dict, run: Path, replay_json: Path | None = None) -> dict:
    if replay_json:
        data = read_json(replay_json)
        write_json(run / 'replay.json', data)
        return data
    return run_bench(cfg, run / 'candidates.txt', run)


def cmd_judge(cfg: dict, run: Path) -> list[dict]:
    plan = read_json(run / 'plan.json')
    data = read_json(run / 'replay.json')
    if (run / 'wall.json').exists():
        data['_wallSec'] = read_json(run / 'wall.json')['wallSec']
    if data['judgeVersion'] != plan['judgeVersion']:
        say(f'  주의: 후보를 만든 기준 벤치(판정기 {plan["judgeVersion"]})와 후보 벤치(판정기 {data["judgeVersion"]})의 판정 코드가 달라요.')
    base = next(c for c in data['candidates'] if c['isBase'])
    base_replay = read_json(run / 'base' / 'replay.json') if (run / 'base' / 'replay.json').exists() else data
    metas = {c['id']: c for c in plan['candidates']}
    results = []
    for cand in data['candidates']:
        if cand['isBase'] or cand['name'] not in metas:
            continue
        meta = metas[cand['name']]
        r = judge_candidate(base, cand, meta, meta['search'], meta['holdout'], cfg['gate'])
        r['judgeVersion'] = data['judgeVersion']
        r['failures'] = target_failures(base_replay, meta)
        results.append(r)
    write_json(run / 'result.json', {'run': run.name, 'judgeVersion': data['judgeVersion'], 'gate': cfg['gate'], 'splits': plan['splits'],
                                     'timing': data.get('timing'), 'results': results})
    (run / 'report.md').write_text(report_md(run, plan, data, results, plan.get('notes', [])), encoding='utf-8')
    added = register_results(cfg, [threshold_payload(r, run) for r in results if r['pass']])
    passed = sum(r['pass'] for r in results)
    say(f'  채택 규칙 통과 {passed}/{len(results)} → 승인 대기 {added or "없음"} · 표: {run / "report.md"}')
    return results


def cmd_list(cfg: dict) -> None:
    try:
        srv = server_from(cfg)
        a = load_approvals() if srv is None else server_view(srv.all())
    except ServerError as e:
        raise SystemExit(str(e))
    if not a['candidates']:
        say('승인 기록이 비어 있어요: ' + (srv.url if srv else str(approvals_path())))
        return
    for c in a['candidates']:
        s = c.get('summary', {})
        pp = lambda v: '–' if v is None else f'{v:+.1f}%p'
        extra = c.get('reason') or (c.get('mr') or {}).get('url') or ''
        say(f'{STATUS_KO.get(c["status"], c["status"]):6} {c["id"]:22} {c["targetLabel"]:10} 탐색 {pp(s.get("searchGainPp"))} · 검증 {pp(s.get("holdoutGainPp"))}'
            + f' · 실행 {c.get("run")} {extra}')


def fetch_logs(cfg: dict) -> None:
    env_name = cfg['fetch']['sshKeyEnv']
    if not os.environ.get(env_name):
        say(f'  환경 변수 {env_name}가 없어 새 로그 받기는 건너뛰어요(받아 둔 로그로 진행).')
        return
    since = cfg['fetch'].get('since') or (date.today() - timedelta(days=int(cfg.get('days') or 14))).isoformat()
    args = [sys.executable, '-I', '-X', 'utf8', str(ROOT / 'ai' / 'reports' / 'camera-recognition-report.py'), '--since', since]
    done = subprocess.run(args, cwd=ROOT, capture_output=True, text=True, encoding='utf-8', errors='replace')  # 키는 스크립트가 같은 환경 변수에서 읽는다(명령줄에 경로를 남기지 않음)
    for line in (done.stdout or '').splitlines()[-3:]:
        say('  ' + line)
    if done.returncode != 0:
        say(f'  새 로그 받기 실패(종료 코드 {done.returncode}) — 받아 둔 로그로 진행해요. {(done.stderr or "").strip()[-300:]}')


def cmd_nightly(cfg: dict, create_mr: bool) -> Path:
    global LOG_FILE
    work_dir().mkdir(parents=True, exist_ok=True)
    LOG_FILE = work_dir() / 'nightly.log'
    say(f'==== 밤 작업 시작 {datetime.now():%Y-%m-%d %H:%M:%S}')
    steps = []

    def step(name, fn):
        say(f'[{datetime.now():%H:%M:%S}] {name}')
        t0 = time.time()
        res = fn()
        steps.append({'step': name, 'sec': round(time.time() - t0, 1)})
        return res

    can_create = bool(os.environ.get(cfg['gitlab']['tokenEnv'])) and bool(cfg['gitlab'].get('jiraKey'))
    if create_mr and not can_create:
        say(f'  MR 토큰(환경 변수 {cfg["gitlab"]["tokenEnv"]})이나 config.json gitlab.jiraKey가 없어 MR은 미리 보기만 만들어요.')
    step('1. 승인된 후보 MR 만들기', lambda: make_mrs(cfg, create=create_mr and can_create))
    step('2. 새 로그 받기 · 인식률 리포트', lambda: fetch_logs(cfg))
    run = step('3. 기준 벤치 · 후보 만들기', lambda: cmd_propose(cfg))
    step('4. 후보 벤치', lambda: cmd_bench(cfg, run))
    step('5. 채택 규칙 · 승인 대기 등록', lambda: cmd_judge(cfg, run))
    step('6. 노 젓기 모델 재학습(튜토리얼 정답이 충분할 때만)', lambda: cmd_rowing(cfg, run))
    write_json(run / 'timing.json', {'steps': steps, 'totalSec': round(sum(s['sec'] for s in steps), 1)})
    say(f'밤 작업 끝: {sum(s["sec"] for s in steps):.0f}초 · {run}')
    return run


def main(argv=None) -> None:
    if hasattr(sys.stdout, 'reconfigure'):
        sys.stdout.reconfigure(encoding='utf-8')
    ap = argparse.ArgumentParser(description='모션 인식 자동 개선 파이프라인(1차)')
    ap.add_argument('--config', type=Path, help='설정 파일(기본 Logs/motion-improve/config.json)')
    sub = ap.add_subparsers(dest='cmd', required=True)
    p = sub.add_parser('propose', help='기준 벤치 → 근접 점수로 후보 → candidates.txt')
    p.add_argument('--base-json', type=Path, help='Unity를 돌리지 않고 이 replay.json(후보 없이 돌린 것)을 기준으로 씀')
    p = sub.add_parser('bench', help='후보 벤치(Unity 배치)')
    p.add_argument('--run', type=Path)
    p.add_argument('--replay-json', type=Path, help='Unity를 돌리지 않고 이 replay.json(같은 candidates.txt로 돌린 것)을 씀')
    p = sub.add_parser('judge', help='채택 규칙 → result.json · report.md · 승인 대기 등록')
    p.add_argument('--run', type=Path)
    sub.add_parser('list', help='승인 파일 보기')
    p = sub.add_parser('approve')
    p.add_argument('id')
    p.add_argument('--by', default='')
    p = sub.add_parser('reject')
    p.add_argument('id')
    p.add_argument('--reason', required=True)
    p.add_argument('--by', default='')
    p = sub.add_parser('mr', help='승인된 후보 → 브랜치 + MR(--create 없으면 미리 보기 파일만)')
    p.add_argument('--create', action='store_true')
    p = sub.add_parser('rowing', help='노 젓기 모델 재학습(튜토리얼 지시 로그가 충분할 때만)')
    p.add_argument('--run', type=Path, help='기준 벤치(base/replay.json · base/rowing-windows.json)가 있는 실행 폴더(기본 가장 최근)')
    p.add_argument('--base-json', type=Path, help='Unity를 돌리지 않고 이 기준 replay.json을 씀(같은 폴더의 rowing-windows.json도)')
    p.add_argument('--replay-json', type=Path, help='후보 벤치도 Unity 대신 이 replay.json(같은 candidates.txt로 돌린 것)을 씀')
    p = sub.add_parser('nightly', help='밤 작업 전체')
    p.add_argument('--create-mr', action='store_true', help='승인된 후보 MR을 실제로 만듦(토큰 · Jira 키가 있을 때만)')
    a = ap.parse_args(argv)
    cfg = load_config(a.config)
    with keep_awake():
        run_command(a, cfg)


def run_command(a, cfg: dict) -> None:
    if a.cmd == 'nightly':
        try:
            cmd_nightly(cfg, a.create_mr)
        except SystemExit as e:
            say(f'밤 작업 멈춤: {e}')
            raise
        return
    if a.cmd == 'propose':
        cmd_propose(cfg, base_json=a.base_json)
    elif a.cmd == 'bench':
        cmd_bench(cfg, a.run or latest_run_dir(), a.replay_json)
    elif a.cmd == 'judge':
        cmd_judge(cfg, a.run or latest_run_dir())
    elif a.cmd == 'list':
        cmd_list(cfg)
    elif a.cmd in ('approve', 'reject') and (cfg.get('server') or {}).get('url'):
        raise SystemExit('서버 모드예요: 승인 · 거절은 웹 대시보드(/dev-dashboard?tab=motion-candidates)에서 개발자 계정으로 해요.')
    elif a.cmd == 'approve':
        c = decide(a.id, 'approved', by=a.by)
        say(f'승인: {c["id"]} — 다음 밤 작업(또는 mr --create)이 MR을 만들어요.')
    elif a.cmd == 'reject':
        c = decide(a.id, 'rejected', reason=a.reason, by=a.by)
        say(f'거절: {c["id"]} — 이 값과 같거나 더 많이 바꾼 값은 다시 제안하지 않아요.')
    elif a.cmd == 'mr':
        make_mrs(cfg, create=a.create)
    elif a.cmd == 'rowing':
        if a.base_json:
            run = new_run_dir()
            cmd_rowing(cfg, run, base=read_json(a.base_json), windows_path=a.base_json.with_name('rowing-windows.json'), replay_json=a.replay_json)
        else:
            cmd_rowing(cfg, a.run or latest_run_dir(), replay_json=a.replay_json)


if __name__ == '__main__':
    main()
