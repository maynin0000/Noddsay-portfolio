using System.Collections.Generic;
using System.Linq;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    // Widens the figure-eight road in the open desert scene after DesertLoopCourse.HalfWidth grew past the 9 m the
    // course was built with, without re-running the course builders (they would reset the start line, the treasure
    // cavern and other hand edits):
    // - the deck source that DesertGroundedOasisBuilder reuses is rebuilt at the new width;
    // - the cavern (dome, buried shell and everything inside) is spread apart along the lane by the width change, so each
    //   object keeps its place relative to the lane, the walls and the roof; the sand over it is lifted to match;
    // - the entrance and exit facades open up to the new lane;
    // - lane obstacle chests move out until they block one side again, and lane-side pieces follow the ramps.
    // Then run DesertGroundedOasisBuilder.Apply to regenerate terrain, deck, banks and shoulders (it saves the scene).
    public static class DesertRoadWidening
    {
        private const string Grounded = "Assets/_Project/Art/Maps/DesertCarpet/Grounded/";
        private const string Cavern = "Assets/_Project/Art/Maps/DesertCarpet/Underground/Cavern/";
        private const string RootName = "Desert underground | grand treasure cavern";
        private const string MarkerName = "Road widened in place";
        private const float BuiltHalfWidth = 9f, CaveStart = 45f, CaveEnd = 265f;
        // DesertCarpetController: hull 4.6 m wide, carpet centre kept within Width - 2.5 of the centre line.
        private const float HullHalf = 2.3f, LaneMargin = 2.5f;
        // DesertUndergroundBuilder.BuildPortals maps the facade opening (|z| = 2 in the palace model) to 9.08 m.
        private const float BuiltAperture = 6.4f + 1.2f / 4.3f * 9.6f;

        [MenuItem("noddsay/Sandbox/Widen Desert Road In Place")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new System.InvalidOperationException("Exit Play mode first.");
            float delta = DesertLoopCourse.HalfWidth - BuiltHalfWidth;
            if (delta <= 0) throw new System.InvalidOperationException("DesertLoopCourse.HalfWidth is not wider than the built 9 m road.");
            var root = GameObject.Find(RootName);
            if (!root) throw new System.InvalidOperationException("Treasure cavern not found: " + RootName);
            if (root.transform.Find(MarkerName)) throw new System.InvalidOperationException("The road was already widened; restore the backup to widen it again.");
            Undo.IncrementCurrentGroup(); Undo.SetCurrentGroupName("Widen desert road"); int group = Undo.GetCurrentGroup();

            RebuildDeckSource();
            var dome = root.transform.Find("Cavern shell/Cavern rock dome").gameObject;
            var shell = root.transform.Find("Cavern shell/Cavern buried shell").gameObject;
            var domeMesh = dome.GetComponent<MeshFilter>().sharedMesh;
            SpreadMesh(domeMesh, dome.transform, delta);
            var domeSource = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(Cavern + "CavernDome.asset");
            if (domeSource && domeSource != domeMesh) SpreadMesh(domeSource, dome.transform, delta);
            SpreadMesh(shell.GetComponent<MeshFilter>().sharedMesh, shell.transform, delta);
            int lifted = LiftSand(delta);
            int lips = ClearPortalLips();
            int moved = SpreadContent(root.transform, delta);
            WidenFacades();
            DesertTreasureCaveBuilder.ClearRoofIntrusions(dome);
            string lane = ClearLane(root.transform);

            var marker = new GameObject(MarkerName); marker.transform.SetParent(root.transform, false);
            Undo.RegisterCreatedObjectUndo(marker, "Widen desert road");
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(root.scene); AssetDatabase.SaveAssets();
            Debug.Log($"[RoadWidening] half-width {BuiltHalfWidth} -> {DesertLoopCourse.HalfWidth}: sand lifted {lifted} vertices, " +
                $"portal lip triangles cut {lips}, cavern objects moved {moved}; {lane}. Next: DesertGroundedOasisBuilder.Apply.");
        }

        // Just outside each cave mouth, sand triangles join the hill over the portal (about 10 m up) to the road two metres
        // further out, leaving a slanted lip over the lane edges that stops a carpet. Cut the triangles that reach into the
        // lane's space there; the facade stands in front of the hill face.
        [MenuItem("noddsay/Sandbox/Clear Cave Portal Lips")]
        public static int ClearPortalLips()
        {
            var ground = GameObject.Find("Sand road and sculpted dunes").transform;
            var source = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(Grounded + "SourceCavernDunes.asset");
            var vertices = source.vertices; var triangles = source.triangles; var kept = new List<int>(triangles.Length); int cut = 0;
            for (int t = 0; t < triangles.Length; t += 3)
            {
                Vector3 a = ground.TransformPoint(vertices[triangles[t]]), b = ground.TransformPoint(vertices[triangles[t + 1]]),
                    c = ground.TransformPoint(vertices[triangles[t + 2]]);
                float across = Across((a + b + c) / 3, out float distance, out float legacy);
                bool atMouth = (legacy > CaveStart - 4 && legacy < CaveStart + 3) || (legacy > CaveEnd - 3 && legacy < CaveEnd + 4);
                float road = DesertLoopCourse.At(distance).y, low = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), high = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                // Only the slanted ones hanging from the hill (a corner well above a carpet, another down at rider height);
                // the low banks beside the road stay.
                if (atMouth && Mathf.Abs(across) < DesertLoopCourse.HalfWidth + 1.5f && low < road + 3.5f && high > road + 4.5f) { cut++; continue; }
                kept.Add(triangles[t]); kept.Add(triangles[t + 1]); kept.Add(triangles[t + 2]);
            }
            if (cut > 0) { source.SetTriangles(kept, 0); EditorUtility.SetDirty(source); AssetDatabase.SaveAssets(); }
            Debug.Log($"[RoadWidening] cave portal lip triangles cut: {cut}");
            return cut;
        }

        // ---------------- geometry along the cave branch ----------------
        // Signed horizontal offset of p from the cave branch (legacy 30..280), with its course and legacy distance.
        private static float Across(Vector3 p, out float distance, out float legacy)
        {
            float best = float.MaxValue, across = 0; distance = 0; legacy = CaveStart;
            for (int i = 0; i < DesertLoopCourse.Samples; i++)
            {
                if (DesertLoopCourse.LegacyDistances[i + 1] < 30 || DesertLoopCourse.LegacyDistances[i] > 280) continue;
                Vector3 a = DesertLoopCourse.Points[i], v = DesertLoopCourse.Points[i + 1] - a;
                float t = Mathf.Clamp01(((p.x - a.x) * v.x + (p.z - a.z) * v.z) / (v.x * v.x + v.z * v.z));
                Vector3 q = a + v * t;
                float sq = (p.x - q.x) * (p.x - q.x) + (p.z - q.z) * (p.z - q.z);
                if (sq >= best) continue;
                best = sq;
                distance = Mathf.Lerp(DesertLoopCourse.Distances[i], DesertLoopCourse.Distances[i + 1], t);
                legacy = Mathf.Lerp(DesertLoopCourse.LegacyDistances[i], DesertLoopCourse.LegacyDistances[i + 1], t);
                across = Vector3.Dot(p - q, DesertLoopCourse.Right(distance));
            }
            return across;
        }

        // p moved away from the lane centre by delta: a strip of 2*delta inserted along the cave, faded out beyond its mouths.
        private static Vector3 Spread(Vector3 p, float delta)
        {
            float across = Across(p, out float distance, out float legacy);
            float weight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(CaveStart - 10, CaveStart, legacy))
                * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(CaveEnd, CaveEnd + 10, legacy)));
            if (Mathf.Abs(across) < 1e-3f || weight <= 0) return p;
            return p + DesertLoopCourse.Right(distance) * (Mathf.Sign(across) * delta * weight);
        }

        private static float RoadHeight(float distance) => DesertLoopCourse.At(distance).y + .09f;
        private static Vector3 RoadUp(float distance) => Vector3.Cross(DesertLoopCourse.Tangent(distance), DesertLoopCourse.Right(distance)).normalized;

        // ---------------- deck ----------------
        // DesertGroundedOasisBuilder lowers a cached copy of the original deck through the oasis; give it the wide one.
        private static void RebuildDeckSource()
        {
            var saved = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(Grounded + "SourceRoad0.asset");
            if (!saved) throw new System.InvalidOperationException("Missing " + Grounded + "SourceRoad0.asset");
            var ribbon = DesertEightBuilder.Ribbon(0);
            saved.Clear(); saved.indexFormat = ribbon.indexFormat;
            saved.vertices = ribbon.vertices; saved.uv = ribbon.uv; saved.subMeshCount = ribbon.subMeshCount;
            for (int sub = 0; sub < ribbon.subMeshCount; sub++) saved.SetTriangles(ribbon.GetTriangles(sub), sub, false);
            saved.RecalculateNormals(); saved.RecalculateBounds();
            EditorUtility.SetDirty(saved); Object.DestroyImmediate(ribbon);
        }

        // ---------------- cavern ----------------
        // In place, so the asset keeps its GUID. Normals stay (the shape only gains a flat strip at the centre); the
        // planar uv0 the cavern builder gives these meshes is re-projected, uv2/uv3 of the entrance blend stay on their vertices.
        private static void SpreadMesh(UnityEngine.Mesh mesh, Transform owner, float delta)
        {
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = owner.InverseTransformPoint(Spread(owner.TransformPoint(vertices[i]), delta));
            mesh.vertices = vertices;
            mesh.uv = vertices.Select(v => { var w = owner.TransformPoint(v); return new Vector2(w.x, w.z) * .25f; }).ToArray();
            mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
        }

        // The sand source DesertGroundedOasisBuilder grounds: lifted over the spread roof and shell, normals redone where it moved.
        private static int LiftSand(float delta)
        {
            var ground = GameObject.Find("Sand road and sculpted dunes").transform;
            var source = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(Grounded + "SourceCavernDunes.asset");
            if (!source) throw new System.InvalidOperationException("Missing " + Grounded + "SourceCavernDunes.asset");
            var before = source.vertices; var vertices = source.vertices;
            int lifted = DesertTreasureCaveBuilder.LiftSand(ground, source, vertices, delta);
            if (lifted == 0) return 0;
            var copy = Object.Instantiate(source); copy.vertices = vertices; copy.RecalculateNormals();
            var normals = source.normals; var fresh = copy.normals; var triangles = source.triangles;
            for (int t = 0; t < triangles.Length; t += 3)
            {
                if (vertices[triangles[t]] == before[triangles[t]] && vertices[triangles[t + 1]] == before[triangles[t + 1]]
                    && vertices[triangles[t + 2]] == before[triangles[t + 2]]) continue;
                for (int k = 0; k < 3; k++) normals[triangles[t + k]] = fresh[triangles[t + k]];
            }
            Object.DestroyImmediate(copy);
            source.vertices = vertices; source.normals = normals; source.RecalculateBounds(); EditorUtility.SetDirty(source);
            return lifted;
        }

        // Every placed object of the cavern (heaps, chests, rocks, lights, shafts...) moves out with the walls.
        private static int SpreadContent(Transform root, float delta)
        {
            int moved = 0;
            foreach (Transform group in root)
            {
                if (group.name == "Cavern shell" || group.name == MarkerName) continue;
                foreach (Transform item in group)
                {
                    var heap = item.GetComponent<PharaohCoinHoard>();
                    if (heap && heap.shape == PharaohCoinHoard.Shape.Road) continue;
                    var to = Spread(item.position, delta);
                    if ((to - item.position).sqrMagnitude < 1e-6f) continue;
                    Move(item, to - item.position); moved++;
                }
            }
            return moved;
        }

        private static void Move(Transform t, Vector3 by)
        {
            Undo.RecordObject(t, "Widen desert road");
            t.position += by;
            if (PrefabUtility.IsPartOfPrefabInstance(t)) PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        }

        // ---------------- facades ----------------
        // The opening grows to the new lane plus 1 m (the hull reaches Width - 0.2 m when yawed); the lintel stretches, the jambs move out.
        private static void WidenFacades()
        {
            float grow = DesertLoopCourse.HalfWidth + 1f - BuiltAperture;
            foreach (bool entry in new[] { true, false })
            {
                var go = GameObject.Find(entry ? "Deep entrance facade" : "Deep exit facade");
                if (!go) throw new System.InvalidOperationException("Missing cave facade");
                float d = DesertLoopCourse.FromLegacy(entry ? CaveStart : CaveEnd);
                Vector3 centre = DesertLoopCourse.At(d), right = DesertLoopCourse.Right(d);
                var mesh = go.GetComponent<MeshFilter>().sharedMesh; var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var w = go.transform.TransformPoint(vertices[i]);
                    float s = Vector3.Dot(w - centre, right), a = Mathf.Abs(s);
                    float to = a <= 6.4f ? a * (6.4f + grow) / 6.4f : a + grow;
                    vertices[i] = go.transform.InverseTransformPoint(w + right * (Mathf.Sign(s) * (to - a)));
                }
                mesh.vertices = vertices; mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
                var collider = go.GetComponent<MeshCollider>();
                if (collider) { Undo.RecordObject(collider, "Widen cave facade"); collider.sharedMesh = null; collider.sharedMesh = mesh; }
            }
        }

        // ---------------- lane ----------------
        // Obstacle chests out until a carpet hugging the wall can no longer slip past them, everything in the lane seated on
        // the road's own slope, and decor that would now stand in the lane without a collider taken out.
        private static string ClearLane(Transform root)
        {
            var heaps = root.GetComponentsInChildren<PharaohCoinHoard>().ToList();
            var gems = root.GetComponentsInChildren<Transform>().Where(t => t.name == "Glinting gem").ToList();
            int pushed = 0, seated = 0, retired = 0;
            foreach (var box in root.GetComponentsInChildren<BoxCollider>().Where(b => b.name == "Lane obstacle | treasure chest"))
            {
                var chest = box.transform; var centre = box.bounds.center;
                float across = Across(centre, out float d, out _); int side = across >= 0 ? 1 : -1;
                Vector3 right = DesertLoopCourse.Right(d), lineCentre = DesertLoopCourse.At(d);
                float outer = Corners(box).Max(c => side * Vector3.Dot(c - lineCentre, right));
                float need = DesertLoopCourse.Width(d) - LaneMargin - HullHalf + .3f;
                var spill = heaps.Where(h => h.name == "Lane obstacle | spilled coins").OrderBy(h => Flat(h.transform.position - centre)).FirstOrDefault();
                var near = gems.Where(g => Flat(g.position - centre) < 4f || (spill && Flat(g.position - spill.transform.position) < 3f)).ToList();
                if (need > outer)
                {
                    var by = right * (side * (need - outer));
                    Move(chest, by); if (spill) Move(spill.transform, by);
                    foreach (var g in near) Move(g, by);
                    pushed++;
                }
                // Tilt onto the ramp about the middle of its collider's lowest face (the prefab's own axes are not
                // necessarily upright), then rest that face on the road.
                var up = RoadUp(d); var tilt = Quaternion.FromToRotation(Vector3.up, up);
                Vector3 bottom = BottomFace(box);
                Undo.RecordObject(chest, "Seat lane obstacle");
                chest.SetPositionAndRotation(bottom + tilt * (chest.position - bottom), tilt * chest.rotation);
                bottom = BottomFace(box);
                Across(bottom, out float db, out _);
                chest.position += Vector3.up * (RoadHeight(db) - bottom.y);
                if (PrefabUtility.IsPartOfPrefabInstance(chest)) PrefabUtility.RecordPrefabInstancePropertyModifications(chest);
            }
            foreach (var heap in heaps.Where(h => h.name == "Lane edge coins" || h.name == "Lane obstacle | spilled coins"))
            {
                var t = heap.transform; Across(t.position, out float d, out _);
                Undo.RecordObject(t, "Seat lane coins");
                t.rotation = Quaternion.FromToRotation(Vector3.up, RoadUp(d)) * t.rotation;
                t.position = new Vector3(t.position.x, RoadHeight(d) - .05f, t.position.z);
                seated++;
            }
            foreach (var gem in gems)
            {
                float across = Across(gem.position, out float d, out _);
                if (Mathf.Abs(across) > DesertLoopCourse.Width(d) + .5f) continue;
                Undo.RecordObject(gem, "Seat lane gem");
                gem.position = new Vector3(gem.position.x, RoadHeight(d) - gem.localScale.x * .2f, gem.position.z);
                seated++;
            }
            // Golden urns are tall and have no collider: one standing in the lane would be driven straight through.
            foreach (var urn in root.GetComponentsInChildren<Transform>().Where(t => t.name == "Hoard | golden urn"))
            {
                var b = BoundsOf(urn); float across = Across(b.center, out float d, out _); int side = across >= 0 ? 1 : -1;
                Vector3 right = DesertLoopCourse.Right(d), lineCentre = DesertLoopCourse.At(d);
                float inner = BoxCorners(b).Min(c => side * Vector3.Dot(c - lineCentre, right));
                if (inner >= DesertLoopCourse.Width(d) + 1f) continue;
                Undo.RecordObject(urn.gameObject, "Retire urn in lane"); urn.gameObject.SetActive(false); retired++;
                Debug.Log($"[RoadWidening] retired {urn.name} at {urn.position}: inner edge {inner:F2} m inside lane {DesertLoopCourse.Width(d):F1} m");
            }
            return $"obstacles pushed {pushed}, lane pieces seated {seated}, urns retired {retired}";
        }

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private static IEnumerable<Vector3> Corners(BoxCollider box)
        {
            for (int i = 0; i < 8; i++)
                yield return box.transform.TransformPoint(box.center + Vector3.Scale(box.size * .5f,
                    new Vector3(i % 2 == 0 ? -1 : 1, i / 2 % 2 == 0 ? -1 : 1, i / 4 == 0 ? -1 : 1)));
        }

        private static Vector3 BottomFace(BoxCollider box)
        {
            var lowest = Corners(box).OrderBy(c => c.y).Take(4).ToList();
            return lowest.Aggregate(Vector3.zero, (sum, c) => sum + c) / 4;
        }

        private static IEnumerable<Vector3> BoxCorners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
                yield return new Vector3(i % 2 == 0 ? b.min.x : b.max.x, i / 2 % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z);
        }

        private static Bounds BoundsOf(Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
