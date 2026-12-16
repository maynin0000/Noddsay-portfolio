"""Local-only disposable review fixtures. Does not use production settings or send email."""
import argparse
import base64
import hashlib
import json
import secrets
from pathlib import Path
from urllib.request import Request, urlopen
from urllib.error import HTTPError
import psycopg

ROOT = Path(__file__).resolve().parents[2]
ARTIFACTS = ROOT / 'Artifacts/Motion288'
API = 'http://127.0.0.1:18088/api/v1'
TOKEN = 'local-motion288-review-only'


def call(method, path, body=None, pc=False):
    headers = {'Content-Type': 'application/json'}
    if pc:
        headers['X-Motion-Improve-Token'] = TOKEN
    request = Request(API + path, data=None if body is None else json.dumps(body).encode(), headers=headers, method=method)
    with urlopen(request, timeout=15) as response:
        return json.load(response)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--database-only', action='store_true')
    args = parser.parse_args()
    with psycopg.connect(host='127.0.0.1', port=55488, user='noddsay', dbname='postgres', autocommit=True) as db:
        if not db.execute("SELECT 1 FROM pg_database WHERE datname='motion288_review'").fetchone():
            db.execute('CREATE DATABASE motion288_review')
    if args.database_only:
        print('Local review database is ready (127.0.0.1:55488/motion288_review).')
        return
    ARTIFACTS.mkdir(parents=True, exist_ok=True)
    credentials = ARTIFACTS / 'review-credentials.json'
    if credentials.exists():
        account = json.loads(credentials.read_text(encoding='utf-8'))
    else:
        account = {'email': 'motion288-review@example.com', 'password': secrets.token_urlsafe(24), 'displayName': '로컬 후보 검토자'}
        credentials.write_text(json.dumps(account, ensure_ascii=False), encoding='utf-8')
    with psycopg.connect(host='127.0.0.1', port=55488, user='noddsay', dbname='motion288_review', autocommit=True) as db:
        row = db.execute('SELECT user_id FROM noddsay.accounts WHERE email=%s', (account['email'],)).fetchone()
        if not row:
            proof = 'su_' + base64.urlsafe_b64encode(secrets.token_bytes(32)).decode().rstrip('=')
            db.execute("INSERT INTO noddsay.signup_email_verifications(email,last_sent_at,window_start,send_count,proof_hash,proof_expires_at) VALUES(%s,now(),now(),1,%s,now()+interval '5 minutes') ON CONFLICT(email) DO UPDATE SET proof_hash=excluded.proof_hash,proof_expires_at=excluded.proof_expires_at", (account['email'], hashlib.sha256(proof.encode()).hexdigest()))
            call('POST', '/auth/register', dict(account, signupToken=proof))
            row = db.execute('SELECT user_id FROM noddsay.accounts WHERE email=%s', (account['email'],)).fetchone()
        db.execute('INSERT INTO noddsay.developer_accounts(user_id) VALUES(%s) ON CONFLICT DO NOTHING', (row[0],))
    for key, target, label, kind in [('review288-CrocDx=0.6', 'CrocClap', '악어박수', 'threshold'), ('review288-DodgeDx=0.4', 'DodgeLeft+DodgeRight', '좌우 피하기', 'threshold'), ('review288-rowing-model', 'Rowing', '노 젓기 모델', 'rowingModel')]:
        parameter = 'DodgeDx' if target.startswith('Dodge') else 'CrocDx'
        body = {'id': key, 'kind': kind, 'target': target, 'targetLabel': label, 'expectedRevision': 0,
                'changes': {parameter: 0.4 if parameter == 'DodgeDx' else 0.6} if kind == 'threshold' else {'rowingModel': 'models/review-candidate.json'},
                'current': {parameter: 0.3 if parameter == 'DodgeDx' else 0.5} if kind == 'threshold' else {'rowingModelSha': 'a' * 64},
                'run': 'runs/local-review-fixture', 'judgeVersion': 'synthetic-review-only',
                'summary': {'search': {'dates': ['2026-11-11']}, 'holdout': {'dates': ['2026-11-12', '2026-11-13']}, 'holdoutGainPp': 7},
                'rules': [{'key': 'gain', 'ok': True, 'text': '검증 날짜 성공률 증가', 'value': '50% → 57%, +7%p'}, {'key': 'false-positive', 'ok': True, 'text': '요청 없는 동작 증가 제한', 'value': '0.1회/분'}],
                'table': [['검증 성공률', '50.0% (25/50)', '57.0% (57/100)', '+7.0%p'], ['요청 없는 인식', '0.1회/분', '0.1회/분', '변화 없음']],
                'failures': [{'game': 'synthetic-game', 'date': '2026-11-12', 'request': 41, 'slot': 1, 'cond': 'CrocDx', 'value': 0.58, 'threshold': 0.5}]}
        try:
            call('PUT', '/motion-improve/pc/candidates/' + key, body, pc=True)
        except HTTPError as error:
            if error.code != 409:
                raise
    print('Local review account and synthetic candidates are ready. No production or GitLab request was sent.')


if __name__ == '__main__':
    main()
