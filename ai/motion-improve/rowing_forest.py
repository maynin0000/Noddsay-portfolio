"""노 젓기 랜덤포레스트 — 실험실 learn.mjs trainForest · predict와 train-model.mjs 반올림을 그대로 옮긴 것(표준 라이브러리만).

같은 견본 · 같은 순서 · 같은 씨앗이면 JS와 같은 나무가 나온다(rng32 · 분위수 구간 · 지니 · 동점 처리까지 같게).
확인: 지금 게임 모델(Assets/_Project/Models/Motion/rowing-model.json)을 같은 견본으로 다시 학습해 model 칸이 글자까지 같은지
(test_motion_improve.py, 견본 파일이 있을 때).
"""
from __future__ import annotations

import bisect
import json
import math
import re

M32 = 0xFFFFFFFF
DIR_CLASSES = ['fwd', 'back', 'none']


def rng32(seed: int):
    """learn.mjs rng32(mulberry32 꼴)와 같은 수열."""
    a = seed & M32

    def rand() -> float:
        nonlocal a
        a = (a + 0x6D2B79F5) & M32
        t = a
        t = ((t ^ (t >> 15)) * (t | 1)) & M32
        t = (t ^ ((t + (((t ^ (t >> 7)) * (t | 61)) & M32)) & M32)) & M32
        return ((t ^ (t >> 14)) & M32) / 4294967296
    return rand


def js_round(x: float) -> int:
    """Math.round(양수 · 음수 모두): 가장 가까운 정수, .5는 위로."""
    r = math.floor(x)
    return r + 1 if x - r >= 0.5 else r


def gini(c, t) -> float:
    g = 1.0
    for v in c:
        g -= (v / t) ** 2
    return g


def train_forest(xs: list[list[float]], ys: list[str], trees: int = 40, max_depth: int = 8, min_leaf: int = 5, bins: int = 32, seed: int = 1,
                 order=DIR_CLASSES, cols: list[int] | None = None) -> dict:
    if cols is not None:
        xs = [[x[j] for j in cols] for x in xs]
    seen = list(dict.fromkeys(ys))
    classes = [c for c in order if c in seen] + [c for c in seen if c not in order]
    if len(classes) < 2:
        raise ValueError('동작이 두 가지 이상 필요해요')
    n, d, K = len(xs), len(xs[0]), len(classes)
    cidx = {c: i for i, c in enumerate(classes)}
    Y = [cidx[y] for y in ys]
    edges, B = [], []
    for j in range(d):
        v = sorted(x[j] for x in xs)
        e: list[float] = []
        for q in range(1, bins):
            c = v[min(n - 1, math.floor(q * n / bins))]
            if not e or c > e[-1]:
                e.append(c)
        edges.append(e)
        B.append([bisect.bisect_left(e, x[j]) for x in xs])
    rand = rng32(seed)
    mtry = max(1, js_round(math.sqrt(d)))
    out = []
    for _ in range(trees):
        f, th, lt, rt, p = [], [], [], [], []

        def leaf(cnt, tot):
            f.append(-1); th.append(0); lt.append(-1); rt.append(-1); p.append([v / tot for v in cnt])
            return len(f) - 1

        def grow(idx, depth):
            cnt = [0] * K
            for i in idx:
                cnt[Y[i]] += 1
            m = len(idx)
            if depth >= max_depth or m < 2 * min_leaf or any(v == m for v in cnt):
                return leaf(cnt, m)
            feats = []
            while len(feats) < mtry:
                j = math.floor(rand() * d)
                if j not in feats:
                    feats.append(j)
            best = None
            for j in feats:
                E = len(edges[j])
                h = [[0] * K for _ in range(E + 1)]
                Bj = B[j]
                for i in idx:
                    h[Bj[i]][Y[i]] += 1
                left = [0] * K
                nl = 0
                for b in range(E):
                    hb = h[b]
                    for c in range(K):
                        left[c] += hb[c]
                        nl += hb[c]
                    nr = m - nl
                    if nl < min_leaf or nr < min_leaf:
                        continue
                    imp = (nl * gini(left, nl) + nr * gini([cnt[c] - left[c] for c in range(K)], nr)) / m
                    if best is None or imp < best[0]:
                        best = (imp, j, b)
            if best is None or best[0] >= gini(cnt, m) - 1e-12:
                return leaf(cnt, m)
            me = len(f)
            f.append(best[1]); th.append(edges[best[1]][best[2]]); lt.append(-1); rt.append(-1); p.append(None)
            Bj = B[best[1]]
            L = [i for i in idx if Bj[i] <= best[2]]
            R = [i for i in idx if Bj[i] > best[2]]
            lt[me] = grow(L, depth + 1)
            rt[me] = grow(R, depth + 1)
            return me

        idx = [math.floor(rand() * n) for _ in range(n)]
        grow(idx, 0)
        out.append({'f': f, 'th': th, 'l': lt, 'r': rt, 'p': p})
    return {'kind': 'forest', 'classes': classes, 'cols': cols, 'trees': out}


