using System.IO;
using Noddsay.Christmas;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static partial class ChristmasMapBuilder
    {
        private const string SnowfallName = "Snowfall | drifts down in front of this camera";
        private static readonly int[] PresentColours =
            { 0, 1, 2, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41 };

        // ---------- smooth low-poly props (replacing the voxel pack) ----------

        private static string Tree() => "Christmas_Tree_V1_0" + rng.Next(4);
        private static string Candy() => "Christmas_Candy_0" + rng.Next(5);

        private static GameObject PlacePresent(Transform parent, Vector3 at, float height, float? baseY = null)
        {
            double pick = rng.NextDouble();
            if (pick < .42) return Place(parent, Polycraft, "Present_Box_Pattern_" + rng.Next(24).ToString("00"), at, height, Next(0f, 360f), baseY: baseY);
            if (pick < .8) return Place(parent, Polycraft, "Present_Box_Color_" + PresentColours[rng.Next(PresentColours.Length)].ToString("00"), at, height, Next(0f, 360f), baseY: baseY);
            return Place(parent, Happy, "Present_00" + rng.Next(1, 7), at, height, Next(0f, 360f), baseY: baseY);
        }

        // ---------- obstacles ----------

        /// <summary>
        /// Decorated trees standing on the ice through the bend (steer round them) and giant snowballs rolling down the first
        /// straight towards the crews (dodge them). Both are handled by <see cref="ChristmasBoatMotor"/>.
        /// </summary>
        private static void Obstacles(Transform zone)
        {
            int index = 0;
            foreach (var (d, lane) in new[] { (180f, 4.5f), (214f, -4.5f), (250f, 4.5f) })
            {
                var root = new GameObject("Obstacle | decorated tree on the ice " + ++index).transform;
                root.SetParent(zone, false);
                root.position = Lane(d, 1, lane);
                root.gameObject.AddComponent<ChristmasObstacle>();
                // No group-level collider: the tree and presents collide with their own mesh colliders, so a hit always
                // matches what is seen, even after the pieces are moved by hand in the scene.
                Place(root, Polycraft, Tree(), root.position, 9f, Next(0f, 360f), baseY: ChristmasCourse.Surface);
                for (int g = 0; g < 7; g++)
                {
                    float a = g * Mathf.PI * 2f / 7f + Next(-.2f, .2f);
                    PlacePresent(root, root.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Next(1.5f, 2.2f), Next(.7f, 1.2f), ChristmasCourse.Surface);
                }
            }
            // One snowball at a time, taking a different lane each run.
            (float[] lanes, float delay, float speed)[] balls =
            {
                (new[] { -4f, 3f, 0f, -2f, 4f }, 0f, 6.5f)
            };
            index = 0;
            foreach (var setup in balls)
            {
                var root = new GameObject("Obstacle | rolling snowball " + ++index).transform;
                root.SetParent(zone, false);
                var snowball = root.gameObject.AddComponent<ChristmasSnowball>();
                snowball.lanes = setup.lanes; snowball.startDelay = setup.delay; snowball.speed = setup.speed;
                snowball.radius = 1.6f; snowball.fromDistance = 150f; snowball.toDistance = 30f; snowball.pauseBetweenRuns = 1.5f;
                root.position = ChristmasCourse.At(150f) + ChristmasCourse.Right(150f) * setup.lanes[0] + Vector3.up * snowball.radius;
                var spin = new GameObject("Spin").transform; spin.SetParent(root, false);
                var ball = Place(spin, Happy, "Snow_002", root.position, snowball.radius * 2f, Next(0f, 360f), baseY: 0f);
                Vector3 centre = RenderBounds(ball).center;
                ball.transform.position += root.position - centre; // spin about the ball's own centre
                snowball.ball = spin;
            }
        }

        // ---------- the finish: home is a gingerbread house ----------

        /// <summary>
        /// Like the river's cottage and the desert palace: the run ends at home. A giant gingerbread house stands beyond the end
        /// of the ice, facing the arriving sleds, with a candy-cane path, nutcracker guards, a reindeer sleigh and heaps of presents.
        /// </summary>
        private static Transform FinishHome(Transform zone)
        {
            var house = Place(zone, Perfect, "Ginger_House", HomeCentre, 16f, HomeYaw, sink: .2f);
            house.name = "Finish home | gingerbread house";
            float front = RenderBounds(house).max.z;
            // A candy-cane path with lit garlands from the end of the ice to the door.
            for (int row = 0; row < 3; row++)
            {
                float z = 106f - row * 5f;
                for (int side = -1; side <= 1; side += 2)
                    Place(zone, Happy, "Shugar_cane_001", new Vector3(HomeCentre.x + side * 4.6f, 0f, z), 5.2f, 0f);
                var garland = Place(zone, Happy, "Garland_001", new Vector3(HomeCentre.x, 0f, z), .9f, 0f, baseY: GroundY + 3.6f);
                garland.transform.localScale *= 9.6f / RenderBounds(garland).size.x;
                Vector3 c = RenderBounds(garland).center;
                garland.transform.position += new Vector3(HomeCentre.x - c.x, 0f, z - c.z);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Place(zone, Perfect, "Nutcracker", new Vector3(HomeCentre.x + side * 7.5f, 0f, front + 2f), 6f, 0f);
                Place(zone, Perfect, side < 0 ? "Toy_Teddy_Bear_A" : "Toy_Teddy_Bear_B", new Vector3(HomeCentre.x + side * 11f, 0f, front + 4f), 3f, side * -20f);
                Place(zone, Happy, "Snowman_001", new Vector3(HomeCentre.x + side * 13.5f, 0f, 104f), 4.6f, side * -15f);
                Place(zone, Ronin, "LampPost", new Vector3(HomeCentre.x + side * 9.5f, 0f, 108f), 6.5f, 0f);
            }
            // Four tall decorated trees round the house, each buried in presents.
            foreach (var at in new[] { new Vector3(58f, 0f, 98f), new Vector3(94f, 0f, 98f), new Vector3(55f, 0f, 74f), new Vector3(97f, 0f, 74f) })
            {
                Place(zone, Polycraft, Tree(), at, 12f, Next(0f, 360f));
                for (int g = 0; g < 9; g++)
                {
                    float a = g * Mathf.PI * 2f / 9f + Next(-.2f, .2f);
                    PlacePresent(zone, at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Next(3.4f, 5.2f), Next(1.2f, 2.4f));
                }
            }
            // A mountain of presents either side of the door.
            for (int i = 0; i < 18; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                PlacePresent(zone, new Vector3(HomeCentre.x + side * Next(4f, 9f), 0f, front + Next(-.5f, 3.5f)), Next(1.1f, 2.6f));
            }
            Place(zone, Perfect, "Sleigh_Christmas", new Vector3(104f, 0f, 92f), 3.4f, 235f);
            Place(zone, Winter, "Santa", new Vector3(98f, 0f, 100f), 3.4f, 225f);
            foreach (var at in new[] { new Vector3(50f, 0f, 88f), new Vector3(102f, 0f, 84f), new Vector3(66f, 0f, 64f), new Vector3(88f, 0f, 62f) })
                Place(zone, Polyart, "PF_Christmas_Snowpatch_0" + Pick(1, 2, 3), at, Next(1.2f, 1.8f), Next(0f, 360f), sink: .3f);
            return house.transform;
        }

        private static readonly Vector3 HomeCentre = new Vector3(76f, 0f, 82f);
        private const float HomeYaw = 0f;
        private static bool InHomeYard(Vector3 p) => (p - HomeCentre).sqrMagnitude < 34f * 34f;

        // ---------- weather ----------

        /// <summary>
        /// Snow drifting down in front of a chase camera. The emitter rides with the camera but its flakes live in world space,
        /// so the sled moves through falling snow. One per camera keeps the split screen snowy on both halves.
        /// </summary>
        private static void CameraSnowfall(Transform camera)
        {
            var old = camera.Find(SnowfallName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(SnowfallName);
            go.transform.SetParent(camera, false);
            go.transform.localPosition = new Vector3(0f, 10f, 24f);
            var system = go.AddComponent<ParticleSystem>();
            var main = system.main;
            main.loop = true; main.prewarm = true; main.playOnAwake = true;
            main.startLifetime = 8f; main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(.18f, .4f);
            main.startColor = new Color(1f, 1f, 1f, .92f);
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission; emission.rateOverTime = 75f;
            var shape = system.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(48f, 2f, 48f);
            var velocity = system.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-.5f, .5f);
            velocity.y = new ParticleSystem.MinMaxCurve(-2.6f, -1.7f);
            velocity.z = new ParticleSystem.MinMaxCurve(-.5f, .5f);
                        var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = SnowflakeMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        }

        private static Material SnowflakeMaterial()
        {
            string texturePath = Art + "/Snowflake soft dot.png", path = Art + "/Snowflake.mat";
            if (!File.Exists(texturePath))
            {
                const int size = 64;
                var dot = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float r = new Vector2(x - size * .5f + .5f, y - size * .5f + .5f).magnitude / (size * .5f);
                        dot.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.35f, 1f, r))));
                    }
                File.WriteAllBytes(texturePath, dot.EncodeToPNG());
                Object.DestroyImmediate(dot);
                AssetDatabase.ImportAsset(texturePath);
                var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
                importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "Snowflake" };
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
                material.SetColor("_BaseColor", Color.white);
                Transparent(material, false);
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }
    }
}
