"""Read-only comparison of actual Unity Play artifacts, local PostgreSQL, and browser CSV download.

Requires psycopg. Set REVIEW_DATABASE_URL; pass --user-id and --csv. No generated log payloads.
"""
import argparse
import csv
import io
import json
import os
from pathlib import Path
import zipfile

import psycopg


def require(value, message):
    if not value:
        raise AssertionError(message)


def main():
    parser = argparse.ArgumentParser(__doc__)
    parser.add_argument('--artifacts', type=Path, default=Path('unity/Artifacts/Dashboard248'))
    parser.add_argument('--user-id', required=True)
    parser.add_argument('--csv', type=Path, required=True)
    parser.add_argument('--stage', choices=['Stage01_River', 'Stage02_Desert'], help='Verify two rounds on one authored stage instead of both stages')
    args = parser.parse_args()
    with zipfile.ZipFile(args.csv) as archive:
        expected_names = {'games.csv', 'seats.csv', 'motion_requests.csv', 'team_results.csv',
                          'item_events.csv', 'collision_events.csv', 'game_rules.csv', 'camera.csv', 'camera_requests.csv', 'export.json'}
        require(set(archive.namelist()) == expected_names, 'ZIP file set')
        tables = {}
        for name in expected_names - {'export.json'}:
            raw = archive.read(name)
            require(raw.startswith(b'\xef\xbb\xbf'), name + ' UTF-8 BOM')
            tables[name] = list(csv.DictReader(io.StringIO(raw.decode('utf-8-sig'))))
        metadata = json.loads(archive.read('export.json'))
        require(metadata['games'] == len(tables['games.csv']), 'Export metadata row count')
    evidence = []
    expected_files = sorted(args.artifacts.glob((args.stage or 'Stage*') + '/*.live.expected.json'))
    require(len(expected_files) >= (2 if args.stage else 4), 'Need completed and aborted runs of the selected authored maps')
    with psycopg.connect(os.environ['REVIEW_DATABASE_URL']) as db:
        db.execute('SET TRANSACTION READ ONLY')
        for path in expected_files:
            require((path.parent / 'status.txt').read_text().startswith('PASS:'), str(path.parent) + ' Play status')
            event_id = path.name.split('.')[0]
            live = json.loads(path.read_text(encoding='utf-8-sig'))
            result = json.loads(path.with_name(event_id + '.expected.json').read_text(encoding='utf-8-sig'))
            for table, body in [('gameplay_live_sessions', live), ('gameplay_logs', result)]:
                rows = db.execute('SELECT body FROM noddsay.' + table + ' WHERE user_id=%s AND event_id=%s', (args.user_id, event_id)).fetchall()
                require(len(rows) == 1 and rows[0][0] == body, event_id + ' Unity == DB ' + table)
            def rows(name):
                return [r for r in tables[name + '.csv'] if r['user_id'] == args.user_id and r['event_id'] == event_id]
            game = rows('games')
            require(len(game) == 1, event_id + ' CSV game uniqueness')
            state = 'INTERRUPTED' if result['endReason'] in ('INTERRUPTED', 'ABORTED') else 'FINISHED'
            require(game[0]['state'] == state and int(game[0]['elapsed_ms']) == result['playDurationMs'], event_id + ' CSV state/time')
            seats = rows('seats')
            require(len(seats) == 4, event_id + ' four seats')
            for s in live['seats']:
                row = next(r for r in seats if int(r['slot']) == s['slot'])
                for key in ['forward', 'backward']:
                    require(int(row[key]) == s[key], event_id + ' ' + key)
                for key, value in s['rejected'].items():
                    require(int(row['rejected_' + key.lower()]) == value, event_id + ' rejected ' + key)
            requests = rows('motion_requests')
            require(len(requests) == len(live['requests'] or []), event_id + ' motion groups')
            for r in live['requests'] or []:
                row = next(x for x in requests if x['motion'] == r['motion'] and x['target'] == r['target'] and int(x['target_id']) == r['targetId'])
                for source, dest in [('asked', 'asked'), ('recognized', 'recognized'), ('timedOut', 'timed_out'), ('cancelled', 'cancelled'), ('pending', 'pending')]:
                    require(int(row[dest]) == r[source], event_id + ' request ' + source)
            teams = rows('team_results')
            require(len(teams) == 2, event_id + ' two team results')
            for t in result['teams']:
                row = next(r for r in teams if int(r['team_id']) == t['teamId'])
                if t.get('teamName') is not None:
                    require(row['team_name'] == t['teamName'], event_id + ' CSV team name')
                    require(game[0]['team' + str(t['teamId']) + '_name'] == t['teamName'], event_id + ' CSV game name')
                    require(live['teams'][t['teamId'] - 1]['teamName'] == t['teamName'], event_id + ' final/live frozen names')
                    for s in seats:
                        if (int(s['slot']) + 1) // 2 == t['teamId']:
                            require(s['team_name'] == t['teamName'], event_id + ' CSV seat name')
                require(row['finish_time_ms'] == ('' if t['finishTimeMs'] is None else str(t['finishTimeMs'])), event_id + ' finish time')
                require(row['completed'] == str(t['completed']).lower(), event_id + ' completed')
                for category, key in [('OBSTACLE', 'obstacle_collision_count'), ('TERRAIN', 'terrain_collision_count')]:
                    require(int(row[key]) == sum(e['teamId'] == t['teamId'] and e['category'] == category for e in result['collisionEvents']), event_id + ' ' + key)
            require(len(rows('item_events')) == len(result['itemEvents']), event_id + ' item events')
            require(len(rows('collision_events')) == len(result['collisionEvents']), event_id + ' collision events')
            require(len(rows('game_rules')) == len(result['rules']), event_id + ' rules')
            evidence.append(dict(eventId=event_id, map=result['mapName'], endReason=result['endReason'],
                state=state, finishTimes=[t['finishTimeMs'] for t in result['teams']],
                seats=[dict(slot=s['slot'], forward=s['forward'], backward=s['backward']) for s in live['seats']],
                teamNames=[t.get('teamName') for t in result['teams']],
                recognized=sum(r['recognized'] for r in live['requests'] or [] if not (r['motion'].lower() == 'eagle' and r['target'] == 'team')),
                timedOut=sum(r['timedOut'] for r in live['requests'] or [] if not (r['motion'].lower() == 'eagle' and r['target'] == 'team')),
                items=len(result['itemEvents']), collisions=len(result['collisionEvents'])))
    output = args.artifacts / 'verification.json'
    output.write_text(json.dumps(dict(status='PASS', games=evidence, export=metadata), ensure_ascii=False, indent=2), encoding='utf-8')
    print(f'PASS: {len(evidence)} actual Unity games == DB == browser CSV; evidence: {output}')


if __name__ == '__main__':
    main()
