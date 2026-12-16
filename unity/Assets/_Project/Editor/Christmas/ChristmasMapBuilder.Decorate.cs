using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Christmas;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace Noddsay.Editor
{
    public static partial class ChristmasMapBuilder
    {
        private const string DecorRoot = "CHRISTMAS | decoration";
        private const string MaterialFolder = Art + "/Materials";
        private const float GroundY = -.4f, BankOffset = 14.2f;
        private const string Polycraft = "Christmas Tree - POLYCRAFT Series", Happy = "ithappy/Christmas_Pack_FREE",
            Perfect = "polyperfect/Poly Christmas", Polyart = "Polyart/PolyartStudio", Forest = "Lowpoly Forest Pack Winter",
            Finotti = "FinottiGames", Ronin = "PolyRonin/Wooden House In The Snow", Winter = "low-poly Winter snow",
            Hobi = "HobiSoloved";
        private static readonly Dictionary<Material, Material> Converted = new Dictionary<Material, Material>();
        private static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();
        private static readonly Vector3 PlazaCenter = new Vector3(38f, 0f, 150f);
        private static Random rng;
        /// <summary>Multiplier on every placed height in the current zone: props must read large next to the seated crews.</summary>
        private static float propScale = 1f;
        private const float VillageScale = 1.6f, HouseScale = 1.3f;
        /// <summary>The start line: the START gate, its checkered line and the festive start trees all stand here.</summary>
        public static float StartLine => ChristmasCourse.Start + 2.5f;
        private static readonly float[] RopeAt = { 62f, 118f, ChristmasCourse.Straight + Mathf.PI * ChristmasCourse.Radius * .5f, ChristmasCourse.ArcEnd + 20f };

        /// <summary>Rebuilds every decoration under one root; the course mesh and race rig are left alone.</summary>
        [MenuItem("noddsay/Christmas/2 Decorate course")]
        public static void Decorate()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
                throw new InvalidOperationException("Stop Play and open " + ScenePath + " as the active scene.");
            foreach (var old in scene.GetRootGameObjects().Where(g => g.name == DecorRoot).ToArray()) Object.DestroyImmediate(old);
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder(Art, "Materials");
            Converted.Clear(); Prefabs.Clear(); rng = new Random(1225);
            var root = new GameObject(DecorRoot).transform;
            Palette();
            try
            {
            propScale = 1.3f; Ground(Zone(root, "Ground | snow field and drifts"));
            propScale = 1.7f; Gates(Zone(root, "Gates | start and finish"));
            propScale = 1.7f; BankLine(Zone(root, "Banks | lanterns, candy canes, gifts and holly"));
            Guardrails(Zone(root, "Guardrails | candy-cane rails along the ice"));
            propScale = 1f; Obstacles(Zone(root, "Obstacles | trees on the ice and rolling snowballs"));
            propScale = 1.25f; LightRopes(Zone(root, "Overhead | light ropes across the ice"));
            propScale = 1.55f; TreePlaza(Zone(root, "Plaza | great tree inside the bend"));
            propScale = VillageScale; Village(Zone(root, "Village | snowed cottages"));
            propScale = 1.2f; ForestBelt(Zone(root, "Forest | snowy pines"));
            propScale = 1f; Mountains(Zone(root, "Backdrop | snow mountains"));
            FinishHome(Zone(root, "Finish home | gingerbread house and its yard"));
            }
            finally { propScale = 1f; }
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                // Rolling snowballs move; everything else is batched.
                if (!renderer.GetComponentInParent<ChristmasSnowball>())
                    GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, StaticEditorFlags.BatchingStatic);
                // Mobile budget: only the course-side props cast shadows; scenery beyond the banks does not.
                string zone = renderer.transform.parent ? ZoneOf(renderer.transform) : "";
                if (zone.StartsWith("Forest") || zone.StartsWith("Backdrop") || zone.StartsWith("Ground"))
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            // The motor never collides with scenery; disabled colliders keep the follow camera's obstacle avoidance off the props.
            foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                if (collider.gameObject.name != "Snow field | 640 m" && !collider.GetComponentInParent<ChristmasObstacle>()) collider.enabled = false;
            // Split screen draws the map twice: keep both race cameras' view inside the fog.
            foreach (var camera in Object.FindObjectsByType<Noddsay.Gameplay.BoatFollowCamera>(FindObjectsInactive.Include))
                if (camera.gameObject.scene == scene)
                {
                    var c = camera.GetComponent<Camera>(); c.farClipPlane = 340f; c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(.80f, .86f, .89f); EditorUtility.SetDirty(c);
                    // finishLandmark stays empty: BoatFollowCamera measures the approach on the river course only.
                    var data = new SerializedObject(camera); data.FindProperty("finishLandmark").objectReferenceValue = null; data.ApplyModifiedPropertiesWithoutUndo();
                    CameraSnowfall(camera.transform);
                }
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Decorate Christmas course");
            AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(scene);
            Debug.Log(ValidateDecor());
        }

        public static string ValidateDecor()
        {
            var root = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == DecorRoot)
                ?? throw new InvalidOperationException("No decoration root.");
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var broken = renderers.SelectMany(r => r.sharedMaterials).Where(m => m == null || !m.shader.isSupported
                || m.shader.name == "Standard" || m.shader.name.StartsWith("Legacy Shaders/") || m.shader.name.StartsWith("Mobile/") || m.shader.name.StartsWith("Particles/")).Distinct().ToArray();
            if (broken.Length > 0) throw new InvalidOperationException("Unconverted materials: " + string.Join(", ", broken.Select(m => m ? m.name + "/" + m.shader.name : "null")));
            var blocking = new List<string>();
            foreach (var renderer in renderers)
            {
                // Obstacles stand on the ice on purpose; the guardrail meshes span the whole course and sit at RailOffset by construction.
                if (renderer is ParticleSystemRenderer || ZoneOf(renderer.transform).StartsWith("Obstacles") || ZoneOf(renderer.transform).StartsWith("Guardrails")) continue;
                var b = renderer.bounds;
                float clearance = IsOverhead(renderer.transform) ? 5.5f : 6f;
                if (b.min.y > ChristmasCourse.Surface + clearance) continue;
                foreach (var corner in new[] { b.center, new Vector3(b.min.x, 0, b.min.z), new Vector3(b.max.x, 0, b.max.z), new Vector3(b.min.x, 0, b.max.z), new Vector3(b.max.x, 0, b.min.z) })
                    if (InLane(corner))
                    {
                        var owner = PrefabUtility.GetOutermostPrefabInstanceRoot(renderer.gameObject) ?? renderer.gameObject;
                        blocking.Add(owner.name + "@" + owner.transform.parent.name.Split('|')[0].Trim() + Vector3Int.RoundToInt(b.center));
                        break;
                    }
            }
            if (blocking.Count > 0) throw new InvalidOperationException("Props intrude on the ice lane: " + string.Join(", ", blocking.Distinct().Take(12)));
            var zones = root.transform.Cast<Transform>().Select(z => z.name.Split('|')[0].Trim() + "=" + z.childCount);
            return "DECOR PASS renderers=" + renderers.Length + " materials=" + Converted.Count + " " + string.Join(" ", zones);
        }

        private static string ZoneOf(Transform t)
        {
            for (; t.parent; t = t.parent) if (t.parent.name == DecorRoot) return t.name;
            return "";
        }

        private static bool IsOverhead(Transform t)
        {
            for (; t; t = t.parent) if (t.name.StartsWith("Overhead") || t.name.StartsWith("Gates")) return true;
            return false;
        }

        // ---------- zones ----------

        private static void Palette()
        {
            var ice = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Glacier blue.mat");
            ice.SetColor("_BaseColor", new Color(.70f, .86f, .95f)); ice.SetFloat("_Smoothness", .6f);
            var rock = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Blue slate.mat");
            rock.SetColor("_BaseColor", new Color(.56f, .52f, .49f)); rock.SetFloat("_Smoothness", .08f);
            EditorUtility.SetDirty(ice); EditorUtility.SetDirty(rock);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            // A plain overcast winter sky: no skybox, the cameras clear to this grey-blue and the fog fades the far snow mountains into it.
            RenderSettings.skybox = null;
            RenderSettings.fogColor = new Color(.82f, .88f, .93f);
            RenderSettings.fogStartDistance = 90f; RenderSettings.fogEndDistance = 330f;
        }

        private static void Ground(Transform zone)
        {
            var field = GameObject.CreatePrimitive(PrimitiveType.Plane);
            field.name = "Snow field | 640 m"; field.transform.SetParent(zone, false);
            field.transform.position = new Vector3(38f, GroundY, 110f); field.transform.localScale = new Vector3(64f, 1f, 64f);
            field.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Fresh snow.mat");
            // Drifts and boulders along the foot of the stone walls, both sides, the whole way round.
            for (float d = 4f; d < ChristmasCourse.Length; d += 7f + Next(0f, 5f))
                for (int side = -1; side <= 1; side += 2)
                {
                    if (side > 0 && InPlaza(Lane(d, side, 18f))) continue;
                    bool rock = rng.NextDouble() < .45;
                    if (rock) Place(zone, Forest, "Winter Rock " + Pick(1, 2, 3), Lane(d, side, 17.6f + Next(0f, 1.5f)), Next(1.1f, 2.4f), Next(0f, 360f), sink: .25f);
                    else Place(zone, Polyart, "PF_Christmas_Snowpatch_0" + Pick(1, 2), Lane(d, side, 19.5f + Next(0f, 1.5f)), Next(.6f, .9f), Next(0f, 360f), sink: .2f);
                }
            for (int i = 0; i < 40; i++)
            {
                var at = new Vector3(Next(-70f, 150f), 0f, Next(-40f, 250f));
                if (LaneSide(at) < 28f || InPlaza(at) || InVillage(at)) continue;
                Place(zone, Polyart, "PF_Christmas_Snowpatch_0" + Pick(1, 2, 3), at, Next(1f, 2f), Next(0f, 360f), sink: .3f);
            }
        }

        private static void Gates(Transform zone)
        {
            Gate(zone, "Start gate", StartLine);
            Gate(zone, "Finish gate", ChristmasCourse.Finish);
            // Close both open ends of the ice with a snow bank piled with presents.
            foreach (float d in new[] { 0f, ChristmasCourse.Length })
            {
                Vector3 back = -ChristmasCourse.Forward(d) * (d > 1f ? -1f : 1f);
                if (d > 1f)
                {
                    // The finish end: a candy-cane fence closes the ice in front of the gingerbread house's yard.
                    for (int i = -4; i <= 4; i++)
                        Place(zone, Happy, "Fence_001", ChristmasCourse.At(d) + back * 3f + ChristmasCourse.Right(d) * (i * 3.6f), 1.2f, Yaw(ChristmasCourse.Right(d)), baseY: GroundY);
                    continue;
                }
                for (int i = -3; i <= 3; i++)
                {
                    Vector3 at = ChristmasCourse.At(d) + back * Next(8f, 9f) + ChristmasCourse.Right(d) * (i * 4.8f);
                    Place(zone, Polyart, "PF_Christmas_Snowpatch_03", at, Next(1.6f, 2f), Next(0f, 360f), sink: .3f, baseY: GroundY);
                    if (i % 2 == 0) PlacePresent(zone, at + back * 5f + Jitter(1f), Next(1.8f, 2.4f), GroundY);
                }
            }
        }

        private static void Gate(Transform zone, string name, float d)
        {
            var gate = new GameObject(name).transform; gate.SetParent(zone, false);
            Vector3 right = ChristmasCourse.Right(d);
            for (int side = -1; side <= 1; side += 2)
            {
                // Behind the timber START/FINISH posts (offset 11.4): a lit tree, a lantern and presents on each bank.
                Place(gate, Polycraft, Tree(), Lane(d + 3f, side, 15.6f), 7f, Next(0f, 360f));
                Place(gate, Ronin, "LampPost", Lane(d - 3.5f, side, 13.8f), 5f, Yaw(-right * side));
                for (int g = 0; g < 3; g++)
                    PlacePresent(gate, Lane(d + 7.5f + g * 1.8f, side, 13.4f + g * .4f), g == 0 ? 1.6f : 1f);
            }
            Rope(gate, d + 3f, 15f);
        }

        private static void BankLine(Transform zone)
        {
            int slot = 0;
            for (float d = 16f; d < ChristmasCourse.Finish - 6f; d += 6.5f, slot++)
            {
                if (Mathf.Abs(d - StartLine) < 12f || RopeAt.Any(r => Mathf.Abs(d - r) < 4.5f || Mathf.Abs(d + 3.2f - r) < 4.5f)) continue;
                // Outer bank: lanterns, pines and holly. Inner bank: candy canes, presents and little trees.
                Vector3 outer = Lane(d, -1, BankOffset + .6f), inner = Lane(d + 3.2f, 1, BankOffset);
                switch (slot % 4)
                {
                    case 0: Place(zone, Ronin, "LampPost", outer, 5.5f, Yaw(ChristmasCourse.Right(d))); break;
                    case 1: Place(zone, Forest, "Winter Pine Tree " + Pick(1, 2), outer, Next(5f, 6.5f), Next(0f, 360f)); break;
                    case 2: Place(zone, Winter, "HollyBerry", outer, 1.3f, Yaw(ChristmasCourse.Right(d)) + 90f); PlacePresent(zone, Lane(d + 1.6f, -1, 13.2f), 1f); break;
                    default: Place(zone, Winter, "tree" + Pick("White1", "SemiSnow1", "Green1"), outer, Next(2.5f, 3f), Next(0f, 360f)); break;
                }
                switch (slot % 5)
                {
                    case 0: Place(zone, Polycraft, Candy(), inner, 3.2f, Yaw(ChristmasCourse.Forward(d))); break;
                    case 1: GiftPile(zone, inner, 3); break;
                    case 2: Place(zone, Ronin, "LampPost", inner, 5.5f, Yaw(-ChristmasCourse.Right(d))); break;
                    case 3: Place(zone, Polycraft, Tree(), inner, Next(3.5f, 4.2f), Next(0f, 360f)); break;
                    default: if (rng.NextDouble() < .5) Place(zone, Happy, "Snowman_001", inner, 2.4f, Yaw(-ChristmasCourse.Right(d))); else Place(zone, Perfect, "Snowman_" + Pick("A", "B"), inner, 2.4f, Yaw(-ChristmasCourse.Right(d))); break;
                }
            }
        }

        private static void LightRopes(Transform zone)
        {
            foreach (float d in RopeAt)
            {
                for (int side = -1; side <= 1; side += 2)
                    Place(zone, Forest, "Winter Pine Tree 4", Lane(d, side, 15f), 13f, Next(0f, 360f), sink: .4f);
                Rope(zone, d, 15f);
            }
        }

        private static void Rope(Transform parent, float d, float top)
        {
            // The rope model runs along local X; stretch it across the 30 m between the banks.
            var rope = Place(parent, Polyart, "PF_Christmas_LightsRope", ChristmasCourse.At(d), 1f, Yaw(ChristmasCourse.Right(d)) - 90f, baseY: 0f);
            var b = RenderBounds(rope);
            float scale = 30f / Mathf.Max(b.size.x, b.size.z);
            rope.transform.localScale *= scale;
            b = RenderBounds(rope);
            rope.transform.position += new Vector3(ChristmasCourse.At(d).x - b.center.x, ChristmasCourse.Surface + top - b.max.y, ChristmasCourse.At(d).z - b.center.z);
        }

        private static void TreePlaza(Transform zone)
        {
            float top = GroundY + 1.6f;
            var plinth = Primitive(zone, "Plaza | stone plinth", PlazaCenter + Vector3.up * (GroundY + .7f), new Vector3(22f, .7f, 22f), Art + "/Blue slate.mat");
            Primitive(plinth.parent, "Plaza | snow cap", PlazaCenter + Vector3.up * (top - .1f), new Vector3(21f, .15f, 21f), Art + "/Fresh snow.mat");
            Place(zone, Polyart, "PF_ChristmasTree", PlazaCenter, 17f, 20f, baseY: top);
            // Presents heaped all round the great tree: on the plinth under its branches and spilling onto the snow.
            for (int i = 0; i < 26; i++)
            {
                float a = i * Mathf.PI * 2f / 26f + Next(-.08f, .08f);
                PlacePresent(zone, PlazaCenter + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Next(8.9f, 10.4f), Next(1.2f, 2.2f), top);
                if (i % 2 == 0) PlacePresent(zone, PlazaCenter + new Vector3(Mathf.Cos(a + .1f), 0f, Mathf.Sin(a + .1f)) * Next(7.6f, 8.6f), Next(.8f, 1.3f), top + 1.6f);
            }
            for (int i = 0; i < 34; i++)
            {
                float a = i * Mathf.PI * 2f / 34f + Next(-.06f, .06f);
                PlacePresent(zone, PlazaCenter + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Next(11.8f, 13.6f), Next(1f, 2f));
            }
            for (int i = 0; i < 4; i++)
            {
                float a = (i + .5f) * Mathf.PI * .5f;
                var at = PlazaCenter + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 15f;
                Place(zone, Polycraft, Tree(), at, 7f, Next(0f, 360f));
                for (int g = 0; g < 5; g++) PlacePresent(zone, at + Jitter(3.2f), Next(.9f, 1.5f));
                Place(zone, Ronin, "LampPost", PlazaCenter + new Vector3(Mathf.Cos(a + .78f), 0f, Mathf.Sin(a + .78f)) * 12.5f, 5.5f, Yaw(PlazaCenter - at));
            }
            Place(zone, Winter, "Santa", PlazaCenter + new Vector3(-3f, 0f, -12.5f), 2.8f, 200f);
            Place(zone, Happy, "Snowman_001", PlazaCenter + new Vector3(7f, 0f, -15.5f), 3.2f, 160f);
            Place(zone, Perfect, "Snowman_A", PlazaCenter + new Vector3(-16f, 0f, 8f), 3f, 110f);
            Place(zone, Perfect, "Toy_Teddy_Bear_A", PlazaCenter + new Vector3(-6f, 0f, -18f), 2.2f, 170f);
            Place(zone, Perfect, "Toy_Teddy_Bear_B", PlazaCenter + new Vector3(12f, 0f, -18f), 2.2f, 200f);
            Place(zone, Perfect, "Nutcracker", PlazaCenter + new Vector3(-17f, 0f, -12f), 3.6f, 150f);
            Place(zone, Perfect, "Nutcracker", PlazaCenter + new Vector3(17f, 0f, -12f), 3.6f, 210f);
            for (int i = 0; i < 10; i++) GiftPile(zone, PlazaCenter + new Vector3(Next(-17f, 17f), 0f, Next(-30f, -18f)), 2);
        }

        private static void Village(Transform zone)
        {
            (string pack, string name, Vector3 at, float height, float yaw)[] houses =
            {
                (Finotti, "LogHouse_01_Snow", new Vector3(33f, 0f, 22f), 9f, 270f),
                (Ronin, "House", new Vector3(48f, 0f, 38f), 8f, 250f),
                (Winter, "house", new Vector3(32f, 0f, 56f), 7.5f, 90f),
                (Finotti, "LogHouse_03_Snow", new Vector3(49f, 0f, 74f), 10f, 280f),
                (Winter, "house2", new Vector3(32f, 0f, 92f), 7.5f, 90f),
                (Finotti, "LogHouse_02_Snow", new Vector3(110f, 0f, 150f), 9f, 90f),
                (Ronin, "House", new Vector3(108f, 0f, 118f), 8f, 100f),
                (Finotti, "LogHouse_01_Snow", new Vector3(-36f, 0f, 70f), 9f, 90f),
                (Hobi, "Cottage2", new Vector3(-34f, 0f, 120f), 7f, 90f)
            };
            foreach (var h in houses)
            {
                Place(zone, h.pack, h.name, h.at, h.height * HouseScale / VillageScale, h.yaw);
                Place(zone, Ronin, "LampPost", h.at + new Vector3(h.at.x < 38f && h.at.x > 0f ? -6f : 6f, 0f, -5f), 3.5f, 0f);
                Place(zone, Ronin, rng.NextDouble() < .5 ? "LogsPack" : "Log-Axe", h.at + Jitter(7f), 1.2f, Next(0f, 360f));
                GiftPile(zone, h.at + new Vector3(0f, 0f, 7f) + Jitter(1.5f), 2);
            }
            Place(zone, Forest, "Water Well", new Vector3(42f, 0f, 56f), 3.5f, 30f);
            Place(zone, Winter, "Santa", new Vector3(41f, 0f, 30f), 2.8f, 270f);
            Place(zone, Winter, "FirePlace", new Vector3(44f, 0f, 90f), 2f, 270f);
            Place(zone, Ronin, "SnowMan", new Vector3(26f, 0f, 40f), 2.6f, 270f);
            Place(zone, Winter, "SnowMan2", new Vector3(26f, 0f, 74f), 3f, 280f);
            Place(zone, Winter, "Snowman" + Pick(3, 4), new Vector3(52f, 0f, 56f), 2.4f, 250f);
            Place(zone, Winter, "TreePotChristmas", new Vector3(40f, 0f, 12f), 4.5f, 0f);
            Place(zone, Hobi, "Sign1", new Vector3(22f, 0f, 8f), 2f, 270f);
            // A low fence lines the village side of the lane.
            for (float z = 6f; z < 104f; z += 3.9f)
                if (Mathf.Abs(z - 58f) > 6f) Place(zone, Happy, "Fence_001", new Vector3(21.5f, 0f, z), 1.4f, 90f);
        }

        private static void ForestBelt(Transform zone)
        {
            var placed = new List<Vector3>();
            for (int attempt = 0; attempt < 5000 && placed.Count < 260; attempt++)
            {
                var at = new Vector3(Next(-150f, 230f), 0f, Next(-110f, 320f));
                float side = LaneSide(at), fromMiddle = Vector3.Distance(at, new Vector3(38f, 0f, 110f));
                if (side < 21f || InPlaza(at) || InVillage(at) || fromMiddle > 205f) continue;
                if (rng.NextDouble() > Mathf.Lerp(1f, .35f, (side - 21f) / 120f)) continue;
                if (placed.Any(p => (p - at).sqrMagnitude < 36f)) continue;
                placed.Add(at);
                double kind = rng.NextDouble();
                if (kind < .28) Place(zone, Finotti, "PinesTree_0" + Pick(1, 2, 3) + "_Snow", at, Next(10f, 16f), Next(0f, 360f), sink: .3f);
                else if (kind < .52) Place(zone, Forest, "Winter Pine Tree " + Pick(3, 4), at, Next(9f, 15f), Next(0f, 360f), sink: .3f);
                else if (kind < .66) Place(zone, Ronin, "PineTree", at, Next(8f, 12f), Next(0f, 360f), sink: .2f);
                else if (kind < .80) Place(zone, Winter, "tree" + Pick("White1", "White2", "SemiSnow1", "SemiSnow2"), at, Next(5f, 8f), Next(0f, 360f));
                else if (kind < .88) Place(zone, Forest, "Winter Round Tree " + Pick(1, 2, 3), at, Next(4.5f, 6.5f), Next(0f, 360f), sink: .2f);
                else if (kind < .94) Place(zone, Forest, "Winter Shrub " + Pick(1, 2, 3, 4), at, Next(1.4f, 2.2f), Next(0f, 360f), sink: .2f);
                else Place(zone, Forest, Pick("Winter Dead Standing Tree 1", "Winter Tree Stump 1", "Winter Fallen Log"), at, Next(1f, 5f), Next(0f, 360f), sink: .2f);
            }
        }

        private static void Mountains(Transform zone)
        {
            var centre = new Vector3(38f, 0f, 110f);
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2f / 16f + Next(-.08f, .08f), r = Next(200f, 235f);
                var at = centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                switch (i % 4)
                {
                    case 0: Place(zone, Finotti, "IceMountain01", at, Next(55f, 75f), Next(0f, 360f), sink: 4f); break;
                    case 1: Place(zone, Finotti, "IceMountain01", at, Next(40f, 55f), Next(0f, 360f), sink: 4f); break;
                    case 2: Place(zone, Finotti, "IceMountain02", at, Next(50f, 70f), Next(0f, 360f), sink: 4f); break;
                    default: Place(zone, Forest, "Mountain", at, Next(45f, 65f), Next(0f, 360f), sink: 3f); break;
                }
            }
        }

        // ---------- placement helpers ----------

        private static Transform Zone(Transform root, string name)
        {
            var zone = new GameObject(name).transform; zone.SetParent(root, false); return zone;
        }

        private static void GiftPile(Transform zone, Vector3 at, int count)
        {
            for (int i = 0; i < count; i++)
                PlacePresent(zone, at + Jitter(i == 0 ? 0f : 1.2f), i == 0 ? Next(1.3f, 1.9f) : Next(.7f, 1.1f));
        }

        /// <summary>Instantiates a prefab with URP materials, scales it to a height and stands its bounds on the ground at a point.</summary>
        private static GameObject Place(Transform parent, string pack, string name, Vector3 at, float height, float yaw, float sink = 0f, float? baseY = null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Prefab(pack, name), parent);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation;
            ConvertMaterials(go);
            var b = RenderBounds(go);
            if (b.size.y > .001f) go.transform.localScale *= height * propScale / b.size.y;
            b = RenderBounds(go);
            float ground = baseY ?? GroundHeight(at);
            go.transform.position += new Vector3(at.x - b.center.x, ground - sink - b.min.y, at.z - b.center.z);
            return go;
        }

        private static Transform Primitive(Transform parent, string name, Vector3 at, Vector3 scale, string material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name; go.transform.SetParent(parent, false);
            go.transform.position = at; go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(material);
            return go.transform;
        }

        private static GameObject Prefab(string pack, string name)
        {
            string key = pack + "/" + name;
            if (Prefabs.TryGetValue(key, out var cached)) return cached;
            var path = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/" + pack }).Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name) ?? throw new FileNotFoundException("Prefab not found: " + key);
            return Prefabs[key] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        private static Bounds RenderBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Height of the course mesh (ice, snow bank, stone side) or the snow field under a point.</summary>
        private static float GroundHeight(Vector3 p)
        {
            float d = ChristmasCourse.Project(p);
            Vector3 offset = p - ChristmasCourse.At(d);
            float along = Vector3.Dot(offset, ChristmasCourse.Forward(d)), side = Mathf.Abs(Vector3.Dot(offset, ChristmasCourse.Right(d)));
            if (Mathf.Abs(along) > .5f || side >= 16f) return GroundY;
            if (side <= ChristmasCourse.HalfWidth) return ChristmasCourse.Surface;
            if (side <= 13f) return ChristmasCourse.Surface + 1.5f * (side - ChristmasCourse.HalfWidth) / 2.5f;
            return ChristmasCourse.Surface + Mathf.Lerp(1.5f, .6f, (side - 13f) / 3f);
        }

        /// <summary>Horizontal distance from a point to the centre line, measured to the end point beyond either open end.</summary>
        private static float LaneSide(Vector3 p)
        {
            Vector3 offset = p - ChristmasCourse.At(ChristmasCourse.Project(p));
            return new Vector2(offset.x, offset.z).magnitude;
        }

        /// <summary>True over the ice the boats can reach (between the banks, within the course ends).</summary>
        private static bool InLane(Vector3 p)
        {
            float d = ChristmasCourse.Project(p);
            Vector3 offset = p - ChristmasCourse.At(d);
            return Mathf.Abs(Vector3.Dot(offset, ChristmasCourse.Forward(d))) <= .5f
                && Mathf.Abs(Vector3.Dot(offset, ChristmasCourse.Right(d))) < ChristmasCourse.HalfWidth - .2f;
        }

        private static Vector3 Lane(float d, int side, float offset) => ChristmasCourse.At(d) + ChristmasCourse.Right(d) * (side * offset);
        private static bool InPlaza(Vector3 p) => p.x > 17f && p.x < 59f && p.z > 104f && p.z < 196f;
        private static bool InVillage(Vector3 p) => p.x > 17f && p.x < 60f && p.z > -6f && p.z < 104f
            || (p - new Vector3(109f, 0f, 134f)).sqrMagnitude < 30f * 30f || (p - new Vector3(-35f, 0f, 95f)).sqrMagnitude < 34f * 34f || InHomeYard(p);
        private static float Yaw(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        private static float Next(float min, float max) => min + (float)rng.NextDouble() * (max - min);
        private static Vector3 Jitter(float radius) => new Vector3(Next(-radius, radius), 0f, Next(-radius, radius));
        private static T Pick<T>(params T[] values) => values[rng.Next(values.Length)];

        // ---------- built-in to URP material conversion ----------

        public static void ConvertMaterials(GameObject go)
        {
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials; bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (!materials[i]) continue;
                    var urp = Convert(materials[i], renderer is ParticleSystemRenderer);
                    if (urp != materials[i]) { materials[i] = urp; changed = true; }
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        private static Material Convert(Material source, bool particle)
        {
            // Polyart's colour-cycling bulb shader stays solid magenta in this project; use warm glowing bulbs instead.
            if (source.name == "MI_Christmas_Lights") return WarmBulb();
            string shader = source.shader.name;
            bool legacy = shader == "Standard" || shader.StartsWith("Standard (") || shader.StartsWith("Legacy Shaders/") || shader.StartsWith("Mobile/")
                || shader.StartsWith("Particles/") || shader.Contains("InternalError") || !source.shader.isSupported;
            if (!legacy) return source;
            if (Converted.TryGetValue(source, out var done)) return done;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long id);
            string safe = new string(source.name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            string path = MaterialFolder + "/" + safe + "_" + (guid ?? "x").Substring(0, 8) + "_" + Math.Abs(id % 100000) + ".mat";
            var urp = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!urp)
            {
                Texture main = source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
                Color color = source.HasProperty("_Color") ? source.GetColor("_Color") : source.HasProperty("_TintColor") ? source.GetColor("_TintColor") * 2f : Color.white;
                if (particle || shader.Contains("Particles"))
                {
                    urp = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                    urp.SetTexture("_BaseMap", main); urp.SetColor("_BaseColor", color);
                    Transparent(urp, shader.Contains("Additive") || shader.Contains("Premultiply"));
                }
                else
                {
                    urp = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    urp.SetTexture("_BaseMap", main); urp.SetColor("_BaseColor", color);
                    urp.SetTextureScale("_BaseMap", source.mainTextureScale); urp.SetTextureOffset("_BaseMap", source.mainTextureOffset);
                    urp.SetFloat("_Metallic", 0f);
                    urp.SetFloat("_Smoothness", source.HasProperty("_Glossiness") ? Mathf.Min(.35f, source.GetFloat("_Glossiness")) : .15f);
                    Color emission = source.HasProperty("_EmissionColor") ? source.GetColor("_EmissionColor") : Color.black;
                    if (source.IsKeywordEnabled("_EMISSION") && emission.maxColorComponent > .01f)
                    {
                        urp.EnableKeyword("_EMISSION"); urp.SetColor("_EmissionColor", emission);
                        if (source.HasProperty("_EmissionMap")) urp.SetTexture("_EmissionMap", source.GetTexture("_EmissionMap"));
                        urp.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                    }
                    float mode = source.HasProperty("_Mode") ? source.GetFloat("_Mode") : 0f;
                    if (mode == 1f || shader.Contains("Cutout"))
                    {
                        urp.SetFloat("_AlphaClip", 1f); urp.EnableKeyword("_ALPHATEST_ON");
                        urp.SetFloat("_Cutoff", source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : .5f);
                    }
                    else if (mode >= 2f || shader.Contains("Transparent")) Transparent(urp, false);
                }
                urp.name = source.name;
                AssetDatabase.CreateAsset(urp, path);
            }
            return Converted[source] = urp;
        }

        private static Material WarmBulb()
        {
            string path = MaterialFolder + "/Warm bulb glow.mat";
            var bulb = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (bulb) return bulb;
            bulb = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Warm bulb glow" };
            bulb.SetColor("_BaseColor", new Color(1f, .78f, .38f)); bulb.SetFloat("_Smoothness", .7f);
            bulb.EnableKeyword("_EMISSION"); bulb.SetColor("_EmissionColor", new Color(1f, .62f, .22f) * 2.2f);
            bulb.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            AssetDatabase.CreateAsset(bulb, path);
            return bulb;
        }

        private static void Transparent(Material material, bool additive)
        {
            material.SetFloat("_Surface", 1f); material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
        }
    }
}
