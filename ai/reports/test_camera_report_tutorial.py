"""Local fixtures only: training data stays loaded while race reports exclude tutorials."""
import importlib.util
import json
from pathlib import Path
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('camera_report', ROOT / 'ai/reports/camera-recognition-report.py')
report = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = report
spec.loader.exec_module(report)


class TutorialReportTest(unittest.TestCase):
    def test_tutorial_is_preserved_but_not_counted_in_race_report(self):
        fixture = json.loads((ROOT / 'backend/src/test/resources/camera-summary-v1.json').read_text(encoding='utf-8'))
        race = report.Game('race-fixture')
        race.summary = fixture
        tutorial = report.Game('tutorial-fixture')
        tutorial.summary = dict(fixture, mapId='Tutorial', durationMs=20000, requests=[], raceEventId=race.event)
        games = [race, tutorial]
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'report.html'
            report.build(games, path)
            html = path.read_text(encoding='utf-8')
            self.assertIn('1판', html)
            self.assertIn('race-fix', html)
            self.assertNotIn('tutorial', html)
            self.assertNotIn('Tutorial', html)
            self.assertEqual(len(games), 2)
            self.assertEqual(tutorial.summary['raceEventId'], race.event)
            report.build([tutorial], path)
            self.assertIn('0판', path.read_text(encoding='utf-8'))


if __name__ == '__main__':
    unittest.main()
