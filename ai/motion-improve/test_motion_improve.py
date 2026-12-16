"""motion_improve.py 검사(표준 라이브러리 unittest). Unity 없이 합성 replay.json으로 후보 만들기 · 채택 규칙 · 승인 파일 · MoveRules 고치기를 본다.

  python -I -X utf8 ai/motion-improve/test_motion_improve.py
"""
import importlib.util
import json
import os
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('motion_improve', HERE / 'motion_improve.py')
mi = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mi)

OPT = {'minNear': 3, 'maxRelax': 0.3, 'steps': [1 / 3, 2 / 3, 1.0], 'condsPerMotion': 2, 'maxCandidates': 12, 'excludeConds': ['BowHip']}
GATE = {'minGainPp': 5.0, 'minTargetRequests': 10, 'holdoutMinGainPp': 0.0, 'offTolerancePerMin': 0.0, 'rowForwardDropPct': 1.0}


class ProjectLayoutTests(unittest.TestCase):
    def test_default_checkout_and_explicit_project_find_the_same_model(self):
        for path in ('', str(mi.ROOT), str(mi.ROOT / 'unity')):
            with self.subTest(project=path):
                project = mi.project_dir({'project': path})
                self.assertEqual(project / mi.MODEL_ASSET, mi.ROOT / mi.MODEL_PATH)
                self.assertTrue((project / 'ProjectSettings' / 'ProjectVersion.txt').is_file())

    def test_standalone_project_path_is_preserved(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(mi.project_dir({'project': folder}), Path(folder).resolve())


def motion(codes, hit, n, solo=True):
    return {'id': codes + (':solo' if solo else ':team'), 'codes': codes, 'solo': solo, 'label': codes, 'hit': hit, 'n': n}


def block(date, motions, off=1.0, croc_off=0.5, fwd=100.0, flips=0, minutes=10.0):
    return {'date': date, 'games': 1, 'minutes': minutes, 'motions': motions, 'offSec': {'Croc': croc_off, 'Bow': off - croc_off},
            'offSecTotal': off, 'forwardSec': fwd, 'backwardSec': 0.0, 'rowFlips': flips}


def entry(name, by_date, is_base=False, gained=0, lost=0):
    return {'name': name, 'isBase': is_base, 'diff': '' if is_base else name, 'changes': {}, 'gained': gained, 'lost': lost, 'byDate': by_date}


def near(date, cond, value, threshold, above, codes='CrocClap'):
    slack = value - threshold if above else threshold - value
    return {'game': 'g', 'date': date, 'request': 1, 'motion': codes + ':solo', 'codes': codes, 'slot': 1, 'share': 0.1,
            'cond': cond, 'value': value, 'threshold': threshold, 'above': above, 'slack': slack}


def base_replay():
    days = ['2026-11-11', '2026-11-12', '2026-11-13']
    by = [block(days[0], [motion('CrocClap', 20, 40), motion('Bow', 30, 30)]),
          block(days[1], [motion('CrocClap', 10, 15), motion('Bow', 20, 20)]),
          block(days[2], [motion('CrocClap', 9, 9), motion('Bow', 10, 10)])]
    nm = [near(days[0], 'CrocDx', v, 0.5, False) for v in (0.52, 0.55, 0.58, 0.61, 0.9)]
    nm += [near(days[1], 'CrocDx', 0.53, 0.5, False)]                         # 검증 날짜: 후보 만들 때 안 씀
    nm += [near(days[0], 'BowHip', -0.3, -0.25, True, codes='Bow')] * 4        # 빼는 조건
    nm += [near(days[0], 'CrocDx', 0.3, 0.5, False)]                          # 여유가 +(통과한 조건) → 무시
    return {'dates': days, 'thresholds': {'CrocDx': 0.5, 'BowHip': -0.25, 'PeekAbove': 0.3, 'BowTorso': 1.0},
            'candidates': [entry('지금 기준', by, is_base=True)], 'nearMisses': nm, 'judgeVersion': 'test'}


class SplitTests(unittest.TestCase):
    def test_holdout_walks_back_until_enough_misses(self):
        days = ['a', 'b', 'c']
        self.assertEqual(mi.split_dates(days, {'a': 20, 'b': 5, 'c': 0}, 3), (['a'], ['b', 'c']))
        self.assertEqual(mi.split_dates(days, {'a': 20, 'b': 0, 'c': 4}, 3), (['a', 'b'], ['c']))

    def test_no_holdout_when_misses_only_in_first_date(self):
        self.assertEqual(mi.split_dates(['a', 'b'], {'a': 9, 'b': 0}, 3), (['a', 'b'], []))
        self.assertEqual(mi.split_dates(['a'], {'a': 9}, 3), (['a'], []))


class NeededValueTests(unittest.TestCase):
    def test_below_threshold_rounds_up_past_value(self):
        self.assertEqual(mi.needed_value(near('d', 'CrocDx', 0.581, 0.5, False), 0.5), 0.59)
        self.assertEqual(mi.needed_value(near('d', 'CrocDx', 0.6, 0.5, False), 0.5), 0.61)  # 같으면 통과 못 하니 한 칸 더

    def test_above_threshold_rounds_down_past_value(self):
        self.assertEqual(mi.needed_value(near('d', 'BowNose', -0.334, -0.3, True), -0.3), -0.34)

    def test_negated_and_fixed_thresholds(self):
        # PeekAbove: 근접 점수 기준은 -필드 값, 값이 -0.25면 필드는 0.25보다 커야(→ 0.26)
        self.assertEqual(mi.needed_value(near('d', 'PeekAbove', -0.255, -0.3, True), 0.3), 0.26)
        self.assertIsNone(mi.needed_value(near('d', 'PeekSpread', -0.1, 0.0, True), 0.4))


class ProposeTests(unittest.TestCase):
    def test_candidates_from_search_dates_only_and_excluded_conds(self):
        cands, notes, splits = mi.propose_candidates(base_replay(), {'candidates': []}, OPT, 3)
        self.assertEqual(splits['CrocClap'], {'search': ['2026-11-11'], 'holdout': ['2026-11-12', '2026-11-13']})
        self.assertEqual([c['id'] for c in cands], ['CrocDx=0.53', 'CrocDx=0.59', 'CrocDx=0.62'])
        self.assertTrue(all(c['holdout'] == ['2026-11-12', '2026-11-13'] for c in cands))
        self.assertEqual([c['covers'] for c in cands], [1, 3, 4])
        self.assertTrue(any('BowHip' in n and 'excludeConds' in n for n in notes))
        self.assertFalse(any(c['cond'] == 'BowHip' for c in cands))

    def test_rejected_value_and_further_are_not_proposed_again(self):
        approvals = {'candidates': [{'id': 'CrocDx=0.59', 'status': 'rejected', 'reason': '박수 오인식', 'changes': {'CrocDx': 0.59}, 'current': {'CrocDx': 0.5}}]}
        cands, notes, _ = mi.propose_candidates(base_replay(), approvals, OPT, 3)
        self.assertEqual([c['id'] for c in cands], ['CrocDx=0.53'])
        self.assertEqual(sum('거절된 CrocDx=0.59' in n for n in notes), 2)

    def test_too_few_near_misses_in_range(self):
        cands, notes, _ = mi.propose_candidates(base_replay(), {'candidates': []}, dict(OPT, minNear=5), 3)
        self.assertEqual(cands, [])
        self.assertTrue(any('범위' in n and 'CrocDx' in n for n in notes))


class GateTests(unittest.TestCase):
    META = {'id': 'CrocDx=0.6', 'target': 'CrocClap', 'cond': 'CrocDx', 'from': 0.5, 'to': 0.6}

    def run_gate(self, croc, other_bow=30, off=1.0, croc_off=0.5, flips=0, hold_croc=(12, 15)):
        base = base_replay()['candidates'][0]
        cand = entry('CrocDx=0.6', [block('2026-11-11', [motion('CrocClap', *croc), motion('Bow', other_bow, 30)], off=off, croc_off=croc_off, flips=flips),
                                     block('2026-11-12', [motion('CrocClap', *hold_croc), motion('Bow', 20, 20)]),
                                     block('2026-11-13', [motion('CrocClap', 9, 9), motion('Bow', 10, 10)])], gained=5)
        return mi.judge_candidate(base, cand, self.META, ['2026-11-11'], ['2026-11-12', '2026-11-13'], GATE)

    def test_passes_when_every_rule_holds(self):
        r = self.run_gate((23, 40))
        self.assertTrue(r['pass'], mi.rules_list(r))
        self.assertAlmostEqual(r['search']['gainPp'], 7.5)

    def test_each_rule_can_fail(self):
        fails = lambda r: {x['key'] for x in r['rules'] if not x['ok']}
        self.assertEqual(fails(self.run_gate((21, 40))), {'searchGain'})                      # +2.5%p
        self.assertEqual(fails(self.run_gate((23, 40), other_bow=29)), {'othersNoDrop'})     # 숙이기 하나 놓침
        self.assertEqual(fails(self.run_gate((23, 40), off=1.5, croc_off=1.0)), {'offNoIncrease'})
        self.assertEqual(fails(self.run_gate((23, 40), hold_croc=(10, 15))), {'holdoutGain'})
        self.assertEqual(fails(self.run_gate((23, 40), flips=2)), {'rowing'})

    def test_table_has_before_after_rows(self):
        table = mi.before_after_table(self.run_gate((23, 40)))
        self.assertIn('악어박수 성공률 — 탐색 날짜(11-11) | 50.0% (20/40) | 57.5% (23/40) | +7.5%p', table)
        self.assertIn('악어박수만', table)


class MoveRulesEditTests(unittest.TestCase):
    TEXT = (mi.ROOT / mi.MOVE_RULES).read_bytes().decode('utf-8')

    def test_changes_only_the_named_constant(self):
        cur = float(__import__('re').search(r'\bCrocDx = (-?[\d.]+)', self.TEXT).group(1))
        out = mi.set_const(self.TEXT, 'CrocDx', cur, 0.61)
        self.assertIn('CrocDx = 0.61,', out)
        self.assertEqual(len(out.splitlines()), len(self.TEXT.splitlines()))
        self.assertEqual([l for l in out.splitlines() if 'CrocDx' in l and l not in self.TEXT.splitlines()], [l for l in out.splitlines() if 'CrocDx = 0.61' in l])
        self.assertIn('public double CrocGap = MoveRules.CrocGap, CrocDx = MoveRules.CrocDx', out)  # MoveThresholds 필드는 그대로

    def test_refuses_when_current_value_moved(self):
        with self.assertRaises(ValueError):
            mi.set_const(self.TEXT, 'CrocDx', 0.123, 0.6)

    def test_constant_in_shared_declaration(self):
        cur = float(__import__('re').search(r'\bShare = (-?[\d.]+)', self.TEXT).group(1))
        self.assertIn('Share = 0.25,', mi.set_const(self.TEXT, 'Share', cur, 0.25))


class ApprovalTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        os.environ['MOTION_IMPROVE_HOME'] = self.tmp.name

    def tearDown(self):
        os.environ.pop('MOTION_IMPROVE_HOME', None)
        self.tmp.cleanup()

    def result(self, ok=True):
        r = GateTests().run_gate((23, 40) if ok else (20, 40))
        return r

    def test_pending_approve_reject_flow(self):
        run = Path(self.tmp.name) / 'runs' / 'r1'
        run.mkdir(parents=True)
        a = mi.load_approvals()
        self.assertEqual(mi.register_pending(a, [self.result(True)], run), ['CrocDx=0.6'])
        mi.save_approvals(a)
        saved = json.loads((Path(self.tmp.name) / 'approvals.json').read_text(encoding='utf-8'))
        self.assertEqual(saved['candidates'][0]['status'], 'pending')
        self.assertEqual(saved['candidates'][0]['changes'], {'CrocDx': 0.6})
        with self.assertRaises(SystemExit):
            mi.decide('CrocDx=0.6', 'rejected', reason='  ')  # 사유 없이는 거절 못 함
        c = mi.decide('CrocDx=0.6', 'rejected', reason='노 젓다 박수로 켜짐', by='tester')
        self.assertEqual((c['status'], c['decidedBy']), ('rejected', 'tester'))
        # 거절된 건 다음 실행에서 다시 대기로 올라가지 않는다
        a = mi.load_approvals()
        self.assertEqual(mi.register_pending(a, [self.result(True)], run), [])

    def test_failed_candidates_are_not_registered(self):
        a = mi.load_approvals()
        self.assertEqual(mi.register_pending(a, [self.result(False)], Path(self.tmp.name)), [])

    def test_mr_text_follows_convention(self):
        c = {'id': 'CrocDx=0.6', 'target': 'CrocClap', 'targetLabel': '악어박수', 'changes': {'CrocDx': 0.6}, 'current': {'CrocDx': 0.5},
             'decidedBy': 'tester', 'decidedAt': '2026-11-15T09:00:00+09:00'}
        commit, title, body = mi.mr_texts(c, 'auto/motion-croc-20261115', 'S15P31A206-999', self.result(True))
        self.assertEqual(commit, 'fix(motion): 악어박수 인식 기준 자동 조정 CrocDx 0.5 → 0.6 (S15P31A206-999)')
        self.assertTrue(title.startswith('[S15P31A206-999] fix: '))
        for head in ('## 관련 Jira 이슈', '## 병합 정보', '## 작업 내용', '## 테스트', '## 스크린샷 및 참고 사항', '## 배포 및 추가 반영'):
            self.assertIn(head, body)
        self.assertNotIn('\n', commit)                                                   # 커밋 메시지는 한 줄(덧붙이는 줄 없음)
        self.assertTrue(body.rstrip().endswith('- Feature 작업이므로 해당 없음'))        # 본문은 템플릿 마지막 줄로 끝남


def backend_check(key, body):
    """MotionImproveService.payload() · key() · GameSupport.fields()와 같은 검사(develop db4b4a29). 통과면 None, 아니면 (상태, 코드)."""
    import re as re_mod
    allowed = {'id', 'kind', 'target', 'targetLabel', 'changes', 'current', 'run', 'judgeVersion', 'summary', 'rules', 'table', 'failures',
               'status', 'expectedRevision'}

    def text(n, k, mx):
        v = n.get(k) if isinstance(n, dict) else None
        return isinstance(v, str) and v.strip() != '' and len(v) <= mx and not any(ord(c) < 32 or 127 <= ord(c) <= 159 for c in v)

    def number(v):
        return isinstance(v, (int, float)) and not isinstance(v, bool)
    if not re_mod.fullmatch(r'[A-Za-z0-9][A-Za-z0-9_.=+:-]{0,199}', key):
        return 422, 'INVALID_CANDIDATE_KEY'
    if not isinstance(body, dict):
        return 422, 'VALIDATION_FAILED'
    if set(body) - allowed:
        return 400, 'MALFORMED_REQUEST'
    if not text(body, 'id', 200):
        return 422, 'VALIDATION_FAILED'
    if body['id'] != key:
        return 422, 'CANDIDATE_KEY_MISMATCH'
    if not all(text(body, f, 256) for f in ('target', 'targetLabel', 'run', 'judgeVersion')):
        return 422, 'VALIDATION_FAILED'
    kind = body.get('kind', 'threshold')
    if 'kind' in body and not text(body, 'kind', 32) or kind not in ('threshold', 'rowingModel'):
        return 422, 'VALIDATION_FAILED'
    if not all(isinstance(body.get(f), dict) for f in ('changes', 'current', 'summary')) or not body['changes'] or not body['current']:
        return 422, 'VALIDATION_FAILED'
    if kind == 'rowingModel':
        if not text(body['changes'], 'rowingModel', 512) or not text(body['current'], 'rowingModelSha', 64) \
                or not re_mod.fullmatch(r'[0-9a-f]{64}', body['current']['rowingModelSha']):
            return 422, 'VALIDATION_FAILED'
    elif not all(number(v) for f in ('changes', 'current') for v in body[f].values()):
        return 422, 'VALIDATION_FAILED'
    if not all(isinstance(body.get(f), list) and len(body[f]) <= 500 for f in ('rules', 'table', 'failures')):
        return 422, 'VALIDATION_FAILED'
    for rule in body['rules']:
        if not isinstance(rule, dict) or not isinstance(rule.get('ok'), bool) or not (text(rule, 'key', 128) and text(rule, 'text', 1024) and text(rule, 'value', 1024)):
            return 422, 'VALIDATION_FAILED'
    for row in body['table']:
        if not isinstance(row, list) or len(row) != 4 or not all(isinstance(c, str) and len(c) <= 2048 for c in row):
            return 422, 'VALIDATION_FAILED'
    if not all(isinstance(f, dict) for f in body['failures']):
        return 422, 'VALIDATION_FAILED'
    rev = body.get('expectedRevision')
    if not number(rev) or rev != int(rev) or rev < 0:
        return 422, 'VALIDATION_FAILED'
    if len(json.dumps(body, ensure_ascii=False).encode('utf-8')) > 64 * 1024:
        return 413, 'PAYLOAD_TOO_LARGE'
    return None


class FakeMotionServer:
    """서버 PC API 계약(docs/development/motion-improve-api.md, MotionImproveService)을 메모리로 흉내 낸다. 올리기 검사는 backend_check(서버와 같은 규칙)."""
    TOKEN = 'test-token'
    PREFIX = '/api/v1/motion-improve/pc/candidates'
    PROJECT = 'https://lab.ssafy.com/s15-final/S15P31A206'

    def __init__(self):
        import threading
        from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
        self.rows, self.fail_record = {}, 0
        fake = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *args):
                pass

            def route(self, method):
                from urllib.parse import parse_qs, urlparse
                u = urlparse(self.path)
                n = int(self.headers.get('Content-Length') or 0)
                body = json.loads(self.rfile.read(n)) if n else None
                if self.headers.get('X-Motion-Improve-Token') != FakeMotionServer.TOKEN:
                    code, out = 401, {'code': 'MOTION_PC_AUTHENTICATION_REQUIRED', 'message': 'PC 인증이 필요합니다.'}
                elif not u.path.startswith(FakeMotionServer.PREFIX):
                    code, out = 404, {'code': 'NOT_FOUND'}
                else:
                    code, out = fake.handle(method, u.path[len(FakeMotionServer.PREFIX):], parse_qs(u.query), body)
                data = json.dumps(out, ensure_ascii=False).encode('utf-8')
                self.send_response(code)
                self.send_header('Content-Type', 'application/json')
                self.send_header('Content-Length', str(len(data)))
                self.end_headers()
                self.wfile.write(data)

            def do_GET(self):
                self.route('GET')

            def do_PUT(self):
                self.route('PUT')

            def do_POST(self):
                self.route('POST')

        self.httpd = ThreadingHTTPServer(('127.0.0.1', 0), Handler)
        self.url = f'http://127.0.0.1:{self.httpd.server_address[1]}'
        threading.Thread(target=self.httpd.serve_forever, daemon=True).start()

    def close(self):
        self.httpd.shutdown()
        self.httpd.server_close()

    @staticmethod
    def view(r):
        return {**r['payload'], 'id': r['id'], 'candidateKey': r['key'], 'revision': r['revision'], 'status': r['status'], 'reason': r['reason'],
                'decidedBy': r.get('by') and 'uuid-of-dev', 'decidedByName': r.get('by'), 'decidedAt': r.get('at'), 'claimId': r.get('claim'), 'mr': r.get('mr')}

    def handle(self, method, rest, q, body):
        import uuid as uuid_mod
        from urllib.parse import unquote
        if method == 'GET' and rest == '':
            status, page = q.get('status', ['approved'])[0], int(q.get('page', ['0'])[0])
            items = [self.view(r) for r in self.rows.values() if r['status'] == status]
            return 200, {'items': items[page * 20:(page + 1) * 20], 'total': len(items), 'page': page, 'limit': 20}
        seg = rest.lstrip('/').split('/')
        key, action = unquote(seg[0]), (seg[1] if len(seg) > 1 else '')
        r = self.rows.get(key)
        if method == 'PUT' and not action:
            bad = backend_check(key, body)
            if bad:
                return bad[0], {'code': bad[1]}
            payload = {k: v for k, v in body.items() if k not in ('id', 'expectedRevision', 'status')}
            h = json.dumps(payload, sort_keys=True)
            if r is None and body['expectedRevision'] == 0:
                r = self.rows[key] = {'id': str(uuid_mod.uuid4()), 'key': key, 'payload': payload, 'hash': h, 'revision': 1, 'status': 'pending', 'reason': ''}
                return 200, self.view(r)
            if r is None:
                return 404, {'code': 'CANDIDATE_NOT_FOUND'}
            if r['status'] != 'pending':
                return 409, {'code': 'CANDIDATE_IMMUTABLE'}
            if r['hash'] == h:
                return 200, self.view(r)
            if r['revision'] != body['expectedRevision']:
                return 409, {'code': 'CANDIDATE_CHANGED'}
            r.update(payload=payload, hash=h, revision=r['revision'] + 1)
            return 200, self.view(r)
        if r is None:
            return 404, {'code': 'CANDIDATE_NOT_FOUND'}
        if action == 'mr-claim':
            if r.get('claim') == body['claimId']:
                return 200, self.view(r)
            if r['revision'] != body['expectedRevision']:
                return 409, {'code': 'CANDIDATE_CHANGED'}
            if r['status'] != 'approved':
                return 409, {'code': 'CANDIDATE_NOT_APPROVED'}
            r.update(status='mr_pending', claim=body['claimId'], revision=r['revision'] + 1)
            return 200, self.view(r)
        if action == 'mr':
            import re as re_mod
            if set(body) != {'claimId', 'url', 'iid', 'branch'} or body['url'] != f'{self.PROJECT}/-/merge_requests/{body["iid"]}' \
                    or not re_mod.fullmatch(r'[A-Za-z0-9][A-Za-z0-9_./-]{0,239}', body['branch']) or '..' in body['branch']:
                return 422, {'code': 'INVALID_MR_LINK'}
            if self.fail_record:
                self.fail_record -= 1
                return 503, {'code': 'TEMPORARY'}
            if r.get('claim') != body['claimId']:
                return 409, {'code': 'CLAIM_CONFLICT'}
            if r['status'] == 'mr_created':
                return (200, self.view(r)) if r['mr']['url'] == body['url'] else (409, {'code': 'CANDIDATE_IMMUTABLE'})
            if r['status'] != 'mr_pending':
                return 409, {'code': 'MR_CLAIM_REQUIRED'}
            r.update(status='mr_created', mr={'url': body['url'], 'iid': body['iid'], 'branch': body['branch']}, revision=r['revision'] + 1)
            return 200, self.view(r)
        return 404, {'code': 'NOT_FOUND'}

    def decide(self, key, status, reason='', by='개발자'):
        """웹 대시보드에서 개발자가 한 결정."""
        r = self.rows[key]
        r.update(status=status, reason=reason, by=by, at='2026-11-16T09:00:00Z', revision=r['revision'] + 1)


