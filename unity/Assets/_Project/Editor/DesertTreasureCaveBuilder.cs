using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Editor
{
    // Turns the narrow underground gallery into a wide treasure cavern: a rocky dome over the course,
    // heaps of pharaoh coins with chests and relics beside the lane, chests blocking the lane, crystals, braziers and light shafts.
    // Re-running replaces the previous cavern; the same seed gives the same layout.
    public static class DesertTreasureCaveBuilder
    {
        private const string Underground = "Assets/_Project/Art/Maps/DesertCarpet/Underground/";
        private const string Art = Underground + "Cavern/";
        private const string GalleryName = "Desert underground | long treasure gallery";
        private const string RootName = "Desert underground | grand treasure cavern";
        private const string SyntyProps = "Assets/Synty/PolygonGeneric/Prefabs/Props/SM_Gen_Prop_";
        private const string SyntyEnv = "Assets/Synty/PolygonGeneric/Prefabs/Environment/SM_Gen_Env_";
        private const string Chests = "Assets/POLY STYLE - Fantasy Treasure Chest/Fantasy Treasure Chest_URP/Prefabs/Chest/Treasure_Chest_";
        private const string Egypt = "Assets/CGM_EgyptPack/Prefabs/";
        private const float Start = 45f, End = 265f, Step = 1.25f;

        private static System.Random rng;
        private static readonly HashSet<Collider> MoundColliders = new HashSet<Collider>();
        private static Material rock, sand, path, coins, buriedCoins, statueGold, beam, fire;
        private static Material[] gemMats, crystalMats;
        private static Mesh[] crystalMeshes;
        private static Mesh gemMesh, shaftMesh;

        // kind: 0 hoard beside the lane, 1 featured under a light shaft, 2 gold mountain at the wall, 3 low border along the lane
        private sealed class Hoard { public float L, s, rx, rz, h; public int side, kind; }

        // ---------------- cross-section profile ----------------
        private static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));
        // The hall stays clear of L<106 and L>200, where the old dunes sit at the old lid height over the passages.
        private static float HallBlend(float L) => Smooth(106, 132, L) * (1 - Smooth(176, 200, L));
        private static float HalfWidth(float L) =>
            Mathf.Lerp(Mathf.Lerp(11, 14, Smooth(Start, Start + 10, L) * (1 - Smooth(End - 10, End, L))), 26, HallBlend(L));
        private static float Height(float L) => Mathf.Lerp(9.5f, 13.5f, HallBlend(L));
        private static float Power(float L) => Mathf.Lerp(5f, 2.6f, HallBlend(L));
        private static float Rough(float L) => Mathf.Lerp(.35f, 1.3f, HallBlend(L)) * Smooth(Start, Start + 12, L) * (1 - Smooth(End - 12, End, L));
        private static float Lane(float L) => DesertLoopCourse.Width(DesertLoopCourse.FromLegacy(L));

        private static float Roof(float L, float s)
        {
            float t = Mathf.Clamp01(Mathf.Abs(s) / HalfWidth(L)), n = Power(L);
            return Height(L) * Mathf.Pow(1 - Mathf.Pow(t, n), 1 / n);
        }

        // Over the passages the buried shell is the old gallery's flat 13.6 m wide, 10.5 m high lid, so it lines up with
        // the old terrain openings; the wider passage walls below it stay under the sand. The hall gets a dome-shaped shell.
        private static float OuterPower(float L) => Mathf.Lerp(20f, 3.2f, HallBlend(L));
        private static float OuterWidth(float L) => Mathf.Lerp(13.6f, HalfWidth(L) + 2.6f, HallBlend(L));
        private static float OuterHeight(float L) => Height(L) + 1f + Mathf.Max(0, Rough(L) - .35f);

        private static float ShellTop(float L, float s)
        {
            float w = OuterWidth(L), h = OuterHeight(L), n = OuterPower(L), t = Mathf.Abs(s) / w;
            return t >= 1 ? float.NegativeInfinity : FrameAt(L).p.y + h * Mathf.Pow(1 - Mathf.Pow(t, n), 1 / n);
        }

        private struct Frame { public Vector3 p, right, forward; }
        private static Frame FrameAt(float L)
        {
            float d = DesertLoopCourse.FromLegacy(L); var f = DesertLoopCourse.Tangent(d);
            return new Frame { p = DesertLoopCourse.At(d) + Vector3.up * .09f, right = DesertLoopCourse.Right(d),
                forward = new Vector3(f.x, 0, f.z).normalized };
        }

        private static Vector2 Arch(float w, float h, float n, float theta)
        {
            float c = Mathf.Cos(theta), s = Mathf.Sin(theta);
            return new Vector2(w * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2 / n), h * Mathf.Pow(Mathf.Abs(s), 2 / n));
        }

        private static float Noise(Vector3 w) =>
            (Mathf.PerlinNoise(w.x * .21f + 11, w.y * .23f + 3) + Mathf.PerlinNoise(w.z * .19f + 7, w.y * .17f + 19)
             + Mathf.PerlinNoise(w.x * .09f + w.z * .07f + 5, w.z * .11f - w.x * .05f + 2)) / 1.5f - 1f;

        private static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        private static bool Chance(float p) => rng.NextDouble() < p;
        private static T Pick<T>(IList<T> list) => list[rng.Next(list.Count)];

        // ---------------- mesh helpers ----------------
        private sealed class MeshBuilder
        {
            private readonly List<Vector3> v = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int>[] subs;
            public MeshBuilder(int count) { subs = new List<int>[count]; for (int i = 0; i < count; i++) subs[i] = new List<int>(); }
            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, float uvScale = 1)
            {
                int i = v.Count; v.Add(a); v.Add(b); v.Add(c);
                uv.Add(new Vector2(a.x, a.z) * uvScale); uv.Add(new Vector2(b.x, b.z) * uvScale); uv.Add(new Vector2(c.x, c.z) * uvScale);
                subs[sub].Add(i); subs[sub].Add(i + 1); subs[sub].Add(i + 2);
            }
            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetUVs(0, uv); m.subMeshCount = subs.Length;
                for (int i = 0; i < subs.Length; i++) m.SetTriangles(subs[i], i);
                m.RecalculateNormals(); m.RecalculateBounds(); return m;
            }
        }

        private static Mesh SaveMesh(Mesh mesh, string name)
        {
            string assetPath = Art + name + ".asset"; mesh.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (!existing) { AssetDatabase.CreateAsset(mesh, assetPath); return mesh; }
            // Overwrite through the Mesh API (CopySerialized left the dunes asset's vertices stale) and keep the asset GUID.
            existing.Clear(); existing.indexFormat = mesh.indexFormat;
            existing.SetVertices(mesh.vertices); existing.SetNormals(mesh.normals); existing.SetTangents(mesh.tangents); existing.SetUVs(0, mesh.uv);
            existing.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++) existing.SetTriangles(mesh.GetTriangles(i), i);
            existing.RecalculateBounds(); EditorUtility.SetDirty(existing); Object.DestroyImmediate(mesh); return existing;
        }

        private static Material Mat(string name, Color color, float smooth, Color glow, float ambient, Texture texture = null)
        {
            string assetPath = Art + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (!m) { m = new Material(Shader.Find("Noddsay/Desert/Underground Lit")); AssetDatabase.CreateAsset(m, assetPath); }
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smooth); m.SetColor("_EmissionColor", glow);
            m.SetFloat("_Ambient", ambient); m.SetFloat("_Pattern", 0); m.SetTexture("_BaseMap", texture);
            m.SetTextureScale("_BaseMap", Vector2.one); m.enableInstancing = true; EditorUtility.SetDirty(m); return m;
        }

        private static GameObject MeshObject(string name, Transform parent, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = materials; r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private static Bounds BoundsOf(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        // ---------------- cavern shell ----------------
        private static List<Vector2> Section(float L)
        {
            float w = HalfWidth(L), h = Height(L), n = Power(L), lane = Lane(L) + .6f;
            var pts = new List<Vector2>();
            for (int i = 0; i <= 4; i++) pts.Add(new Vector2(Mathf.Lerp(-w, -lane, i / 4f), 0));
            for (int i = 1; i <= 4; i++) pts.Add(new Vector2(Mathf.Lerp(-lane, lane, i / 4f), 0));
            for (int i = 1; i <= 4; i++) pts.Add(new Vector2(Mathf.Lerp(lane, w, i / 4f), 0));
            for (int k = 1; k < 30; k++) pts.Add(Arch(w, h, n, Mathf.PI * k / 30f));
            return pts;
        }

        private static void BuildShell(Transform parent)
        {
            var inner = new List<Vector3[]>(); var outer = new List<Vector3[]>();
            for (float L = Start; L <= End + .01f; L += Step)
            {
                var f = FrameAt(L); var pts = Section(L); var ring = new Vector3[pts.Count];
                float lane = Lane(L) + .6f;
                for (int j = 0; j < pts.Count; j++)
                {
                    var q = pts[j]; var world = f.p + f.right * q.x + Vector3.up * q.y;
                    if (j <= 12)
                    {
                        float edge = Smooth(lane, lane + 2.5f, Mathf.Abs(q.x));
                        ring[j] = world + Vector3.up * (Mathf.Max(0, Noise(world * 1.7f)) * .35f * edge);
                        continue;
                    }
                    var t = pts[(j + 1) % pts.Count] - pts[j - 1]; var inward = new Vector2(-t.y, t.x).normalized;
                    float push = Rough(L) * Noise(world) * Smooth(.2f, 1.6f, q.y);
                    ring[j] = world + (f.right * inward.x + Vector3.up * inward.y) * push;
                }
                inner.Add(ring);

                float wo = OuterWidth(L), ho = OuterHeight(L), no = OuterPower(L);
                var shell = new List<Vector3> { f.p + f.right * wo + Vector3.down * 1.5f };
                for (int k = 0; k <= 24; k++) { var a = Arch(wo, ho, no, Mathf.PI * k / 24f); shell.Add(f.p + f.right * a.x + Vector3.up * a.y); }
                shell.Add(f.p - f.right * wo + Vector3.down * 1.5f);
                outer.Add(shell.ToArray());
            }

            var cave = new MeshBuilder(3); // 0 sand, 1 rock, 2 lane path
            for (int i = 0; i + 1 < inner.Count; i++)
            {
                int n = inner[i].Length;
                for (int j = 0; j < n; j++)
                {
                    int k = (j + 1) % n; int sub = j < 12 ? (j >= 4 && j < 8 ? 2 : 0) : 1;
                    cave.Tri(sub, inner[i][j], inner[i + 1][j], inner[i][k], .25f);
                    cave.Tri(sub, inner[i][k], inner[i + 1][j], inner[i + 1][k], .25f);
                }
            }
            MeshObject("Cavern rock dome", parent, SaveMesh(cave.Build("CavernDome"), "CavernDome"), sand, rock, path);

            var skin = new MeshBuilder(1);
            for (int i = 0; i + 1 < outer.Count; i++)
                for (int j = 0; j + 1 < outer[i].Length; j++)
                {
                    skin.Tri(0, outer[i][j], outer[i][j + 1], outer[i + 1][j], .25f);
                    skin.Tri(0, outer[i][j + 1], outer[i + 1][j + 1], outer[i + 1][j], .25f);
                }
            var stone = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Maps/DesertCarpet/SphinxStationStone.mat");
            MeshObject("Cavern buried shell", parent, SaveMesh(skin.Build("CavernShell"), "CavernShell"), stone);
        }

        // ---------------- dunes above the dome ----------------
        private static float GroundY(MeshCollider ground, Vector3 p) =>
            ground.Raycast(new Ray(new Vector3(p.x, 500, p.z), Vector3.down), out var hit, 1000) ? hit.point.y : float.NaN;

        private static void LiftDunes()
        {
            var ground = GameObject.Find("Sand road and sculpted dunes");
            var filter = ground.GetComponent<MeshFilter>(); var collider = ground.GetComponent<MeshCollider>();
            var source = AssetDatabase.LoadAssetAtPath<Mesh>(Underground + "DeepDunes.asset");
            var vertices = source.vertices; int lifted = LiftSand(ground.transform, source, vertices, 0);
            // Sample prop footing on the dunes as currently rendered, before that asset is overwritten
            // (the scene collider may still hold older cooked data).
            var groups = SurfaceGroups();
            var probe = new GameObject("TEMP dunes probe") { hideFlags = HideFlags.HideAndDontSave };
            var probeCollider = probe.AddComponent<MeshCollider>(); probeCollider.sharedMesh = filter.sharedMesh;
            var before = groups.Select(g => GroundY(probeCollider, g[0].position)).ToList();
            Object.DestroyImmediate(probe);
            var mesh = Object.Instantiate(source); mesh.vertices = vertices; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            // Recalculated normals only where the sand moved: the old dunes carry the uncut mesh's smooth normals,
            // and recomputing them along the openings shades the opening edges into visible teeth.
            var normals = mesh.normals; var oldNormals = source.normals; var oldVertices = source.vertices; var tris = source.triangles;
            var touched = new bool[vertices.Length];
            for (int t = 0; t < tris.Length; t += 3)
                if (Enumerable.Range(0, 3).Any(k => vertices[tris[t + k]] != oldVertices[tris[t + k]]))
                    for (int k = 0; k < 3; k++) touched[tris[t + k]] = true;
            for (int i = 0; i < normals.Length; i++) if (!touched[i]) normals[i] = oldNormals[i];
            mesh.normals = normals;
            mesh = SaveMesh(mesh, "CavernDunes");

            // Props standing on the dunes ride up with the sand (re-assigning the collider forces it to re-cook).
            Undo.RecordObject(filter, "Cavern dunes"); Undo.RecordObject(collider, "Cavern dunes");
            filter.sharedMesh = mesh; collider.sharedMesh = null; collider.sharedMesh = mesh;
            int moved = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                float delta = GroundY(collider, groups[i][0].position) - before[i];
                // Only props seated on the sand follow it; ones already half-buried (old road columns) stay put.
                bool seated = Mathf.Abs(groups[i][0].position.y - before[i]) < 1.5f;
                if (!seated || float.IsNaN(delta) || Mathf.Abs(delta) < .02f) continue;
                Raise(groups[i], delta); moved++;
            }
            Debug.Log($"[TreasureCavern] dunes lifted {lifted} vertices, re-seated {moved} surface props");
        }

        // Sand over the cavern, in the ground's local space: pushed above the rock roof where it would hang into the
        // passages, and raised to cover the buried shell. widen > 0 evaluates the cavern as if spread apart by that much on
        // each side of the lane (DesertRoadWidening); 0 is the cavern as built. Returns the number of vertices moved.
        internal static int LiftSand(Transform ground, Mesh source, Vector3[] vertices, float widen)
        {
            int lifted = 0;
            // Vertices of the openings DesertUndergroundBuilder cut over the passages stay where they are,
            // so the shell lid keeps hiding the jagged opening edges.
            // Lifting fades in over 12 m away from those openings, like the old trench walls.
            Vector2Int Cell(Vector3 v) => new Vector2Int(Mathf.RoundToInt(v.x / 2), Mathf.RoundToInt(v.z / 2));
            var openingCells = new HashSet<Vector2Int>();
            var uncut = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Maps/DesertCarpet/Adventure/AdventureDunes.asset");
            if (uncut && uncut.vertexCount == source.vertexCount)
            {
                var uncutTris = uncut.triangles; var keptTris = source.triangles; int j = 0;
                for (int i = 0; i < uncutTris.Length; i += 3)
                {
                    if (j < keptTris.Length && uncutTris[i] == keptTris[j] && uncutTris[i + 1] == keptTris[j + 1] && uncutTris[i + 2] == keptTris[j + 2]) { j += 3; continue; }
                    for (int k = 0; k < 3; k++) openingCells.Add(Cell(vertices[uncutTris[i + k]]));
                }
            }
            else Debug.LogWarning("[TreasureCavern] uncut dunes not found; opening edges may show above the lid");
            float OpeningDistance(Vector3 v)
            {
                var c = Cell(v); float best = 99;
                for (int dx = -6; dx <= 6; dx++) for (int dz = -6; dz <= 6; dz++)
                    if (openingCells.Contains(new Vector2Int(c.x + dx, c.y + dz))) best = Mathf.Min(best, 2 * Mathf.Sqrt(dx * dx + dz * dz));
                return best;
            }

            for (int i = 0; i < vertices.Length; i++)
            {
                var world = ground.TransformPoint(vertices[i]);
                float legacy = DesertUndergroundBuilder.LegacyProjection(world, out _, out float side);
                if (legacy < Start || legacy > End) continue;
                // A cavern spread apart by `widen` has, at this offset, the roof and shell found `widen` closer to the lane.
                float across = Mathf.Abs(side), core = Mathf.Max(0, across - widen);
                // Sand dipping toward the openings would hang into the wider passages; push only that sand above the rock roof.
                float aboveRoof = FrameAt(legacy).p.y + Roof(legacy, core) + Rough(legacy) + .5f;
                if (across < HalfWidth(legacy) + widen + .5f && world.y < aboveRoof)
                {
                    world.y = aboveRoof; vertices[i] = ground.InverseTransformPoint(world); lifted++;
                }
                float openingDistance = OpeningDistance(vertices[i]);
                if (openingDistance < 1) continue;
                // Where the shell is no taller than the old gallery lid (10.5 m, 13.5 m wide), the old dunes already fit it;
                // lifting there would hide the lid's smooth outline and expose the jagged opening edges instead.
                float oldLid = across <= 13.5f + widen ? FrameAt(legacy).p.y + 10.5f : float.NegativeInfinity;
                if (ShellTop(legacy, core) <= oldLid + .05f && HallBlend(legacy) < .05f) continue;
                // Cover the shell; over the hall, ease back down to the old dunes instead of stepping along the 2 m grid.
                float w = OuterWidth(legacy) + widen;
                float apron = FrameAt(legacy).p.y + (OuterHeight(legacy) + .6f) * (1 - Smooth(w - 1, w + 10, across)) * HallBlend(legacy);
                float need = Mathf.Max(ShellTop(legacy, core) + .6f, apron);
                float weight = Smooth(Start + 3, Start + 12, legacy) * (1 - Smooth(End - 12, End - 3, legacy)) * Smooth(1f, 12f, openingDistance);
                if (world.y >= need || weight <= 0) continue;
                world.y = Mathf.Lerp(world.y, need, weight); vertices[i] = ground.InverseTransformPoint(world); lifted++;
            }
            return lifted;
        }

        // Surface props, with multi-part monuments (obelisk, columns) grouped so they move as one.
        private static List<List<Transform>> SurfaceGroups()
        {
            var world = GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform;
            var all = new List<Transform>();
            foreach (var group in new[] { world, world.Find("Desert village | settlements beside the road"), world.Find("Desert dressing | layered oasis borders") })
                if (group) foreach (Transform t in group) all.Add(t);
            var groups = new List<List<Transform>>();
            foreach (var t in all)
            {
                if (!(t.name.StartsWith("Desert asset |") || t.name.StartsWith("Oasis layer |") || t.name.StartsWith("Village |")
                    || t.name == "Obelisk plinth" || t.name == "Column foot")) continue;
                var parts = new List<Transform> { t };
                if (t.name == "Obelisk plinth")
                    parts.AddRange(all.Where(o => (o.name == "Inscribed obelisk" || o.name == "Lapis inscription") && Flat(o.position - t.position) < 3.5f));
                if (t.name == "Column foot")
                    parts.AddRange(all.Where(o => (o.name == "Ancient sandstone column" || o.name == "Lapis column collar" || o.name == "Column crown") && Flat(o.position - t.position) < 1.5f));
                groups.Add(parts);
            }
            // Some old road columns lost their foot; group each with its own collar and crown.
            var claimed = new HashSet<Transform>(groups.SelectMany(g => g));
            foreach (var t in all.Where(o => o.name == "Ancient sandstone column" && !claimed.Contains(o)).ToList())
            {
                var parts = new List<Transform> { t };
                parts.AddRange(all.Where(o => (o.name == "Lapis column collar" || o.name == "Column crown") && !claimed.Contains(o) && Flat(o.position - t.position) < 1.5f));
                foreach (var p in parts) claimed.Add(p);
                groups.Add(parts);
            }
            return groups;
        }

        private static void Raise(List<Transform> parts, float delta)
        {
            foreach (var t in parts) { Undo.RecordObject(t, "Lift dune props"); t.position += Vector3.up * delta; PrefabUtility.RecordPrefabInstancePropertyModifications(t); }
        }

        // The wider dome reaches some half-buried props of the old surface road (ruined columns); lift any prop
        // whose underside hangs into the cavern so it sits just above the rock roof.
        internal static void ClearRoofIntrusions(GameObject dome)
        {
            var roof = dome.AddComponent<MeshCollider>(); Physics.SyncTransforms(); int moved = 0;
            foreach (var parts in SurfaceGroups())
            {
                var rs = parts.SelectMany(t => t.GetComponentsInChildren<Renderer>()).Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
                if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                float lift = 0;
                for (int x = 0; x <= 4; x++) for (int z = 0; z <= 4; z++)
                {
                    var p = new Vector3(Mathf.Lerp(b.min.x, b.max.x, x / 4f), b.min.y, Mathf.Lerp(b.min.z, b.max.z, z / 4f));
                    if (roof.Raycast(new Ray(p, Vector3.up), out var hit, 60f) && hit.normal.y < -.2f) lift = Mathf.Max(lift, hit.point.y - p.y + .3f);
                }
                if (lift > 0) { Raise(parts, lift); moved++; }
            }
            Object.DestroyImmediate(roof);
            Debug.Log($"[TreasureCavern] lifted {moved} surface props clear of the cavern roof");
        }

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        // ---------------- procedural treasure meshes ----------------
        private static Mesh GemMesh()
        {
            var b = new MeshBuilder(1); var top = new Vector3(0, 1, 0); var bottom = Vector3.zero; const int seg = 6;
            var ring = Enumerable.Range(0, seg).Select(k => new Vector3(Mathf.Cos(k * Mathf.PI * 2 / seg) * .45f, .4f, Mathf.Sin(k * Mathf.PI * 2 / seg) * .45f)).ToArray();
            for (int k = 0; k < seg; k++) { int n = (k + 1) % seg; b.Tri(0, top, ring[n], ring[k]); b.Tri(0, bottom, ring[k], ring[n]); }
            return b.Build("CavernGem");
        }

        private static Mesh CrystalMesh(int seed)
        {
            var r = new System.Random(seed); float Rand() => (float)r.NextDouble();
            var b = new MeshBuilder(1); int count = 5 + r.Next(3); const int seg = 6;
            for (int c = 0; c < count; c++)
            {
                var basePoint = new Vector3(Rand() - .5f, 0, Rand() - .5f) * .7f;
                var axis = (Vector3.up + new Vector3(basePoint.x, 0, basePoint.z) * (1.2f + Rand())).normalized;
                float radius = .12f + Rand() * .16f, length = .6f + Rand() * 1.1f;
                var side1 = Vector3.Cross(axis, Vector3.forward).normalized; var side2 = Vector3.Cross(axis, side1);
                Vector3 Ring(int k, float along) => basePoint + axis * along + (side1 * Mathf.Cos(k * Mathf.PI * 2 / seg) + side2 * Mathf.Sin(k * Mathf.PI * 2 / seg)) * radius;
                var tip = basePoint + axis * length;
                for (int k = 0; k < seg; k++)
                {
                    int n = (k + 1) % seg;
                    var b0 = Ring(k, -.2f); var b1 = Ring(n, -.2f); var t0 = Ring(k, length * .72f); var t1 = Ring(n, length * .72f);
                    b.Tri(0, b0, t0, b1); b.Tri(0, b1, t0, t1); b.Tri(0, tip, t1, t0);
                }
            }
            return b.Build("CavernCrystal" + seed);
        }

        private static Mesh ShaftMesh()
        {
            const int seg = 16; var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            for (int k = 0; k <= seg; k++)
            {
                float a = k * Mathf.PI * 2 / seg, c = Mathf.Cos(a), s = Mathf.Sin(a);
                v.Add(new Vector3(c * .07f, 0, s * .07f)); uv.Add(new Vector2((float)k / seg, 0));
                v.Add(new Vector3(c * .2f, -1, s * .2f)); uv.Add(new Vector2((float)k / seg, 1));
            }
            for (int k = 0; k < seg; k++) { int i = k * 2; tris.AddRange(new[] { i + 1, i, i + 3, i + 3, i, i + 2 }); }
            var m = new Mesh { name = "CavernLightShaft" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        // ---------------- placement ----------------
        private static GameObject Place(string assetPath, string name, Transform parent, Vector3 at, Vector3 face, float size,
            float yaw, float sink, Material material = null, bool byHeight = false, Quaternion? tilt = null)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!source) throw new System.InvalidOperationException("Missing cavern asset: " + assetPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source, parent.gameObject.scene);
            go.name = name; go.transform.SetParent(parent, true);
            var authored = go.transform.rotation; face.y = 0; if (face.sqrMagnitude < 1e-4f) face = Vector3.forward;
            go.transform.rotation = (tilt ?? Quaternion.identity) * Quaternion.LookRotation(face.normalized) * Quaternion.Euler(0, yaw, 0) * authored;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.Contains("_COLL")) r.enabled = false;
                else
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = material ? material : mats[i] ? DesertUndergroundBuilder.CopyMaterial(mats[i]) : null;
                    r.sharedMaterials = mats; r.shadowCastingMode = ShadowCastingMode.Off;
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) { c.enabled = false; PrefabUtility.RecordPrefabInstancePropertyModifications(c); }
            var b = BoundsOf(go); float current = byHeight ? b.size.y : Mathf.Max(b.size.x, b.size.z);
            go.transform.localScale *= size / Mathf.Max(current, .001f);
            b = BoundsOf(go);
            go.transform.position += new Vector3(at.x - b.center.x, at.y - b.min.y - sink * b.size.y, at.z - b.center.z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
            return go;
        }

        // A heap of pharaoh coins (rx across the lane, rz along it); its coins are rebuilt from these numbers at load.
        // Bigger heaps use bigger coins, so a mountain stays about ten coins high like a real heap.
        private static PharaohCoinHoard Heap(Transform parent, string name, Vector3 at, Vector3 forward, Vector3 toLane, float rx, float rz, float h,
            float yaw, int stacks, float spill = 1.4f, bool collide = true)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.position = at + Vector3.down * .05f;
            go.transform.rotation = Quaternion.LookRotation(forward) * Quaternion.Euler(0, yaw, 0);
            go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = new[] { coins, buriedCoins }; r.shadowCastingMode = ShadowCastingMode.Off;
            var heap = go.AddComponent<PharaohCoinHoard>();
            heap.seed = rng.Next(); heap.radiusX = rx; heap.radiusZ = rz; heap.height = h; heap.stacks = stacks; heap.spill = spill;
            heap.coinSize = Mathf.Clamp(.4f + h * .06f, .42f, .7f);
            heap.front = go.transform.InverseTransformDirection(toLane);
            heap.Rebuild();
            if (collide)
            {
                var surface = go.AddComponent<MeshCollider>(); surface.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
                MoundColliders.Add(surface);
            }
            return heap;
        }

        // Renderer bounds in the object's own space, for a collider that fits however the object is turned.
        private static Bounds LocalBounds(GameObject go)
        {
            var local = new Bounds(); bool first = true;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var filter = r.GetComponent<MeshFilter>();
                if (!r.enabled || !filter || !filter.sharedMesh) continue;
                var b = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = go.transform.InverseTransformPoint(r.transform.TransformPoint(
                        new Vector3(i % 2 == 0 ? b.min.x : b.max.x, i / 2 % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z)));
                    if (first) { local = new Bounds(corner, Vector3.zero); first = false; } else local.Encapsulate(corner);
                }
            }
            return local;
        }

        private static Vector3 OnHoard(Vector3 at, out Vector3 normal)
        {
            var point = at; normal = Vector3.up;
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * 12, Vector3.down, 13f))
                if (MoundColliders.Contains(hit.collider) && hit.point.y > point.y) { point = hit.point; normal = hit.normal; }
            return point;
        }

        private static void Gem(Transform parent, Vector3 at, Vector3 normal, float size, Material mat = null)
        {
            var g = MeshObject("Glinting gem", parent, gemMesh, mat ? mat : Pick(gemMats));
            g.transform.position = at - normal * size * .2f;
            g.transform.rotation = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, normal, .6f)) * Quaternion.Euler(R(-30, 30), R(0, 360), R(-30, 30));
            g.transform.localScale = Vector3.one * size;
        }

        private static Light Glow(Transform parent, string name, Vector3 at, Color color, float intensity, float range)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.position = at;
            var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
            return l;
        }

        private static void Flame(Transform parent, Vector3 at)
        {
            var light = Glow(parent, "Cavern brazier fire", at, new Color(1, .53f, .17f), 16, 15);
            var ps = light.gameObject.AddComponent<ParticleSystem>(); var main = ps.main;
            main.startLifetime = .7f; main.startSpeed = .55f; main.startSize = new ParticleSystem.MinMaxCurve(.14f, .45f);
            main.startColor = new Color(1, .5f, .08f, .8f); main.maxParticles = 28; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission; emission.rateOverTime = 24;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.radius = .16f; shape.angle = 8; shape.rotation = new Vector3(-90, 0, 0);
            var color = ps.colorOverLifetime; color.enabled = true; var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(new Color(1, .9f, .3f), 0), new GradientColorKey(new Color(1, .18f, .02f), 1) },
                new[] { new GradientAlphaKey(.8f, 0), new GradientAlphaKey(0, 1) });
            color.color = gradient; ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = fire;
        }

        // ---------------- layout ----------------
        private static List<Hoard> PlanHoards(List<(float L, int side, float s)> shafts)
        {
            var hoards = new List<Hoard>();
            float[] shaftL = { 126, 141, 156, 170, 184 };
            for (int i = 0; i < shaftL.Length; i++)
            {
                int side = i % 2 == 0 ? 1 : -1; float L = shaftL[i] + R(-2, 2), s = R(15.5f, 18f);
                float rx = Mathf.Min(4.6f, s - (Lane(L) + 1f));
                hoards.Add(new Hoard { L = L, side = side, s = s, rx = rx, rz = rx * R(1.1f, 1.35f), h = Mathf.Min(rx * .75f, Roof(L, s) - 4f), kind = 1 });
                shafts.Add((L, side, s));
            }
            foreach (int side in new[] { -1, 1 })
            {
                for (float L = 50 + R(0, 3); L < End - 5; L += Mathf.Lerp(5.5f, 4.6f, HallBlend(L)) + R(0, 1.8f))
                {
                    if (hoards.Any(o => o.kind == 1 && o.side == side && Mathf.Abs(o.L - L) < 6)) continue;
                    float W = HalfWidth(L), lane = Lane(L) + 1f, room = W - 1.2f - lane;
                    if (room < 2.2f) continue;
                    float s = lane + R(.3f, .65f) * room;
                    float big = Mathf.Lerp(1.5f, 4.6f, Mathf.Clamp01((room - 3) / 12f));
                    float rx = Mathf.Min(Mathf.Lerp(1.1f, big, (s - lane) / room) * R(.8f, 1.15f), s - lane, W + .8f - s);
                    if (rx < .8f) continue;
                    float h = Mathf.Min(rx * R(.95f, 1.3f), Roof(L, s) - 2.2f);
                    hoards.Add(new Hoard { L = L, side = side, s = s, rx = rx, rz = rx * R(1f, 1.5f), h = h });
                }
                for (float L = 104 + R(0, 4); L < 206; L += R(7f, 10f))
                {
                    float W = HalfWidth(L); if (W < 20) continue;
                    float s = W - R(3.5f, 6.5f), rx = R(4f, 6f);
                    hoards.Add(new Hoard { L = L, side = side, s = s, rx = rx, rz = rx * R(1.1f, 1.5f), h = Mathf.Min(rx * R(1f, 1.3f), Roof(L, s) - 1.2f), kind = 2 });
                }
                for (float L = 100 + R(0, 2); L < 210; L += R(2.6f, 3.6f))
                {
                    if (HallBlend(L) < .6f) continue;
                    float lane = Lane(L) + 1f, rx = R(.9f, 1.6f);
                    hoards.Add(new Hoard { L = L, side = side, s = lane + rx + R(0, .8f), rx = rx, rz = rx * R(1f, 1.3f), h = rx * R(.55f, .8f), kind = 3 });
                }
            }
            return hoards;
        }

        private static void DressHoard(Hoard h, Transform hoardGroup, Transform relics, Transform lights)
        {
            var f = FrameAt(h.L); var center = f.p + f.right * (h.side * h.s); var toLane = -f.right * h.side;
            bool hall = HallBlend(h.L) > .5f; float lane = Lane(h.L) + .9f;
            bool InsideLane(Vector3 p, float radius) => Mathf.Abs(Vector3.Dot(p - f.p, f.right)) - radius < lane;
            bool featured = h.kind == 1, mountain = h.kind == 2, edge = h.kind == 3;
            // Any of the pack's 15 open chests; capped so a big chest neither touches the roof nor overhangs the lane.
            string AnyChest() => Chests + (rng.Next(5) + 1) + "abc"[rng.Next(3)] + ".prefab";
            float Fit(Vector3 at, float size)
            {
                float side = Mathf.Abs(Vector3.Dot(at - f.p, f.right));
                return Mathf.Min(size, (side - (Lane(h.L) + .3f)) / .6f, (f.p.y + Roof(h.L, side) - at.y - .5f) / .8f);
            }

            if (featured)
            {
                var top = OnHoard(center, out _);
                var plinth = Place(SyntyProps + "Plinth_01.prefab", "Hoard | statue plinth", relics, top, toLane, 2.8f, 0, .25f);
                var b = BoundsOf(plinth); var statueAt = new Vector3(b.center.x, b.max.y, b.center.z);
                if (Chance(.6f)) Place(SyntyProps + Pick(new[] { "Statue_05", "Statue_02", "Statue_04" }) + ".prefab", "Hoard | golden statue", relics, statueAt, toLane, 4.2f, R(-15, 15), 0, statueGold, true);
                else if (Fit(statueAt, 4.2f) > 1.2f) Place(AnyChest(), "Hoard | crowning treasure chest", relics, statueAt, toLane, Fit(statueAt, 4.2f), R(-10, 10), 0);
            }
            else if (!edge && Chance(mountain ? .45f : hall ? .75f : .8f))
            {
                // Half buried in the coins, lid open towards the lane.
                var spot = OnHoard(center + toLane * h.rx * R(.2f, .5f) + f.forward * R(-.3f, .3f) * h.rz, out var n);
                float size = Fit(spot, mountain ? R(3.8f, 5f) : hall ? R(3f, 4.2f) : R(2.5f, 3.2f));
                if (size > 1.2f)
                    Place(AnyChest(), "Hoard | open treasure chest", relics, spot, toLane, size, R(-25, 25), .22f, null, false,
                        Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, n, .5f)));
            }

            int spills = edge ? rng.Next(0, 2) : hall ? 4 : 2;
            for (int i = 0; i < spills; i++)
            {
                float a = R(0, Mathf.PI * 2), r = R(.6f, 1.3f);
                var at = center + (f.forward * Mathf.Cos(a) * h.rz + f.right * Mathf.Sin(a) * h.rx) * R(.85f, 1.15f);
                if (!InsideLane(at, r)) Heap(hoardGroup, "Coin spill", at, f.forward, toLane, r, r * R(1f, 1.3f), r * R(.5f, .75f), R(0, 360), rng.Next(0, 3), 1.6f, false);
            }

            if (h.kind == 0 && Chance(.45f))
            {
                var at = center + toLane * (h.rx + .5f) + f.forward * R(-.5f, .5f) * h.rz;
                if (InsideLane(at, .8f)) at = center - toLane * (h.rx + .3f);
                if (Chance(.6f))
                {
                    // Coins heaped in the mouth only: no loose coins, which would hang in the air beside the pot.
                    var pot = Place(SyntyProps + "Pot_0" + (rng.Next(5) + 1) + ".prefab", "Hoard | pot of gold", relics, at, toLane, R(2f, 2.8f), R(0, 360), .05f, null, true);
                    var b = BoundsOf(pot);
                    Heap(hoardGroup, "Pot of gold coins", new Vector3(b.center.x, b.max.y - .15f, b.center.z), f.forward, toLane, b.size.x * .36f, b.size.z * .36f, .35f, R(0, 360), 0, 1f, false);
                }
                else
                {
                    Place(SyntyProps + "Sack_0" + (rng.Next(5) + 1) + ".prefab", "Hoard | sack of gold", relics, at, toLane, R(1.8f, 2.4f), R(0, 360), .05f, null, true);
                    Heap(hoardGroup, "Sack spill", at + f.forward * .9f, f.forward, toLane, .8f, 1f, .3f, R(0, 360), rng.Next(1, 3), 1.6f, false);
                }
            }

            // Skulls of the treasure's earlier visitors, in twos and threes.
            if (!edge && Chance(.55f))
            {
                var spot = center + f.forward * R(-.6f, .6f) * h.rz + toLane * R(.3f, .8f) * h.rx;
                for (int i = rng.Next(1, 4); i > 0; i--)
                    Place(SyntyProps + "Skull_01.prefab", "Hoard | skull", relics, OnHoard(spot + (f.forward * R(-1f, 1f) + f.right * R(-1f, 1f)) * 1.1f, out _), toLane, R(1.1f, 1.5f), R(-50, 50), .15f);
            }
            if (!edge && Chance(hall ? .45f : .25f))
                Place(Egypt + "Weapons/CGM_ENV_WEP_" + Pick(new[] { "shield1", "shield3", "khopesh4", "sword1" }) + ".prefab", "Hoard | buried relic", relics,
                    OnHoard(center + f.forward * R(-.5f, .5f) * h.rz, out _), f.forward, R(2f, 3f), R(0, 360), .25f, null, false, Quaternion.Euler(R(-55, 55), 0, R(-55, 55)));
            for (int i = edge ? (Chance(.3f) ? 1 : 0) : rng.Next(1, 3); i > 0; i--)
            {
                var at = center + toLane * (h.rx * R(.9f, 1.15f)) + f.forward * R(-.8f, .8f) * h.rz;
                if (!InsideLane(at, .4f)) Heap(hoardGroup, "Hoard | coin stacks", at, f.forward, toLane, .45f, .45f, .15f, R(0, 360), rng.Next(2, 5), 2.2f, false);
            }
            for (int i = edge ? rng.Next(1, 3) : mountain ? rng.Next(8, 13) : hall || featured ? rng.Next(6, 10) : rng.Next(3, 5); i > 0; i--)
            {
                var at = center + (f.forward * R(-.9f, .9f) * h.rz + f.right * R(-.9f, .9f) * h.rx);
                Gem(hoardGroup, OnHoard(at, out var n), n, R(.7f, 1.2f));
            }
            if (!edge && (featured || Chance(mountain ? .5f : hall ? .6f : .4f)))
                Glow(lights, "Gold hoard glow", OnHoard(center, out _) + Vector3.up * (mountain ? 3.5f : 2.4f) + toLane * h.rx * .4f, new Color(1, .84f, .55f),
                    featured ? 14 : mountain ? 12 : 9, featured ? 13 : mountain ? 14 : 10);
        }

        private static void Shaft(Transform parent, float L, int side, float s)
        {
            var f = FrameAt(L); float sTop = side * R(8f, 12f);
            var top = f.p + f.right * sTop + Vector3.up * (Roof(L, sTop) + .6f) + f.forward * R(-3, 3);
            var bottom = f.p + f.right * (side * s); float length = Vector3.Distance(top, bottom);
            var go = MeshObject("Cavern light shaft", parent, shaftMesh, beam);
            go.transform.position = top; go.transform.up = (top - bottom).normalized; go.transform.localScale = Vector3.one * length;
            var sun = new GameObject("Shaft daylight"); sun.transform.SetParent(parent, false);
            sun.transform.position = top; sun.transform.rotation = Quaternion.LookRotation(bottom - top);
            var l = sun.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 40; l.innerSpotAngle = 16; l.range = length + 6;
            l.intensity = 150; l.color = new Color(1, .93f, .78f); l.shadows = LightShadows.None;
            var dust = new GameObject("Shaft dust motes"); dust.transform.SetParent(parent, false);
            dust.transform.position = (top + bottom) * .5f; dust.transform.up = go.transform.up;
            var ps = dust.AddComponent<ParticleSystem>(); var main = ps.main;
            main.startLifetime = 7; main.startSpeed = .06f; main.startSize = new ParticleSystem.MinMaxCurve(.04f, .1f);
            main.startColor = new Color(1, .93f, .72f, .55f); main.maxParticles = 45; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission; emission.rateOverTime = 7;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(1.8f, length * .85f, 1.8f);
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = fire;
        }

        private static void DressWalls(Transform rocks, Transform crystals, Transform lights)
        {
            foreach (int side in new[] { -1, 1 })
                for (float L = Start + 4; L < End - 4; L += R(3.5f, 5f))
                {
                    var f = FrameAt(L); float W = HalfWidth(L), lane = Lane(L) + 1f; bool hall = HallBlend(L) > .5f;
                    bool cliff = hall && Chance(.35f);
                    float size = cliff ? R(6, 9) : hall ? R(3.5f, 7f) : R(2.2f, 3.6f);
                    size = Mathf.Min(size, (W - lane) / .7f);
                    string asset = cliff ? SyntyEnv + "Cliff_02.prefab" : SyntyEnv + "Rock_" + Pick(new[] { "01", "05", "06", "09", "10" }) + ".prefab";
                    Place(asset, "Cavern wall rock", rocks, f.p + f.right * side * (W - size * .2f), -f.right * side, size, R(0, 360), R(.1f, .3f), rock);
                }

            for (int i = 0; i < 70; i++)
            {
                float L = R(Start + 8, End - 8), W = HalfWidth(L), lane = Lane(L); bool hall = HallBlend(L) > .4f;
                float s = hall ? R(-W * .85f, W * .85f) : Mathf.Sign(R(-1, 1)) * R(lane + 1.5f, W - 1f);
                float roof = Roof(L, s), length = hall ? R(2f, 4.5f) : R(1f, 2.2f);
                if (Mathf.Abs(s) < lane + 2) length = Mathf.Min(length, roof - 8.5f);
                if (length < 1f) continue;
                var f = FrameAt(L); var at = f.p + f.right * s + Vector3.up * (roof + .5f - length);
                Place(SyntyEnv + "Stalactite_0" + (rng.Next(4) + 1) + ".prefab", "Cavern stalactite", rocks, at, f.forward, length, R(0, 360), 0, rock, true);
            }
            for (int i = 0; i < 22; i++)
            {
                float L = R(110, 200), W = HalfWidth(L); if (W < 18) continue;
                float s = Mathf.Sign(R(-1, 1)) * R(W - 6, W - 2); var f = FrameAt(L);
                Place(SyntyEnv + "Stalactite_0" + (rng.Next(4) + 1) + ".prefab", "Cavern stalagmite", rocks, f.p + f.right * s, f.forward,
                    R(1.8f, 3.8f), R(0, 360), .05f, rock, true, Quaternion.AngleAxis(180, f.forward));
            }
            foreach (var (L, side) in new[] { (132f, 1), (150f, -1), (168f, 1), (184f, -1) })
            {
                var f = FrameAt(L); float s = side * R(19f, 21f);
                Place(SyntyEnv + "Cliff_Pillar_01.prefab", "Cavern rock column", rocks, f.p + f.right * s, f.forward, Roof(L, s) + 1.2f, R(0, 360), 0, rock, true);
            }
            foreach (var (L, side) in new[] { (128f, -1), (136f, 1), (147f, -1), (164f, 1), (174f, -1), (182f, 1) })
            {
                var f = FrameAt(L); float s = side * R(16f, 20f);
                Place(Egypt + "Ground/CGM_ENV_GRD_broken_pillar" + (Chance(.5f) ? "2" : "3") + ".prefab", "Cavern fallen temple pillar", rocks,
                    f.p + f.right * s, f.forward, R(3.5f, 5f), R(0, 360), .15f, null, true, Quaternion.AngleAxis(R(-18, 18), f.forward));
            }
            for (int i = 0; i < 16; i++)
            {
                float L = R(106, 204); if (HallBlend(L) < .75f) continue;
                float W = HalfWidth(L), s = Mathf.Sign(R(-1, 1)) * R(W - 4.5f, W - 1.5f); var f = FrameAt(L);
                var mat = crystalMats[i % crystalMats.Length]; float size = Mathf.Min(R(1.6f, 3.2f), (Mathf.Abs(s) - Lane(L) - 1f) / 1.2f);
                var c = MeshObject("Glowing crystal cluster", crystals, Pick(crystalMeshes), mat);
                c.transform.position = f.p + f.right * s + Vector3.down * .2f;
                c.transform.rotation = Quaternion.LookRotation(-f.right * Mathf.Sign(s)) * Quaternion.Euler(R(-25, 5), R(0, 360), R(-10, 10));
                c.transform.localScale = Vector3.one * size;
                if (i % 2 == 0) Glow(lights, "Crystal glow", c.transform.position + Vector3.up * size * .8f - f.right * Mathf.Sign(s) * 1.5f, mat.GetColor("_BaseColor"), 7, 10);
            }
            for (float L = 60; L < End - 10; L += 18)
            {
                var f = FrameAt(L); bool hall = HallBlend(L) > .5f;
                Glow(lights, "Cavern blue fill", f.p + Vector3.up * (Height(L) - 2.5f), new Color(.35f, .5f, 1f), hall ? 9 : 4, hall ? 30 : 18);
            }
        }

        private static void DressLane(Transform hoards, Transform relics)
        {
            // Coins strewn over the whole lane, thicker towards its edges, and little drifts along the edges.
            var road = new GameObject("Cavern road coins"); road.transform.SetParent(hoards, false);
            road.AddComponent<MeshFilter>();
            var roadRenderer = road.AddComponent<MeshRenderer>(); roadRenderer.sharedMaterial = coins; roadRenderer.shadowCastingMode = ShadowCastingMode.Off;
            var scatter = road.AddComponent<PharaohCoinHoard>();
            scatter.shape = PharaohCoinHoard.Shape.Road; scatter.seed = rng.Next(); scatter.coinSize = .5f; scatter.fromLegacy = Start + 3; scatter.toLegacy = End - 3;
            scatter.Rebuild();
            for (float L = 50; L < End - 4; L += R(2.5f, 4f))
            {
                var f = FrameAt(L); int side = Chance(.5f) ? 1 : -1; float s = side * R(Lane(L) - 1.4f, Lane(L) - .3f);
                Heap(hoards, "Lane edge coins", f.p + f.right * s, f.forward, -f.right * side, R(.5f, .9f), R(.6f, 1.1f), R(.2f, .4f), R(0, 360), rng.Next(0, 2), 1.5f, false);
                if (Chance(.35f)) Gem(hoards, f.p + f.right * (s + R(-.6f, .6f)) + f.forward * R(-.8f, .8f), Vector3.up, R(.35f, .5f));
            }
            int index = 0;
            for (float L = 56; L < End - 6; L += 21, index++)
            {
                if (HallBlend(L) > .3f) continue;
                var f = FrameAt(L); int side = index % 2 == 0 ? -1 : 1;
                var bowl = Place(Egypt + "Props/CGM_ENV_PRP_fire_bowl1.prefab", "Cavern brazier", relics, f.p + f.right * side * (Lane(L) + 1f), -f.right * side, 1.8f, 0, 0, null, true);
                var b = BoundsOf(bowl); Flame(relics, new Vector3(b.center.x, b.max.y + .15f, b.center.z));
            }
        }

        // Treasure chests standing in the lane, alternating sides: each blocks one side and stops a carpet that hits it,
        // the other side always stays wide enough to pass.
        private static void DressObstacles(Transform hoards, Transform relics)
        {
            foreach (var (L, side) in new[] { (72f, 1), (103f, -1), (134f, 1), (163f, -1), (194f, 1), (228f, -1) })
            {
                var f = FrameAt(L);
                string asset = Chests + (rng.Next(5) + 1) + "abc"[rng.Next(3)] + ".prefab";
                var chest = Place(asset, "Lane obstacle | treasure chest", relics, f.p + f.right * side * R(2f, 2.6f), -f.forward, R(3f, 3.5f), R(-25, 25), 0);
                var box = chest.AddComponent<BoxCollider>(); var local = LocalBounds(chest);
                box.center = local.center; box.size = Vector3.Scale(local.size, new Vector3(.92f, 1f, .92f));
                var b = BoundsOf(chest);
                Heap(hoards, "Lane obstacle | spilled coins", new Vector3(b.center.x, f.p.y, b.center.z) - f.forward * (b.extents.z + .7f), f.forward, -f.forward,
                    1.3f, .9f, .25f, R(-20, 20), rng.Next(1, 3), 1.6f, false);
                for (int i = 0; i < 2; i++) Gem(hoards, b.center - f.forward * (b.extents.z + R(.3f, 1.2f)) + f.right * R(-1.2f, 1.2f) + Vector3.down * (b.center.y - f.p.y), Vector3.up, R(.4f, .6f));
            }
        }

        // Golden urns half sunk in the coin mountains of the hall.
        private static void DressUrns(Transform relics)
        {
            foreach (var (L, side) in new[] { (118f, 1), (139f, -1), (158f, 1), (178f, -1), (196f, 1) })
            {
                var f = FrameAt(L); float s = side * (HalfWidth(L) - R(7f, 9f));
                var spot = OnHoard(f.p + f.right * s, out var n);
                Place(SyntyProps + "Pot_0" + (rng.Next(5) + 1) + ".prefab", "Hoard | golden urn", relics, spot, -f.right * side, R(3f, 4f), R(0, 360), .2f, statueGold, true,
                    Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, n, .35f)));
            }
        }

        private static void LoadLook()
        {
            rock = Mat("Cavern rock", new Color(.3f, .32f, .42f), .2f, new Color(.012f, .016f, .035f), .1f);
            sand = Mat("Cavern sand", new Color(.3f, .25f, .21f), .1f, Color.black, .09f);
            path = Mat("Cavern lane", new Color(.42f, .34f, .24f), .15f, Color.black, .09f);
            var atlas = PharaohCoinAtlasBaker.Atlas();
            coins = Mat("Cavern pharaoh coins", new Color(1f, .96f, .85f), .8f, new Color(.16f, .11f, .03f), .16f, atlas);
            buriedCoins = Mat("Cavern buried coins", new Color(.8f, .64f, .36f), .55f, new Color(.07f, .045f, .01f), .12f, atlas);
            statueGold = Mat("Cavern gold statue", new Color(1f, .76f, .28f), .9f, new Color(.05f, .03f, 0), .08f);
            gemMats = new[] { Mat("Cavern sapphire", new Color(.1f, .35f, 1f), .9f, new Color(.03f, .12f, .45f), .1f),
                Mat("Cavern emerald", new Color(.05f, .85f, .4f), .9f, new Color(.02f, .3f, .12f), .1f),
                Mat("Cavern ruby", new Color(1f, .08f, .18f), .9f, new Color(.4f, .02f, .05f), .1f),
                Mat("Cavern amethyst", new Color(.6f, .2f, 1f), .9f, new Color(.22f, .06f, .4f), .1f) };
            crystalMats = new[] { Mat("Cavern crystal blue", new Color(.3f, .65f, 1f), .9f, new Color(.18f, .45f, .9f), .1f),
                Mat("Cavern crystal violet", new Color(.7f, .35f, 1f), .9f, new Color(.45f, .18f, .85f), .1f),
                Mat("Cavern crystal teal", new Color(.25f, 1f, .85f), .9f, new Color(.1f, .6f, .5f), .1f) };
            string beamPath = Art + "Cavern light shaft.mat";
            beam = AssetDatabase.LoadAssetAtPath<Material>(beamPath);
            if (!beam) { beam = new Material(Shader.Find("Noddsay/Desert/Cavern Light Shaft")); AssetDatabase.CreateAsset(beam, beamPath); }
            beam.SetColor("_Color", new Color(1f, .88f, .66f, .12f)); beam.SetFloat("_Fade", 3f); EditorUtility.SetDirty(beam);
            fire = AssetDatabase.LoadAssetAtPath<Material>(Underground + "DeepFire.mat");
            crystalMeshes = Enumerable.Range(0, 3).Select(i => SaveMesh(CrystalMesh(301 + i), "CavernCrystal" + i)).ToArray();
            gemMesh = SaveMesh(GemMesh(), "CavernGem"); shaftMesh = SaveMesh(ShaftMesh(), "CavernLightShaft");
        }

        [MenuItem("noddsay/Sandbox/Rebuild Desert Treasure Cavern")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new System.InvalidOperationException("Stop play mode before building the cavern.");
            // The cavern's widths (HalfWidth, OuterWidth, the 13.5 m lid, prop offsets) are tuned for the 9 m road;
            // the scene's cavern was spread to the wider road in place by DesertRoadWidening.
            if (!Mathf.Approximately(DesertLoopCourse.HalfWidth, 9f))
                throw new System.InvalidOperationException("The cavern layout assumes the 9 m road. Restore the pre-widening backup before rebuilding it.");
            var gallery = GameObject.Find(GalleryName);
            if (!gallery) throw new System.InvalidOperationException("Underground gallery not found; run DesertUndergroundBuilder first.");
            Directory.CreateDirectory(Art); AssetDatabase.Refresh();
            Undo.IncrementCurrentGroup(); Undo.SetCurrentGroupName("Build treasure cavern"); int group = Undo.GetCurrentGroup();
            rng = new System.Random(20261104); MoundColliders.Clear();

            // Remove every earlier cavern, active or not (a stray duplicate would otherwise survive each rebuild).
            foreach (var previous in gallery.transform.parent.Cast<Transform>().Where(t => t.name == RootName).ToList())
                Undo.DestroyObjectImmediate(previous.gameObject);
            foreach (Transform child in gallery.transform)
            {
                if (child.name == "Deep entrance facade" || child.name == "Deep exit facade" || !child.gameObject.activeSelf) continue;
                Undo.RecordObject(child.gameObject, "Retire narrow gallery"); child.gameObject.SetActive(false);
            }

            LoadLook();
            var root = new GameObject(RootName); root.transform.SetParent(gallery.transform.parent, false);
            Transform Group(string name) { var g = new GameObject(name); g.transform.SetParent(root.transform, false); return g.transform; }
            Transform shell = Group("Cavern shell"), hoards = Group("Gold hoards"), relics = Group("Chests, relics and braziers"),
                rocks = Group("Rocks and stalactites"), crystals = Group("Crystals"), lights = Group("Hoard lights"), shafts = Group("Light shafts");

            BuildShell(shell);
            LiftDunes();
            ClearRoofIntrusions(shell.Find("Cavern rock dome").gameObject);
            var shaftSpots = new List<(float L, int side, float s)>();
            var plan = PlanHoards(shaftSpots);
            foreach (var h in plan)
            {
                var f = FrameAt(h.L); var center = f.p + f.right * (h.side * h.s); var toLane = -f.right * h.side;
                Heap(hoards, "Gold coin heap", center, f.forward, toLane, h.rx, h.rz, h.h, R(-18, 18),
                    h.kind == 2 ? rng.Next(8, 14) : h.kind == 1 ? rng.Next(5, 9) : h.kind == 3 ? rng.Next(0, 3) : rng.Next(3, 7));
                int satellites = h.kind == 3 ? 0 : HallBlend(h.L) > .5f || h.kind > 0 ? rng.Next(2, 4) : rng.Next(0, 2);
                for (int i = 0; i < satellites; i++)
                {
                    float rx = h.rx * R(.35f, .6f), along = R(-1.1f, 1.1f) * h.rz, across = h.s + R(-.2f, .8f) * h.rx;
                    if (across - rx < Lane(h.L) + 1f || across + rx > HalfWidth(h.L) + 1f) continue;
                    Heap(hoards, "Gold coin heap", f.p + f.forward * along + f.right * (h.side * across), f.forward, toLane, rx, rx * R(1f, 1.4f),
                        Mathf.Min(h.h * R(.4f, .7f), Roof(h.L, across) - 2f), R(-30, 30), rng.Next(1, 4));
                }
            }
            Physics.SyncTransforms();
            foreach (var h in plan) DressHoard(h, hoards, relics, lights);
            foreach (var (L, side, s) in shaftSpots) Shaft(shafts, L, side, s);
            DressWalls(rocks, crystals, lights);
            DressLane(hoards, relics);
            DressObstacles(hoards, relics);
            DressUrns(relics);
            foreach (var c in MoundColliders) if (c) Object.DestroyImmediate(c);
            MoundColliders.Clear();
            // The small, numerous pieces (gems, rocks) batch statically; big chests, FX and the coin heaps (built at load) stay dynamic.
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh && filter.sharedMesh.vertexCount < 5000 && !filter.GetComponent<PharaohCoinHoard>())
                    GameObjectUtility.SetStaticEditorFlags(filter.gameObject, StaticEditorFlags.BatchingStatic);

            Undo.RegisterCreatedObjectUndo(root, "Build treasure cavern");
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(root.scene); AssetDatabase.SaveAssets();
            var heaps = root.GetComponentsInChildren<PharaohCoinHoard>();
            Debug.Log($"[TreasureCavern] hoards={plan.Count} coinHeaps={heaps.Length} coinTriangles={heaps.Sum(x => x.CoinTriangles)} " +
                $"renderers={root.GetComponentsInChildren<Renderer>().Length} lights={root.GetComponentsInChildren<Light>().Length}");
        }
    }
}
