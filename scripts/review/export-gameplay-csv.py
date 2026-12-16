"""Export a consistent PostgreSQL snapshot. Connection: PGHOST/PGPORT/PGDATABASE/PGUSER/PGPASSWORD.
Install scripts/review/gameplay-requirements.txt. Raw exports include every input mode;
aggregate reports default to CAMERA. Use --stats-mode ALL only intentionally.
"""
import argparse
import csv
import json
from datetime import datetime, timezone
from pathlib import Path
from uuid import UUID
import psycopg

VIEWS = {'games':'gameplay_session_summary','team_results':'gameplay_team_results',
         'item_events':'gameplay_item_timeline','collision_events':'gameplay_collision_timeline',
         'game_rules':'gameplay_rule_snapshots'}
ORDER = {'games':'v.started_at,v.user_id,v.event_id','team_results':'v.event_id,v.user_id,v.team_id',
         'item_events':'v.event_id,v.user_id,v.elapsed_ms,v.item_event_id',
         'collision_events':'v.event_id,v.user_id,v.elapsed_ms,v.collision_event_id',
         'game_rules':'v.event_id,v.user_id,v.rule_name'}

def cell(value):
    if value is None: return ''
    if isinstance(value, datetime): return value.isoformat()
    if isinstance(value,str) and value.lstrip().startswith(('=','+','-','@')): return "'"+value
    return value

def export(conn, output, event_id=None, since=None, until=None, stats_mode='CAMERA'):
    output=Path(output);output.mkdir(parents=True,exist_ok=True)
    filters=[];params=[]
    if event_id: filters.append('event_id=%s');params.append(UUID(str(event_id)))
    if since: filters.append('started_at>=%s');params.append(since)
    if until: filters.append('started_at<%s');params.append(until)
    where=' AND '.join(filters) or 'true'
    rows={}
    def write(name,query,args=()):
        with conn.cursor(name='csv_'+name) as cur:
            cur.execute(query,args)
            first=cur.fetchmany(1000)
            with (output/(name+'.csv')).open('w',encoding='utf-8-sig',newline='') as f:
                writer=csv.writer(f);writer.writerow([d.name for d in cur.description]);count=0
                while first:
                    writer.writerows([[cell(v) for v in row] for row in first]);count+=len(first);first=cur.fetchmany(1000)
            rows[name]=count
    with conn.transaction():
        conn.execute('SET TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY')
        base=f'SELECT * FROM noddsay.gameplay_session_summary WHERE {where}'
        for name,view in VIEWS.items():
            write(name,f'WITH selected AS ({base}) SELECT v.* FROM noddsay.{view} v JOIN selected s USING(user_id,event_id) ORDER BY {ORDER[name]}',params)
        stats_filter='' if stats_mode=='ALL' else ' AND input_mode=%s'
        stats_params=params+([] if stats_mode=='ALL' else [stats_mode])
        cte=f'WITH selected AS ({base}{stats_filter}) '
        write('map_stats',cte+'''SELECT s.map_id,s.map_version,s.rules_version,
            count(DISTINCT (s.user_id,s.event_id)) AS game_count,count(*) AS team_count,
            count(*) FILTER(WHERE t.completed) AS completed_team_count,
            avg(t.completed::int) AS completion_rate,
            avg(t.finish_time_ms) AS avg_finish_ms,
            percentile_cont(0.5) WITHIN GROUP(ORDER BY t.finish_time_ms) AS median_finish_ms,
            percentile_cont(0.9) WITHIN GROUP(ORDER BY t.finish_time_ms) AS p90_finish_ms,
            avg(t.obstacle_collision_count) AS avg_obstacle_collisions_per_team,
            avg(t.terrain_collision_count) AS avg_terrain_collisions_per_team
            FROM selected s JOIN noddsay.gameplay_team_results t USING(user_id,event_id)
            GROUP BY s.map_id,s.map_version,s.rules_version ORDER BY s.map_id''',stats_params)
        write('item_stats',cte+''', totals AS (
            SELECT map_id,map_version,rules_version,count(*) AS games FROM selected GROUP BY 1,2,3),
            uses AS (
            SELECT s.map_id,s.map_version,s.rules_version,i.* FROM selected s
            JOIN noddsay.gameplay_item_timeline i USING(user_id,event_id) WHERE i.event_type='USE')
            SELECT u.map_id,u.map_version,u.rules_version,u.item_id,count(*) AS use_count,
            count(*)::numeric/max(totals.games) AS uses_per_game,
            count(DISTINCT (u.user_id,u.event_id,u.actor_team)) AS using_team_count,
            count(DISTINCT (u.user_id,u.event_id,u.actor_team)) FILTER(WHERE t.result='WIN')::numeric/
                count(DISTINCT (u.user_id,u.event_id,u.actor_team)) AS using_team_win_rate,
            count(c.item_event_id) FILTER(WHERE c.event_type='COUNTER_SUCCESS') AS counter_success_count,
            count(c.item_event_id) FILTER(WHERE c.event_type='COUNTER_FAILED') AS counter_failed_count,
            count(c.item_event_id) FILTER(WHERE c.event_type='COUNTER_SUCCESS')::numeric/nullif(count(c.item_event_id),0) AS resolved_counter_success_rate
            FROM uses u JOIN totals USING(map_id,map_version,rules_version)
            JOIN noddsay.gameplay_team_results t ON t.user_id=u.user_id AND t.event_id=u.event_id AND t.team_id=u.actor_team
            LEFT JOIN noddsay.gameplay_item_timeline c ON c.user_id=u.user_id AND c.event_id=u.event_id AND c.related_use_id=u.item_event_id
            GROUP BY u.map_id,u.map_version,u.rules_version,u.item_id ORDER BY u.map_id,u.item_id''',stats_params)
        write('collision_stats',cte+'''SELECT s.map_id,s.map_version,s.rules_version,c.category,c.target_code,
            count(*) AS collision_count,count(DISTINCT (c.user_id,c.event_id,c.team_id)) AS affected_team_count
            FROM selected s JOIN noddsay.gameplay_collision_timeline c USING(user_id,event_id)
            GROUP BY s.map_id,s.map_version,s.rules_version,c.category,c.target_code ORDER BY s.map_id,c.category,c.target_code''',stats_params)
    manifest=dict(exportedAt=datetime.now(timezone.utc).isoformat(),statsMode=stats_mode,
                  eventId=str(event_id) if event_id else None,since=since.isoformat() if since else None,
                  until=until.isoformat() if until else None,rows=rows,encoding='UTF-8 BOM',durationUnit='ms')
    (output/'export.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2),encoding='utf-8')
    return manifest

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--output',required=True);p.add_argument('--event-id',type=UUID)
    p.add_argument('--since',type=datetime.fromisoformat);p.add_argument('--until',type=datetime.fromisoformat)
    p.add_argument('--stats-mode',choices=['CAMERA','KEYBOARD','AUTOMATED_TEST','ALL'],default='CAMERA')
    args=p.parse_args()
    for date in [args.since,args.until]:
        if date and date.tzinfo is None:p.error('Dates must include a time zone, e.g. 2026-11-06T00:00:00+09:00')
    with psycopg.connect('') as conn:
        print(json.dumps(export(conn,args.output,args.event_id,args.since,args.until,args.stats_mode),ensure_ascii=False,indent=2))
