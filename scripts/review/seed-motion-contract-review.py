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
ARTIFACTS = ROOT / 'Artifacts/MotionContract'
API = 'http://127.0.0.1:18089/api/v1'
TOKEN = 'local-motion-contract-review-only'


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
        if not db.execute("SELECT 1 FROM pg_database WHERE datname='motioncontract_review'").fetchone():
            db.execute('CREATE DATABASE motioncontract_review')
    if args.database_only:
        print('Local review database is ready (127.0.0.1:55488/motioncontract_review).')
        return
    ARTIFACTS.mkdir(parents=True, exist_ok=True)
    credentials = ARTIFACTS / 'review-credentials.json'
    if credentials.exists():
        account = json.loads(credentials.read_text(encoding='utf-8'))
    else:
        account = {'email': 'motion-contract-review@example.com', 'password': secrets.token_urlsafe(24), 'displayName': '로컬 후보 검토자'}
        credentials.write_text(json.dumps(account, ensure_ascii=False), encoding='utf-8')
    with psycopg.connect(host='127.0.0.1', port=55488, user='noddsay', dbname='motioncontract_review', autocommit=True) as db:
        row = db.execute('SELECT user_id FROM noddsay.accounts WHERE email=%s', (account['email'],)).fetchone()
        if not row:
            proof = 'su_' + base64.urlsafe_b64encode(secrets.token_bytes(32)).decode().rstrip('=')
            db.execute("INSERT INTO noddsay.signup_email_verifications(email,last_sent_at,window_start,send_count,proof_hash,proof_expires_at) VALUES(%s,now(),now(),1,%s,now()+interval '5 minutes') ON CONFLICT(email) DO UPDATE SET proof_hash=excluded.proof_hash,proof_expires_at=excluded.proof_expires_at", (account['email'], hashlib.sha256(proof.encode()).hexdigest()))
            call('POST', '/auth/register', dict(account, signupToken=proof))
            row = db.execute('SELECT user_id FROM noddsay.accounts WHERE email=%s', (account['email'],)).fetchone()
        db.execute('INSERT INTO noddsay.developer_accounts(user_id) VALUES(%s) ON CONFLICT DO NOTHING', (row[0],))
    for key, target, label, kind in [('contract-review-CrocDx=0.6', 'CrocClap', '악어박수', 'threshold'), ('contract-review-DodgeDx=0.4', 'DodgeLeft+DodgeRight', '좌우 피하기', 'threshold'), ('contract-review-rowing-model', 'Rowing', '노 젓기 모델', 'rowingModel')]:
        parameter = 'DodgeDx' if target.startswith('Dodge') else 'CrocDx'
        body = json.loads((ROOT / 'backend/src/test/resources/motion-candidate-upload.json').read_text(encoding='utf-8'))
        body.update(id=key, kind=kind, target=target, targetLabel=label, run='runs/local-contract-review-fixture', judgeVersion='synthetic-review-only')
        body['table'][0][0] = label + ' 검증 성공률'
        if kind == 'rowingModel':
            body['changes'] = {'rowingModel':'models/review-candidate.json'}
            body['current'] = {'rowingModelSha':'a' * 64}
            keys = ['holdoutGain','holdoutNoDirDrop','holdoutOpposite','legacy','race']
            labels = ['검증 날짜 지시 인식 개선','전진·후진 인식 유지','반대 방향 판정 증가 제한','기존 검증 성능 유지','경기 중 노 젓기 성능 유지']
            body['rules'] = [dict(key=k,ok=True,text=label,value='검증용 가상 결과: 통과') for k,label in zip(keys,labels)]
            body['failures'] = [dict(game='synthetic-tutorial', date='2026-11-13', request=1, slot=2, cond='Forward', value='미인식', threshold='지시 구간')]
        elif parameter == 'DodgeDx':
            body['changes'] = {'DodgeDx':0.4}
            body['current'] = {'DodgeDx':0.3}
            body['failures'][0].update(cond='DodgeDx', value=0.38, threshold=0.3)
        try:
            call('PUT', '/motion-improve/pc/candidates/' + key, body, pc=True)
        except HTTPError as error:
            if error.code != 409:
                raise
    print('Local review account and synthetic candidates are ready. No production or GitLab request was sent.')


if __name__ == '__main__':
    main()
