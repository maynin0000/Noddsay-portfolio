using System;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static class RiverBoostAuthoringReview
    {
        [MenuItem("noddsay/Sandbox/River Boosts/Verify Authoring Reuse")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            Directory.CreateDirectory(RiverBoostSetup.ReportFolder);
            string report = RiverBoostSetup.ReportFolder + "/authoring-review.txt";
            File.WriteAllText(report, "Boost authoring reuse regression.\n");
            var rows = Object.FindObjectsByType<RiverBoostRow>();
            var positions = rows.Select(r => r.transform.position).ToArray();
            for (int pass = 0; pass < 3; pass++)
                foreach (var row in rows) RiverBoostPlacement.Arrange(row, true);
            for (int i = 0; i < rows.Length; i++)
                Check((rows[i].transform.position - positions[i]).sqrMagnitude < .00000001f, report,
                    rows[i].name + ": repeated water fitting keeps the authored position.");

            var sample = rows.First(r => r.Lanes.Length == 1);
            var original = sample.Settings;
            bool firstRed = sample.StartsWithRed;
            var custom = Object.Instantiate(original);
            try
            {
                custom.tileSize = original.tileSize * .9f;
                sample.Configure(firstRed, custom);
                RiverBoostPlacement.Arrange(sample, true);
                var mesh = sample.Lanes[0].GetComponentInChildren<MeshFilter>().sharedMesh;
                Check(Mathf.Abs(mesh.bounds.size.x - custom.tileSize) < .001f, report,
                    "A custom profile builds its own tile geometry without regenerating the base prefab.");
                RiverBoostPlacement.Normalize();
                Check(sample.Settings == custom, report, "Normalization preserves a row's custom settings asset.");
                Check(sample.Lanes.Length == 1, report, "Normalization preserves single-tile areas.");
                custom.surfaceGrid = 0;
                bool rejected = false;
                try { RiverBoostSetup.CreateTileMesh(custom); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected, report, "Invalid geometry settings are rejected before mesh generation.");
            }
            finally
            {
                sample.Configure(firstRed, original);
                RiverBoostPlacement.Arrange(sample, true);
                Object.DestroyImmediate(custom);
            }
            RiverBoostSetup.VerifyLayouts();
            File.AppendAllText(report, "ALL AUTHORING REUSE CHECKS PASSED\n");
        }

        private static void Check(bool condition, string report, string message)
        {
            File.AppendAllText(report, (condition ? "PASS: " : "FAIL: ") + message + "\n");
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
