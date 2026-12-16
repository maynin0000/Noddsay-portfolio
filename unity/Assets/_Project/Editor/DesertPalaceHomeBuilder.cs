using System.Linq;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    // "Home": a golden-domed palace straight ahead of the finish line, seen through the palace gate as the racers come in.
    // Assembled from Low Poly Arabian City Pack pieces (towers with blue bands, onion domes, striped walls, the red arched
    // door, date palms); the domes get a gold material. Purely scenery: it stands well off the road and has no colliders.
    // Re-running replaces the previous palace.
    public static class DesertPalaceHomeBuilder
    {
        private const string RootName = "FINISH | palace of home";
        private const string Pieces = "Assets/Low Poly Arabian City Pack/Prefabs/Pieces/";
        private const string GoldPath = "Assets/_Project/Art/Maps/DesertCarpet/Palace/PalaceDomeGold.mat";
        // Palace centre: this far past the finish line, and this far to its right (+) along the course's right vector.
        private const float Ahead = 85f, Side = 6f;

        private static Transform root;
        private static Material gold;
        private static Vector3 origin;

        [MenuItem("noddsay/Sandbox/Build Palace Of Home At Finish")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new System.InvalidOperationException("Exit Play mode first.");
            var world = GameObject.Find("EGYPT | dunes, pyramids and ancient road");
            if (!world) throw new System.InvalidOperationException("Desert scene is not open.");
            Undo.IncrementCurrentGroup(); Undo.SetCurrentGroupName("Palace of home"); int group = Undo.GetCurrentGroup();
            foreach (var old in world.transform.Cast<Transform>().Where(t => t.name == RootName).ToList()) Undo.DestroyObjectImmediate(old.gameObject);

            gold = AssetDatabase.LoadAssetAtPath<Material>(GoldPath);
            if (!gold)
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(GoldPath)); AssetDatabase.Refresh();
                gold = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Palace dome gold" };
                gold.SetColor("_BaseColor", new Color(1f, .76f, .22f)); gold.SetFloat("_Metallic", .55f); gold.SetFloat("_Smoothness", .62f);
                AssetDatabase.CreateAsset(gold, GoldPath);
            }

            // Frame: z along the course's heading at the line (away from the racers), x to its right; the facade is at -z,
            // facing the racers as they come in.
            float finish = Object.FindObjectsByType<DesertCarpetController>(FindObjectsInactive.Include).Select(c => c.startDistance).DefaultIfEmpty(586).First();
            var line = DesertOasisSurface.Position(finish); var t = DesertLoopCourse.Tangent(finish);
            var forward = new Vector3(t.x, 0, t.z).normalized;
            origin = line + forward * Ahead + DesertLoopCourse.Right(finish) * Side;
            origin.y = GroundUnder(origin, 30f) - 1.5f;

            root = new GameObject(RootName).transform; root.SetParent(world.transform, false);
            root.SetPositionAndRotation(origin, Quaternion.LookRotation(forward));
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Palace of home");

            // Main hall, its drum and the great dome. Blocks reach 6 m below the floor so slopes never show a gap.
            Block("Main hall", 0, 0, 48, 24, 36);
            Block("Dome drum", 0, 24, 26, 8, 26, 0);
            Piece("Fort Set/dome4", "Great golden dome", 0, 32, 0, 9.2f, true);
            // Side wings ending in corner towers.
            foreach (int s in new[] { -1, 1 })
            {
                Block("Wing", s * 34, 0, 20, 16, 26, -2);
                Tower("Fort Set/fort_tower4", "Fort Set/dome3", "Front corner tower", s * 22, -17, 4.6f, 9.6f, 4.6f);
                Tower("Fort Set/fort_tower0", "Fort Set/dome3", "Wing tower", s * 45, -12, 2.6f, 6.6f, 3.9f);
                Tower("Fort Set/fort_tower5", "Fort Set/dome2", "Door tower", s * 11.5f, -20, 2.1f, 4.1f, 2.9f);
                Tower("Fort Set/fort_tower4", "Fort Set/dome3", "Rear tower", s * 20, 16, 3.8f, 8.4f, 3.8f);
            }
            // The red arched door in the middle of the facade. The model faces its own +z, so it is turned round; its pivot is
            // then its front face, and the frame stands 3 m proud of the wall.
            Piece("Fort Set/palace_door_frame", "Red arched door", 0, 0, -21.3f, 6.4f, false);
            root.Find("Red arched door").localRotation = Quaternion.Euler(0, 180, 0);
            Record(root.Find("Red arched door"));
            // Date palms in the forecourt.
            foreach (var (x, z, s) in new[] { (-30f, -27f, 4.4f), (30f, -26f, 4.1f), (-17f, -31f, 3.7f), (17f, -32f, 3.9f), (-41f, -22f, 3.6f), (41f, -23f, 4f) })
                Piece("Trees/date_tree0", "Forecourt date palm", x, 0, z, s, false, true);

            foreach (var c in root.GetComponentsInChildren<Collider>(true)) { c.enabled = false; Record(c); }
            // Scenery that stood on the palace grounds or its forecourt (the mesa, rocks, cacti, a village house) is
            // switched off, not deleted, so the facade reads clearly from the finish line.
            int cleared = 0;
            foreach (var item in Object.FindObjectsByType<Transform>())
            {
                bool scenery = item.name == "Distant sandstone mesa" || item.name.StartsWith("Desert asset |") || item.name.StartsWith("Village |") || item.name.StartsWith("Oasis layer |");
                if (!scenery || item.IsChildOf(root) || item.GetComponentsInChildren<Renderer>().Length == 0) continue;
                var centre = Bounds(item).center; var local = root.InverseTransformPoint(centre);
                if (Mathf.Abs(local.x) > 52f || local.z < -46f || local.z > 42f || RoadDistance(centre) < 14f) continue;
                Undo.RecordObject(item.gameObject, "Clear palace grounds"); item.gameObject.SetActive(false); cleared++;
            }
            // The finish gate's onion domes match the palace's.
            var gate = GameObject.Find("FINISH | palace gate");
            if (gate)
                foreach (var r in gate.GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("dome")))
                {
                    Undo.RecordObject(r, "Golden gate domes"); r.sharedMaterials = r.sharedMaterials.Select(_ => gold).ToArray(); Record(r);
                }
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene); AssetDatabase.SaveAssets();
            var all = Bounds(root);
            Debug.Log($"[PalaceOfHome] built at {origin} ({Ahead} m past the finish line): size {all.size}, scenery cleared {cleared}");
        }

        // A striped wall block: x/z along the palace frame, y from the floor, sized in metres.
        private static void Block(string name, float x, float y, float width, float height, float depth, float z = 0)
        {
            var go = Spawn("Casbah Set/basic_structure_stripe", name);
            const float sink = 6f;
            go.transform.localPosition = new Vector3(x, y - (y == 0 ? sink : 0), z);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(width, (height + (y == 0 ? sink : 0)) / 2.5f, depth);
            Record(go.transform);
        }

        private static void Tower(string tower, string dome, string name, float x, float z, float radiusScale, float heightScale, float domeScale)
        {
            var body = Spawn(tower, name);
            body.transform.localPosition = new Vector3(x, -6f, z); body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = new Vector3(radiusScale, heightScale, radiusScale);
            Record(body.transform);
            float top = Bounds(body.transform).max.y - root.position.y;
            Piece(dome, name + " dome", x, top - .2f, z, domeScale, true);
        }

        private static void Piece(string asset, string name, float x, float y, float z, float scale, bool golden, bool ground = false)
        {
            var go = Spawn(asset, name);
            go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one * scale;
            go.transform.localPosition = new Vector3(x, y, z);
            if (ground)
            {
                var p = go.transform.position; go.transform.position = new Vector3(p.x, GroundUnder(p, 2f) - .2f, p.z);
                go.transform.localRotation = Quaternion.Euler(0, (x * 37 + z * 11) % 360, 0);
            }
            if (golden)
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { r.sharedMaterials = r.sharedMaterials.Select(_ => gold).ToArray(); Record(r); }
            Record(go.transform);
        }

        private static GameObject Spawn(string asset, string name)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Pieces + asset + ".prefab");
            if (!source) throw new System.InvalidOperationException("Missing palace piece: " + asset);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source, root.gameObject.scene);
            go.name = name; go.transform.SetParent(root, false);
            return go;
        }

        private static void Record(Object o) { if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o); }

        // Horizontal distance to the nearest course centre point; roadside dressing near the bend after the line stays.
        private static float RoadDistance(Vector3 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < DesertLoopCourse.Samples; i++)
            {
                var a = DesertLoopCourse.Points[i];
                best = Mathf.Min(best, new Vector2(a.x - p.x, a.z - p.z).magnitude);
            }
            return best;
        }

        // Average sand height under a footprint (the terrain only), for seating the palace.
        private static float GroundUnder(Vector3 centre, float radius)
        {
            var ground = GameObject.Find("Sand road and sculpted dunes").GetComponent<MeshCollider>();
            float sum = 0; int n = 0;
            for (float dx = -radius; dx <= radius; dx += radius / 3)
                for (float dz = -radius; dz <= radius; dz += radius / 3)
                    if (ground.Raycast(new Ray(new Vector3(centre.x + dx, 500, centre.z + dz), Vector3.down), out var hit, 1000)) { sum += hit.point.y; n++; }
            return n > 0 ? sum / n : centre.y;
        }

        private static Bounds Bounds(Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
