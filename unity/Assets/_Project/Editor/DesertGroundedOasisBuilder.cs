using System.Collections.Generic;
using System.IO;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Noddsay.Editor
{
    public static class DesertGroundedOasisBuilder
    {
        private const string Folder = "Assets/_Project/Art/Maps/DesertCarpet/Grounded/";
        private const string RootName = "Desert | grounded sand and oasis";
        private static Vector3[] path;
        private static float[] widths;
        private static MeshCollider ground;

        private static UnityEngine.Mesh SaveMesh(UnityEngine.Mesh mesh, string name)
        {
            string assetPath = Folder + name + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(assetPath);
            if (saved == null) { AssetDatabase.CreateAsset(mesh, assetPath); return mesh; }
            saved.Clear(); saved.indexFormat = mesh.indexFormat;
            saved.vertices = mesh.vertices; saved.normals = mesh.normals;
            saved.tangents = mesh.tangents; saved.colors = mesh.colors;
            for (int channel = 0; channel < 8; channel++)
            {
                var coordinates = new List<Vector4>(); mesh.GetUVs(channel, coordinates);
                if (coordinates.Count > 0) saved.SetUVs(channel, coordinates);
            }
            saved.subMeshCount = mesh.subMeshCount;
            for (int sub = 0; sub < mesh.subMeshCount; sub++) saved.SetTriangles(mesh.GetTriangles(sub), sub, false);
            saved.bounds = mesh.bounds;
            EditorUtility.SetDirty(saved);
            Object.DestroyImmediate(mesh);
            return saved;
        }

        private static UnityEngine.Mesh Source(GameObject go, string name)
        {
            string assetPath = Folder + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(assetPath);
            if (mesh != null) return mesh;
            mesh = Object.Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        private static void SetMesh(GameObject go, UnityEngine.Mesh mesh)
        {
            Undo.RecordObject(go.GetComponent<MeshFilter>(), "Ground desert surface");
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var collider = go.GetComponent<MeshCollider>();
            if (collider != null)
            {
                Undo.RecordObject(collider, "Ground desert collision");
                collider.sharedMesh = null;
                collider.sharedMesh = mesh;
            }
        }

        private static float RoadNear(Vector3 point, out float distance, out float edge, float skipFrom = 35, float skipTo = 275)
        {
            float best = float.MaxValue;
            distance = 0; edge = 1000;
            float height = point.y;
            for (int i = 0; i < DesertLoopCourse.Samples; i++)
            {
                float legacy = DesertLoopCourse.LegacyDistances[i];
                if (legacy > skipFrom && legacy < skipTo) continue;
                Vector3 a = path[i], v = path[i + 1] - a;
                float t = Mathf.Clamp01(((point.x - a.x) * v.x + (point.z - a.z) * v.z) / (v.x * v.x + v.z * v.z));
                Vector3 p = a + t * v;
                float sq = new Vector2(point.x - p.x, point.z - p.z).sqrMagnitude;
                if (sq >= best) continue;
                best = sq; height = p.y;
                distance = Mathf.Lerp(DesertLoopCourse.Distances[i], DesertLoopCourse.Distances[i + 1], t);
                edge = Mathf.Sqrt(sq) - Mathf.Lerp(widths[i], widths[i + 1], t);
            }
            return height;
        }

        private static float BasinHeight(Vector3 p, float previous)
        {
            float m = DesertOasisSurface.PondMeasure(p), water = DesertOasisSurface.WaterLevel;
            if (m >= 1.4f) return previous;
            if (m < 1f) return water - .85f * (1f - Mathf.Pow(m, 4));
            return Mathf.Lerp(water, previous, Mathf.SmoothStep(0, 1, (m - 1f) / .4f));
        }

        private static float GroundHeight(Vector3 p)
        {
            float cave = DesertUndergroundBuilder.LegacyProjection(p, out _, out float caveSide);
            bool mouth = Mathf.Abs(caveSide) < 37 && ((cave > 28 && cave < 67) || (cave > 243 && cave < 282));
            if (mouth)
            {
                // LegacyProjection clamps to legacy 30..280, so "mouth" also takes in the open road from the start straight
                // to the sphinx plaza. Over the cave itself the sand stays as cut; elsewhere the surface lane is kept clear.
                if (cave > 45 && cave < 265) return p.y;
                float lane = RoadNear(p, out _, out float laneEdge, 45, 265);
                // 3 m past the edge: the hull reaches 0.6 m past it when turned, and the cut walls by the cave mouths rise steeply.
                return laneEdge < 3 ? Mathf.Min(p.y, lane + .08f + Mathf.Max(0, laneEdge) * .6f) : p.y;
            }
            float road = RoadNear(p, out _, out float edge);
            float weight = 1f - Mathf.SmoothStep(0, 1, (edge - 2f) / 35f);
            float target = road - .035f + Mathf.Max(0, edge) * .018f;
            float y = Mathf.Lerp(p.y, target, weight);
            // Keep existing cavern overburden, including the lower crossing's ceiling, intact.
            if (cave > 45 && cave < 265 && Mathf.Abs(caveSide) < 38) y = Mathf.Max(p.y, y);
            y = BasinHeight(p, y);
            // The dry exit ramp must meet its sand bank, not stand above the basin's outer blend.
            float pond = DesertOasisSurface.PondMeasure(p);
            if (pond > 1f && edge < 4f)
            {
                float ramp = Mathf.SmoothStep(0, 1, (pond - 1f) / .09f)
                    * (1f - Mathf.SmoothStep(0, 1, (edge - 2f) / 2f));
                y = Mathf.Lerp(y, road - .035f, ramp);
            }
            if (edge < -.2f) y = Mathf.Min(y, road + .08f);
            return y;
        }

        private static void BuildTerrain(GameObject terrain)
        {
            var source = Source(terrain, "SourceCavernDunes");
            var mesh = Object.Instantiate(source);
            var vertices = mesh.vertices;
            var previousNormals = mesh.normals;
            var protectedVertices = new bool[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                float y = GroundHeight(vertices[i]);
                protectedVertices[i] = Mathf.Approximately(y, vertices[i].y);
                vertices[i].y = y;
            }
            mesh.vertices = vertices; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var normals = mesh.normals;
            for (int i = 0; i < normals.Length; i++) if (protectedVertices[i]) normals[i] = previousNormals[i];
            mesh.normals = normals;
            SetMesh(terrain, SaveMesh(mesh, "GroundedDunes"));
        }

        private static bool WetTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            const float margin = 1.09f;
            return DesertOasisSurface.PondMeasure(a) < margin || DesertOasisSurface.PondMeasure(b) < margin
                || DesertOasisSurface.PondMeasure(c) < margin || DesertOasisSurface.PondMeasure((a + b + c) / 3) < margin
                || DesertOasisSurface.PondMeasure((a + b) * .5f) < margin
                || DesertOasisSurface.PondMeasure((a + c) * .5f) < margin
                || DesertOasisSurface.PondMeasure((b + c) * .5f) < margin;
        }

        private static void BuildRoad(int edge, Material sand)
        {
            string name = edge == 0 ? "Eight road deck" : edge < 0 ? "Eight left parapet" : "Eight right parapet";
            var go = GameObject.Find(name);
            var source = Source(go, "SourceRoad" + edge);
            var mesh = Object.Instantiate(source);
            var vertices = mesh.vertices;
            var uv = mesh.uv;
            for (int i = 0; i < vertices.Length; i++)
            {
                int row = i / 4, corner = i % 4;
                float distance = DesertLoopCourse.Distances[row];
                float y = DesertOasisSurface.Height(distance);
                if (edge == 0) vertices[i].y += y - DesertLoopCourse.Points[row].y;
                else
                {
                    float half = corner < 2 ? .28f : .85f;
                    float offset = edge * widths[row] + (corner % 2 == 0 ? -half : half);
                    vertices[i] = DesertLoopCourse.Points[row] + DesertLoopCourse.Right(distance) * offset;
                    vertices[i].y = y + (corner < 2 ? .13f : -.07f);
                    uv[i] = new Vector2(vertices[i].x, vertices[i].z) / 6f;
                }
            }
            mesh.vertices = vertices; mesh.uv = uv;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var kept = new List<int>(); var triangles = source.GetTriangles(sub);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    float legacy = DesertLoopCourse.LegacyDistances[Mathf.Min(a, Mathf.Min(b, c)) / 4];
                    if (edge == 0 && sub == 1 && (legacy < 44 || legacy > 266)) continue;
                    if (WetTriangle(vertices[a], vertices[b], vertices[c])) continue;
                    kept.Add(a); kept.Add(b); kept.Add(c);
                }
                mesh.SetTriangles(kept, sub);
            }
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            SetMesh(go, SaveMesh(mesh, "GroundedRoad" + edge));
            if (edge != 0)
            {
                Undo.RecordObject(go.GetComponent<MeshRenderer>(), "Low sand course banks");
                go.GetComponent<MeshRenderer>().sharedMaterials = new[] { sand, sand };
            }
        }

        private static GameObject MeshObject(Transform root, string name, UnityEngine.Mesh mesh, Material material, bool collision)
        {
            var child = root.Find(name);
            var go = child != null ? child.gameObject : new GameObject(name);
            if (child == null) { go.transform.SetParent(root); Undo.RegisterCreatedObjectUndo(go, "Grounded desert scenery"); }
            var filter = go.GetComponent<MeshFilter>();
            if (filter == null) filter = go.AddComponent<MeshFilter>();
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
            filter.sharedMesh = mesh; renderer.sharedMaterial = material;
            if (collision)
            {
                var collider = go.GetComponent<MeshCollider>();
                if (collider == null) collider = go.AddComponent<MeshCollider>();
                collider.sharedMesh = null; collider.sharedMesh = mesh;
            }
            return go;
        }

        private static void Shoulders(Transform root, Material sand)
        {
            float[] columns = { -.1f, .8f, 2f, 3.5f, 6f, 10f, 16f, 23f, 30f, 38f };
            foreach (int side in new[] { -1, 1 })
            {
                int count = columns.Length;
                var v = new Vector3[(DesertLoopCourse.Samples + 1) * count];
                var uv = new Vector2[v.Length]; var triangles = new List<int>();
                for (int row = 0; row <= DesertLoopCourse.Samples; row++)
                {
                    float s = DesertLoopCourse.Distances[row];
                    for (int col = 0; col < count; col++)
                    {
                        int i = row * count + col;
                        Vector3 p = path[row] + DesertLoopCourse.Right(s) * side * (widths[row] + columns[col]);
                        float y;
                        if (ground.Raycast(new Ray(p + Vector3.up * 100, Vector3.down), out var hit, 300)) y = hit.point.y;
                        else { p.y = DesertLoopCourse.Ground(p.x, p.z); y = GroundHeight(p); }
                        p.y = Mathf.Lerp(path[row].y + .025f, y + .022f,
                            Mathf.SmoothStep(0, 1, Mathf.Max(0, columns[col]) / 3.5f));
                        v[i] = p; uv[i] = new Vector2(p.x, p.z) / 6f;
                    }
                    if (row == DesertLoopCourse.Samples) continue;
                    float legacy = DesertLoopCourse.LegacyDistances[row];
                    if (legacy > 35 && legacy < 275) continue;
                    for (int col = 0; col < count - 1; col++)
                    {
                        int a = row * count + col, b = a + count, c = a + 1, d = b + 1;
                        // The next row is evaluated after all vertex positions have been built.
                        triangles.AddRange(side > 0 ? new[] { a, b, c, c, b, d } : new[] { a, c, b, c, d, b });
                    }
                }
                var kept = new List<int>();
                for (int i = 0; i < triangles.Count; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    if (WetTriangle(v[a], v[b], v[c])) continue;
                    int column = Mathf.Min(a % count, Mathf.Min(b % count, c % count));
                    Vector3 center = (v[a] + v[b] + v[c]) / 3;
                    if (column >= 3 && ground.Raycast(new Ray(center + Vector3.up * 100, Vector3.down), out _, 300)) continue;
                    kept.Add(a); kept.Add(b); kept.Add(c);
                }
                var mesh = new UnityEngine.Mesh { name = "Sand shoulder " + side, vertices = v, uv = uv, triangles = kept.ToArray() };
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                MeshObject(root, "Sand shoulder " + side, SaveMesh(mesh, "SandShoulder" + side), sand, true);
            }
        }

        private static void Water(Transform root)
        {
            const int segments = 128;
            var vertices = new Vector3[segments + 1]; var uv = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length]; var triangles = new List<int>();
            vertices[0] = DesertOasisSurface.PondCenter; vertices[0].y = DesertOasisSurface.WaterLevel;
            for (int i = 0; i < segments; i++)
            {
                vertices[i + 1] = DesertOasisSurface.PondPoint(i * Mathf.PI * 2 / segments);
                triangles.Add(0); triangles.Add((i + 1) % segments + 1); triangles.Add(i + 1);
            }
            for (int i = 0; i < vertices.Length; i++) { uv[i] = new Vector2(vertices[i].x, vertices[i].z) * .1f; colors[i] = Color.white; }
            var mesh = new UnityEngine.Mesh { name = "Shallow oasis crossing", vertices = vertices, uv = uv, colors = colors, triangles = triangles.ToArray() };
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            var bounds = mesh.bounds; bounds.Expand(new Vector3(0, 2, 0)); mesh.bounds = bounds;
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "OasisRiverWater.mat");
            if (material == null)
            {
                material = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Maps/JungleRiver/Materials/River_Synty.mat"));
                material.name = "Oasis river water"; AssetDatabase.CreateAsset(material, Folder + "OasisRiverWater.mat");
            }
            MeshObject(root, "Oasis | shallow river-water crossing", SaveMesh(mesh, "OasisCrossing"), material, false);
            foreach (var t in Object.FindObjectsByType<Transform>())
                if (t.name == "Bright oasis | turquoise pond") { Undo.RecordObject(t.gameObject, "Retire separated oasis ponds"); t.gameObject.SetActive(false); }
        }

        private static Bounds BoundsOf(Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>(); var b = renderers[0].bounds;
            foreach (var renderer in renderers) b.Encapsulate(renderer.bounds);
            return b;
        }

        private static bool LaneClear(Bounds b)
        {
            for (int i = 0; i < DesertLoopCourse.Samples; i += 3)
            {
                var p = path[i];
                if (p.y < b.min.y - 5 || p.y > b.max.y + 1) continue;
                float dx = Mathf.Max(b.min.x - p.x, 0, p.x - b.max.x), dz = Mathf.Max(b.min.z - p.z, 0, p.z - b.max.z);
                float clearance = widths[i] + 1;
                if (dx * dx + dz * dz < clearance * clearance) return false;
            }
            return true;
        }

        private static void SnapToGround(Transform t)
        {
            var b = BoundsOf(t);
            if (ground.Raycast(new Ray(b.center + Vector3.up * 100, Vector3.down), out var hit, 300))
                t.position += Vector3.up * (hit.point.y - b.min.y - .08f);
        }

        private static void GroundProps()
        {
            int moved = 0, shoreMoved = 0, unresolved = 0;
            foreach (var t in Object.FindObjectsByType<Transform>())
            {
                if (!t.name.StartsWith("Desert asset |") && !t.name.StartsWith("Oasis layer |")
                    && !t.name.StartsWith("Village |") && t.name != "Oasis bank palm") continue;
                if (t.GetComponentsInChildren<Renderer>().Length == 0) continue;
                var before = t.position;
                Undo.RecordObject(t, "Reground desert scenery");
                SnapToGround(t);
                var b = BoundsOf(t);
                float radius = new Vector2(b.extents.x, b.extents.z).magnitude / DesertOasisSurface.HalfWidth;
                for (int n = 0; n < 70; n++)
                {
                    b = BoundsOf(t);
                    bool wet = DesertOasisSurface.PondMeasure(b.center) - radius < 1.22f;
                    if (!wet && LaneClear(b)) break;
                    Vector3 outward;
                    if (wet)
                    {
                        outward = Vector3.ProjectOnPlane(b.center - DesertOasisSurface.PondCenter, Vector3.up).normalized;
                        if (outward == Vector3.zero) outward = DesertOasisSurface.PondRight;
                        if (n == 0) shoreMoved++;
                    }
                    else
                    {
                        RoadNear(b.center, out float distance, out _);
                        var right = DesertLoopCourse.Right(distance);
                        float side = Vector3.Dot(b.center - DesertOasisSurface.Position(distance), right);
                        outward = right * (side < 0 ? -1 : 1);
                    }
                    t.position += outward;
                    SnapToGround(t);
                }
                b = BoundsOf(t);
                if (!LaneClear(b) || DesertOasisSurface.PondMeasure(b.center) - radius < 1.22f)
                { unresolved++; Debug.LogWarning("Check grounded prop clearance: " + t.name, t); }
                if (Vector3.Distance(before, t.position) > .015f)
                {
                    moved++;
                    if (PrefabUtility.IsPartOfPrefabInstance(t)) PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                }
            }
            Debug.Log("Grounded exterior props=" + moved + " shoreline relocations=" + shoreMoved + " unresolved=" + unresolved);
            File.WriteAllText("output/desert/grounded-props-check.txt",
                "moved=" + moved + " shorelineRelocations=" + shoreMoved + " unresolved=" + unresolved);
        }

        public static void Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (EditorApplication.isPlaying || !scene.path.EndsWith("DesertCarpetSandbox.unity"))
                throw new System.InvalidOperationException("Open desert scene outside Play mode.");
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var root = GameObject.Find(RootName);
            if (root == null)
            {
                root = new GameObject(RootName); root.transform.SetParent(GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform);
                Undo.RegisterCreatedObjectUndo(root, "Grounded desert and oasis");
            }
            path = new Vector3[DesertLoopCourse.Samples + 1]; widths = new float[path.Length];
            for (int i = 0; i < path.Length; i++)
            {
                path[i] = DesertOasisSurface.Position(DesertLoopCourse.Distances[i]);
                widths[i] = DesertLoopCourse.Width(DesertLoopCourse.Distances[i]);
            }
            var terrain = GameObject.Find("Sand road and sculpted dunes"); ground = terrain.GetComponent<MeshCollider>();
            var sand = terrain.GetComponent<Renderer>().sharedMaterial;
            BuildTerrain(terrain);
            foreach (int edge in new[] { 0, -1, 1 }) BuildRoad(edge, sand);
            Physics.SyncTransforms();
            Shoulders(root.transform, sand); Water(root.transform); GroundProps();
            foreach (var t in Object.FindObjectsByType<Transform>())
                if (t.name == "Bridge sandstone pier") { Undo.RecordObject(t.gameObject, "Bury bridge supports in dunes"); t.gameObject.SetActive(false); }
            var camera = GameObject.Find("Desert follow camera").GetComponent<Camera>().GetUniversalAdditionalCameraData();
            Undo.RecordObject(camera, "River shader depth and refraction");
            camera.requiresDepthTexture = true; camera.requiresColorTexture = true;
            EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(scene);
            Debug.Log("Grounded desert terrain and shallow river-water oasis saved.");
        }
    }
}
