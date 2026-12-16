using System.Collections.Generic;
using System.IO;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Noddsay.Editor
{
    public static class DesertCarpetSandboxBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox/DesertCarpetSandbox.unity";
        private const string Art = "Assets/_Project/Art/Maps/DesertCarpet";
        private static Material sand, stone, stoneLight, gold, green, darkGreen, cloth, blue;
        private static Transform world;

        [MenuItem("noddsay/Sandbox/Open Desert Carpet")]
        public static void Open()
        {
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            else BuildArt();
        }

        public static void BuildArt()
        {
            if (File.Exists(ScenePath)) throw new System.InvalidOperationException("Desert scene already exists. Open it to keep edits.");
            Directory.CreateDirectory(Art);
            AssetDatabase.Refresh();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            world = new GameObject("EGYPT | dunes, pyramids and ancient road").transform;
            sand = Material("Golden ripple sand", new Color(0.94f, 0.64f, 0.25f));
            stone = Material("Warm sandstone", new Color(0.76f, 0.49f, 0.24f));
            stoneLight = Material("Sunlit limestone", new Color(0.95f, 0.76f, 0.43f));
            gold = Material("Antique gold", new Color(0.93f, 0.62f, 0.13f), 0.65f);
            green = Material("Cactus jade", new Color(0.24f, 0.43f, 0.12f));
            darkGreen = Material("Cactus ribs", new Color(0.13f, 0.28f, 0.075f));
            cloth = Material("Royal garnet carpet", new Color(0.32f, 0.025f, 0.09f));
            blue = Material("Lapis lazuli", new Color(0.035f, 0.35f, 0.48f));
            Lighting();
            Terrain();
            Shape("Distant sand horizon", PrimitiveType.Plane, new Vector3(0, -4, 250), new Vector3(100, 1, 100), sand);
            Pyramid(new Vector3(-45, 0, 55), 52, 38);
            Pyramid(new Vector3(85, 0, 105), 65, 48);
            Pyramid(new Vector3(-65, 0, 175), 72, 52);
            Pyramid(new Vector3(75, 0, 255), 55, 39);
            Sphinx(new Vector3(38, 0, 47));
            Obelisk(new Vector3(-17, 0, 26), 13);
            Obelisk(new Vector3(28, 0, 204), 14);
            for (int i = 0; i < 7; i++)
            {
                float z = 187 + i * 6f;
                foreach (float side in new[] { -1f, 1f }) Column(DesertCourse.Center(z) + Vector3.right * side * 13f, 7f);
            }
            var random = new System.Random(110326);
            for (int i = 0; i < 105; i++)
            {
                float z = -18 + (float)random.NextDouble() * 308;
                float side = i % 2 == 0 ? -1 : 1;
                float x = DesertCourse.CenterX(z) + side * (12 + (float)random.NextDouble() * 22);
                var p = new Vector3(x, DesertCourse.Ground(x, z), z);
                if (i % 3 == 0) Cactus(p, 2.2f + (float)random.NextDouble() * 3.8f);
                else Rock(p, 0.7f + (float)random.NextDouble() * 2f);
            }
            for (int i = 0; i < 18; i++)
            {
                float z = 12 + i * 15;
                var p = DesertCourse.Center(z) + Vector3.right * (i % 2 == 0 ? -11.5f : 11.5f);
                Cactus(p, i < 4 ? 5.5f : 3.4f);
            }
            Gate(4, "START | valley of the sun");
            Gate(DesertCourse.Length, "FINISH | temple of the sun");
            Carpet();
            var camera = new GameObject("Desert follow camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 57;
            camera.nearClipPlane = 0.15f;
            camera.farClipPlane = 700;
            camera.transform.position = new Vector3(0, 5, -7);
            camera.transform.LookAt(new Vector3(2, 1.5f, 12));
            camera.gameObject.AddComponent<AudioListener>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            PolishArt();
            SetupGameplay();
            Debug.Log("DESERT_ART_READY " + ScenePath);
        }

        private static Material Material(string name, Color color, float metallic = 0)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", metallic > 0 ? 0.4f : 0.16f);
            AssetDatabase.CreateAsset(m, Art + "/" + name + ".mat");
            return m;
        }

        private static void Lighting()
        {
            var sun = new GameObject("Desert afternoon sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(42, -32, 0);
            sun.color = new Color(1, 0.87f, 0.65f);
            sun.intensity = 1.55f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.47f, 0.64f, 0.84f);
            RenderSettings.ambientEquatorColor = new Color(0.65f, 0.57f, 0.4f);
            RenderSettings.ambientGroundColor = new Color(0.38f, 0.27f, 0.15f);
            var sky = new Material(Shader.Find("Skybox/Procedural")) { name = "Desert blue sky" };
            sky.SetColor("_SkyTint", new Color(0.36f, 0.55f, 0.92f));
            sky.SetFloat("_AtmosphereThickness", 0.75f);
            sky.SetFloat("_Exposure", 1.15f);
            AssetDatabase.CreateAsset(sky, Art + "/DesertSky.mat");
            RenderSettings.skybox = sky;
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.94f, 0.74f, 0.47f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0018f;
        }

        private static void Terrain()
        {
            const int nx = 180, nz = 175;
            var vertices = new Vector3[(nx + 1) * (nz + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[nx * nz * 6];
            for (int z = 0; z <= nz; z++) for (int x = 0; x <= nx; x++)
            {
                int i = z * (nx + 1) + x;
                float wx = -180 + x * 2f, wz = -35 + z * 2f;
                vertices[i] = new Vector3(wx, DesertCourse.Ground(wx, wz), wz);
                uv[i] = new Vector2(wx / 6, wz / 6);
            }
            int n = 0;
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
            {
                int i = z * (nx + 1) + x;
                triangles[n++] = i; triangles[n++] = i + nx + 1; triangles[n++] = i + 1;
                triangles[n++] = i + 1; triangles[n++] = i + nx + 1; triangles[n++] = i + nx + 2;
            }
            var mesh = new Mesh { name = "Sculpted dunes and sand road", vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, Art + "/DesertDunes.asset");
            var ground = new GameObject("Sand road and sculpted dunes"); ground.transform.SetParent(world);
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            ground.AddComponent<MeshRenderer>().sharedMaterial = sand;
            ground.AddComponent<MeshCollider>().sharedMesh = mesh;
            var texture = new Texture2D(128, 128) { name = "Fine sand ripples", wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
            {
                float v = 0.95f + 0.018f * Mathf.Sin(y * Mathf.PI / 8f + Mathf.Sin(x * Mathf.PI / 32f))
                    + 0.015f * Mathf.PerlinNoise(x * 0.3f, y * 0.3f);
                texture.SetPixel(x, y, new Color(v, v, v, 1));
            }
            texture.Apply(); AssetDatabase.CreateAsset(texture, Art + "/SandRipples.asset");
            sand.SetTexture("_BaseMap", texture);
        }

        private static GameObject Shape(string name, PrimitiveType type, Vector3 p, Vector3 scale, Material m, Transform parent = null)
        {
            var g = GameObject.CreatePrimitive(type); g.name = name;
            g.transform.SetParent(parent != null ? parent : world, false);
            g.transform.localPosition = p; g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            return g;
        }

        private static void Pyramid(Vector3 p, float width, float height)
        {
            p.y = DesertCourse.Ground(p.x, p.z) - 1;
            var root = new GameObject("Great stepped pyramid").transform; root.SetParent(world); root.position = p;
            for (int i = 0; i < 24; i++)
            {
                float w = width * (1f - i / 24f);
                var row = Shape("Limestone course " + i, PrimitiveType.Cube, new Vector3(0, height / 24f * (i + 0.5f), 0),
                    new Vector3(w, height / 24f, w), stoneLight, root);
                row.GetComponent<MeshFilter>().sharedMesh = PyramidCourse(i);
            }
        }

        private static Mesh PyramidCourse(int row)
        {
            string path = Art + "/PyramidStone_" + row + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            float upper = (23f - row) / (24f - row) * 0.5f;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int face = 0; face < 4; face++)
            {
                Quaternion q = Quaternion.Euler(0, face * 90, 0);
                int n = vertices.Count;
                vertices.Add(q * new Vector3(-0.5f, -0.5f, -0.5f));
                vertices.Add(q * new Vector3(-upper, 0.5f, -upper));
                vertices.Add(q * new Vector3(upper, 0.5f, -upper));
                vertices.Add(q * new Vector3(0.5f, -0.5f, -0.5f));
                triangles.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            var mesh = new Mesh { name = "Sloping limestone course " + row };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        public static void PolishArt()
        {
            world = GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform;
            stoneLight = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Sunlit limestone.mat");
            stone = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Warm sandstone.mat");
            foreach (Transform root in world)
            {
                if (root.name != "Great stepped pyramid") continue;
                if (Mathf.Abs(root.position.x - 48) < 1)
                {
                    Vector3 p = root.position; p.x = 85; p.y = DesertCourse.Ground(p.x, p.z) - 1; root.position = p;
                }
                for (int i = 0; i < root.childCount; i++)
                {
                    root.GetChild(i).GetComponent<MeshFilter>().sharedMesh = PyramidCourse(i);
                    root.GetChild(i).GetComponent<Renderer>().sharedMaterial = stoneLight;
                }
            }
            GameObject.Find("Desert afternoon sun").GetComponent<Light>().intensity = 1.55f;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/SandRipples.asset");
            for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
            {
                float v = 0.95f + 0.018f * Mathf.Sin(y * Mathf.PI / 8f + Mathf.Sin(x * Mathf.PI / 32f))
                    + 0.015f * Mathf.PerlinNoise(x * 0.3f, y * 0.3f);
                texture.SetPixel(x, y, new Color(v, v, v));
            }
            texture.Apply(); EditorUtility.SetDirty(texture);
            var clouds = Material("Cloud cream", new Color(1f, 0.96f, 0.84f));
            for (int i = 0; i < 22; i++)
            {
                float x = -190 + i * 19, z = 120 + i % 5 * 38, y = 60 + i % 3 * 7;
                for (int j = 0; j < 3; j++)
                    Shape("Distant soft cloud", PrimitiveType.Sphere, new Vector3(x + j * 7, y + (j == 1 ? 2 : 0), z), new Vector3(18, 5 + j % 2 * 3, 9), clouds)
                        .GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            var vendor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Synty/PolygonNatureBiomes/PNB_Tropical_Jungle/Prefabs/SM_Env_Rock_Cliff_01.prefab");
            for (int i = 0; i < 12; i++)
            {
                var g = (GameObject)PrefabUtility.InstantiatePrefab(vendor);
                g.name = "Distant sandstone mesa"; g.transform.SetParent(world);
                float x = (i % 2 == 0 ? -1 : 1) * (95 + i % 3 * 19); float z = 120 + i * 19;
                g.transform.position = new Vector3(x, DesertCourse.Ground(x, z) - 3, z);
                g.transform.localScale = Vector3.one * 5;
                foreach (var r in g.GetComponentsInChildren<Renderer>()) r.sharedMaterial = stone;
            }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene()); AssetDatabase.SaveAssets();
        }

        private static void Rock(Vector3 p, float size)
        {
            DesertImportedProps.Create(false, p, size, world);
        }

        private static void Cactus(Vector3 p, float h)
        {
            DesertImportedProps.Create(true, p, h, world);
        }

        private static void Column(Vector3 p, float h)
        {
            p.y = DesertCourse.Ground(p.x, p.z);
            Shape("Column foot", PrimitiveType.Cube, p + Vector3.up * 0.3f, new Vector3(2.8f, 0.6f, 2.8f), stoneLight);
            Shape("Ancient sandstone column", PrimitiveType.Cylinder, p + Vector3.up * h * 0.5f, new Vector3(1.5f, h * 0.5f, 1.5f), stoneLight);
            Shape("Lapis column collar", PrimitiveType.Cylinder, p + Vector3.up * (h - 0.5f), new Vector3(1.7f, 0.18f, 1.7f), blue);
            Shape("Column crown", PrimitiveType.Cube, p + Vector3.up * h, new Vector3(2.6f, 0.6f, 2.6f), stoneLight);
        }

        private static void Obelisk(Vector3 p, float h)
        {
            p.y = DesertCourse.Ground(p.x, p.z);
            Shape("Obelisk plinth", PrimitiveType.Cube, p + Vector3.up * 0.4f, new Vector3(3, 0.8f, 3), stone);
            Shape("Inscribed obelisk", PrimitiveType.Cube, p + Vector3.up * h * 0.5f, new Vector3(1.6f, h, 1.6f), stoneLight);
            for (int i = 1; i < 8; i++) Shape("Lapis inscription", PrimitiveType.Cube, p + new Vector3(0, i * h / 9, -0.81f), new Vector3(0.55f, 0.15f, 0.04f), blue);
        }

        private static void Sphinx(Vector3 p)
        {
            p.y = DesertCourse.Ground(p.x, p.z);
            var root = new GameObject("Guardian sphinx").transform; root.SetParent(world); root.position = p;
            Shape("Lion body", PrimitiveType.Sphere, new Vector3(0, 2, 3), new Vector3(6, 4, 10), stoneLight, root);
            foreach (float side in new[] { -1f, 1f })
                Shape("Guardian paw", PrimitiveType.Cube, new Vector3(side * 2, 0.8f, -3), new Vector3(2, 1.6f, 6), stoneLight, root);
            Shape("Pharaoh head", PrimitiveType.Sphere, new Vector3(0, 5.5f, -0.5f), new Vector3(3.1f, 4, 2.8f), stoneLight, root);
            Shape("Nemes headdress", PrimitiveType.Cube, new Vector3(0, 5.7f, 0.2f), new Vector3(4.8f, 4, 1.8f), gold, root);
            Shape("Pharaoh nose", PrimitiveType.Cube, new Vector3(0, 5.5f, -2), new Vector3(0.4f, 0.7f, 0.6f), stoneLight, root);
            foreach (float side in new[] { -1f, 1f })
                Shape("Carved eye", PrimitiveType.Sphere, new Vector3(side * 0.7f, 6, -1.75f), new Vector3(0.48f, 0.17f, 0.12f), blue, root);
        }

        private static void Gate(float z, string name)
        {
            Vector3 c = DesertCourse.Center(z);
            var root = new GameObject(name).transform; root.SetParent(world);
            foreach (float side in new[] { -1f, 1f }) Column(c + Vector3.right * side * 10.5f, 10);
            Shape(name + " lintel", PrimitiveType.Cube, c + Vector3.up * 10.4f, new Vector3(24, 1.2f, 3), stoneLight, root);
            Shape("Golden winged sun", PrimitiveType.Sphere, c + new Vector3(0, 10.4f, -1.6f), new Vector3(2.3f, 0.85f, 0.2f), gold, root);
        }

        private static void Carpet()
        {
            var root = new GameObject("Royal magic carpet | A D paddle | Z C reverse | R restart").transform;
            root.position = DesertCourse.Center(8) + Vector3.up * 0.8f;
            Shape("Flying garnet carpet", PrimitiveType.Cube, Vector3.zero, new Vector3(4.6f, 0.12f, 4), cloth, root);
            foreach (float side in new[] { -1f, 1f })
            {
                Shape("Gold woven border", PrimitiveType.Cube, new Vector3(side * 2.12f, 0.08f, 0), new Vector3(0.15f, 0.02f, 3.8f), gold, root);
                Shape("Gold woven border", PrimitiveType.Cube, new Vector3(0, 0.08f, side * 1.8f), new Vector3(4.3f, 0.02f, 0.16f), gold, root);
                for (int i = 0; i < 15; i++)
                    Shape("Gold fringe", PrimitiveType.Capsule, new Vector3(-2.1f + i * 0.3f, -0.03f, side * 2.12f), new Vector3(0.08f, 0.16f, 0.08f), gold, root).transform.localRotation = Quaternion.Euler(70, 0, 0);
            }
            var jewel = Shape("Central lapis medallion", PrimitiveType.Cylinder, new Vector3(0, 0.08f, 0.7f), new Vector3(1.8f, 0.025f, 1.6f), blue, root);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6;
                Shape("Woven gold diamond", PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * 1.15f, 0.1f, 0.5f + Mathf.Sin(a) * 0.95f), new Vector3(0.18f, 0.025f, 0.18f), gold, root).transform.localRotation = Quaternion.Euler(0, 45, 0);
            }
        }

        public static void SetupGameplay()
        {
            world = GameObject.Find("EGYPT | dunes, pyramids and ancient road").transform;
            gold = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Antique gold.mat");
            stone = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Warm sandstone.mat");
            var root = GameObject.Find("Royal magic carpet | A D paddle | Z C reverse | R restart");
            if (root.GetComponent<DesertCarpetController>() != null) return;
            var body = root.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var box = root.AddComponent<BoxCollider>(); box.size = new Vector3(4.3f, 0.25f, 3.7f);
            var controller = root.AddComponent<DesertCarpetController>(); controller.followCamera = Camera.main;
            var wood = Material("Carved paddle wood", new Color(0.4f, 0.17f, 0.045f));
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1 : 1;
                var paddle = new GameObject(i == 0 ? "Carpet left paddle" : "Carpet right paddle").transform;
                paddle.SetParent(root.transform, false); paddle.localPosition = new Vector3(side * 1.45f, 1, -0.3f);
                paddle.localRotation = Quaternion.Euler(-12, side * -65, 0);
                var blade = new GameObject("Carved wooden paddle"); blade.transform.SetParent(paddle, false);
                blade.transform.localPosition = new Vector3(0, 0, -0.85f); blade.transform.localScale = Vector3.one * 0.58f;
                blade.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Meshes/Noddsay_TeardropPaddle.asset");
                blade.AddComponent<MeshRenderer>().sharedMaterial = wood;
                if (i == 0) controller.leftPaddle = paddle; else controller.rightPaddle = paddle;
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(i == 0
                    ? "Assets/_Project/Prefabs/Characters/Char01Rower.prefab" : "Assets/_Project/Prefabs/Characters/Char02Rower.prefab");
                var character = (GameObject)PrefabUtility.InstantiatePrefab(source);
                character.name = i == 0 ? "Carpet left rider" : "Carpet right rider";
                character.transform.SetParent(root.transform, false);
                character.transform.localPosition = new Vector3(side * 0.9f, 0.1f, -0.45f);
                character.transform.localRotation = Quaternion.identity;
                character.transform.localScale = source.transform.localScale * 0.9f;
                var animator = character.GetComponentInChildren<Animator>(); animator.Update(0f);
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                character.transform.position += Vector3.up * (root.transform.position.y + 0.32f - hips.position.y);
                var rider = character.AddComponent<DesertCarpetRider>(); rider.carpet = controller; rider.left = i == 0;
                foreach (var collider in character.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(collider);
            }
            Directory.CreateDirectory("Assets/_Project/Prefabs/Environment/DesertCarpet");
            PrefabUtility.SaveAsPrefabAssetAndConnect(root, "Assets/_Project/Prefabs/Environment/DesertCarpet/RoyalCarpet.prefab", InteractionMode.AutomatedAction);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene()); AssetDatabase.SaveAssets();
        }
    }
}
