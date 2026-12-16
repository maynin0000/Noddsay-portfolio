using System.Collections.Generic;
using Noddsay.Nodleihi.Characters;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi
{
    /// <summary>Isolated winner presentation: uses copies of the selected models, never race actors.</summary>
    public sealed class NodleihiVictoryStage : MonoBehaviour
    {
        public RawImage viewport;
        public GameObject raftPrefab;
        public GameObject trophyPrefab;
        public NodleihiCharacter[] characters;
        public Shader stageShader;
        [SerializeField,HideInInspector] private int savedTeam=-1;
        [SerializeField,HideInInspector] private int[] savedPicks;
        private GameObject stage;
        private Transform raft;
        private Transform trophy;
        private Camera lens;
        private RenderTexture texture;
        private float clock;
        private readonly List<NodleihiVictoryDance> dancers = new List<NodleihiVictoryDance>();
        private readonly List<Material> materials = new List<Material>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<Transform> confetti = new List<Transform>();
        private readonly List<Transform> sparkles = new List<Transform>();
        private readonly List<NodleihiDefeatPose> defeated = new List<NodleihiDefeatPose>();
        private readonly List<float> seatedFloorOffsets = new List<float>();
        private readonly List<Transform> rain = new List<Transform>();
        /// <summary>Large tear drops that swell on an eye, fall and splash; <c>eye</c> is the lower eye edge in head-bone space.</summary>
        private readonly List<(Transform drop, Transform head, Vector3 eye, float phase, LineRenderer splash)> tearDrops = new List<(Transform, Transform, Vector3, float, LineRenderer)>();
        /// <summary>One growing tear puddle in front of each runner-up, fed by that character's drops.</summary>
        private readonly List<(Transform puddle, Transform head, Vector3 left, Vector3 right)> tearPuddles = new List<(Transform, Transform, Vector3, Vector3)>();
        private const float TearCycle = 1.5f;
        private static readonly Vector3 TearSize = new Vector3(.19f, .25f, .19f);
        private readonly List<LineRenderer> puddleRipples = new List<LineRenderer>();
        private Transform rainCloud;
        /// <summary>Where the runners-up sit, under their rain cloud.</summary>
        private static readonly Vector3 RunnerUpOrigin = new Vector3(-3.35f, 0, .2f);
        private static readonly Vector3 WinnerOrigin = new Vector3(1.3f,0,0);
        public int WinnerTeam { get; private set; } = -1;
        public int DancerCount => dancers.Count;
        public int DefeatedCount => defeated.Count;
        public int TearCount => tearDrops.Count;
        public int TearPuddleCount => tearPuddles.Count;
        public bool HasVolumetricCloud => rainCloud && rainCloud.GetComponent<MeshRenderer>();
        public float DanceTime => clock;
        /// <summary>
        /// Off once the result board has faded the podium out: the stage keeps its dancers and clock but its camera stops
        /// drawing. The next <see cref="Show"/> turns it back on.
        /// </summary>
        public bool Rendering
        {
            get => lens && lens.enabled;
            set { if (lens) lens.enabled = value; }
        }

        public void Show(int team, int[] picks)
        {
            Release(); WinnerTeam = team;savedTeam=team;savedPicks=picks!=null?(int[])picks.Clone():null;
            if (!Application.isPlaying || team < 0 || team>1 || savedPicks==null || savedPicks.Length<4 || characters==null || !raftPrefab || !viewport) return;
            stage = new GameObject("Winner celebration stage");
            stage.hideFlags = HideFlags.DontSave;
            stage.transform.position = new Vector3(1600, -1200, 1600);
            raft = new GameObject("Winning raft").transform;
            raft.SetParent(stage.transform, false);
            // Copy only the authored raft's visible hull and paddles; no physics or race controllers.
            foreach (Transform part in raftPrefab.transform)
                if (part.name == "Low Poly Raft" || part.name == "Left oar" || part.name == "Right oar")
                {
                    var copy = Instantiate(part.gameObject, raft);
                    foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
                    foreach (var collider in copy.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                }
            raft.localScale = new Vector3(1.25f, 1, 1.05f);
            for (int side = 0; side < 2; side++)
            {
                int index = picks[team * 2 + side];
                if (index < 0 || index >= characters.Length || !characters[index].modelPrefab) continue;
                var definition = characters[index];
                var model = Instantiate(definition.modelPrefab, stage.transform);
                Noddsay.Nodleihi.UI.ResultCharacterLook.Apply(model, materials);
                model.name = (team * 2 + side + 1) + "P winner · " + definition.displayName;
                foreach (var animator in model.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var b in model.GetComponentsInChildren<Rigidbody>(true)) b.isKinematic = true;
                model.transform.localScale *= definition.previewScale * 1.30f;
                model.transform.localEulerAngles = definition.previewEuler;
                model.transform.localPosition = WinnerOrigin+new Vector3(side == 0 ? 1.45f : -1.45f, .92f, .35f);
                var d = model.AddComponent<NodleihiVictoryDance>();
                d.Initialize(definition.characterId == "final-04");
                d.ReferenceCheer = true;
                dancers.Add(d);
            }
            // Runners-up sit under a rain cloud, big tears dropping from each eye into a puddle. Only the winners dance.
            int losingTeam=1-team;
            var shade=new MaterialPropertyBlock();
            for(int side=0;side<2;side++)
            {
                int index=picks[losingTeam*2+side];
                if(index<0||index>=characters.Length||!characters[index].modelPrefab)continue;
                var definition=characters[index];var model=Instantiate(definition.modelPrefab,stage.transform);
                Noddsay.Nodleihi.UI.ResultCharacterLook.Apply(model, materials);
                model.name=(losingTeam*2+side+1)+"P seated runner-up";
                foreach(var animator in model.GetComponentsInChildren<Animator>(true))animator.enabled=false;
                foreach(var collider in model.GetComponentsInChildren<Collider>(true))collider.enabled=false;
                foreach(var body in model.GetComponentsInChildren<Rigidbody>(true))body.isKinematic=true;
                if (definition.defeatExpressionMesh)
                    foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        if (skin.sharedMesh && skin.sharedMesh.vertexCount == definition.defeatExpressionMesh.vertexCount)
                            skin.sharedMesh = definition.defeatExpressionMesh;
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    var material = renderer.sharedMaterial;
                    if (!material || !material.HasProperty("_BaseColor")) continue;
                    renderer.GetPropertyBlock(shade);
                    shade.SetColor("_BaseColor", material.GetColor("_BaseColor") * new Color(.70f, .73f, .84f, 1));
                    renderer.SetPropertyBlock(shade);
                }
                model.transform.localScale*=definition.previewScale*1.05f;
                // Keep the lowered face visible so the two streams of tears read at result-screen size.
                model.transform.localEulerAngles=definition.previewEuler+new Vector3(0,side==0?18:-18,0);
                model.transform.localPosition=new Vector3(-2.55f-side*1.6f,.16f,.35f);
                var pose=model.AddComponent<NodleihiDefeatPose>();pose.Initialize(definition.characterId=="final-04");defeated.Add(pose);
                pose.ReferenceSeated = true;
                var head = System.Array.Find(model.GetComponentsInChildren<Transform>(true), joint => joint.name == "Head" || joint.name == "mixamorig:Head");
                if (head)
                {
                    // Authored eyes are measured on the rest pose, so convert them into head space before the crying pose bends the neck.
                    var eyes = definition.defeatTearOrigins != null && definition.defeatTearOrigins.Length == 2 ? definition.defeatTearOrigins : null;
                    var tearMaterial = MaterialFor(new Color(.30f, .74f, 1f), true);
                    var local = new Vector3[2];
                    for (int e = 0; e < 2; e++)
                    {
                        // Unmeasured characters fall back to a point in front of the head bone.
                        Vector3 eye = eyes != null ? model.transform.TransformPoint(eyes[e])
                            : head.position + model.transform.up * .27f + model.transform.forward * .45f + model.transform.right * (e == 0 ? .2f : -.2f);
                        local[e] = head.InverseTransformPoint(eye);
                        for (int n = 0; n < 2; n++)
                        {
                            var drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                            drop.name = "Runner-up tear " + side + "." + e + "." + n;
                            Destroy(drop.GetComponent<Collider>());
                            drop.transform.SetParent(stage.transform, false);
                            drop.GetComponent<Renderer>().sharedMaterial = tearMaterial;
                            var splash = Line("Tear splash", .022f, new Color(.55f, .87f, 1), 25);
                            // Eyes and drops are staggered so the four drops of one character never land together.
                            tearDrops.Add((drop.transform, head, local[e], n * .5f + e * .23f + side * .11f, splash));
                        }
                    }
                    var puddle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    puddle.name = "Runner-up tear puddle " + side;
                    Destroy(puddle.GetComponent<Collider>());
                    puddle.transform.SetParent(stage.transform, false);
                    var water = MaterialFor(new Color(.22f, .60f, 1f, .55f));
                    water.renderQueue = 3001; // above the shared rain puddle
                    puddle.GetComponent<Renderer>().sharedMaterial = water;
                    tearPuddles.Add((puddle.transform, head, local[0], local[1]));
                }
                pose.Sample(0);
                float floorOffset = stage.transform.position.y - .32f - VisibleFloor(model);
                seatedFloorOffsets.Add(floorOffset); model.transform.position += Vector3.up * floorOffset;
            }
            if (defeated.Count > 0) RainCloud();
            if (trophyPrefab && dancers.Count == 2)
            {
                trophy = Instantiate(trophyPrefab, stage.transform).transform;
                trophy.name = "Shared victory trophy";
                trophy.localScale = Vector3.one * 2.0f;
            }
            Disc("Winner light pool", WinnerOrigin+new Vector3(0,-.34f,0),new Vector3(6.0f,.025f,4.6f),new Color(1,.84f,.35f,.22f));
            Disc("Runner-up stage",new Vector3(-3.35f,-.35f,.2f),new Vector3(3.7f,.025f,2.5f),new Color(.16f,.22f,.32f,.18f));
            var colors = new[] { new Color(1, .73f, .12f), new Color(.12f, .88f, 1), new Color(1, .35f, .38f), Color.white };
            for (int i = 0; i < 32; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = "Celebration confetti " + i;
                go.transform.SetParent(stage.transform, false); Destroy(go.GetComponent<Collider>());
                go.transform.localScale = new Vector3(.07f, .16f, 1);
                go.GetComponent<Renderer>().sharedMaterial = MaterialFor(colors[i % colors.Length]);
                confetti.Add(go.transform);
            }
            for (int i = 0; i < 10; i++)
            {
                var sparkle = new GameObject("Victory sparkle " + i, typeof(MeshFilter), typeof(MeshRenderer));
                sparkle.transform.SetParent(stage.transform, false);
                var mesh = new Mesh { name = "Four point celebration sparkle" };
                mesh.vertices = new[] { Vector3.zero, new Vector3(0,.30f,0), new Vector3(.055f,.055f,0), new Vector3(.21f,0,0), new Vector3(.055f,-.055f,0), new Vector3(0,-.30f,0), new Vector3(-.055f,-.055f,0), new Vector3(-.21f,0,0), new Vector3(-.055f,.055f,0) };
                var triangles = new int[24]; for (int n = 0; n < 8; n++) { triangles[n*3] = 0; triangles[n*3+1] = n+1; triangles[n*3+2] = (n+1)%8+1; }
                mesh.triangles = triangles; mesh.RecalculateBounds(); meshes.Add(mesh);
                sparkle.GetComponent<MeshFilter>().sharedMesh = mesh; sparkle.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(new Color(1,.88f,.30f)); sparkles.Add(sparkle.transform);
            }
            foreach (var t in stage.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
            Light("Soft fill", new Vector3(-3, 5, 6), 14, new Color(.93f, .97f, 1));
            var pin = new GameObject("Winner pin light", typeof(Light)).GetComponent<Light>();
            pin.transform.SetParent(stage.transform, false);
            pin.transform.localPosition = WinnerOrigin + new Vector3(0, 7, 4);
            pin.transform.LookAt(stage.transform.position + WinnerOrigin + Vector3.up);
            pin.type = LightType.Spot; pin.spotAngle = 58; pin.innerSpotAngle = 32;
            pin.range = 16; pin.intensity = 42; pin.color = new Color(1, .99f, .96f);
            pin.cullingMask = 1 << 30; pin.shadows = LightShadows.None;
            lens = new GameObject("Victory camera", typeof(Camera)).GetComponent<Camera>();
            lens.transform.SetParent(stage.transform, false);
            lens.transform.localPosition = new Vector3(0, 4.2f, 12); // centred between podium and runners-up so neither side is clipped
            lens.transform.LookAt(stage.transform.position + new Vector3(-.5f, 1.8f, 0));
            lens.orthographic = true; lens.orthographicSize = 3.7f;
            lens.clearFlags = CameraClearFlags.SolidColor; lens.backgroundColor = Color.clear;
            lens.cullingMask = 1 << 30; lens.nearClipPlane = .1f; lens.farClipPlane = 24;
            texture = new RenderTexture(1340, 980, 24, RenderTextureFormat.ARGB32) { name = "Result winning and runner-up teams", antiAliasing = 2 };
            lens.targetTexture = texture; viewport.texture = texture; viewport.color = Color.white;
            clock = 0; Animate();
        }

        /// <summary>A small grey cloud over the runners-up with blue drops falling onto them.</summary>
        private void RainCloud()
        {
            rainCloud = new GameObject("Runner-up rain cloud").transform;
            rainCloud.SetParent(stage.transform, false);
            var cloud = Noddsay.Nodleihi.UI.ResultCloudMesh.Build(); meshes.Add(cloud);
            rainCloud.gameObject.AddComponent<MeshFilter>().sharedMesh = cloud;
            rainCloud.gameObject.AddComponent<MeshRenderer>().sharedMaterial = MaterialFor(new Color(.27f, .30f, .40f), true);
            var drop = MaterialFor(new Color(.36f, .72f, 1), true);
            for (int i = 0; i < 18; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); go.name = "Rain drop " + i;
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(stage.transform, false);
                go.transform.localScale = new Vector3(.065f, .23f, .055f);
                go.transform.localEulerAngles = new Vector3(0, 180, 8);
                go.GetComponent<Renderer>().sharedMaterial = drop;
                rain.Add(go.transform);
            }
            Disc("Rain puddle", RunnerUpOrigin + new Vector3(0, -.33f, .15f), new Vector3(3.55f, .015f, 1.75f), new Color(.13f, .36f, .62f, .28f));
            for (int i = 0; i < 6; i++) puddleRipples.Add(Line("Puddle ripple " + i, .020f, new Color(.51f, .85f, 1, .78f), 33));
        }

        private LineRenderer Line(string name, float width, Color tint, int points)
        {
            var line = new GameObject(name, typeof(LineRenderer)).GetComponent<LineRenderer>(); line.transform.SetParent(stage.transform, false);
            line.useWorldSpace = true; line.positionCount = points; line.startWidth = line.endWidth = width;
            line.numCapVertices = 5; line.numCornerVertices = 5; line.sharedMaterial = MaterialFor(tint); line.alignment = LineAlignment.View; return line;
        }

        private float VisibleFloor(GameObject model)
        {
            var baked = new Mesh(); float floor = float.PositiveInfinity;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.BakeMesh(baked, true);
                foreach (var vertex in baked.vertices) floor = Mathf.Min(floor, skin.transform.TransformPoint(vertex).y);
            }
            Destroy(baked); return float.IsPositiveInfinity(floor) ? model.transform.position.y : floor;
        }

        private Material MaterialFor(Color color, bool lit = false)
        {
            var material = new Material(lit ? Shader.Find("Universal Render Pipeline/Lit") : stageShader ? stageShader : Shader.Find("Universal Render Pipeline/Unlit"));
            if (lit) { material.SetFloat("_Smoothness", .30f); material.SetFloat("_Metallic", 0); }
            material.color = color;
            if (color.a < .999f)
            {
                material.SetFloat("_Surface", 1); material.SetFloat("_ZWrite", 0);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); material.renderQueue = 3000;
                material.SetOverrideTag("RenderType", "Transparent");
            }
            materials.Add(material); return material;
        }
        private void Disc(string name, Vector3 position, Vector3 scale, Color color)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); g.name = name;
            g.transform.SetParent(stage.transform, false); g.transform.localPosition = position; g.transform.localScale = scale;
            Destroy(g.GetComponent<Collider>()); g.GetComponent<Renderer>().sharedMaterial = MaterialFor(color);
        }
        private void Light(string name, Vector3 position, float intensity, Color color)
        {
            var g = new GameObject(name, typeof(Light)); g.transform.SetParent(stage.transform, false); g.transform.localPosition = position;
            var light = g.GetComponent<Light>(); light.type = LightType.Point; light.range = 15; light.intensity = intensity;
            light.color = color; light.cullingMask = 1 << 30; light.shadows = LightShadows.None;
        }
        private void OnEnable(){if(Application.isPlaying&&savedTeam>=0&&savedPicks!=null)Show(savedTeam,savedPicks);}
        private void LateUpdate()
        {
            if(Application.isPlaying&&savedTeam>=0&&savedPicks!=null&&(!stage||!texture||!texture.IsCreated())){Show(savedTeam,savedPicks);return;}
            if(stage){clock+=Time.unscaledDeltaTime;if(Rendering)Animate();}
        }
        private void Animate()
        {
            raft.localPosition = WinnerOrigin+new Vector3(0, Mathf.Sin(clock * 2.6f) * .035f, 0);
            raft.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(clock * 2.6f) * .65f);
            if (trophy)
            {
                float beat = clock * 112f / 60f;
                float sway = Mathf.Sin(beat * Mathf.PI);
                float lift = .5f - .5f * Mathf.Cos(clock * Mathf.PI * .65f);
                trophy.localPosition = WinnerOrigin+new Vector3(-.35f + sway * .08f, 2.70f + lift * .20f + .06f * Mathf.Sin(beat * Mathf.PI * 2), 1.05f);
                trophy.localRotation = Quaternion.Euler(0, Mathf.Sin(clock * 2) * 5, sway * 4);
            }
            for (int i = 0; i < dancers.Count; i++) dancers[i].Sample(clock);
            for(int i=0;i<defeated.Count;i++) { defeated[i].Sample(clock+i*.21f); defeated[i].transform.position += Vector3.up * seatedFloorOffsets[i]; }
            float tearFloor = stage.transform.position.y - .31f;
            foreach (var tear in tearDrops)
            {
                Vector3 eye = TearEye(tear.head, tear.eye);
                float t = Mathf.Repeat(clock / TearCycle + tear.phase, 1);
                if (t < .38f)
                {
                    // Swells on the lower eyelid before letting go.
                    float grow = Mathf.SmoothStep(.15f, 1, t / .38f);
                    tear.drop.position = eye + Vector3.down * (TearSize.y * .5f * grow);
                    tear.drop.localScale = TearSize * grow;
                }
                else
                {
                    float fall = (t - .38f) / .62f;
                    tear.drop.position = new Vector3(eye.x, Mathf.Lerp(eye.y - TearSize.y * .5f, tearFloor + TearSize.y * .3f, fall * fall), eye.z);
                    tear.drop.localScale = Vector3.Scale(TearSize, new Vector3(1 - .15f * fall, 1 + .45f * fall, 1 - .15f * fall));
                }
                // The splash ring follows each landing; none before the drop has fallen once.
                bool landed = clock / TearCycle + tear.phase >= 1 && t < .42f;
                tear.splash.enabled = landed;
                if (landed)
                {
                    float radius = .07f + t / .42f * .32f;
                    for (int point = 0; point < 25; point++)
                    {
                        float angle = point * Mathf.PI * 2 / 24;
                        tear.splash.SetPosition(point, new Vector3(eye.x + Mathf.Cos(angle) * radius, tearFloor + .02f, eye.z + Mathf.Sin(angle) * radius * .6f));
                    }
                }
            }
            foreach (var pool in tearPuddles)
            {
                Vector3 centre = (TearEye(pool.head, pool.left) + TearEye(pool.head, pool.right)) * .5f;
                float fill = Mathf.SmoothStep(.25f, 1, Mathf.Clamp01((clock - TearCycle * .5f) / 6f)) * (1 + .03f * Mathf.Sin(clock * 3));
                pool.puddle.position = new Vector3(centre.x, tearFloor, centre.z);
                pool.puddle.localScale = new Vector3(1.25f * fill, .008f, .62f * fill);
            }
            for (int ripple = 0; ripple < puddleRipples.Count; ripple++)
            {
                float radius = .12f + Mathf.Repeat(clock * .7f + ripple * .19f, 1) * .45f;
                Vector3 centre = stage.transform.position + RunnerUpOrigin + new Vector3(ripple < 3 ? -.65f : .65f, -.30f, .40f);
                for (int point = 0; point < 33; point++)
                {
                    float angle = point * Mathf.PI * 2 / 32;
                    puddleRipples[ripple].SetPosition(point, centre + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius * .70f));
                }
            }
            if (rainCloud)
            {
                rainCloud.localPosition = RunnerUpOrigin + new Vector3(Mathf.Sin(clock * .8f) * .08f, 3.65f + Mathf.Sin(clock * 1.3f) * .04f, .1f);
                for (int i = 0; i < rain.Count; i++)
                {
                    float t = Mathf.Repeat(clock * 1.6f + i * .173f, 1);
                    rain[i].localPosition = RunnerUpOrigin + new Vector3(-1.25f + (i * .618f % 1) * 2.5f, 3.25f - t * 2.7f, .1f + Mathf.Sin(i * 7.3f) * .35f);
                }
            }
            if (trophy)
            {
                int holder = Mathf.Min(1, dancers.Count - 1);
                float lowerBy = Mathf.Max(0, trophy.TransformPoint(new Vector3(-.14f, .08f, 0)).y - dancers[holder].MaximumGripHeight(false));
                trophy.position -= Vector3.up * lowerBy;
                dancers[holder].HoldTrophy(false, trophy.TransformPoint(new Vector3(-.14f, .08f, 0)));
            }
            for (int i = 0; i < sparkles.Count; i++)
            {
                sparkles[i].localPosition = WinnerOrigin + new Vector3(Mathf.Sin(i * 2.37f) * 2.25f, 1.35f + (i * .337f % 1) * 3.0f, 1.1f);
                sparkles[i].rotation = lens.transform.rotation;
                sparkles[i].localScale = Vector3.one * (.55f + .30f * Mathf.Sin(clock * 5 + i * 2));
            }
            for (int i = 0; i < confetti.Count; i++)
            {
                float t = Mathf.Repeat(clock * .22f + i * .137f, 1);
                confetti[i].localPosition = WinnerOrigin+new Vector3(Mathf.Sin(i * 23.7f) * 2.5f + Mathf.Sin(clock + i) * .15f, 4.8f - t * 5.1f, -1.2f + Mathf.Cos(i * 13.1f) * .6f);
                confetti[i].localEulerAngles = new Vector3(20, 180 + Mathf.Sin(clock * 2 + i) * 50, clock * 70 + i * 27);
            }
        }
        /// <summary>
        /// The lower eye edge, moved straight toward the orthographic camera: it stays on the eye on screen while drawing in front
        /// of hands that cover the face, and its drops land in front of the knees.
        /// </summary>
        private Vector3 TearEye(Transform head, Vector3 eye) => head.TransformPoint(eye) - lens.transform.forward * .45f;
        private void OnDisable() => Release();
        private void OnDestroy() => Release();
        private void Release()
        {
            if (lens) lens.targetTexture = null;
            if (viewport) { viewport.texture = null; viewport.color = Color.clear; }
            if (stage) { stage.SetActive(false); Destroy(stage); }
            if (texture) { texture.Release(); Destroy(texture); }
            foreach (var m in materials) if (m) Destroy(m);
            foreach (var mesh in meshes) if (mesh) Destroy(mesh);
            meshes.Clear(); sparkles.Clear(); tearDrops.Clear(); tearPuddles.Clear(); puddleRipples.Clear();
            seatedFloorOffsets.Clear();
            materials.Clear(); dancers.Clear(); confetti.Clear();defeated.Clear();rain.Clear(); rainCloud = null;
            stage = null; lens = null; raft = null; trophy = null; texture = null; WinnerTeam = -1;
        }
    }
}
