using System.Collections.Generic;
using Noddsay.Nodleihi.Characters;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Six real character models share one atlas camera above the existing top-three podium artwork.</summary>
    public sealed class ResultHallOfFameStage : MonoBehaviour
    {
        public RawImage[] crewViews = new RawImage[0];
        public Image[] stillFigures = new Image[0];
        private readonly List<NodleihiVictoryDance> dancers = new List<NodleihiVictoryDance>();
        private readonly List<NodleihiDefeatPose> runnersUp = new List<NodleihiDefeatPose>();
        private readonly List<(Transform drop, Transform head, int side)> tears = new List<(Transform, Transform, int)>();
        private readonly List<Material> materials = new List<Material>();
        private readonly List<FootContact> contacts = new List<FootContact>();
        private GameObject studio;
        private Camera camera;
        private RenderTexture atlas;
        private CanvasGroup visibility;
        public int ActorCount => dancers.Count;
        public int WinnerDancerCount { get; private set; }
        public int DefeatedCount { get; private set; }
        public float DanceTime { get; private set; }
        public bool Rendering => camera && camera.enabled;

        public void Show(IReadOnlyList<RankingEntry> entries)
        {
            Release();
            if (!Application.isPlaying || entries == null || entries.Count == 0) return;
            visibility = GetComponent<CanvasGroup>();
            studio = new GameObject("No-jeondang animated crews") { hideFlags = HideFlags.DontSave };
            studio.transform.position = new Vector3(2600, -1400, 2600);
            for (int i = 0; i < crewViews.Length; i++)
            {
                var character = i / 2 < entries.Count ? i % 2 == 0 ? entries[i / 2].first : entries[i / 2].second : null;
                crewViews[i].gameObject.SetActive(character && character.modelPrefab);
                if (i < stillFigures.Length) stillFigures[i].enabled = false;
                if (!character || !character.modelPrefab) continue;
                var model = Instantiate(character.modelPrefab, studio.transform);
                foreach (var animator in model.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
                foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var body in model.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
                model.transform.localPosition = new Vector3((2.5f - i) * 4.32f, 0, 0);
                model.transform.localEulerAngles = character.previewEuler;
                model.transform.localScale *= character.previewScale * 1.03f;
                // Renderer.bounds may contain the imported animation padding, rather than the visible soles.
                var contact = new FootContact(model, studio.transform.position.y, character.characterId == "final-04");
                var bounds = contact.VisibleBounds();
                model.transform.localScale *= Mathf.Clamp((i < 2 ? 4.25f : 3.8f) / Mathf.Max(.1f, bounds.size.y), .7f, 3);
                model.transform.position -= Vector3.up * (contact.VisibleBounds().min.y - studio.transform.position.y);
                ResultCharacterLook.Apply(model, materials);
                NodleihiVictoryDance dancer = null; NodleihiDefeatPose pose = null;
                if (i < 2)
                {
                    dancer = model.AddComponent<NodleihiVictoryDance>(); dancer.Initialize(character.characterId == "final-04"); dancer.Sample(0); WinnerDancerCount++;
                }
                else
                {
                    if (character.defeatExpressionMesh)
                        foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                            if (skin.sharedMesh && skin.sharedMesh.vertexCount == character.defeatExpressionMesh.vertexCount) skin.sharedMesh = character.defeatExpressionMesh;
                    pose = model.AddComponent<NodleihiDefeatPose>(); pose.Initialize(character.characterId == "final-04"); pose.Sample(0); DefeatedCount++;
                    var head = System.Array.Find(model.GetComponentsInChildren<Transform>(), joint => joint.name == "Head" || joint.name == "mixamorig:Head");
                    if (head) for (int cheek = -1; cheek <= 1; cheek += 2)
                    {
                        var drop = Prop("Podium tear", PrimitiveType.Sphere, new Color(.25f, .73f, 1));
                        drop.localScale = new Vector3(.12f, .29f, .10f); tears.Add((drop, head, cheek));
                    }
                    if (i < 4)
                        for (int puff = -1; puff <= 1; puff++)
                        {
                            var cloud = Prop("Podium rain cloud", PrimitiveType.Sphere, new Color(.40f, .46f, .59f));
                            cloud.localPosition = new Vector3((2.5f - i) * 4.32f + puff * .43f, 4.25f + (puff == 0 ? .12f : 0), 0);
                            cloud.localScale = new Vector3(.85f, .50f, .55f);
                        }
                }
                dancers.Add(dancer); runnersUp.Add(pose);
                contact.Bind(); contact.Plant(); contacts.Add(contact);
            }
            foreach (var node in studio.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 29;
            var lens = new GameObject("No-jeondang camera", typeof(Camera)); lens.transform.SetParent(studio.transform, false);
            camera = lens.GetComponent<Camera>();
            // The texture's bottom is the podium contact plane: no transparent strip beneath the feet.
            camera.transform.localPosition = new Vector3(0, 2.69f, 18); camera.transform.localRotation = Quaternion.Euler(0, 180, 0);
            camera.orthographic = true; camera.orthographicSize = 2.7f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << 29; camera.nearClipPlane = .1f; camera.farClipPlane = 35;
            atlas = new RenderTexture(1536, 320, 24, RenderTextureFormat.ARGB32) { name = "No-jeondang moving characters", antiAliasing = 2 };
            camera.targetTexture = atlas;
            for (int i = 0; i < crewViews.Length; i++) { crewViews[i].texture = atlas; crewViews[i].uvRect = new Rect(i / 6f, 0, 1 / 6f, 1); }
            AddLight("Soft key", new Vector3(-6, 7, 7), 24);
            AddLight("Soft fill", new Vector3(9, 6, 5), 16);
            DanceTime = 0; Tick(0);
        }

        private void AddLight(string name, Vector3 position, float intensity)
        {
            var light = new GameObject(name, typeof(Light)).GetComponent<Light>(); light.transform.SetParent(studio.transform, false);
            light.transform.localPosition = position; light.type = LightType.Point; light.range = 38; light.intensity = intensity;
            light.color = new Color(1, .98f, .96f); light.cullingMask = 1 << 29; light.shadows = LightShadows.None;
        }

        private Transform Prop(string name, PrimitiveType shape, Color tint)
        {
            var prop = GameObject.CreatePrimitive(shape); prop.name = name; prop.transform.SetParent(studio.transform, false);
            Destroy(prop.GetComponent<Collider>());
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")); material.color = tint; materials.Add(material);
            prop.GetComponent<Renderer>().sharedMaterial = material; return prop.transform;
        }

        private void LateUpdate() => Tick(Time.unscaledDeltaTime);
        private void Tick(float delta)
        {
            if (!camera) return;
            camera.enabled = !visibility || visibility.alpha > .001f;
            if (!camera.enabled) return;
            DanceTime += delta;
            for (int i = 0; i < dancers.Count; i++)
            {
                if (dancers[i]) dancers[i].Sample(DanceTime + i * .13f);
                if (runnersUp[i]) runnersUp[i].Sample(DanceTime + i * .13f);
                contacts[i].Plant();
            }
            foreach (var tear in tears)
                tear.drop.position = tear.head.position + new Vector3(tear.side * .22f, .12f - Mathf.Repeat(DanceTime * 1.8f, 1) * .65f, .55f);
        }

        /// <summary>For review: actual visible sole distance from the podium plane, in studio units.</summary>
        public float MaximumSoleClearance()
        {
            float maximum = 0;
            foreach (var contact in contacts) maximum = Mathf.Max(maximum, Mathf.Abs(contact.VisibleBounds().min.y - studio.transform.position.y));
            return maximum;
        }

        private sealed class FootContact
        {
            private readonly Transform model;
            private readonly SkinnedMeshRenderer[] skins;
            private readonly Mesh baked = new Mesh();
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Transform> feet = new List<Transform>();
            private readonly float ground;
            private readonly bool tail;
            private float soleDepth;

            public FootContact(GameObject actor, float ground, bool tail)
            {
                model = actor.transform; skins = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                this.ground = ground; this.tail = tail;
                foreach (var joint in actor.GetComponentsInChildren<Transform>(true))
                    if (joint.name == "Left_Foot" || joint.name == "Right_Foot" || joint.name == "mixamorig:LeftFoot" || joint.name == "mixamorig:RightFoot") feet.Add(joint);
            }
            public void Bind() => soleDepth = FootHeight() - VisibleBounds().min.y;
            private float FootHeight()
            {
                float height = float.PositiveInfinity;
                foreach (var foot in feet) height = Mathf.Min(height, foot.position.y);
                return height;
            }
            public void Plant()
            {
                float sole = tail || feet.Count < 2 ? VisibleBounds().min.y : FootHeight() - soleDepth;
                model.position += Vector3.up * (ground - sole);
            }
            public Bounds VisibleBounds()
            {
                var bounds = new Bounds(model.position, Vector3.zero); bool first = true;
                foreach (var skin in skins)
                {
                    // Imported FBX renderer scale must be removed before TransformPoint applies it once.
                    skin.BakeMesh(baked, true); baked.GetVertices(vertices);
                    foreach (var vertex in vertices)
                    {
                        var world = skin.transform.TransformPoint(vertex);
                        if (first) { bounds = new Bounds(world, Vector3.zero); first = false; }
                        else bounds.Encapsulate(world);
                    }
                }
                return bounds;
            }
            public void Release() => Object.Destroy(baked);
        }

        public void Release()
        {
            foreach (var view in crewViews) if (view) { view.texture = null; view.gameObject.SetActive(false); }
            if (camera) camera.targetTexture = null;
            if (studio) { studio.SetActive(false); Destroy(studio); }
            if (atlas) { atlas.Release(); Destroy(atlas); }
            foreach (var material in materials) if (material) Destroy(material);
            foreach (var contact in contacts) contact.Release(); contacts.Clear();
            dancers.Clear(); runnersUp.Clear(); tears.Clear(); WinnerDancerCount = DefeatedCount = 0;
            materials.Clear(); studio = null; camera = null; atlas = null;
        }
        private void OnDisable() => Release();
    }
}
