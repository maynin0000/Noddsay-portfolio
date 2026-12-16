using System.Collections;
using System.Collections.Generic;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Nodleihi.Characters;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi
{
    /// <summary>Title chase shot inside the actual TropicalRiverSandbox scene, retaining its lighting and water.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class NodleihiAnimatedTitle : MonoBehaviour
    {
        public NodleihiCharacter[] characters;
        public GameObject raftPrefab;
        public RawImage viewport;
        public Shader waterShader;
        private NodleihiFlow flow;
        private Camera lens;
        private RenderTexture target;
        private Material sprayMaterial;
        private Texture2D dropTexture;
        private float time;
        private int generation;
        private readonly List<Rig> fleet = new List<Rig>();
        private sealed class Rig
        {
            public KeyboardRowingBoat boat;
            public readonly Transform[] oars = new Transform[2], spines = new Transform[2];
            public readonly Quaternion[] rest = new Quaternion[2];
            public readonly ParticleSystem[] spray = new ParticleSystem[2];
            public float cadence;
        }
        public int RowerCount => fleet.Count * 2;
        public int ShoreCharacterCount => 0;
        public float AnimationTime => time;
        public bool Ready => lens && fleet.Count == 2;
        public int LiveSplashCount
        {
            get { int n = 0; foreach (var r in fleet) foreach (var p in r.spray) if (p) n += p.particleCount; return n; }
        }
        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            flow = GetComponentInParent<NodleihiFlow>();
            if (flow && flow.river) flow.StartCoroutine(Load(++generation));
        }
        private IEnumerator Load(int version)
        {
            // Coroutine belongs to the persistent flow: leaving during loading must still clean up the scene.
            yield return null;
            while (flow.river.IsLoading) yield return null;
            if (version != generation || !isActiveAndEnabled) yield break;
            yield return flow.river.LoadRoutine();
            if (version != generation || !isActiveAndEnabled)
            {
                if (flow.Current != NodleihiPage.Camera && flow.Current != NodleihiPage.Race && flow.Current != NodleihiPage.Result)
                    flow.river.Unload();
                yield break;
            }
            if (!flow.river.IsLoaded || !flow.river.Boats[0] || !flow.river.Boats[1]) yield break;
            // Keep the authored scene presentation, but clear foreground race barriers from the title shot.
            foreach (var root in flow.river.Boats[0].gameObject.scene.GetRootGameObjects())
                foreach (var child in root.GetComponentsInChildren<Transform>(true))
                    if (child.name.StartsWith("07 Low logs")) child.gameObject.SetActive(false);
            CreateSprayMaterial();
            int[] picks = { 0, 4, 2, 6 };
            for (int i = 0; i < 2; i++)
            {
                var boat = flow.river.Boats[i];
                boat.KeyboardInput = false; boat.Body.isKinematic = true; boat.enabled = false;
                foreach (var c in boat.GetComponentsInChildren<Collider>()) c.enabled = false;
                NodleihiRaftCharacters.Apply(boat, characters, picks, i);
                var fillObject = new GameObject("Title rower fill", typeof(Light)); fillObject.transform.SetParent(boat.transform, false);
                fillObject.transform.localPosition = new Vector3(0, 3, -2);
                var fill = fillObject.GetComponent<Light>(); fill.type = LightType.Point; fill.range = 8; fill.intensity = 13;
                fill.color = new Color(.84f, .94f, 1);
                var rig = new Rig { boat = boat, cadence = i == 0 ? 5.8f : 8.2f };
                foreach (var seat in boat.GetComponentsInChildren<RaftRider>())
                {
                    int side = (int)seat.Side;
                    rig.oars[side] = boat.GetOar(seat.Side); rig.rest[side] = rig.oars[side].localRotation;
                    var animator = seat.GetComponentInChildren<Animator>();
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    rig.spines[side] = animator.GetBoneTransform(HumanBodyBones.Spine);
                    rig.spray[side] = CreateSpray(boat.transform, side, i == 1);
                }
                fleet.Add(rig);
            }
            flow.river.SetSplit(false);
            foreach (var follow in flow.river.Cameras) if (follow) follow.enabled = false;
            lens = flow.river.Cameras[0].GetComponent<Camera>();
            lens.rect = new Rect(0, 0, 1, 1); lens.fieldOfView = 54;
            target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { name = "Title · actual tropical river", antiAliasing = 2 };
            lens.targetTexture = target; viewport.texture = target; viewport.color = Color.white;
            time = 0;
            UpdateShot();
        }
        private void CreateSprayMaterial()
        {
            dropTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            {
                float distance = new Vector2((x - 15.5f) / 15, (y - 15.5f) / 15).magnitude;
                dropTexture.SetPixel(x, y, new Color(1, 1, 1, 1 - Mathf.SmoothStep(.65f, 1, distance)));
            }
            dropTexture.Apply(); sprayMaterial = new Material(waterShader); sprayMaterial.mainTexture = dropTexture;
        }
        private ParticleSystem CreateSpray(Transform parent, int side, bool chase)
        {
            var go = new GameObject("Title oar spray " + side, typeof(ParticleSystem)); go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(side == 0 ? -2.05f : 2.05f, .05f, -.4f);
            go.transform.localRotation = Quaternion.Euler(-70, side == 0 ? -25 : 25, 0);
            var p = go.GetComponent<ParticleSystem>(); p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main; main.startLifetime = new ParticleSystem.MinMaxCurve(.4f, .85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, chase ? 4 : 3);
            main.startSize = new ParticleSystem.MinMaxCurve(.045f, .14f); main.startColor = new Color(.83f, .98f, 1, .9f);
            main.gravityModifier = .8f; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 180;
            var shape = p.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 30; shape.radius = .2f;
            var fade = p.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) }); fade.color = gradient;
            p.GetComponent<ParticleSystemRenderer>().sharedMaterial = sprayMaterial;
            p.Play(); return p;
        }
        private void Update()
        {
            if (!Ready) return;
            time += Time.unscaledDeltaTime;
            UpdateShot();
        }
        private void UpdateShot()
        {
            // A short moving attract-mode shot. The trailing team closes the gap on its quicker strokes.
            float cycle = Mathf.Repeat(time, 16);
            float distance = 10 + cycle * 2.1f;
            float gap = 4.8f + Mathf.Cos(time * .7f) * 1.3f;
            for (int i = 0; i < fleet.Count; i++)
            {
                var r = fleet[i];
                float t = TropicalRiverCourse.ParameterAtDistance(distance + (i == 0 ? gap : 0));
                Vector3 center = TropicalRiverCourse.Center(t), right = TropicalRiverCourse.Right(t);
                center.y = TropicalRiverCourse.SurfaceHeight(t) + .08f + Mathf.Sin(time * 4.2f + i) * .065f;
                r.boat.transform.position = center + right * (i == 0 ? -1.9f : 1.9f);
                r.boat.transform.rotation = Quaternion.LookRotation(TropicalRiverCourse.Tangent(t), Vector3.up)
                    * Quaternion.Euler(Mathf.Sin(time * 3 + i) * 1.4f, 0, Mathf.Sin(time * 4 + i) * 1.8f);
                for (int side = 0; side < 2; side++)
                {
                    float stroke = time * r.cadence + side * .13f;
                    r.oars[side].localRotation = r.rest[side] * Quaternion.Euler(Mathf.Sin(stroke) * 14,
                        (side == 0 ? -1 : 1) * Mathf.Cos(stroke) * 29, Mathf.Sin(stroke) * 6);
                    var emission = r.spray[side].emission;
                    emission.rateOverTime = Mathf.Sin(stroke) > 0 ? (i == 0 ? 70 : 115) : 7;
                }
            }
            if (!lens || fleet.Count != 2) return;
            var back = fleet[1].boat.transform;
            var forward = back.forward;
            var mid = Vector3.Lerp(back.position, fleet[0].boat.transform.position, .55f);
            lens.transform.position = back.position - forward * 8.8f + back.right * 3.6f + Vector3.up * 5.8f;
            lens.transform.LookAt(mid + Vector3.up * 1.8f);
            // Brief fade at the loop cut; the camera travels with the boats throughout the shot.
            float fade = Mathf.Min(1, cycle / .45f, (16 - cycle) / .45f);
            viewport.color = new Color(1, 1, 1, fade);
        }
        private void LateUpdate()
        {
            foreach (var r in fleet) foreach (var spine in r.spines)
                if (spine) spine.rotation = Quaternion.AngleAxis(Mathf.Sin(time * r.cadence) * 9, r.boat.transform.right) * spine.rotation;
        }
        private void OnDisable()
        {
            generation++;
            Release();
            if (flow && flow.river && flow.river.IsLoaded) flow.river.Unload();
        }
        private void OnDestroy() => Release();
        private void Release()
        {
            if (lens) lens.targetTexture = null;
            if (viewport) { viewport.texture = null; viewport.color = Color.white; }
            foreach (var r in fleet) foreach (var p in r.spray) if (p) Destroy(p.gameObject);
            if (target) { target.Release(); Destroy(target); }
            if (sprayMaterial) Destroy(sprayMaterial);
            if (dropTexture) Destroy(dropTexture);
            fleet.Clear(); lens = null; target = null;
        }
    }
}
