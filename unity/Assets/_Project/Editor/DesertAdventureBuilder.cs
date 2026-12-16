using System.Collections.Generic;
using System.IO;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Editor
{
    public static class DesertAdventureBuilder
    {
        private const string Art = "Assets/_Project/Art/Maps/DesertCarpet/Adventure/";
        private const string Palace = "Assets/CGM_EgyptPack/Prefabs/Buildings/LVL_3/Present_House_LVL_3/CGM_ENV_BLD_LVL3_palace1.prefab";
        private static readonly Dictionary<Material, Material> Copies = new Dictionary<Material, Material>();
        private struct Vertex { public Vector3 p; public Vector2 uv; }

        private static Bounds BoundsOf(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>(true);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static Material CopyMaterial(Material source)
        {
            if (Copies.TryGetValue(source, out var cached)) return cached;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
            string path = Art + source.name + "_" + guid.Substring(0, 8) + "_URP.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = source.name + " adventure" };
                string albedo = source.HasProperty("_Albedo_Map") ? "_Albedo_Map" : source.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                if (source.HasProperty(albedo)) material.SetTexture("_BaseMap", source.GetTexture(albedo));
                material.SetColor("_BaseColor", source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor")
                    : source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
                if (source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap"))
                {
                    material.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
                    material.SetFloat("_BumpScale", 0.6f); material.EnableKeyword("_NORMALMAP");
                }
                material.SetFloat("_Smoothness", 0.25f); material.enableInstancing = true;
                AssetDatabase.CreateAsset(material, path);
            }
            Copies[source] = material;
            return material;
        }

        private static Material ColorMaterial(string name, Color color, bool glow = false)
        {
            string path = Art + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            material.SetColor("_BaseColor", color); material.SetFloat("_Smoothness", 0.7f);
            material.SetFloat("_Metallic", 0.35f);
            if (glow) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", color * 0.25f); }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static List<Vertex> Clip(List<Vertex> polygon, int axis, float plane, float sign)
        {
            var output = new List<Vertex>();
            if (polygon.Count == 0) return output;
            Vertex a = polygon[polygon.Count - 1];
            float da = (a.p[axis] - plane) * sign;
            foreach (Vertex b in polygon)
            {
                float db = (b.p[axis] - plane) * sign;
                if ((da >= 0) != (db >= 0))
                {
                    float t = da / (da - db);
                    output.Add(new Vertex { p = Vector3.Lerp(a.p, b.p, t), uv = Vector2.Lerp(a.uv, b.uv, t) });
                }
                if (db >= 0) output.Add(b);
                a = b; da = db;
            }
            return output;
        }

        private static void Emit(List<Vertex> polygon, List<Vertex> output)
        {
            for (int i = 1; i + 1 < polygon.Count; i++)
            { output.Add(polygon[0]); output.Add(polygon[i]); output.Add(polygon[i + 1]); }
        }

        private static Mesh PalaceMesh(Mesh source)
        {
            var vertices = source.vertices; var uv = source.uv; var triangles = source.triangles;
            var output = new List<Vertex>();
            var hole = new Bounds(new Vector3(-3.8f, -2.3f, 0), new Vector3(3f, 5f, 1.8f));
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var poly = new List<Vertex>();
                var bounds = new Bounds(vertices[triangles[i]], Vector3.zero);
                for (int k = 0; k < 3; k++)
                {
                    int index = triangles[i + k]; bounds.Encapsulate(vertices[index]);
                    poly.Add(new Vertex { p = vertices[index], uv = uv[index] });
                }
                if (!bounds.Intersects(hole)) { Emit(poly, output); continue; }
                for (int axis = 0; axis < 3 && poly.Count > 0; axis++)
                {
                    Emit(Clip(poly, axis, hole.min[axis], -1), output);
                    poly = Clip(poly, axis, hole.min[axis], 1);
                    Emit(Clip(poly, axis, hole.max[axis], 1), output);
                    poly = Clip(poly, axis, hole.max[axis], -1);
                }
            }
            output = OpenEntrance(output);
            var points = new Vector3[output.Count]; var textureUV = new Vector2[output.Count]; var indices = new int[output.Count];
            for (int i = 0; i < output.Count; i++)
            {
                Vector3 p = output[i].p;
                float s = DesertAdventureZones.PalaceCenter - p.x * 6f;
                float width = Mathf.Abs(p.z) <= 0.8f ? Mathf.Abs(p.z) * 8f
                    : Mathf.LerpUnclamped(6.4f, 16f, (Mathf.Abs(p.z) - 0.8f) / 4.3f);
                points[i] = DesertLoopCourse.At(s) + DesertLoopCourse.Right(s) * Mathf.Sign(p.z) * width
                    + Vector3.up * ((p.y + 4.48f) * 2.4f + 0.08f);
                textureUV[i] = output[i].uv; indices[i] = i;
            }
            var mesh = new Mesh { name = "PalacePassage", indexFormat = IndexFormat.UInt32,
                vertices = points, uv = textureUV, triangles = indices };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static List<Vertex> OpenEntrance(List<Vertex> input)
        {
            var output = new List<Vertex>();
            var aperture = new Bounds(new Vector3(3.9f, -2.5f, 0), new Vector3(3.2f, 5.6f, 1.8f));
            for (int i = 0; i < input.Count; i += 3)
            {
                var poly = new List<Vertex> { input[i], input[i + 1], input[i + 2] };
                var bounds = new Bounds(input[i].p, Vector3.zero);
                bounds.Encapsulate(input[i + 1].p); bounds.Encapsulate(input[i + 2].p);
                if (!bounds.Intersects(aperture)) { Emit(poly, output); continue; }
                for (int axis = 0; axis < 3 && poly.Count > 0; axis++)
                {
                    Emit(Clip(poly, axis, aperture.min[axis], -1), output);
                    poly = Clip(poly, axis, aperture.min[axis], 1);
                    Emit(Clip(poly, axis, aperture.max[axis], 1), output);
                    poly = Clip(poly, axis, aperture.max[axis], -1);
                }
            }
            return output;
        }

        public static void RebuildPalacePassage()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Palace).GetComponent<MeshFilter>().sharedMesh;
            var asset = AssetDatabase.LoadAssetAtPath<Mesh>(Art + "PalacePassage.asset");
            Undo.RecordObject(asset, "Open palace entrance and exit");
            var generated = PalaceMesh(source);
            EditorUtility.CopySerialized(generated, asset);
            Object.DestroyImmediate(generated);
            var collider = GameObject.Find("Egyptian palace | dark treasure passage").GetComponent<MeshCollider>();
            collider.sharedMesh = null; collider.sharedMesh = asset;
            AssetDatabase.SaveAssets();
        }

        private static GameObject Prop(string path, string name, Vector3 position, float size, Transform parent, bool height = true)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!source) throw new System.InvalidOperationException("Missing prop: " + path);
            var g = (GameObject)PrefabUtility.InstantiatePrefab(source);
            g.name = name; g.transform.SetParent(parent); g.transform.position = position;
            var bounds = BoundsOf(g);
            g.transform.localScale *= size / (height ? bounds.size.y : Mathf.Max(bounds.size.x, bounds.size.z));
            bounds = BoundsOf(g);
            g.transform.position += new Vector3(position.x - bounds.center.x, position.y - bounds.min.y, position.z - bounds.center.z);
            foreach (var renderer in g.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = CopyMaterial(materials[i]);
                renderer.sharedMaterials = materials;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            foreach (var c in g.GetComponentsInChildren<Collider>()) { c.enabled = false; PrefabUtility.RecordPrefabInstancePropertyModifications(c); }
            PrefabUtility.RecordPrefabInstancePropertyModifications(g.transform);
            return g;
        }

        private static Vector3 RoomPoint(float distance, float offset) => DesertLoopCourse.At(distance)
            + DesertLoopCourse.Right(distance) * offset + Vector3.up * 0.12f;

        private static void Treasure(Transform room)
        {
            const string generic = "Assets/Synty/PolygonGeneric/Prefabs/Props/";
            var gems = new[] { ColorMaterial("Sapphire", new Color(0.03f, 0.3f, 0.95f), true),
                ColorMaterial("Emerald", new Color(0.03f, 0.8f, 0.4f), true), ColorMaterial("Ruby", new Color(0.9f, 0.05f, 0.15f), true) };
            for (int row = 0; row < 7; row++) foreach (int side in new[] { -1, 1 })
            {
                float s = 89 + row * 4.8f;
                var chest = Prop(generic + "SM_Gen_Prop_Chest_0" + (row % 2 + 1) + ".prefab", "Palace treasure chest",
                    RoomPoint(s, side * 8.5f), 1.2f, room);
                chest.transform.rotation = Quaternion.LookRotation(-DesertLoopCourse.Right(s) * side);
                PrefabUtility.RecordPrefabInstancePropertyModifications(chest.transform);
                for (int k = 0; k < 3; k++)
                {
                    var p = RoomPoint(s + k * 0.75f - 0.6f, side * (5.8f + k * 1.3f));
                    Prop(generic + "SM_Gen_Prop_Coin_Pile_0" + (k % 2 + 1) + ".prefab", "Palace golden coin pile", p, 1.4f + k * 0.3f, room, false);
                    var gem = GameObject.CreatePrimitive(PrimitiveType.Sphere); gem.name = "Palace precious gem";
                    gem.transform.SetParent(room); gem.transform.position = p + Vector3.up * 0.26f;
                    gem.transform.localScale = new Vector3(0.22f, 0.35f, 0.22f);
                    gem.GetComponent<Renderer>().sharedMaterial = gems[(row + k) % gems.Length];
                    Object.DestroyImmediate(gem.GetComponent<Collider>());
                }
            }
            var flameMaterial = ColorMaterial("Flame amber", new Color(1, 0.35f, 0.025f), true);
            for (int i = 0; i < 4; i++)
            {
                float s = 90 + i * 9;
                float side = i % 2 == 0 ? -1 : 1;
                var position = RoomPoint(s, side * 9.1f);
                Prop("Assets/CGM_EgyptPack/Prefabs/Props/CGM_ENV_PRP_fire_bowl1.prefab", "Palace brazier", position, 1.1f, room);
                var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere); flame.name = "Warm brazier flame";
                flame.transform.SetParent(room); flame.transform.position = position + Vector3.up * 1.2f;
                flame.transform.localScale = new Vector3(0.45f, 0.85f, 0.45f);
                flame.GetComponent<Renderer>().sharedMaterial = flameMaterial; Object.DestroyImmediate(flame.GetComponent<Collider>());
                var light = flame.AddComponent<Light>(); light.type = LightType.Point;
                light.color = new Color(1, 0.53f, 0.18f); light.intensity = 7; light.range = 14;
                light.shadows = LightShadows.None;
            }
        }

        private static void Oasis(Transform root)
        {
            var material = new Material(Shader.Find("Noddsay/Desert/Oasis Water"));
            AssetDatabase.CreateAsset(material, Art + "OasisWater.mat");
            foreach (int side in new[] { -1, 1 })
            {
                var points = new List<Vector3>(); var uv = new List<Vector2>(); var indices = new List<int>();
                const int rows = 65;
                for (int i = 0; i < rows; i++)
                {
                    float t = i / (float)(rows - 1);
                    float s = Mathf.Lerp(DesertAdventureZones.OasisEntry, DesertAdventureZones.OasisExit, t);
                    float span = 9f * Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow(t * 2 - 1, 2)));
                    for (int edge = 0; edge < 2; edge++)
                    {
                        var p = DesertLoopCourse.At(s) + DesertLoopCourse.Right(s) * side * (23 + (edge == 0 ? -span : span));
                        p.y = DesertAdventureZones.WaterHeight;
                        points.Add(p); uv.Add(new Vector2(edge, t));
                    }
                    if (i == rows - 1) continue;
                    int a = i * 2;
                    indices.AddRange(side == 1 ? new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }
                        : new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
                }
                var mesh = new Mesh { name = "Oasis pond", vertices = points.ToArray(), uv = uv.ToArray(), triangles = indices.ToArray() };
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, Art + "OasisPond" + side + ".asset");
                var pond = new GameObject("Bright oasis | turquoise pond"); pond.transform.SetParent(root);
                pond.AddComponent<MeshFilter>().sharedMesh = mesh; pond.AddComponent<MeshRenderer>().sharedMaterial = material;
                for (int i = 0; i < 10; i++)
                {
                    float s = DesertAdventureZones.OasisEntry + 4 + i * 5;
                    var p = DesertLoopCourse.At(s) + DesertLoopCourse.Right(s) * side * (i % 2 == 0 ? 35 : 12);
                    p.y = DesertAdventureZones.OasisGround(p, DesertLoopCourse.Ground(p.x, p.z));
                    Prop("Assets/PolyRonin/Desert Village/Prefabs/Palm.prefab", "Oasis bank palm", p, 8 + i % 3, root);
                }
            }
        }

        public static void Apply()
        {
            if (EditorApplication.isPlaying || GameObject.Find("Desert adventure | palace and oasis"))
                throw new System.InvalidOperationException("Adventure already built, or editor is playing.");
            var world = GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform;
            var root = new GameObject("Desert adventure | palace and oasis"); root.transform.SetParent(world);
            Undo.RegisterCreatedObjectUndo(root, "Build palace and oasis");
            Copies.Clear();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Palace);
            var mesh = PalaceMesh(source.GetComponent<MeshFilter>().sharedMesh);
            AssetDatabase.CreateAsset(mesh, Art + "PalacePassage.asset");
            var room = new GameObject("Egyptian palace | dark treasure passage"); room.transform.SetParent(root.transform);
            room.AddComponent<MeshFilter>().sharedMesh = mesh;
            room.AddComponent<MeshRenderer>().sharedMaterial = CopyMaterial(source.GetComponent<Renderer>().sharedMaterial);
            room.AddComponent<MeshCollider>().sharedMesh = mesh;
            ClearExistingDecorations(world, mesh.bounds);
            Treasure(room.transform);
            var oasis = new GameObject("Bright oasis | palms and water"); oasis.transform.SetParent(root.transform);
            Oasis(oasis.transform);
            var ground = GameObject.Find("Sand road and sculpted dunes");
            var old = ground.GetComponent<MeshFilter>().sharedMesh;
            var terrain = Object.Instantiate(old); terrain.name = "Adventure dunes and oasis basins";
            var vertices = terrain.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i].y = DesertAdventureZones.OasisGround(vertices[i], vertices[i].y);
            terrain.vertices = vertices; terrain.RecalculateBounds(); terrain.RecalculateNormals();
            AssetDatabase.CreateAsset(terrain, Art + "AdventureDunes.asset");
            Undo.RecordObject(ground.GetComponent<MeshFilter>(), "Oasis terrain");
            Undo.RecordObject(ground.GetComponent<MeshCollider>(), "Oasis terrain collision");
            ground.GetComponent<MeshFilter>().sharedMesh = terrain;
            ground.GetComponent<MeshCollider>().sharedMesh = terrain;
            FinishTreasureAndGrounding();
            var carpet = Object.FindAnyObjectByType<DesertCarpetController>();
            var zones = Undo.AddComponent<DesertAdventureZones>(carpet.gameObject);
            zones.sun = GameObject.Find("Desert afternoon sun").GetComponent<Light>();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene()); AssetDatabase.SaveAssets();
        }

        public static void FinishTreasureAndGrounding()
        {
            var gold = ColorMaterial("Treasure gold", new Color(1, 0.64f, 0.08f), true);
            gold.SetFloat("_Metallic", 0.75f); gold.SetFloat("_Smoothness", 0.65f);
            foreach (var t in Object.FindObjectsByType<Transform>())
            {
                if (t.name != "Palace golden coin pile") continue;
                foreach (var renderer in t.GetComponentsInChildren<Renderer>())
                {
                    Undo.RecordObject(renderer, "Golden palace treasure");
                    renderer.sharedMaterial = gold;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            }
            var terrain = GameObject.Find("Sand road and sculpted dunes").GetComponent<MeshCollider>();
            float horizon = GameObject.Find("Distant sand horizon").GetComponent<Renderer>().bounds.max.y;
            foreach (var t in Object.FindObjectsByType<Transform>())
            {
                if (t.name != "Distant sandstone mesa") continue;
                var b = BoundsOf(t.gameObject); float lowest = float.MaxValue;
                for (int x = 0; x <= 4; x++) for (int z = 0; z <= 4; z++)
                {
                    var p = new Vector3(Mathf.Lerp(b.min.x, b.max.x, x / 4f), 500, Mathf.Lerp(b.min.z, b.max.z, z / 4f));
                    float y = terrain.Raycast(new Ray(p, Vector3.down), out var hit, 1000) ? hit.point.y : horizon;
                    lowest = Mathf.Min(lowest, y);
                }
                Undo.RecordObject(t, "Ground mesa footprint");
                t.position += Vector3.up * (lowest - b.min.y - 0.15f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
        }

        private static void ClearExistingDecorations(Transform world, Bounds palace)
        {
            palace.Expand(4);
            foreach (var t in world.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Desert asset |") && !t.name.StartsWith("Oasis layer |") && !t.name.StartsWith("Village |")
                    && t.name != "Distant sandstone mesa") continue;
                if (t.GetComponentsInChildren<Renderer>(true).Length == 0) continue;
                var b = BoundsOf(t.gameObject);
                bool room = b.min.x < palace.max.x && b.max.x > palace.min.x && b.min.z < palace.max.z && b.max.z > palace.min.z;
                bool water = DesertAdventureZones.PondMeasure(b.center) < 1.35f;
                if (!room && !water) continue;
                Undo.RecordObject(t, "Clear palace and oasis scenery");
                int seed = 0; float best = float.MaxValue;
                for (int i = 0; i < DesertLoopCourse.Samples; i += 2)
                {
                    float sq = (DesertLoopCourse.Points[i] - b.center).sqrMagnitude;
                    if (sq < best) { best = sq; seed = i; }
                }
                float s = DesertLoopCourse.Distances[seed];
                Vector3 right = DesertLoopCourse.Right(s);
                float side = Mathf.Sign(Vector3.Dot(b.center - DesertLoopCourse.At(s), right));
                for (int step = 0; step < 40; step++)
                {
                    t.position += right * (side == 0 ? 1 : side) * 3;
                    b = BoundsOf(t.gameObject);
                    room = b.min.x < palace.max.x && b.max.x > palace.min.x && b.min.z < palace.max.z && b.max.z > palace.min.z;
                    water = DesertAdventureZones.PondMeasure(b.center) < 1.35f;
                    if (!room && !water) break;
                }
                b = BoundsOf(t.gameObject);
                t.position += Vector3.up * (DesertAdventureZones.OasisGround(b.center, DesertLoopCourse.Ground(b.center.x, b.center.z)) - b.min.y);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
        }
    }
}
