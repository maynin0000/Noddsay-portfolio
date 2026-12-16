using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// Cartoon daze over each rower of a stunned raft: gold stars and small blue birds orbit a white ring above the head bone.
    /// It presents <see cref="KeyboardRowingBoat.IsDazed"/> (siren and lightning stuns). A wall, bank or rock hit (S15P31A206-255)
    /// and an upright low-log hit (S15P31A206-283) only bounce the boat and show no daze; the escape and crocodile holds are separate states and never show it, and no timer here decides game state. One rig per seat is built once and
    /// toggled, so repeated hits cannot stack effects. Runs after <see cref="RaftRider"/> so the head bone is already posed.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(20)]
    public sealed class StunDazeView : MonoBehaviour
    {
        private sealed class Rig
        {
            public RaftRider Rider;
            public Transform Root, Ring;
            /// <summary>Visual top of the seated figure above its head bone (metres), measured once from the posed mesh.</summary>
            public float TopAboveHead;
            public readonly List<Transform> Stars = new List<Transform>(), Birds = new List<Transform>();
        }

        [SerializeField] private ItemEffectStyle style;
        private static Mesh starMesh, birdMesh, ringMesh;
        private KeyboardRowingBoat boat;
        private readonly List<Rig> rigs = new List<Rig>();
        private float visible01, orbit;

        /// <summary>0 hidden … 1 fully shown (the scale of the rigs).</summary>
        public float Visibility => visible01;
        public bool IsVisible => visible01 > 0f;
        public int RigCount => rigs.Count;
        public ItemEffectStyle Style { get => style; set => style = value; }
        /// <summary>World position of one rig's orbit centre (tests, review tools); zero when the rig does not exist.</summary>
        public Vector3 RigWorldPosition(int index) => index >= 0 && index < rigs.Count && rigs[index].Root != null ? rigs[index].Root.position : Vector3.zero;
        /// <summary>Head bone the rig follows (null without a bound humanoid).</summary>
        public Transform RigHead(int index) => index >= 0 && index < rigs.Count && rigs[index].Rider != null ? rigs[index].Rider.HeadBone : null;

        private void Awake() => boat = GetComponent<KeyboardRowingBoat>();

        private void LateUpdate()
        {
            if (boat == null || style == null) return;
            bool dazed = boat.isActiveAndEnabled && boat.IsDazed;
            visible01 = Mathf.MoveTowards(visible01, dazed ? 1f : 0f, Time.deltaTime / Mathf.Max(.02f, style.dazeFadeSeconds));
            if (visible01 <= 0f) { SetRigsActive(false); return; }
            if (rigs.Count == 0) BuildRigs();
            orbit += style.orbitDegreesPerSecond * Time.deltaTime;
            float scale = Mathf.SmoothStep(0f, 1f, visible01);
            foreach (var rig in rigs)
            {
                if (rig.Root == null) continue;
                if (!rig.Root.gameObject.activeSelf) rig.Root.gameObject.SetActive(true);
                rig.Root.position = Anchor(rig);
                rig.Root.rotation = Quaternion.Euler(0f, orbit * .35f, 0f);
                rig.Root.localScale = Vector3.one * scale;
                if (rig.Ring != null) rig.Ring.localRotation = Quaternion.Euler(12f, orbit, 0f);
                for (int i = 0; i < rig.Stars.Count; i++)
                {
                    float angle = orbit + i * 360f / Mathf.Max(1, rig.Stars.Count);
                    rig.Stars[i].localPosition = Orbit(angle, style.orbitRadius, Mathf.Sin((orbit + i * 70f) * Mathf.Deg2Rad * 2f) * .03f);
                    rig.Stars[i].localRotation = Quaternion.Euler(0f, orbit * 2f + i * 40f, 0f);
                }
                for (int i = 0; i < rig.Birds.Count; i++)
                {
                    float angle = -orbit * .8f + i * 360f / Mathf.Max(1, rig.Birds.Count) + 45f;
                    rig.Birds[i].localPosition = Orbit(angle, style.orbitRadius * .75f, .09f + Mathf.Sin((orbit * 3f + i * 90f) * Mathf.Deg2Rad) * .02f);
                    rig.Birds[i].localRotation = Quaternion.Euler(0f, -angle, 0f);
                    float flap = .6f + .4f * Mathf.Abs(Mathf.Sin((orbit * 4f + i * 60f) * Mathf.Deg2Rad));
                    rig.Birds[i].localScale = new Vector3(style.birdSize, style.birdSize * flap, style.birdSize);
                }
            }
        }

        /// <summary>
        /// Centre of the orbit: the head bone (the neck of these cartoon figures) plus the measured height of the figure above it
        /// (<see cref="Rig.TopAboveHead"/>) plus the style clearance, so the ring clears the oversized heads and hats and follows the
        /// head as the figure rocks. Falls back to the seat without a humanoid.
        /// </summary>
        private Vector3 Anchor(Rig rig)
        {
            Transform head = rig.Rider != null ? rig.Rider.HeadBone : null;
            if (head != null) return head.position + Vector3.up * (rig.TopAboveHead + style.dazeHeight);
            return rig.Rider != null ? rig.Rider.transform.position + Vector3.up * (1.3f + style.dazeHeight) : transform.position + Vector3.up * (1.6f + style.dazeHeight);
        }

        /// <summary>
        /// Height of the figure's rendered top above its head bone, from the posed skinned mesh (renderer bounds are bind-pose
        /// boxes and overstate it by well over half a metre on these models). Measured once when the rig is built.
        /// </summary>
        private static float TopAboveHead(RaftRider rider, Transform head)
        {
            if (rider == null || head == null) return 0f;
            float top = head.position.y;
            var baked = new Mesh();
            foreach (var renderer in rider.GetComponentsInChildren<Renderer>())
            {
                if (renderer == null || !renderer.enabled) continue;
                if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                {
                    // With useScale the baked vertices are expressed for the renderer transform including its scale, so TransformPoint maps them to world space.
                    skinned.BakeMesh(baked, true);
                    Transform space = skinned.transform;
                    foreach (var vertex in baked.vertices) top = Mathf.Max(top, space.TransformPoint(vertex).y);
                }
                else if (renderer is MeshRenderer) top = Mathf.Max(top, renderer.bounds.max.y);
            }
            Destroy(baked);
            return Mathf.Max(0f, top - head.position.y);
        }

        private static Vector3 Orbit(float degrees, float radius, float height)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a) * radius, height, Mathf.Sin(a) * radius);
        }

        private void BuildRigs()
        {
            var riders = GetComponentsInChildren<RaftRider>(true);
            if (riders.Length == 0) riders = new RaftRider[] { null };
            foreach (var rider in riders)
            {
                var rig = new Rig { Rider = rider, TopAboveHead = TopAboveHead(rider, rider != null ? rider.HeadBone : null) };
                var root = new GameObject("Daze | stun effect");
                // Under the rider pivot the effect follows the hull and the wings hover; the pose is written in world space each frame.
                root.transform.SetParent(rider != null ? rider.transform : transform, false);
                rig.Root = root.transform;
                rig.Ring = Shape(root.transform, "Ring", RingMesh(), style.ringColor, Vector3.one * (style.orbitRadius * 2f));
                for (int i = 0; i < style.starCount; i++) rig.Stars.Add(Shape(root.transform, "Star", StarMesh(), style.starColor, Vector3.one * style.starSize));
                for (int i = 0; i < style.birdCount; i++) rig.Birds.Add(Shape(root.transform, "Bird", BirdMesh(), style.birdColor, Vector3.one * style.birdSize));
                root.SetActive(false);
                rigs.Add(rig);
            }
        }

        private Transform Shape(Transform parent, string name, Mesh mesh, Color color, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = style.dazeMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
            return go.transform;
        }

        private void SetRigsActive(bool active)
        {
            foreach (var rig in rigs) if (rig.Root != null && rig.Root.gameObject.activeSelf != active) rig.Root.gameObject.SetActive(active);
        }

        private void OnDisable()
        {
            visible01 = 0f;
            SetRigsActive(false);
        }

        private void OnDestroy()
        {
            foreach (var rig in rigs) if (rig.Root != null) Destroy(rig.Root.gameObject);
            rigs.Clear();
        }

        // ---- procedural shapes (unit size, centred); two crossed planes read from every camera angle

        private static Mesh StarMesh()
        {
            if (starMesh != null) return starMesh;
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            for (int plane = 0; plane < 2; plane++)
            {
                Quaternion turn = Quaternion.Euler(0f, plane * 90f, 0f);
                int centre = vertices.Count;
                vertices.Add(Vector3.zero);
                for (int i = 0; i < 10; i++)
                {
                    float a = (90f + i * 36f) * Mathf.Deg2Rad, r = i % 2 == 0 ? .5f : .22f;
                    vertices.Add(turn * new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
                }
                for (int i = 0; i < 10; i++) { int a = centre + 1 + i, b = centre + 1 + (i + 1) % 10; triangles.Add(centre); triangles.Add(a); triangles.Add(b); }
            }
            starMesh = Build("Daze star", vertices, triangles);
            return starMesh;
        }

        private static Mesh BirdMesh()
        {
            if (birdMesh != null) return birdMesh;
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            // Two shallow wing strokes meeting at a small body: a flat "m" that reads as a cartoon bird.
            Vector3[] outline = { new Vector3(-.5f, .18f, 0f), new Vector3(-.26f, .34f, 0f), new Vector3(0f, .1f, 0f), new Vector3(.26f, .34f, 0f), new Vector3(.5f, .18f, 0f),
                new Vector3(.26f, .14f, 0f), new Vector3(0f, -.12f, 0f), new Vector3(-.26f, .14f, 0f) };
            for (int plane = 0; plane < 2; plane++)
            {
                Quaternion turn = Quaternion.Euler(0f, plane * 90f, 0f);
                int start = vertices.Count;
                foreach (var p in outline) vertices.Add(turn * p);
                int[] fan = { 0, 1, 7, 1, 2, 7, 2, 6, 7, 2, 3, 6, 3, 5, 6, 3, 4, 5 };
                foreach (int index in fan) triangles.Add(start + index);
            }
            birdMesh = Build("Daze bird", vertices, triangles);
            return birdMesh;
        }

        private static Mesh RingMesh()
        {
            if (ringMesh != null) return ringMesh;
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            const int segments = 28; const float outer = .5f, inner = .44f, half = .025f;
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments, c = Mathf.Cos(a), s = Mathf.Sin(a);
                vertices.Add(new Vector3(c * outer, -half, s * outer)); vertices.Add(new Vector3(c * outer, half, s * outer));
                vertices.Add(new Vector3(c * inner, half, s * inner)); vertices.Add(new Vector3(c * inner, -half, s * inner));
            }
            for (int i = 0; i < segments; i++)
            {
                int a = i * 4, b = (i + 1) * 4;
                for (int side = 0; side < 4; side++)
                {
                    int a0 = a + side, a1 = a + (side + 1) % 4, b0 = b + side, b1 = b + (side + 1) % 4;
                    triangles.Add(a0); triangles.Add(a1); triangles.Add(b0);
                    triangles.Add(a1); triangles.Add(b1); triangles.Add(b0);
                }
            }
            ringMesh = Build("Daze ring", vertices, triangles);
            return ringMesh;
        }

        private static Mesh Build(string name, List<Vector3> vertices, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
