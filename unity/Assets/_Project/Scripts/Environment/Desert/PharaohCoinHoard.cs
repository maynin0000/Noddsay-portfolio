using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Desert
{
    // A heap (or a road scatter) of low-poly pharaoh coins, rebuilt from a few numbers whenever it is enabled,
    // so the scene stores no per-coin data. Submesh 0 holds the coins; a heap adds submesh 1, the buried core under them.
    [ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class PharaohCoinHoard : MonoBehaviour
    {
        public enum Shape { Heap, Road }

        public Shape shape;
        public int seed = 1;
        [Tooltip("Coin diameter in metres.")] public float coinSize = .6f;
        [Range(.1f, 2f)] public float density = 1f;
        [Header("Heap: local space, base on the floor at the origin")]
        public float radiusX = 3f, radiusZ = 3f, height = 2f;
        [Tooltip("Loose coins reach out to this multiple of the heap radius.")] public float spill = 1.4f;
        [Tooltip("Upright stacks of coins standing in and around the heap.")] public int stacks = 6;
        [Tooltip("Local direction the heap is seen from; its far side gets fewer coins.")] public Vector3 front = Vector3.back;
        [Header("Road: course distances in legacy metres")]
        public float fromLegacy, toLegacy;
        [Tooltip("Keep this far inside the lane edge.")] public float edgeMargin = .4f;

        // Unit coin, diameter 1 along +Y. Atlas: the model's plain side on the left half, its pharaoh side on the right;
        // both caps show the pharaoh (the top one mirrored so it reads the right way round from above).
        private const int Sides = 12;
        private const float Thickness = .13f;
        private static Vector3[] unitPositions, unitNormals;
        private static Vector2[] unitUvs;
        private static int[] frontOnly, bothFaces;
        private static int backStart;

        private readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> coinTriangles = new List<int>(), coreTriangles = new List<int>();
        private System.Random rng;
        private Vector4[] bumps;
        private Mesh mesh;

        public int CoinTriangles => coinTriangles.Count / 3;

        private void OnEnable() => Rebuild();

        // Freed on disable as well as destroy: a script reload disables every heap and forgets this field,
        // so a mesh kept until OnDestroy would leak in the editor on each reload.
        private void OnDisable()
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
            mesh = null;
        }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            BuildUnitCoin();
            rng = new System.Random(seed);
            vertices.Clear(); normals.Clear(); uvs.Clear(); coinTriangles.Clear(); coreTriangles.Clear();
            if (shape == Shape.Heap) BuildHeap(); else BuildRoad();
            if (mesh == null || !mesh.isReadable)
                mesh = new Mesh { name = name + " | coins", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs);
            mesh.subMeshCount = coreTriangles.Count > 0 ? 2 : 1;
            mesh.SetTriangles(coinTriangles, 0, false);
            if (coreTriangles.Count > 0) mesh.SetTriangles(coreTriangles, 1, false);
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            // In play the mesh never changes again, so its CPU copy is dropped.
            if (Application.isPlaying) mesh.UploadMeshData(true);
        }

        private float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        // ---------------- heap ----------------
        private float Surface(float x, float z)
        {
            float u = x / radiusX, v = z / radiusZ, q = Mathf.Sqrt(u * u + v * v);
            if (q >= 1) return 0;
            float y = height * Mathf.Pow(1 - Mathf.Pow(q, 1.35f), 1.35f);
            foreach (var b in bumps)
            {
                float du = u - b.x, dv = v - b.y;
                y += b.w * height * Mathf.Exp(-(du * du + dv * dv) / (b.z * b.z)) * (1 - q);
            }
            return Mathf.Max(0, y);
        }

        private Vector3 SurfaceNormal(float x, float z)
        {
            float e = Mathf.Max(.05f, coinSize * .3f);
            float dx = (Surface(x + e, z) - Surface(x - e, z)) / (2 * e), dz = (Surface(x, z + e) - Surface(x, z - e)) / (2 * e);
            return new Vector3(-dx, 1, -dz).normalized;
        }

        private void BuildHeap()
        {
            bumps = new Vector4[4];
            for (int i = 0; i < bumps.Length; i++) bumps[i] = new Vector4(R(-.55f, .55f), R(-.55f, .55f), R(.22f, .4f), R(-.1f, .12f));
            var look = new Vector2(front.x, front.z); look = look.sqrMagnitude < 1e-4f ? Vector2.down : look.normalized;
            float d = coinSize, spacing = d * .66f / Mathf.Sqrt(density);
            float ex = radiusX * spill, ez = radiusZ * spill;
            for (float gx = -ex; gx <= ex; gx += spacing)
                for (float gz = -ez; gz <= ez; gz += spacing)
                {
                    float x = gx + R(-.5f, .5f) * spacing, z = gz + R(-.5f, .5f) * spacing;
                    float q = Mathf.Sqrt(x * x / (radiusX * radiusX) + z * z / (radiusZ * radiusZ));
                    if (q > spill) continue;
                    var flat = new Vector2(x, z);
                    float facing = flat.sqrMagnitude < 1e-4f ? 1 : Vector2.Dot(flat.normalized, look);
                    float keep = Mathf.Lerp(.3f, 1f, (facing + 1) * .5f), size = d * R(.9f, 1.08f);
                    if (q < 1)
                    {
                        if (R(0, 1) > keep) continue;
                        var n = SurfaceNormal(x, z); float y = Surface(x, z);
                        if (R(0, 1) < .1f)
                        {
                            // A coin standing on its edge out of the heap, face turned outwards, as in a heap of real coins.
                            var outward = new Vector3(x, 0, z); outward = outward.sqrMagnitude < 1e-4f ? new Vector3(look.x, 0, look.y) : outward.normalized;
                            float lean = R(50, 80) * Mathf.Deg2Rad;
                            var facingNormal = outward * Mathf.Sin(lean) + Vector3.up * Mathf.Cos(lean);
                            AddCoin(new Vector3(x, y + size * .12f, z), Quaternion.FromToRotation(Vector3.up, facingNormal) * Quaternion.Euler(0, R(0, 360), 0), size, true);
                        }
                        else
                        {
                            float tilt = R(0, 30);
                            AddCoin(new Vector3(x, y - size * Thickness * R(.1f, .6f), z), Tilted(n, tilt), size, tilt > 24);
                        }
                    }
                    else
                    {
                        float chance = .6f * Mathf.Pow(1 - (q - 1) / Mathf.Max(.01f, spill - 1), 1.5f) * keep;
                        if (R(0, 1) > chance) continue;
                        // Lifted by the tilt, so the low edge rests on the floor instead of cutting into it.
                        float tilt = R(0, 9), y = size * (Thickness * .5f + .5f * Mathf.Sin(tilt * Mathf.Deg2Rad));
                        AddCoin(new Vector3(x, y, z), Tilted(Vector3.up, tilt), size, false);
                        if (R(0, 1) < .12f)
                            AddCoin(new Vector3(x + R(-.3f, .3f) * size, y + size * (Thickness + .15f), z + R(-.3f, .3f) * size), Tilted(Vector3.up, R(4, 16)), size, false);
                    }
                }

            for (int i = 0; i < stacks; i++)
            {
                bool loose = i % 3 == 2 && spill > 1.05f;
                float angle = Mathf.Atan2(look.y, look.x) + R(-1.4f, 1.4f), q = loose ? R(1.05f, Mathf.Max(1.06f, spill * .9f)) : R(.3f, .9f);
                float x = Mathf.Cos(angle) * q * radiusX, z = Mathf.Sin(angle) * q * radiusZ;
                var axis = Quaternion.Euler(R(-5, 5), 0, R(-5, 5)) * Vector3.Slerp(Vector3.up, q < 1 ? SurfaceNormal(x, z) : Vector3.up, .35f);
                float size = d * R(.92f, 1.04f), y = q < 1 ? Surface(x, z) - size * .3f : size * Thickness * .5f;
                int count = loose ? rng.Next(2, 6) : rng.Next(3, 10);
                var basis = Quaternion.FromToRotation(Vector3.up, axis);
                for (int k = 0; k < count; k++)
                {
                    var jitter = basis * new Vector3(R(-.04f, .04f), 0, R(-.04f, .04f)) * size;
                    var tip = k == count - 1 && R(0, 1) < .4f ? Quaternion.AngleAxis(R(8, 20), basis * Vector3.right) : Quaternion.identity;
                    AddCoin(new Vector3(x, y, z) + axis * (k * size * Thickness * 1.02f) + jitter, tip * basis * Quaternion.Euler(0, R(0, 360), 0), size, false);
                }
            }

            // One or two coins standing on the summit, faces towards the viewer.
            for (int i = rng.Next(1, 3); i > 0; i--)
            {
                float x = R(-.08f, .08f) * radiusX, z = R(-.08f, .08f) * radiusZ;
                var faceDir = Quaternion.Euler(0, R(-45, 45), 0) * new Vector3(look.x, 0, look.y);
                var normal = (faceDir * Mathf.Cos(R(5, 25) * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(R(5, 25) * Mathf.Deg2Rad)).normalized;
                AddCoin(new Vector3(x, Surface(x, z) + d * .28f, z), Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, R(0, 360), 0), d * R(1f, 1.1f), true);
            }
            BuildCore();
        }

        // The buried coins under the top layer: the heap's shape, tiled with coin faces, so gaps never show the floor.
        private void BuildCore()
        {
            const int rings = 16, segments = 32;
            float sink = coinSize * Thickness * .75f + .02f, cell = coinSize;
            int center = vertices.Count;
            AddCoreVertex(0, 0, sink, cell);
            for (int i = 1; i <= rings; i++)
                for (int k = 0; k < segments; k++)
                {
                    float q = (float)i / rings, a = k * Mathf.PI * 2 / segments;
                    AddCoreVertex(Mathf.Cos(a) * q * radiusX, Mathf.Sin(a) * q * radiusZ, i == rings ? sink + .05f : sink, cell);
                }
            for (int k = 0; k < segments; k++)
            {
                int n = (k + 1) % segments;
                coreTriangles.Add(center); coreTriangles.Add(center + 1 + n); coreTriangles.Add(center + 1 + k);
            }
            for (int i = 1; i < rings; i++)
                for (int k = 0; k < segments; k++)
                {
                    int n = (k + 1) % segments, a = center + 1 + (i - 1) * segments, b = a + segments;
                    coreTriangles.Add(a + k); coreTriangles.Add(a + n); coreTriangles.Add(b + k);
                    coreTriangles.Add(a + n); coreTriangles.Add(b + n); coreTriangles.Add(b + k);
                }
        }

        private void AddCoreVertex(float x, float z, float sink, float cell)
        {
            vertices.Add(new Vector3(x, Surface(x, z) - sink, z)); normals.Add(SurfaceNormal(x, z));
            uvs.Add(new Vector2(x / (cell * 2), z / cell));
        }

        // ---------------- road ----------------
        private void BuildRoad()
        {
            float d = coinSize, step = d * 1.6f / Mathf.Sqrt(density);
            var inverse = Quaternion.Inverse(transform.rotation);
            for (float legacy = fromLegacy; legacy < toLegacy; legacy += step)
            {
                float distance = DesertLoopCourse.FromLegacy(legacy);
                Vector3 center = DesertLoopCourse.At(distance), right = DesertLoopCourse.Right(distance), tangent = DesertLoopCourse.Tangent(distance);
                // Coins lie on the road's own slope (the ramps in and out of the cave are steep), lifted by their tilt.
                var up = Vector3.Cross(tangent, right).normalized;
                float half = DesertLoopCourse.Width(distance) - edgeMargin;
                for (float s = -half; s <= half; s += step)
                {
                    float across = s + R(-.5f, .5f) * step, along = R(-.5f, .5f) * step, edge = Mathf.Abs(across) / half;
                    // Keep the travel corridor mostly clear; spills collect by the treasure banks.
                    float keep = Mathf.Lerp(.007f, .32f, Mathf.Pow(edge, 3));
                    if (edge > 1 || R(0, 1) > keep) continue;
                    float size = d * R(.9f, 1.06f);
                    var ground = center + right * across + tangent * along + up * .09f;
                    int cluster = edge > .72f && R(0, 1) < .08f ? rng.Next(2, 4) : 1;
                    for (int k = 0; k < cluster; k++)
                    {
                        float tilt = R(0, k == 0 ? 8 : 18), lift = size * (Thickness * (.5f + k * .8f) + .5f * Mathf.Sin(tilt * Mathf.Deg2Rad));
                        var offset = k == 0 ? Vector3.zero : (right * R(-.6f, .6f) + tangent * R(-.6f, .6f)) * size;
                        AddCoin(transform.InverseTransformPoint(ground + offset + up * lift), inverse * Tilted(up, tilt), size, false);
                    }
                }
            }
        }

        // ---------------- coins ----------------
        private Quaternion Tilted(Vector3 normal, float degrees)
        {
            var side = Vector3.Cross(normal, Quaternion.Euler(0, R(0, 360), 0) * Vector3.forward);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            return Quaternion.AngleAxis(degrees, side.normalized) * Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, R(0, 360), 0);
        }

        private void AddCoin(Vector3 position, Quaternion rotation, float size, bool withBack)
        {
            int start = vertices.Count, count = withBack ? unitPositions.Length : backStart;
            for (int i = 0; i < count; i++)
            {
                vertices.Add(position + rotation * (unitPositions[i] * size));
                normals.Add(rotation * unitNormals[i]);
                uvs.Add(unitUvs[i]);
            }
            foreach (int index in withBack ? bothFaces : frontOnly) coinTriangles.Add(start + index);
        }

        private static void BuildUnitCoin()
        {
            if (unitPositions != null) return;
            var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            float h = Thickness * .5f;
            int top = p.Count;
            p.Add(new Vector3(0, h, 0)); n.Add(Vector3.up); uv.Add(new Vector2(.75f, .5f));
            for (int k = 0; k < Sides; k++)
            {
                float a = k * Mathf.PI * 2 / Sides, c = Mathf.Cos(a), s = Mathf.Sin(a);
                p.Add(new Vector3(c * .5f, h, s * .5f)); n.Add(Vector3.up); uv.Add(new Vector2(.75f - .245f * c, .5f + .49f * s));
            }
            for (int k = 0; k < Sides; k++) { tris.Add(top); tris.Add(top + 1 + (k + 1) % Sides); tris.Add(top + 1 + k); }
            // The rim takes the outer ring of the face, so it shows the milled edge's gold.
            int rim = p.Count;
            for (int k = 0; k <= Sides; k++)
            {
                float a = k * Mathf.PI * 2 / Sides, c = Mathf.Cos(a), s = Mathf.Sin(a); var outward = new Vector3(c, 0, s);
                p.Add(new Vector3(c * .5f, h, s * .5f)); n.Add(outward); uv.Add(new Vector2(.75f + .228f * c, .5f + .456f * s));
                p.Add(new Vector3(c * .5f, -h, s * .5f)); n.Add(outward); uv.Add(new Vector2(.75f + .243f * c, .5f + .486f * s));
            }
            for (int k = 0; k < Sides; k++)
            {
                int t0 = rim + 2 * k, b0 = t0 + 1, t1 = t0 + 2, b1 = t0 + 3;
                tris.Add(b0); tris.Add(t0); tris.Add(t1); tris.Add(b0); tris.Add(t1); tris.Add(b1);
            }
            frontOnly = tris.ToArray();
            backStart = p.Count;
            p.Add(new Vector3(0, -h, 0)); n.Add(Vector3.down); uv.Add(new Vector2(.75f, .5f));
            for (int k = 0; k < Sides; k++)
            {
                float a = k * Mathf.PI * 2 / Sides, c = Mathf.Cos(a), s = Mathf.Sin(a);
                p.Add(new Vector3(c * .5f, -h, s * .5f)); n.Add(Vector3.down); uv.Add(new Vector2(.75f + .245f * c, .5f + .49f * s));
            }
            for (int k = 0; k < Sides; k++) { tris.Add(backStart); tris.Add(backStart + 1 + k); tris.Add(backStart + 1 + (k + 1) % Sides); }
            bothFaces = tris.ToArray();
            unitPositions = p.ToArray(); unitNormals = n.ToArray(); unitUvs = uv.ToArray();
        }
    }
}