def round_like_train_model(model: dict) -> dict:
    """train-model.mjs: 갈림 기준은 유효숫자 6자리(toPrecision(6)), 잎 확률은 소수 4자리(Math.round)."""
    for t in model['trees']:
        t['th'] = [0 if v == 0 else float(f'{v:.6g}') for v in t['th']]
        t['p'] = [None if a is None else [js_round(v * 1e4) / 1e4 for v in a] for a in t['p']]
    return model


def probs(model: dict, x: list[float]) -> list[float]:
    """learn.mjs predict(forest) · Unity RowingModel.Probs와 같음. 클래스 순서는 model['classes']."""
    if model.get('cols'):
        x = [x[j] for j in model['cols']]
    acc = [0.0] * len(model['classes'])
    for t in model['trees']:
        i = 0
        while t['f'][i] >= 0:
            i = t['l'][i] if x[t['f'][i]] <= t['th'][i] else t['r'][i]
        for c, v in enumerate(t['p'][i]):
            acc[c] += v
    return [v / len(model['trees']) for v in acc]


# ---- JS JSON.stringify와 같은 숫자 모양(파일을 바꿔도 diff가 숫자 바뀐 곳만 나오게) ----

_NUM = re.compile(r'^(\d+)(?:\.(\d+))?(?:e([+-]\d+))?$')


def js_num(v) -> str:
    if isinstance(v, bool):
        return 'true' if v else 'false'
    if isinstance(v, int):
        return str(v)
    if v != v or v in (math.inf, -math.inf):
        return 'null'
    if v == 0:
        return '0'
    sign = '-' if v < 0 else ''
    m = _NUM.match(repr(abs(v)))
    ip, fp, ex = m.group(1), m.group(2) or '', int(m.group(3) or 0)
    alld = ip + fp
    lead = len(alld) - len(alld.lstrip('0'))
    digits = alld.lstrip('0').rstrip('0') or '0'
    n = len(ip) + ex - lead  # 값 = 0.digits × 10^n
    k = len(digits)
    if k <= n <= 21:
        s = digits + '0' * (n - k)
    elif 0 < n <= 21:
        s = digits[:n] + '.' + digits[n:]
    elif -6 < n <= 0:
        s = '0.' + '0' * (-n) + digits
    else:
        e = n - 1
        s = digits[0] + ('.' + digits[1:] if k > 1 else '') + 'e' + ('+' if e > 0 else '-') + str(abs(e))
    return sign + s


def js_dumps(v) -> str:
    if v is None:
        return 'null'
    if isinstance(v, (bool, int, float)):
        return js_num(v)
    if isinstance(v, str):
        return json.dumps(v, ensure_ascii=False)
    if isinstance(v, dict):
        return '{' + ','.join(json.dumps(k, ensure_ascii=False) + ':' + js_dumps(x) for k, x in v.items()) + '}'
    return '[' + ','.join(js_dumps(x) for x in v) + ']'