class ServerModeTests(unittest.TestCase):
    """config.json server.url이 있으면 서버가 승인 원본: 올리기 · 거절 기록 · MR 예약 · 링크 기록 · 끊긴 뒤 이어서."""

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        os.environ['MOTION_IMPROVE_HOME'] = self.tmp.name
        os.environ['TEST_MI_TOKEN'] = FakeMotionServer.TOKEN
        os.environ['TEST_GITLAB_TOKEN'] = 'not-used'
        self.fake = FakeMotionServer()
        self.cfg = mi.load_config()
        self.cfg['server'] = {'url': self.fake.url, 'tokenEnv': 'TEST_MI_TOKEN', 'timeoutSec': 5}
        self.cfg['gitlab'] = {**self.cfg['gitlab'], 'jiraKey': 'S15P31A206-999', 'tokenEnv': 'TEST_GITLAB_TOKEN'}
        self.run = Path(self.tmp.name) / 'runs' / 'r1'
        self.run.mkdir(parents=True)
        self.saved = (mi.change_problem, mi.find_mr, mi.open_mr)

    def tearDown(self):
        mi.change_problem, mi.find_mr, mi.open_mr = self.saved
        self.fake.close()
        for k in ('MOTION_IMPROVE_HOME', 'TEST_MI_TOKEN', 'TEST_GITLAB_TOKEN'):
            os.environ.pop(k, None)
        self.tmp.cleanup()

    def payload(self, croc=(23, 40)):
        return mi.threshold_payload(GateTests().run_gate(croc), self.run)

    def pc_file(self):
        return Path(self.tmp.name) / 'approvals.json'

    def test_upload_new_same_changed_then_decided(self):
        self.assertEqual(mi.register_results(self.cfg, [self.payload()]), ['CrocDx=0.6'])
        row = self.fake.rows['CrocDx=0.6']
        self.assertEqual((row['status'], row['revision'], row['payload']['kind']), ('pending', 1, 'threshold'))
        self.assertEqual([x['key'] for x in row['payload']['rules']], ['searchGain', 'othersNoDrop', 'offNoIncrease', 'holdoutGain', 'rowing'])
        self.assertTrue(all(len(x) == 4 and all(isinstance(c, str) for c in x) for x in row['payload']['table']))
        self.assertFalse(self.pc_file().exists())                                      # 서버 모드면 PC 파일은 안 씀
        mi.register_results(self.cfg, [self.payload()])
        self.assertEqual(row['revision'], 1)                                           # 같은 내용 → 그대로
        mi.register_results(self.cfg, [self.payload((24, 40))])
        self.assertEqual(row['revision'], 2)                                           # 수치가 바뀜 → 지금 revision으로 고침
        self.fake.decide('CrocDx=0.6', 'approved')
        self.assertEqual(mi.register_results(self.cfg, [self.payload((25, 40))]), [])  # 승인된 건 안 건드림
        self.assertEqual(row['status'], 'approved')

    def test_rejected_value_and_further_are_not_uploaded_again(self):
        mi.register_results(self.cfg, [self.payload()])
        self.fake.decide('CrocDx=0.6', 'rejected', reason='노 젓다 박수로 켜짐')
        further = dict(self.payload(), id='CrocDx=0.65', changes={'CrocDx': 0.65})
        self.assertEqual(mi.register_results(self.cfg, [further]), [])
        self.assertNotIn('CrocDx=0.65', self.fake.rows)
        view = mi.approvals_view(self.cfg)                                             # 후보 만들기도 서버의 거절 기록을 봄
        self.assertEqual(mi.rejected_blocks(view, 'CrocDx', 0.5, 0.62)['reason'], '노 젓다 박수로 켜짐')
        self.assertIsNone(mi.rejected_blocks(view, 'CrocDx', 0.5, 0.55))

    def test_missing_token_stops_instead_of_using_pc_file(self):
        os.environ.pop('TEST_MI_TOKEN')
        self.assertEqual(mi.register_results(self.cfg, [self.payload()]), [])
        self.assertEqual((self.fake.rows, self.pc_file().exists()), ({}, False))
        self.assertEqual(mi.make_mrs(self.cfg, create=True), [])
        (Path(self.tmp.name) / 'config.json').write_text(json.dumps({'server': self.cfg['server']}), encoding='utf-8')
        with self.assertRaises(SystemExit) as e:
            mi.main(['approve', 'CrocDx=0.6'])
        self.assertIn('웹 대시보드', str(e.exception))                                  # 승인 · 거절은 웹에서

    def test_wrong_token_is_reported_not_crashing(self):
        os.environ['TEST_MI_TOKEN'] = 'wrong'
        self.assertEqual(mi.register_results(self.cfg, [self.payload()]), [])
        with self.assertRaises(mi.ServerError) as e:
            mi.server_from(self.cfg).items('approved')
        self.assertEqual((e.exception.status, e.exception.code), (401, 'MOTION_PC_AUTHENTICATION_REQUIRED'))

    def test_mr_claim_link_and_resume_after_lost_link(self):
        mi.register_results(self.cfg, [self.payload()])
        self.fake.decide('CrocDx=0.6', 'approved')
        made, mrs = [], {}
        mi.change_problem = lambda cfg, c: None
        mi.find_mr = lambda cfg, token, branch: mrs.get(branch)

        def fake_open(cfg, c, branch, token, key):
            made.append((c['id'], branch, c['decidedBy']))
            mrs[branch] = {'web_url': f'https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/{len(made)}', 'iid': len(made)}
            return mrs[branch]
        mi.open_mr = fake_open
        self.fake.fail_record = 1                                                      # MR은 만들었는데 서버에 링크 기록이 끊김
        mi.make_mrs(self.cfg, create=True)
        row = self.fake.rows['CrocDx=0.6']
        self.assertEqual(row['status'], 'mr_pending')
        claims = json.loads((Path(self.tmp.name) / 'mr-claims.json').read_text(encoding='utf-8'))
        self.assertEqual(claims['CrocDx=0.6']['claimId'], row['claim'])                 # 예약 ID를 먼저 PC에 남김
        mi.make_mrs(self.cfg, create=True)                                              # 다음 밤: 같은 브랜치의 MR을 찾아 같은 링크로 기록
        self.assertEqual(len(made), 1)
        self.assertEqual((row['status'], row['mr']['iid']), ('mr_created', 1))
        self.assertTrue(made[0][1].startswith('feature/S15P31A206-999-auto-croc-'))
        self.assertEqual(made[0][2], '개발자')                                          # MR 본문의 승인자 = 웹에서 승인한 사람 이름
        self.assertEqual(mi.make_mrs(self.cfg, create=True), [])

    def test_changed_develop_value_is_not_claimed(self):
        mi.register_results(self.cfg, [self.payload()])
        self.fake.decide('CrocDx=0.6', 'approved')
        mi.change_problem = lambda cfg, c: 'MoveRules.CrocDx이 지금 0.55라 후보를 만든 값 0.5과 달라요'
        mi.open_mr = lambda *a: self.fail('MR을 만들면 안 됨')
        mi.make_mrs(self.cfg, create=True)
        self.assertEqual(self.fake.rows['CrocDx=0.6']['status'], 'approved')         # 예약 안 함 → 웹에서 거절할 수 있음

    def test_preview_does_not_claim(self):
        mi.register_results(self.cfg, [self.payload()])
        self.fake.decide('CrocDx=0.6', 'approved')
        out = mi.make_mrs(self.cfg, create=False)
        self.assertEqual(self.fake.rows['CrocDx=0.6']['status'], 'approved')
        self.assertTrue(Path(out[0]).exists())

    def test_rowing_key_and_size_limit(self):
        rowing = {'id': 'rowing-model:abcd1234', 'kind': 'rowingModel', 'target': 'Rowing', 'targetLabel': '노 젓기',
                  'changes': {'rowingModel': 'runs/r1/rowing/rowing-model.json'}, 'current': {'rowingModelSha': '0' * 64}, 'run': 'runs/r1',
                  'judgeVersion': 'test', 'summary': {}, 'rules': [], 'table': [], 'failures': []}
        self.assertEqual(mi.register_results(self.cfg, [rowing]), ['rowing-model:abcd1234'])
        big = dict(self.payload(), failures=[{'game': 'g' * 60, 'date': '2026-11-11', 'request': i, 'slot': 1, 'cond': 'CrocDx', 'value': 0.4, 'threshold': 0.5}
                                             for i in range(500)])
        fitted = mi.fit_payload(big)
        self.assertLessEqual(len(json.dumps(fitted, ensure_ascii=False).encode('utf-8')), 60 * 1024)
        self.assertTrue(fitted['failures'])

    def test_backend_rules_catch_bad_payloads(self):
        p = {**self.payload(), 'expectedRevision': 0}
        self.assertIsNone(backend_check('CrocDx=0.6', p))
        self.assertEqual(backend_check('rowing-model@abc', {**p, 'id': 'rowing-model@abc'}), (422, 'INVALID_CANDIDATE_KEY'))  # @는 키에 못 씀
        self.assertEqual(backend_check('CrocDx=0.6', {**p, 'proposedAt': 'x'}), (400, 'MALFORMED_REQUEST'))                     # PC 파일 칸은 못 보냄
        self.assertEqual(backend_check('CrocDx=0.6', {**p, 'rules': [{**p['rules'][0], 'value': ''}]}), (422, 'VALIDATION_FAILED'))
        self.assertEqual(backend_check('CrocDx=0.6', {**p, 'table': [['a', 'b', 'c']]}), (422, 'VALIDATION_FAILED'))

    def test_failures_are_target_condition_misses(self):
        f = mi.target_failures(base_replay(), {'cond': 'CrocDx', 'target': 'CrocClap'})
        self.assertEqual(len(f), 6)                                                    # 여유가 +인 것 · 다른 조건은 뺌
        self.assertEqual(set(f[0]), {'game', 'date', 'request', 'slot', 'motion', 'cond', 'value', 'threshold'})


