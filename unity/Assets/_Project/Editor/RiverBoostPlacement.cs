using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Fits authored placement markers using course geometry and the shared layout settings.</summary>
    public static class RiverBoostPlacement
    {
        private const string SurfaceFolder = RiverBoostSetup.Folder + "/Surfaces";
        private sealed class Candidate
        {
            public Transform Source;
            public RiverBoostRow Row;
            public RiverBoostSettings Settings;
            public Vector3 Position;
            public int Count;
            public float Distance, Offset;
            public bool Red;
            // Lane directions of this source, left to right (a row's pattern or one tile's letter).
            public string Pattern;
        }

        public static void Normalize()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode first.");
            var settings = RiverBoostSetup.GetSettings();
            settings.Validate();
            var candidates = new List<Candidate>();
            foreach (var row in Object.FindObjectsByType<RiverBoostRow>())
            {
                var p = TropicalRiverCourse.Project(row.transform.position);
                if (row.Lanes.Length == 0) throw new InvalidOperationException(row.name + ": no boost tiles to arrange.");
                var profile = row.Settings != null ? row.Settings : settings;
                profile.Validate();
                candidates.Add(new Candidate { Source = row.transform, Row = row, Settings = profile, Position = row.transform.position, Count = row.Lanes.Length,
                    Distance = p.Distance, Offset = p.SignedOffset, Red = row.StartsWithRed, Pattern = row.Pattern });
            }
            foreach (var pad in Object.FindObjectsByType<RiverBoostPad>())
            {
                if (pad.GetComponentInParent<RiverBoostRow>() != null) continue;
                var p = TropicalRiverCourse.Project(pad.transform.position);
                var profile = pad.Settings != null ? pad.Settings : settings;
                profile.Validate();
                candidates.Add(new Candidate { Source = pad.transform, Settings = profile, Position = pad.transform.position, Count = 1,
                    Distance = p.Distance, Offset = p.SignedOffset, Red = pad.IsReverse, Pattern = pad.IsReverse ? "R" : "Y" });
            }
            var groups = new List<List<Candidate>>();
            foreach (var candidate in candidates.OrderBy(c => c.Distance))
            {
                var group = groups.LastOrDefault();
                var profile = candidate.Settings;
                bool adjacent = group != null && group.All(c => c.Row != null) && candidate.Row != null
                    && group.All(c => c.Settings == profile)
                    && Mathf.Abs(candidate.Distance - group[0].Distance) <= profile.mergeDistance
                    && group.Any(c => Mathf.Abs(candidate.Offset - c.Offset) > profile.tileSize
                        && Mathf.Abs(candidate.Offset - c.Offset) <= (Width(candidate.Count, profile) + Width(c.Count, profile)) * .5f + profile.mergeGapTolerance);
                if (adjacent) group.Add(candidate);
                else groups.Add(new List<Candidate> { candidate });
            }
            // Validate every proposed area before modifying any authored object.
            foreach (var group in groups)
            {
                int count = group.Sum(c => c.Count);
                float distance = group.Sum(c => c.Distance * c.Count) / count;
                float offset = group.Sum(c => c.Offset * c.Count) / count;
                ResolvePlacement(count, ref distance, offset, group[0].Settings);
            }
            RiverBoostSetup.PreparePrefabs();
            Transform parent = candidates.Where(c => c.Source.parent != null).GroupBy(c => c.Source.parent)
                .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            if (parent == null)
            {
                var container = new GameObject("River Boost Areas");
                Undo.RegisterCreatedObjectUndo(container, "Create boost area container");
                parent = container.transform;
            }
            int index = 0;
            foreach (var group in groups)
            {
                int count = group.Sum(c => c.Count);
                float distance = group.Sum(c => c.Distance * c.Count) / count;
                float offset = group.Sum(c => c.Offset * c.Count) / count;
                float originalDistance = distance;
                var profile = group[0].Settings;
                Vector3 originalPosition = Vector3.zero;
                foreach (var source in group) originalPosition += source.Position * (source.Count / (float)count);
                var first = group.OrderBy(c => c.Offset).First();
                var row = group.FirstOrDefault(c => c.Row != null)?.Row;
                if (row == null)
                {
                    var host = new GameObject("River boost area");
                    Undo.RegisterCreatedObjectUndo(host, "Expand boost placement marker");
                    row = Undo.AddComponent<RiverBoostRow>(host);
                }
                Undo.SetTransformParent(row.transform, parent, "Group boost areas");
                Undo.RecordObject(row, "Configure boost area");
                row.Configure(first.Red, profile);
                // Keep every authored lane direction (merged sources in lateral order) so re-arranging never restores the alternating layout.
                row.SetLanePattern(group.Count == 1 ? group[0].Pattern : string.Concat(group.OrderBy(c => c.Offset).Select(c => c.Pattern)));
                var tile = AssetDatabase.LoadAssetAtPath<GameObject>(RiverBoostSetup.PrefabPath);
                while (row.Lanes.Length < count)
                {
                    var added = (GameObject)PrefabUtility.InstantiatePrefab(tile, row.transform);
                    Undo.RegisterCreatedObjectUndo(added, "Add standard boost lane");
                }
                foreach (var source in group)
                    if (source.Source != row.transform) Undo.DestroyObjectImmediate(source.Source.gameObject);
                float fittedOffset = ResolvePlacement(count, ref distance, offset, profile);
                row.transform.position = MoveOnCourse(originalPosition, originalDistance, offset, distance, fittedOffset);
                Arrange(row, true);
                Undo.RecordObject(row.gameObject, "Name boost area");
                row.name = $"BoostArea_{++index:00}_{count}_{row.Pattern}";
                Record(row.gameObject);
            }
            Verify();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        private static float Width(int count, RiverBoostSettings settings) => count * settings.tileSize + (count - 1) * settings.gap;

        private static Vector3 MoveOnCourse(Vector3 position, float oldDistance, float oldOffset, float distance, float offset)
        {
            // Apply only the required correction. Re-projecting the position itself causes cumulative drift on curves.
            Vector3 before = TropicalRiverCourse.CenterAtDistance(oldDistance)
                + TropicalRiverCourse.Right(TropicalRiverCourse.ParameterAtDistance(oldDistance)) * oldOffset;
            Vector3 after = TropicalRiverCourse.CenterAtDistance(distance)
                + TropicalRiverCourse.Right(TropicalRiverCourse.ParameterAtDistance(distance)) * offset;
            return position + (after - before);
        }

        public static void SetLaneCount(RiverBoostRow row, int count)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            var tile = AssetDatabase.LoadAssetAtPath<GameObject>(RiverBoostSetup.PrefabPath);
            while (row.Lanes.Length < count)
            {
                var lane = (GameObject)PrefabUtility.InstantiatePrefab(tile, row.transform);
                Undo.RegisterCreatedObjectUndo(lane, "Add boost lane");
            }
            while (row.Lanes.Length > count) Undo.DestroyObjectImmediate(row.Lanes.Last().gameObject);
            Arrange(row, true);
        }

        /// <summary>Sets a row's lane directions (one Y/R letter per lane), adds or removes lanes to match, and fits it to the river again.</summary>
        public static void ApplyLanePattern(RiverBoostRow row, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) throw new ArgumentException("A lane pattern needs at least one lane.", nameof(pattern));
            Undo.RecordObject(row, "Set boost lane pattern");
            row.SetLanePattern(pattern);
            SetLaneCount(row, pattern.Length);
        }

        private static float ResolvePlacement(int count, ref float distance, float desired, RiverBoostSettings settings)
        {
            try { return ResolveOffset(count, distance, desired, settings); }
            catch (InvalidOperationException)
            {
                float step = settings.tileSize / settings.surfaceGrid;
                for (float shift = step; shift <= settings.maximumRouteAdjustment; shift += step)
                foreach (float sign in new[] { 1f, -1f })
                {
                    float candidate = Mathf.Clamp(distance + sign * shift, 0f, TropicalRiverCourse.ApproximateLength);
                    try
                    {
                        float offset = ResolveOffset(count, candidate, desired, settings);
                        distance = candidate;
                        return offset;
                    }
                    catch (InvalidOperationException) { }
                }
                throw;
            }
        }

        private static float ResolveOffset(int count, float distance, float desired, RiverBoostSettings settings)
        {
            float halfWidth = TropicalRiverCourse.HalfWidth(TropicalRiverCourse.ParameterAtDistance(distance));
            float available = halfWidth - Width(count, settings) * .5f - settings.bankMargin;
            if (available < 0f) throw new InvalidOperationException($"{distance:F1}m: {count} standard tiles exceed the river width.");
            float target = Mathf.Clamp(desired, -available, available);
            if (Fits(count, distance, target, settings)) return target;
            if (!Fits(count, distance, 0f, settings)) throw new InvalidOperationException($"{distance:F1}m: tile corners would overlap the bank.");
            float low = 0f, high = 1f;
            for (int i = 0; i < 24; i++)
            {
                float middle = (low + high) * .5f;
                if (Fits(count, distance, target * middle, settings)) low = middle;
                else high = middle;
            }
            return target * low;
        }

        private static bool Fits(int count, float distance, float offset, RiverBoostSettings settings)
        {
            float t = TropicalRiverCourse.ParameterAtDistance(distance);
            Vector3 centre = TropicalRiverCourse.CenterAtDistance(distance);
            Vector3 right = TropicalRiverCourse.Right(t), forward = TropicalRiverCourse.Tangent(t);
            for (int lane = 0; lane < count; lane++)
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
            {
                float side = offset + (lane - (count - 1) * .5f) * (settings.tileSize + settings.gap) + x * settings.tileSize * .5f;
                var projection = TropicalRiverCourse.Project(centre + right * side + forward * (z * settings.tileSize * .5f));
                if (Mathf.Abs(projection.SignedOffset) + settings.bankMargin > TropicalRiverCourse.HalfWidth(projection.Parameter)) return false;
            }
            return true;
        }

        public static void Arrange(RiverBoostRow row, bool fit)
        {
            if (row.Settings == null) row.Configure(row.StartsWithRed, RiverBoostSetup.GetSettings());
            row.Settings.Validate();
            Undo.RecordObjects(row.GetComponentsInChildren<Component>(true), "Fit river boost area");
            row.transform.localScale = Vector3.one;
            row.Arrange();
            if (fit && row.gameObject.scene.IsValid() && PrefabStageUtility.GetPrefabStage(row.gameObject) == null)
            {
                var p = TropicalRiverCourse.Project(row.transform.position);
                float distance = p.Distance;
                float offset = ResolvePlacement(row.Lanes.Length, ref distance, p.SignedOffset, row.Settings);
                float t = TropicalRiverCourse.ParameterAtDistance(distance);
                Vector3 centre = MoveOnCourse(row.transform.position, p.Distance, p.SignedOffset, distance, offset);
                centre.y = TropicalRiverCourse.Project(centre).SurfaceHeight + row.SurfaceClearance;
                row.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(TropicalRiverCourse.Tangent(t)));
                foreach (var pad in row.Lanes) FitSurface(pad, row.Settings);
            }
            foreach (var component in row.GetComponentsInChildren<Component>(true)) Record(component);
            if (row.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(row.gameObject.scene);
        }

        private static void FitSurface(RiverBoostPad pad, RiverBoostSettings settings)
        {
            if (!AssetDatabase.IsValidFolder(SurfaceFolder)) AssetDatabase.CreateFolder(RiverBoostSetup.Folder, "Surfaces");
            var filter = pad.GetComponentInChildren<MeshFilter>();
            filter.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            filter.transform.localScale = Vector3.one;
            Mesh mesh = RiverBoostSetup.CreateTileMesh(settings);
            Vector3[] vertices = mesh.vertices;
            var flow = new Vector2[vertices.Length];
            var origin = TropicalRiverCourse.Project(pad.transform.position);
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 world = filter.transform.TransformPoint(vertices[i]);
                var p = TropicalRiverCourse.Project(world);
                world.y = p.SurfaceHeight + settings.surfaceClearance;
                vertices[i] = filter.transform.InverseTransformPoint(world);
                flow[i] = new Vector2((p.SignedOffset - origin.SignedOffset) / settings.tileSize + .5f,
                    (p.Distance - origin.Distance) / settings.tileSize + .5f);
            }
            mesh.vertices = vertices;
            mesh.uv2 = flow;
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            string path = AssetDatabase.GetAssetPath(filter.sharedMesh);
            if (!path.StartsWith(SurfaceFolder + "/", StringComparison.Ordinal))
                path = AssetDatabase.GenerateUniqueAssetPath(SurfaceFolder + "/BoostSurface.asset");
            mesh.name = Path.GetFileNameWithoutExtension(path);
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved == null) { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
            else { EditorUtility.CopySerialized(mesh, saved); Object.DestroyImmediate(mesh); }
            filter.sharedMesh = saved;
            var trigger = pad.GetComponent<BoxCollider>();
            trigger.center = new Vector3(0f, saved.bounds.center.y - settings.surfaceClearance, 0f);
            trigger.size = new Vector3(settings.tileSize, Mathf.Max(settings.triggerHeight, saved.bounds.size.y + settings.triggerHeight), settings.tileSize);
            Record(filter);
            Record(trigger);
        }

        public static void Verify()
        {
            var report = new StringBuilder("area,lanes,pattern,route_m,lateral_m,river_width_m,min_water_clearance_m,max_water_clearance_m,min_bank_clearance_m\n");
            foreach (var row in Object.FindObjectsByType<RiverBoostRow>().OrderBy(r => TropicalRiverCourse.Project(r.transform.position).Distance))
            {
                if (row.Settings == null) throw new InvalidOperationException(row.name + ": missing settings.");
                row.Settings.Validate();
                float minimum = float.PositiveInfinity, maximum = float.NegativeInfinity, bank = float.PositiveInfinity;
                var pads = row.Lanes;
                if (row.LanePattern.Length != 0 && row.LanePattern.Length != pads.Length)
                    throw new InvalidOperationException(row.name + ": lane pattern " + row.LanePattern + " does not match " + pads.Length + " lanes.");
                for (int lane = 0; lane < pads.Length; lane++)
                {
                    var pad = pads[lane];
                    bool reverse = row.IsReverseLane(lane);
                    if (pad.IsReverse != reverse || pad.name != RiverBoostRow.LaneName(lane, reverse))
                        throw new InvalidOperationException(row.name + ": inconsistent lane name or direction.");
                    float x = (lane - (pads.Length - 1) * .5f) * (row.TileSize + row.Gap);
                    if ((pad.transform.localPosition - Vector3.right * x).sqrMagnitude > .000001f || pad.Settings != row.Settings)
                        throw new InvalidOperationException(row.name + ": inconsistent lane settings or spacing.");
                    var filter = pad.GetComponentInChildren<MeshFilter>();
                    var vertices = filter.sharedMesh.vertices;
                    var flow = filter.sharedMesh.uv2;
                    if (flow.Length != vertices.Length) throw new InvalidOperationException(row.name + ": missing route UVs.");
                    var origin = TropicalRiverCourse.Project(pad.transform.position);
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 point = filter.transform.TransformPoint(vertices[i]);
                        var p = TropicalRiverCourse.Project(point);
                        float height = point.y - p.SurfaceHeight;
                        float margin = TropicalRiverCourse.HalfWidth(p.Parameter) - Mathf.Abs(p.SignedOffset);
                        minimum = Mathf.Min(minimum, height); maximum = Mathf.Max(maximum, height); bank = Mathf.Min(bank, margin);
                        var expected = new Vector2((p.SignedOffset - origin.SignedOffset) / row.TileSize + .5f, (p.Distance - origin.Distance) / row.TileSize + .5f);
                        if (Mathf.Abs(height - row.SurfaceClearance) > row.Settings.surfaceTolerance || margin + .001f < row.Settings.bankMargin
                            || (flow[i] - expected).sqrMagnitude > .000001f)
                            throw new InvalidOperationException(row.name + ": invalid water clearance, bank margin or arrow route UVs.");
                    }
                }
                var centre = TropicalRiverCourse.Project(row.transform.position);
                report.AppendLine(FormattableString.Invariant($"{row.name},{pads.Length},{row.Pattern},{centre.Distance:F3},{centre.SignedOffset:F3},{2 * TropicalRiverCourse.HalfWidth(centre.Parameter):F3},{minimum:F4},{maximum:F4},{bank:F4}"));
            }
            if (Object.FindObjectsByType<RiverBoostPad>().Any(p => p.GetComponentInParent<RiverBoostRow>() == null))
                throw new InvalidOperationException("Unprocessed single-tile placement markers remain.");
            Directory.CreateDirectory(RiverBoostSetup.ReportFolder);
            File.WriteAllText(RiverBoostSetup.ReportFolder + "/placement.csv", report.ToString());
        }

        private static void Record(Object value)
        {
            EditorUtility.SetDirty(value);
            if (PrefabUtility.IsPartOfPrefabInstance(value)) PrefabUtility.RecordPrefabInstancePropertyModifications(value);
        }
    }
}
