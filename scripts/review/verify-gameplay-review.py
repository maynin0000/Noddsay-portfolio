"""Compare actual Unity Play artifacts with PostgreSQL and all CSV exports (PG* environment)."""
import argparse
import csv
import importlib.util
import json
from collections import Counter
from decimal import Decimal
from datetime import datetime
from pathlib import Path
import psycopg

spec=importlib.util.spec_from_file_location('exporter',Path(__file__).with_name('export-gameplay-csv.py'))
exporter=importlib.util.module_from_spec(spec);spec.loader.exec_module(exporter)

def require(ok, message):
    if not ok: raise AssertionError(message)

def read(folder,name):
    file=folder/(name+'.csv')
    require(file.read_bytes().startswith(b'\xef\xbb\xbf'),name+' UTF-8 BOM')
    with file.open(encoding='utf-8-sig',newline='') as f:return list(csv.DictReader(f))

def verify(conn, review, output):
    results=[]
    for scene in ['Stage01_River','Stage02_Desert']:
        folder=review/scene
        require((folder/'status.txt').read_text().startswith('PASS'),scene+' Play review did not pass')
        files=list(folder.glob('*.expected.json'))
        require(len(files)==2,scene+' needs one finished race and one aborted race')
        reasons=set()
        for file in files:
            event_id=file.name.removesuffix('.expected.json');expected=json.loads(file.read_text(encoding='utf-8-sig'))
            stored=conn.execute('SELECT body FROM noddsay.gameplay_logs WHERE event_id=%s',(event_id,)).fetchall()
            require(len(stored)==1,event_id+' must have exactly one DB record')
            actual=stored[0][0].copy();compare=expected.copy()
            # An ISO offset is presentation: compare the instant, not UTC versus local spelling.
            for key in ['startedAt','endedAt']:
                actual[key]=datetime.fromisoformat(actual[key]);compare[key]=datetime.fromisoformat(compare[key])
            require(actual==compare,event_id+' DB body mismatch')
            require(expected['inputMode']=='AUTOMATED_TEST',event_id+' input mode')
            reasons.add(expected['endReason'])
            target=output/event_id
            exporter.export(conn,target,event_id,stats_mode='ALL')
            games=read(target,'games');teams=read(target,'team_results')
            items=read(target,'item_events');collisions=read(target,'collision_events');rules=read(target,'game_rules')
            require(len(games)==1 and len(teams)==2,'game/team row counts')
            require(int(games[0]['play_duration_ms'])==expected['playDurationMs'],'race clock')
            require(len(items)==len(expected['itemEvents']) and len(collisions)==len(expected['collisionEvents']),'timeline row counts')
            require({r['rule_name']:Decimal(r['rule_value']) for r in rules}=={k:Decimal(str(v)) for k,v in expected['rules'].items()},'rule snapshot')
            for team in expected['teams']:
                row=next(t for t in teams if int(t['team_id'])==team['teamId'])
                require(row['finish_time_ms']==('' if team['finishTimeMs'] is None else str(team['finishTimeMs'])),'null DNF / exact finish time')
                for category,column in [('OBSTACLE','obstacle_collision_count'),('TERRAIN','terrain_collision_count')]:
                    count=sum(e['teamId']==team['teamId'] and e['category']==category for e in expected['collisionEvents'])
                    require(int(row[column])==count,'collision episode count')
                for item,column in [('wings','wings_use_count'),('siren','siren_use_count'),('lightning-arrow','lightning_arrow_use_count')]:
                    count=sum(e['actorTeam']==team['teamId'] and e['itemId']==item and e['eventType']=='USE' for e in expected['itemEvents'])
                    require(int(row[column])==count,'item use count')
            map_stats=read(target,'map_stats');item_stats=read(target,'item_stats');collision_stats=read(target,'collision_stats')
            require(len(map_stats)==1 and int(map_stats[0]['team_count'])==2,'aggregate team denominator')
            finish=[t['finishTimeMs'] for t in expected['teams'] if t['completed']]
            require(map_stats[0]['avg_finish_ms']=='' if not finish else Decimal(map_stats[0]['avg_finish_ms'])==Decimal(sum(finish))/len(finish),'DNF excluded from finish average')
            counts=Counter(e['itemId'] for e in expected['itemEvents'] if e['eventType']=='USE')
            require({r['item_id']:int(r['use_count']) for r in item_stats}==counts,'aggregate item counts')
            require(sum(int(r['collision_count']) for r in collision_stats)==len(collisions),'aggregate collision counts')
            camera=output/(event_id+'-camera-default')
            manifest=exporter.export(conn,camera,event_id)
            require(manifest['rows']['games']==1 and all(manifest['rows'][name]==0 for name in ['map_stats','item_stats','collision_stats']),'automated test excluded from default CAMERA stats')
            if expected['endReason']=='ABORTED':require(not finish,'aborted round must keep both DNF')
            else:
                require(finish and set(counts)=={'wings','siren','lightning-arrow'},'real finish and all three item effects')
                require({'OBSTACLE','TERRAIN'}<={e['category'] for e in expected['collisionEvents']},'both collision categories observed')
            results.append(dict(scene=scene,eventId=event_id,endReason=expected['endReason'],durationMs=expected['playDurationMs'],finishTimesMs=[t['finishTimeMs'] for t in expected['teams']],itemEvents=len(items),collisionEvents=len(collisions)))
        require('ABORTED' in reasons and len(reasons)==2,'finished and aborted scenarios')
    output.mkdir(parents=True,exist_ok=True)
    (output/'verification.json').write_text(json.dumps({'status':'PASS','inputMode':'AUTOMATED_TEST','runs':results},ensure_ascii=False,indent=2),encoding='utf-8')
    return results

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--review-dir',type=Path,default=Path('unity/Artifacts/Gameplay222'));p.add_argument('--output',type=Path,default=Path('unity/Artifacts/Gameplay222/verified-csv'))
    args=p.parse_args()
    with psycopg.connect('',autocommit=True) as conn:print(json.dumps(verify(conn,args.review_dir,args.output),ensure_ascii=False,indent=2))