rspec = importlib.util.spec_from_file_location('rowing_forest', HERE / 'rowing_forest.py')
rf = importlib.util.module_from_spec(rspec)
rspec.loader.exec_module(rf)
LEGACY = mi.ROOT / 'Logs' / 'motion-improve' / 'rowing-legacy.json'


class ForestTests(unittest.TestCase):
    def test_rng_matches_js(self):
        r = rf.rng32(1)  # node: rng32(1) 앞 다섯 개(learn.mjs)
        self.assertEqual([r() for _ in range(5)], [0.6270739405881613, 0.002735721180215478, 0.5274470399599522, 0.9810509674716741, 0.9683778982143849])

    def test_numbers_print_like_json_stringify(self):
        vals = [0.25, 123.45, 1e-7, 0.000001, 1.5e20, 1e21, 3.0, -0.00012345, 0.1 + 0.2, 5e-324, 1 / 3]
        self.assertEqual([rf.js_num(v) for v in vals],
                         ['0.25', '123.45', '1e-7', '0.000001', '150000000000000000000', '1e+21', '3', '-0.00012345', '0.30000000000000004', '5e-324', '0.3333333333333333'])

    def test_small_forest_separates_and_predicts(self):
        xs = [[i / 10, (i % 3) / 3] for i in range(60)]
        ys = ['fwd' if x[0] < 3 else 'back' for x in xs]
        m = rf.round_like_train_model(rf.train_forest(xs, ys, trees=5, min_leaf=2))
        self.assertEqual(m['classes'], ['fwd', 'back'])
        self.assertGreater(rf.probs(m, [0.5, 0])[0], 0.7)
        self.assertGreater(rf.probs(m, [5.5, 0])[1], 0.7)

    @unittest.skipUnless(LEGACY.exists(), '기존 9명 견본(lab-rowing.mjs export-legacy)이 없음')
    def test_retrain_reproduces_game_model_exactly(self):
        legacy = json.loads(LEGACY.read_text(encoding='utf-8'))
        text = (mi.ROOT / mi.MODEL_PATH).read_text(encoding='utf-8')
        cols = json.loads(text)['model']['cols']
        m = rf.round_like_train_model(rf.train_forest([s['x'] for s in legacy['samples']], [s['y'] for s in legacy['samples']], cols=cols))
        self.assertEqual(rf.js_dumps(m), text[text.index('"model":') + 8:-1])


