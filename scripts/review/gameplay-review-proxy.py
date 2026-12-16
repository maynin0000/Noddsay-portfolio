"""LOCAL verification only: forward to localhost, replace the first successful gameplay receipt with 503.
This exercises a committed DB write whose receipt was lost. Never log credentials or bodies.
"""
import argparse
import json
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import Request, urlopen

def run(port, upstream_port, report):
    attempts=[];lock=threading.Lock();lost=False
    class Handler(BaseHTTPRequestHandler):
        def log_message(self,*args): pass
        def forward(self):
            nonlocal lost
            body=self.rfile.read(int(self.headers.get('Content-Length','0')))
            headers={k:v for k,v in self.headers.items() if k.lower() not in ['host','connection','content-length']}
            request=Request(f'http://127.0.0.1:{upstream_port}'+self.path,data=body or None,headers=headers,method=self.command)
            try:
                response=urlopen(request,timeout=15)
            except HTTPError as e: response=e
            with response:
                status=response.status;data=response.read();kind=response.headers.get('Content-Type','application/json')
            if self.command=='PUT' and '/users/me/gameplay-logs/' in self.path:
                with lock:
                    drop=not lost and status==200
                    if drop:lost=True
                    attempts.append(dict(eventId=self.path.rsplit('/',1)[1],upstreamStatus=status,receipt=json.loads(data) if status==200 else None,deliveredStatus=503 if drop else status))
                    report.parent.mkdir(parents=True,exist_ok=True)
                    report.write_text(json.dumps(attempts,indent=2),encoding='utf-8')
                    if drop:status=503;data=b'{"code":"SERVICE_UNAVAILABLE","message":"Review: committed receipt deliberately withheld"}'
            self.send_response(status);self.send_header('Content-Type',kind);self.send_header('Content-Length',str(len(data)));self.end_headers();self.wfile.write(data)
        do_GET=do_POST=do_PUT=do_DELETE=forward
    ThreadingHTTPServer(('127.0.0.1',port),Handler).serve_forever()

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--port',type=int,default=18082);p.add_argument('--upstream-port',type=int,default=18081);p.add_argument('--report',type=Path,default=Path('unity/Artifacts/Gameplay222/Resilience/proxy.json'))
    args=p.parse_args();run(args.port,args.upstream_port,args.report)
