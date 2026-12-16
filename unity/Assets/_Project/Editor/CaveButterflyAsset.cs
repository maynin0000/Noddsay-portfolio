using System;
using System.Collections.Generic;
using Noddsay.EnvironmentSandbox;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Editor
{
    /// <summary>Authored Morpho silhouette and coloured wing geometry, shared by all cave butterflies.</summary>
    public static class CaveButterflyAsset
    {
        private const string Folder = "Assets/_Project/Art/Maps/JungleRiver/Butterflies";
        private const string ShaderName = "Noddsay/Cave Butterfly Iridescence";
        private static Mesh wing, body;
        private static Material wingMaterial, bodyMaterial;

        /// <param name="scale">Full wingspan in metres, normally 0.3–0.65.</param>
        public static GameObject Create(Transform parent, Vector3 anchor, Quaternion orientation, float scale, int seed)
        {
            EnsureAssets();
            var root = new GameObject("Blue Morpho | scalloped wings and veins");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(anchor, orientation);
            root.transform.localScale = Vector3.one * scale;
            Transform left = Part("Left forewing and hindwing", wing, wingMaterial, root.transform);
            Transform right = Part("Right forewing and hindwing", wing, wingMaterial, root.transform);
            left.localScale = new Vector3(-1, 1, 1);
            Part("Thorax, abdomen and clubbed antennae", body, bodyMaterial, root.transform);
            var random = new System.Random(seed);
            var flutter = root.AddComponent<CaveButterflyFlutter>();
            flutter.Configure(anchor, .35f + (float)random.NextDouble() * .6f,
                .45f + (float)random.NextDouble() * .35f, (float)random.NextDouble() * Mathf.PI * 2, left, right);
            return root;
        }

        private static Transform Part(string name, Mesh mesh, Material material, Transform parent)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return part.transform;
        }

        private static void EnsureAssets()
        {
            if (wing != null && body != null && wingMaterial != null && bodyMaterial != null) return;
            EnsureFolder(Folder);
            // Update the existing assets in place on the first use after a code reload. A revised
            // silhouette or palette must reach existing scene references without changing GUIDs.
            wing = PersistMesh(BuildWing(), "Morpho_Wings");
            body = PersistMesh(BuildBody(), "Morpho_Body");
            wingMaterial = Material("Morpho_Indigo_Iridescence", .2f, .18f);
            bodyMaterial = Material("Morpho_Charcoal_Body", .05f, .03f);
            AssetDatabase.SaveAssetIfDirty(wing);
            AssetDatabase.SaveAssetIfDirty(body);
        }

        private static Mesh PersistMesh(Mesh draft, string name)
        {
            string path = Folder + "/" + name + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(draft, path); return draft; }
            existing.Clear(false);
            existing.vertices = draft.vertices;
            existing.normals = draft.normals;
            existing.colors = draft.colors;
            existing.triangles = draft.triangles;
            existing.RecalculateBounds();
            existing.UploadMeshData(false);
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(draft);
            return existing;
        }

        private static Material Material(string name, float glow, float iridescence)
        {
            string path = Folder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) throw new InvalidOperationException("Import the CaveButterflyIridescence shader before rebuilding the cave.");
            if (material == null) { material = new Material(shader) { name = name }; AssetDatabase.CreateAsset(material, path); }
            material.shader = shader;
            material.SetFloat("_Glow", glow);
            material.SetFloat("_Iridescence", iridescence);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int split = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, split));
            AssetDatabase.CreateFolder(path.Substring(0, split), path.Substring(split + 1));
        }

        private static Mesh BuildWing()
        {
            var draft = new Draft();
            // Forward is +Z. The swept forewing and round, scalloped hindwing meet at the thorax.
            Vector2[] fore = {
                new Vector2(.018f,.07f), new Vector2(.12f,.225f), new Vector2(.285f,.34f),
                new Vector2(.445f,.345f), new Vector2(.495f,.275f), new Vector2(.48f,.18f),
                new Vector2(.442f,.085f), new Vector2(.37f,.02f), new Vector2(.255f,-.035f),
                new Vector2(.13f,-.055f), new Vector2(.026f,.005f)
            };
            Vector2[] hind = {
                new Vector2(.022f,.015f), new Vector2(.21f,.025f), new Vector2(.35f,-.03f),
                new Vector2(.405f,-.12f), new Vector2(.38f,-.205f), new Vector2(.32f,-.28f),
                new Vector2(.24f,-.325f), new Vector2(.145f,-.31f), new Vector2(.075f,-.245f),
                new Vector2(.027f,-.12f)
            };
            Lobe(draft, hind, new Vector2(.065f,-.055f), false);
            Lobe(draft, fore, new Vector2(.055f,.05f), true);
            return draft.Build("Morpho layered scalloped wings");
        }

        private static void Lobe(Draft draft, Vector2[] controls, Vector2 origin, bool fore)
        {
            const int subdivisions = 5;
            int samples = controls.Length * subdivisions;
            float[] rings = { 0f, .13f, .36f, .64f, .81f, .87f, .92f, 1f };
            var outline = new Vector2[samples];
            for (int i = 0; i < samples; i++)
            {
                Vector2 p = Smooth(controls, i / (float)subdivisions);
                // Gentle scallops on the outer margin, with a quiet leading edge.
                float strength = p.y < .1f ? .006f : .002f;
                p -= (p - origin).normalized * (Mathf.Sin(i * Mathf.PI * .8f) * .5f + .5f) * strength;
                outline[i] = p;
            }
            int start = draft.Vertices.Count;
            for (int r = 0; r < rings.Length; r++)
                for (int i = 0; i < samples; i++)
                {
                    Vector2 p = Vector2.Lerp(origin, outline[i], rings[r]);
                    Color colour = WingColour(rings[r], i / (float)samples, fore);
                    draft.Vertex(Surface(p, fore), colour);
                }
            for (int r = 0; r < rings.Length - 1; r++)
                for (int i = 0; i < samples; i++)
                {
                    int next = (i + 1) % samples;
                    draft.Quad(start + r * samples + i, start + r * samples + next,
                        start + (r + 1) * samples + next, start + (r + 1) * samples + i);
                }
            Color vein = new Color(.008f,.025f,.08f);
            // Radial wing veins and small secondary branches are actual thin mesh strips.
            for (int i = 1; i < controls.Length - 1; i++)
            {
                Vector2 tip = outline[i * subdivisions];
                Vector2 bend = Vector2.Lerp(origin, tip, .56f) + new Vector2(.007f, fore ? .012f : -.007f);
                Stroke(draft, origin, bend, .0032f, vein, fore);
                Stroke(draft, bend, tip, .0026f, vein, fore);
                Vector2 branch = Vector2.Lerp(origin, outline[(i * subdivisions + 3) % samples], .83f);
                Stroke(draft, bend, branch, .0018f, vein, fore);
                if (i > 1 && tip.x > .17f)
                {
                    Vector2 spot = Vector2.Lerp(origin, tip, .935f);
                    Spot(draft, spot, fore ? .0075f : .006f, .0045f, new Color(.55f,.72f,.84f), fore);
                }
            }
        }

        private static Color WingColour(float radius, float angle, bool fore)
        {
            Color cobalt = new Color(.035f,.19f,.62f), turquoise = new Color(.055f,.53f,.84f);
            Color colour = Color.Lerp(cobalt, turquoise, .5f + .5f * Mathf.Sin(angle * Mathf.PI * 2f + (fore ? .3f : 1.1f)));
            if (radius < .2f) colour = Color.Lerp(new Color(.008f,.045f,.12f), colour, radius / .2f);
            if (radius > .81f) colour = Color.Lerp(colour, new Color(.006f,.015f,.035f), Mathf.InverseLerp(.81f,.92f,radius));
            return colour;
        }

        private static Vector3 Surface(Vector2 p, bool fore)
        {
            // A slight camber avoids the perfectly flat paper-plane silhouette.
            return new Vector3(p.x, .018f * Mathf.Sin(p.x * Mathf.PI / .5f) + (fore ? .002f : 0), p.y);
        }

        private static Vector2 Smooth(Vector2[] points, float value)
        {
            int i = Mathf.FloorToInt(value), count = points.Length; float t = value - i;
            Vector2 a = points[(i + count - 1) % count], b = points[i % count], c = points[(i + 1) % count], d = points[(i + 2) % count];
            return .5f * (2*b + (-a+c)*t + (2*a-5*b+4*c-d)*t*t + (-a+3*b-3*c+d)*t*t*t);
        }

        private static void Stroke(Draft draft, Vector2 a, Vector2 b, float width, Color colour, bool fore)
        {
            Vector2 direction = (b-a).normalized, normal = new Vector2(-direction.y,direction.x) * width;
            // A single long straight strip cuts through the cambered wing and leaves broken
            // vein fragments. Follow that curved surface with short connected strips instead.
            int segments = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(a,b)/.018f));
            int first = draft.Vertices.Count;
            for (int i=0;i<=segments;i++)
            {
                Vector2 p=Vector2.Lerp(a,b,i/(float)segments);
                draft.Vertex(Surface(p-normal,fore)+Vector3.up*.0018f,colour);
                draft.Vertex(Surface(p+normal,fore)+Vector3.up*.0018f,colour);
            }
            for (int i=0;i<segments;i++)
                draft.Quad(first+i*2,first+i*2+1,first+i*2+3,first+i*2+2);
        }

        private static void Spot(Draft draft, Vector2 point, float width, float height, Color colour, bool fore)
        {
            int first = draft.Vertices.Count;
            draft.Vertex(Surface(point,fore)+Vector3.up*.001f,colour);
            for (int i=0;i<8;i++)
            {
                float a = i*Mathf.PI/4;
                draft.Vertex(Surface(point+new Vector2(Mathf.Cos(a)*width,Mathf.Sin(a)*height),fore)+Vector3.up*.001f,colour);
            }
            for (int i=0;i<8;i++) draft.Triangle(first,first+1+i,first+1+(i+1)%8);
        }

        private static Mesh BuildBody()
        {
            var draft = new Draft();
            Color dark = new Color(.015f,.025f,.045f), blue = new Color(.035f,.085f,.13f);
            Ellipsoid(draft,new Vector3(0,.013f,-.09f),new Vector3(.021f,.023f,.115f),dark);
            Ellipsoid(draft,new Vector3(0,.017f,.035f),new Vector3(.033f,.029f,.065f),blue);
            Ellipsoid(draft,new Vector3(0,.02f,.107f),new Vector3(.026f,.024f,.025f),dark);
            for (int side=-1;side<=1;side+=2)
            {
                var points = new Vector3[10];
                for(int i=0;i<points.Length;i++)
                {
                    float t=i/(float)(points.Length-1);
                    points[i]=new Vector3(side*(.012f+.062f*t), .026f+.045f*Mathf.Sin(t*Mathf.PI*.6f), .12f+.12f*t-.025f*t*t);
                }
                Tube(draft,points,.0025f,dark);
                Ellipsoid(draft,points[points.Length-1],new Vector3(.005f,.005f,.012f),blue);
            }
            return draft.Build("Morpho tapered body and antennae");
        }

        private static void Ellipsoid(Draft draft, Vector3 center, Vector3 radius, Color colour)
        {
            const int rows=8, segments=10;
            int first=draft.Vertices.Count;
            for(int row=0;row<=rows;row++) for(int i=0;i<=segments;i++)
            {
                float lat=row*Mathf.PI/rows,lon=i*Mathf.PI*2/segments;
                Vector3 n=new Vector3(Mathf.Sin(lat)*Mathf.Cos(lon),Mathf.Sin(lat)*Mathf.Sin(lon),Mathf.Cos(lat));
                draft.Vertex(center+Vector3.Scale(n,radius),colour*(.8f+.2f*Mathf.Max(0,n.y)));
            }
            for(int row=0;row<rows;row++) for(int i=0;i<segments;i++)
            {
                int a=first+row*(segments+1)+i;
                draft.Quad(a,a+1,a+segments+2,a+segments+1);
            }
        }

        private static void Tube(Draft draft, Vector3[] points, float radius, Color colour)
        {
            int first=draft.Vertices.Count;
            for(int row=0;row<points.Length;row++) for(int i=0;i<5;i++)
            {
                float a=i*Mathf.PI*2/5;
                draft.Vertex(points[row]+new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,0),colour);
            }
            for(int row=0;row<points.Length-1;row++) for(int i=0;i<5;i++)
                draft.Quad(first+row*5+i,first+row*5+(i+1)%5,first+(row+1)*5+(i+1)%5,first+(row+1)*5+i);
        }

        private sealed class Draft
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            private readonly List<Color> colours = new List<Color>();
            private readonly List<int> indices = new List<int>();
            // The authored palette is sRGB. Vertex colours do not receive the automatic sRGB
            // decode that a colour texture does, so convert once to retain deep blue gradients.
            public void Vertex(Vector3 p,Color colour) { Vertices.Add(p); colours.Add(colour.linear); }
            public void Triangle(int a,int b,int c) { indices.Add(a); indices.Add(b); indices.Add(c); }
            public void Quad(int a,int b,int c,int d) { Triangle(a,b,c); Triangle(a,c,d); }
            public Mesh Build(string name)
            {
                var mesh=new Mesh {name=name};
                mesh.SetVertices(Vertices); mesh.SetColors(colours); mesh.SetTriangles(indices,0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