def tut_block(date, fwd=(4, 10.0, 9.0, 0.0), back=(4, 10.0, 3.0, 0.5), back_sec=0.0, fwd_sec=100.0, flips=0):
    def d(n, sec, correct, opposite):
        return {'n': n, 'sec': sec, 'correctSec': correct, 'oppositeSec': opposite, 'noneSec': sec - correct - opposite, 'lostSec': 0.0}
    return {'date': date, 'games': 1, 'minutes': 10.0, 'motions': [], 'offSec': {}, 'offSecTotal': 0.0, 'forwardSec': fwd_sec, 'backwardSec': back_sec,
            'rowFlips': flips, 'tutorial': {'Forward': d(*fwd), 'Backward': d(*back), 'skipped': 0}}


class RowingTests(unittest.TestCase):
    GATE = {'minGainPp': 2.0, 'maxDirDropPp': 1.0, 'maxOppositeIncreasePp': 0.0, 'legacyMaxDropPp': 1.0, 'raceBackwardTolerancePerMin': 0.0, 'rowForwardDropPct': 1.0}
    LEG = {'base': 93.0, 'cand': 93.2}

    def judge(self, hold_back=(4, 10.0, 4.0, 0.5), back_sec=0.0, legacy=None, hold_fwd=(4, 10.0, 9.0, 0.0)):
        base = {'byDate': [tut_block('a'), tut_block('b')]}
        cand = {'byDate': [tut_block('a'), tut_block('b', fwd=hold_fwd, back=hold_back, back_sec=back_sec)]}
        return mi.judge_rowing(base, cand, ['a'], ['b'], ['a', 'b'], legacy or self.LEG, self.GATE)

    def test_counts_and_split_by_instructions(self):
        e = {'byDate': [tut_block('a'), tut_block('b', fwd=(1, 1, 1, 0), back=(1, 1, 1, 0)), tut_block('c', fwd=(0, 0, 0, 0), back=(0, 0, 0, 0))]}
        counts = mi.instruction_counts(e)
        self.assertEqual(counts, {'a': 8, 'b': 2, 'c': 0})
        self.assertEqual(mi.split_dates(['a', 'b', 'c'], counts, 6), (['a', 'b', 'c'], []))   # 검증 날짜에 6개를 못 채움
        self.assertEqual(mi.split_dates(['a', 'b', 'c'], counts, 2), (['a'], ['b', 'c']))

    def test_rates_ignore_unseen_time(self):
        r = mi.tutorial_rates({'byDate': [tut_block('a', back=(4, 10.0, 3.0, 0.5))]}, ['a'])
        self.assertAlmostEqual(r['Forward']['correct'], 90.0)
        self.assertAlmostEqual(r['Backward']['correct'], 30.0)
        self.assertAlmostEqual(r['macro'], 60.0)
        self.assertAlmostEqual(r['oppositeAll'], 2.5)

    def test_gate(self):
        fails = lambda r: {x['key'] for x in r['rules'] if not x['ok']}
        self.assertTrue(self.judge(hold_back=(4, 10.0, 4.0, 0.5))['pass'])                                  # 후진 30 → 40%, 평균 +5%p
        self.assertEqual(fails(self.judge(hold_back=(4, 10.0, 3.2, 0.5))), {'holdoutGain'})                   # +1%p
        self.assertEqual(fails(self.judge(hold_back=(4, 10.0, 6.0, 0.5), hold_fwd=(4, 10.0, 8.5, 0.0))), {'holdoutNoDirDrop'})
        self.assertEqual(fails(self.judge(hold_back=(4, 10.0, 4.0, 1.0))), {'holdoutOpposite'})
        self.assertEqual(fails(self.judge(legacy={'base': 93.0, 'cand': 91.0})), {'legacy'})
        self.assertEqual(fails(self.judge(back_sec=5.0)), {'race'})

    def test_window_selection(self):
        w = lambda game, d, sdy, pf, pb, t: {'game': game, 'date': d, 'slot': 1, 'dir': 'fwd', 'sdy': sdy, 'pFwd': pf, 'pBack': pb, 'pNone': 0, 't': t, 'x': []}
        wins = [w('g1', 'a', 0.5, 0.6, 0.3, t) for t in range(10)] + [w('g1', 'a', 0.1, 0.6, 0.3, 99), w('g1', 'a', 0.5, 0.05, 0.95, 98), w('g2', 'b', 0.5, 0.6, 0.3, 1)]
        used, st = mi.select_windows(wins, ['a'], {'minSdy': 0.3, 'dropOpposite': 0.9, 'maxPerGameDir': 4})
        self.assertEqual((st['searchWindows'], st['lowMotion'], st['oppositeDropped'], st['thinned'], st['used']), (12, 1, 1, 6, 4))
        self.assertEqual([x['t'] for x in used], [0, 2, 5, 7])


if __name__ == '__main__':
    unittest.main(verbosity=1)
