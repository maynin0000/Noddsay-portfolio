using System;
using System.IO;
using Noddsay.Desert;
using Noddsay.EnvironmentSandbox;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    public static class CourseGuideInstaller
    {
        private const string Group = "Course guidance | visual only";
        private const string Art = "Assets/_Project/Art/Maps/CourseGuides";
        private static Material rail, board, arrow, reverseArrow, frame, post;
        private static bool desertStyle;
        private static Transform root;

        [MenuItem("noddsay/Environment/Apply River and Desert Guides")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play before installing guides.");
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save open scenes before installing guides.");
            var setup = EditorSceneManager.GetSceneManagerSetup();
            Directory.CreateDirectory(Art);
            rail = Material("Warm wood", new Color(.36f, .19f, .07f));
            board = Material("Midnight blue", new Color(.018f, .07f, .12f));
            var glow = Shader.Find("Noddsay/Environment/Course Guide Glow");
            if (!glow || ShaderUtil.ShaderHasError(glow)) throw new InvalidOperationException("Guide glow shader is missing or has compile errors.");
            arrow = Material("Guide arrow glow", new Color(1f, .55f, .035f));
            arrow.shader = glow;
            arrow.SetColor("_BaseColor", new Color(1f, .55f, .035f));
            arrow.SetFloat("_Direction", 1);
            reverseArrow = Material("Guide arrow glow left", new Color(1f, .55f, .035f));
            reverseArrow.shader = glow;
            reverseArrow.SetColor("_BaseColor", new Color(1f, .55f, .035f));
            reverseArrow.SetFloat("_Direction", -1);
            EditorUtility.SetDirty(arrow);
            EditorUtility.SetDirty(reverseArrow);
            try
            {
                Build(false);
                Build(true);
                AssetDatabase.SaveAssets();
            }
            finally { if (Array.Exists(setup, item => item.isLoaded && item.isActive)) EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }

        public static void Capture()
        {
            Directory.CreateDirectory("output/course-guides");
            foreach (bool desert in new[] { false, true })
            {
                string stage = desert ? "Stage02_Desert" : "Stage01_River";
                EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + stage + ".unity");
                float distance = desert ? DesertLoopCourse.FromLegacy(388) : 145;
                Vector3 position = Position(distance, desert);
                Vector3 target = Position(distance + 28, desert);
                var go = new GameObject("Guide review camera");
                var camera = go.AddComponent<Camera>();
                camera.transform.position = position + Vector3.up * 5;
                camera.transform.LookAt(target + Vector3.up * 1.5f);
                camera.fieldOfView = 65;
                var texture = new RenderTexture(1280, 720, 24);
                camera.targetTexture = texture;
                camera.Render();
                RenderTexture.active = texture;
                var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                image.Apply();
                File.WriteAllBytes("output/course-guides/" + stage + ".png", image.EncodeToPNG());
                RenderTexture.active = null;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(image);
                texture.Release();
                UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
        private static Material Material(string name, Color color)
        {
            string path = Art + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void Build(bool desert)
        {
            desertStyle = desert;
            frame = Material(desert ? "Sandstone frame" : "Turquoise frame", desert ? new Color(.78f,.47f,.22f) : new Color(.08f,.65f,.65f));
            post = Material(desert ? "Sandstone posts" : "Bamboo posts", desert ? new Color(.72f,.59f,.39f) : new Color(.62f,.4f,.14f));
            string stage = desert ? "Stage02_Desert" : "Stage01_River";
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/" + stage + ".unity");
            foreach (var item in scene.GetRootGameObjects())
                if (item.name == Group) UnityEngine.Object.DestroyImmediate(item);
            root = new GameObject(Group).transform;
            Physics.SyncTransforms();
            float length = desert ? DesertLoopCourse.Length : TropicalRiverCourse.ApproximateLength;
            for (float d = 12; d < length - 12; d += 6)
            {
                // Leave launch, waterfall flight and cave portals unobstructed visually.
                if (!desert && d > 300 && d < 367) continue;
                float legacy = desert ? DesertLoopCourse.ToLegacy(d) : 0;
                if (desert && (legacy < 275 || legacy > 375 && legacy < 445)) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 a = Boundary(d, desert, side);
                    Vector3 b = Boundary(d + 6, desert, side);
                    Rail(a, b, Position(d + 3, desert) - (a + b) * .5f, b - a, ((int)d / 6) % 2 == 0);
                }
            }
            if (desert)
            {
                Vector3 exit = DesertOasisSurface.Position(DesertLoopCourse.FromLegacy(455));
                for (int i = 0; i < 48; i++)
                {
                    float angle = i * Mathf.PI * 2 / 48;
                    if (Mathf.Abs(Mathf.Sin(angle)) > .88f) continue;
                    Vector3 a = DesertOasisSurface.PondPoint(angle, 1.025f);
                    Vector3 b = DesertOasisSurface.PondPoint(angle + Mathf.PI * 2 / 48, 1.025f);
                    Vector3 middle = (a + b) * .5f;
                    bool portal = false;
                    for (float legacy = 365; legacy <= 470; legacy += 2)
                    {
                        if (legacy > 392 && legacy < 428) continue;
                        Vector3 route = DesertOasisSurface.Position(DesertLoopCourse.FromLegacy(legacy));
                        if (Vector3.ProjectOnPlane(middle - route, Vector3.up).magnitude < DesertLoopCourse.HalfWidth + 2.5f)
                        { portal = true; break; }
                    }
                    if (!portal) Rail(a, b, DesertOasisSurface.PondCenter - middle, exit - middle, i % 3 == 0);
                }
            }
            if (root.GetComponentsInChildren<Collider>().Length != 0)
                throw new InvalidOperationException("Visual guides must not have colliders.");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("COURSE_GUIDES_OK " + stage + " parts=" + root.childCount + " colliders=0");
        }

        private static Vector3 Position(float d, bool desert) => desert
            ? DesertOasisSurface.Position(d) : TropicalRiverCourse.CenterAtDistance(d);

        private static Vector3 Boundary(float distance, bool desert, int side)
        {
            Vector3 forward = desert ? DesertOasisSurface.Tangent(distance)
                : TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(distance));
            float width = desert ? DesertLoopCourse.Width(distance)
                : TropicalRiverCourse.HalfWidth(TropicalRiverCourse.ParameterAtDistance(distance));
            return Position(distance, desert) + Vector3.Cross(Vector3.up, forward).normalized * (width + .7f) * side;
        }

        private static void Rail(Vector3 a, Vector3 b, Vector3 inward, Vector3 travel, bool panel)
        {
            Vector3 tangent = Vector3.ProjectOnPlane(b - a, Vector3.up).normalized;
            Vector3 normal = Vector3.Cross(tangent, Vector3.up);
            if (Vector3.Dot(normal, inward) < 0) normal = -normal;
            Quaternion rotation = Quaternion.LookRotation(-normal);
            float orientation = Vector3.Dot(rotation * Vector3.right, b - a) >= 0 ? 1f : -1f;
            rotation = Quaternion.LookRotation(-normal, Vector3.Cross(-normal, (b - a).normalized * orientation));
            Vector3 localRight = rotation * Vector3.right;
            float length = Vector3.Distance(a, b);
            Vector3 center = (a + b) * .5f + Vector3.up * 1.25f;
            foreach (float height in new[] { -.55f, .55f })
                Cube("Wood rail", center + rotation * new Vector3(0, height, .12f), rotation,
                    new Vector3(length + .08f, .18f, .22f), rail);
            Cube("Rail post", a + Vector3.up * .95f, Quaternion.identity,
                new Vector3(desertStyle ? .48f : .28f, 1.9f, desertStyle ? .48f : .28f), post);
            Cube("Post cap", a + Vector3.up * 1.94f, Quaternion.identity,
                new Vector3(desertStyle ? .58f : .37f, .14f, desertStyle ? .58f : .37f), frame);
            if (!panel) return;
            // Keep existing scenery intact; slide only panels that intersect authored rocks.
            bool clear = false;
            foreach (float shift in new[] { 0f, -1.5f, 1.5f, -3f, 3f })
            {
                Vector3 candidate = center + localRight * shift;
                var overlaps = Physics.OverlapBox(candidate, new Vector3(1.8f, .75f, .45f), rotation,
                    ~0, QueryTriggerInteraction.Ignore);
                if (Array.Exists(overlaps, collider => collider.name.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                center = candidate;
                clear = true;
                break;
            }
            if (!clear) return;
            Cube("Spaced arrow frame", center, rotation, new Vector3(3.25f, 1.28f, .26f), frame);
            Cube("Spaced arrow board", center + rotation * new Vector3(0, 0, -.16f), rotation,
                new Vector3(3f, 1.04f, .12f), board);
            int direction = Vector3.Dot(localRight, travel) >= 0 ? 1 : -1;
            var neon = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.DestroyImmediate(neon.GetComponent<Collider>());
            neon.name = "Neon rail chevrons";
            neon.transform.SetParent(root);
            neon.transform.SetPositionAndRotation(center + rotation * new Vector3(0, 0, -.25f), rotation);
            neon.transform.localScale = new Vector3(3.6f, 1.65f, 1);
            var renderer = neon.GetComponent<Renderer>();
            renderer.sharedMaterial = direction > 0 ? arrow : reverseArrow;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        private static void Cube(string name, Vector3 p, Quaternion rotation, Vector3 scale, Material material)
        {
            var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(item.GetComponent<Collider>());
            item.name = name;
            item.transform.SetParent(root);
            item.transform.SetPositionAndRotation(p, rotation);
            item.transform.localScale = scale;
            item.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
