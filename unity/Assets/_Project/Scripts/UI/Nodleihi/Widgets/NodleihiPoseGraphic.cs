using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Seamless, softly shaded balloon guide, independent of camera detection.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class NodleihiPoseGraphic : MaskableGraphic
    {
        public override Texture mainTexture => Texture2D.whiteTexture;
        public int motion;
        public int player;
        public bool completed;
        public bool animate;
        public bool balloon;
        [Tooltip("Grey demonstration or pastel player colour.")]
        public bool usePlayerColor;
        private Material balloonMaterial;
        public override Material material { get => balloonMaterial ? balloonMaterial : base.material; set => base.material = value; }
        private static readonly Color DemoColor = new Color(.76f, .78f, .81f);
        private static readonly Color[] PlayerColors =
        {
            new Color(.40f, .74f, .94f), new Color(.98f, .65f, .49f),
            new Color(.44f, .84f, .68f), new Color(.76f, .64f, .94f)
        };
        public Color BalloonColor => usePlayerColor ? PlayerColors[Mathf.Clamp(player, 0, 3)] : DemoColor;
        protected override void OnEnable() { base.OnEnable(); UpdateBalloon(); }
        protected override void OnDisable()
        {
            if (balloonMaterial)
            {
                if (Application.isPlaying) Destroy(balloonMaterial); else DestroyImmediate(balloonMaterial);
                balloonMaterial = null;
            }
            base.OnDisable();
        }
        private void Update()
        {
            if (balloon) { UpdateBalloon(); if (!balloonMaterial && animate) SetVerticesDirty(); }
            else if (animate) SetVerticesDirty();
        }
        private void UpdateBalloon()
        {
            if (!balloon) return;
            if (!balloonMaterial)
            {
                var template = Resources.Load<Material>("Nodleihi/BalloonGuide");
                if (!template || !template.shader.isSupported) return;
                balloonMaterial = new Material(template) { name = "Balloon guide instance", hideFlags = HideFlags.HideAndDontSave };
                SetMaterialDirty(); SetVerticesDirty();
            }
            float time = animate && Application.isPlaying ? Time.unscaledTime : 0;
            float cycle = animate ? Mathf.Sin(time * 2.4f) : 0;
            float bend = motion == 2 ? .10f + .035f * (cycle + 1) : 0;
            var head = new Vector3(bend, .82f - bend, 0);
            var neck = new Vector3(bend * .6f, .66f - bend * .6f, 0);
            var hip = new Vector3(0, .41f, 0);
            var shoulderL = new Vector3(-.12f + bend * .6f, .615f - bend * .6f, 0);
            var shoulderR = new Vector3(.12f + bend * .6f, .615f - bend * .6f, 0);
            Vector3 elbowL, elbowR, handL, handR;
            switch (motion)
            {
                case 1:
                    elbowL = new Vector3(-.19f,.46f,.045f); elbowR = new Vector3(.19f,.46f,.045f);
                    handL = new Vector3(.12f,.64f + cycle * .008f,.15f);
                    handR = new Vector3(-.12f,.64f - cycle * .008f,.245f);
                    break;
                case 2:
                    elbowL = new Vector3(-.12f + bend,.43f,.10f); elbowR = new Vector3(.19f + bend,.43f,.08f);
                    handL = new Vector3(-.06f + bend,.32f,.14f); handR = new Vector3(.19f + bend,.32f,.14f);
                    break;
                case 3:
                    float open = (cycle + 1) * .07f;
                    elbowL = new Vector3(.04f,.60f + open,.15f); elbowR = new Vector3(.19f,.51f - open * .3f,.13f);
                    handL = new Vector3(.34f,.60f + open,.16f); handR = new Vector3(.34f,.51f - open * .3f,.16f);
                    break;
                case 5:
                    // O: elbows out at head height, hands meeting over the head (the sphinx quiz's true answer).
                    elbowL = new Vector3(-.27f,.83f + cycle * .006f,-.02f); elbowR = new Vector3(.27f,.83f + cycle * .006f,-.02f);
                    handL = new Vector3(-.035f,.99f,-.03f); handR = new Vector3(.035f,.99f,-.03f);
                    break;
                default:
                    float side = player % 2 == 0 ? -1 : 1;
                    elbowL = new Vector3(-.18f,.48f,.07f); elbowR = new Vector3(.18f,.48f,.07f);
                    handL = new Vector3(side * .21f + cycle * .035f,.41f + cycle * .035f,.20f);
                    handR = handL + new Vector3(.055f, .025f, .015f);
                    break;
            }
            balloonMaterial.SetVector("_Head", head); balloonMaterial.SetVector("_Neck", neck); balloonMaterial.SetVector("_Hip", hip);
            balloonMaterial.SetVector("_ShoulderL", shoulderL); balloonMaterial.SetVector("_ShoulderR", shoulderR);
            balloonMaterial.SetVector("_ElbowL", elbowL); balloonMaterial.SetVector("_ElbowR", elbowR);
            balloonMaterial.SetVector("_HandL", handL); balloonMaterial.SetVector("_HandR", handR);
            balloonMaterial.SetColor("_BodyColor", BalloonColor); balloonMaterial.SetFloat("_Complete", completed ? 1 : 0);
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            if (balloon && balloonMaterial)
            {
                float width = Mathf.Min(r.width, r.height * .95f);
                float height = width / .95f;
                r = new Rect(r.center.x - width / 2, r.center.y - height / 2, width, height);
                // Hands raised over the head (O) reach past the figure's unit height: only the top edge grows, so the
                // figure keeps the same size and place as the other poses.
                float top = motion == 5 ? 1.08f : 1f, yTop = r.yMin + height * top;
                var tint = new Color(1, 1, 1, color.a);
                vh.AddVert(new Vector3(r.xMin, r.yMin), tint, new Vector2(0, 0));
                vh.AddVert(new Vector3(r.xMin, yTop), tint, new Vector2(0, top));
                vh.AddVert(new Vector3(r.xMax, yTop), tint, new Vector2(1, top));
                vh.AddVert(new Vector3(r.xMax, r.yMin), tint, new Vector2(1, 0));
                vh.AddTriangle(0, 1, 2); vh.AddTriangle(2, 3, 0);
                return;
            }
            if (balloon)
            {
                // Wide player cards must not stretch the head or body sideways.
                float width = Mathf.Min(r.width, r.height * .9f);
                r = new Rect(r.center.x - width / 2, r.yMin, width, r.height);
            }
            Vector2 P(float x, float y) => new Vector2(r.xMin + x * r.width, r.yMin + y * r.height);
            float time = animate && Application.isPlaying ? Time.unscaledTime : 0;
            float bend = motion == 2 ? .10f + (animate ? .04f * Mathf.Sin(time * 3) : .04f) : 0;
            var grey = BalloonColor;
            Vector2 a = P(.36f + bend * .4f, .57f - bend), b = P(.64f + bend * .4f, .57f - bend), ea, eb, ha, hb;
            if (motion == 1)
            {
                float cross = animate ? Mathf.Sin(time * 3) * .015f : 0;
                ea = P(.31f, .36f); eb = P(.69f, .36f); ha = P(.66f, .61f + cross); hb = P(.34f, .61f - cross);
            }
            else if (motion == 2) { ea = P(.42f, .33f); eb = P(.76f, .35f); ha = P(.55f, .20f); hb = P(.78f, .20f); }
            else if (motion == 3)
            {
                float open = animate ? .06f + .07f * (Mathf.Sin(time * 3) + 1) : .13f;
                ea = P(.57f, .53f + open); eb = P(.59f, .45f - open * .3f);
                ha = P(.86f, .53f + open); hb = P(.86f, .45f - open * .3f);
            }
            else if (motion == 5) { ea = P(.2f, .7f); eb = P(.8f, .7f); ha = P(.46f, .95f); hb = P(.54f, .95f); }
            else if (motion == 4)
            {
                float angle = time * 3;
                ea = P(.22f, .48f); eb = P(.78f, .48f);
                ha = P(.22f + Mathf.Cos(angle) * .12f, .48f + Mathf.Sin(angle) * .18f);
                hb = P(.78f - Mathf.Cos(angle) * .12f, .48f + Mathf.Sin(angle) * .18f);
            }
            else
            {
                float side = player % 2 == 0 ? .22f : .78f;
                float row = animate ? Mathf.Sin(time * 4) * .06f : 0;
                ea = P(.24f, .37f); eb = P(.76f, .37f);
                ha = P(side + row, .27f); hb = P(side + .035f + row, .29f);
            }
            if (!balloon)
            {
                Color ink = completed ? new Color(.18f, .95f, .75f) : color;
                Vector2 head = P(.5f + bend, .77f - bend);
                for (int s = 0; s < 32; s++)
                {
                    float angle = s * Mathf.PI * 2 / 32, next = (s + 1) * Mathf.PI * 2 / 32;
                    Wire(vh, head + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r.width * .095f, head + new Vector2(Mathf.Cos(next), Mathf.Sin(next)) * r.width * .095f, 3, ink);
                }
                Wire(vh, P(.5f, .58f), P(.5f, .12f), 3, ink);
                Wire(vh, a, b, 3, ink); Wire(vh, a, ea, 4, ink); Wire(vh, ea, ha, 4, ink);
                Wire(vh, b, eb, 4, ink); Wire(vh, eb, hb, 4, ink);
                return;
            }
            // A diffuse base shadow anchors the rounded upper body without line outlines.
            Oval(vh, P(.5f, .09f), new Vector2(r.width * .19f, r.height * .025f), new Color(0, 0, 0, .16f));
            if (completed) Oval(vh, P(.5f, .095f), new Vector2(r.width * .18f, r.height * .015f), new Color(.12f, .9f, .6f, .65f));
            Pill(vh, P(.5f + bend * .4f, .56f - bend), P(.5f + bend, .67f - bend), r.width * .045f, grey);
            Oval(vh, P(.5f + bend * .3f, .35f - bend * .2f), new Vector2(r.width * .145f, r.height * .245f), grey);
            Oval(vh, P(.5f + bend, .77f - bend), new Vector2(r.width * .122f, r.height * .123f), grey);
            float arm = Mathf.Min(r.width * .047f, r.height * .055f);
            Pill(vh, a, ea, arm, grey * new Color(.94f, .94f, .94f, 1));
            Pill(vh, b, eb, arm, grey);
            Pill(vh, ea, ha, arm * .92f, grey * new Color(.94f, .94f, .94f, 1));
            Pill(vh, eb, hb, arm * .92f, grey);
            Oval(vh, ha, Vector2.one * arm * 1.1f, grey);
            Oval(vh, hb, Vector2.one * arm * 1.1f, grey);
        }
        private static readonly Vector3 LightDirection = new Vector3(-.43f, .6f, .72f).normalized;
        private static readonly Vector2 Uv = new Vector2(.5f, .5f);
        private static void Wire(VertexHelper vh, Vector2 a, Vector2 b, float width, Color ink)
        {
            Vector2 d = (b - a).normalized, n = new Vector2(-d.y, d.x) * width / 2;
            int i = vh.currentVertCount;
            vh.AddVert(a - n, ink, Uv); vh.AddVert(a + n, ink, Uv); vh.AddVert(b + n, ink, Uv); vh.AddVert(b - n, ink, Uv);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }
        private static Color Shade(Color grey, float x, float y)
        {
            var normal = new Vector3(x, y, Mathf.Sqrt(Mathf.Max(0, 1 - x * x - y * y)));
            float diffuse = .37f + .65f * Mathf.Max(0, Vector3.Dot(normal, LightDirection));
            float sheen = Mathf.Pow(Mathf.Max(0, Vector3.Dot(normal, new Vector3(-.25f, .35f, .90f).normalized)), 26) * .25f;
            return new Color(Mathf.Clamp01(grey.r * diffuse + sheen), Mathf.Clamp01(grey.g * diffuse + sheen), Mathf.Clamp01(grey.b * diffuse + sheen), grey.a);
        }
        private static void Pill(VertexHelper vh, Vector2 a, Vector2 b, float radius, Color grey)
        {
            Vector2 d = (b - a).normalized, n = new Vector2(-d.y, d.x);
            const int slices = 12;
            for (int j = 0; j < slices; j++)
            {
                float u = -1 + 2f * j / slices, v = -1 + 2f * (j + 1) / slices;
                Color cu = Shade(grey, n.x * u, n.y * u), cv = Shade(grey, n.x * v, n.y * v);
                int i = vh.currentVertCount;
                vh.AddVert(a + n * (u * radius), cu, Uv); vh.AddVert(a + n * (v * radius), cv, Uv);
                vh.AddVert(b + n * (v * radius), cv, Uv); vh.AddVert(b + n * (u * radius), cu, Uv);
                vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
            }
            Oval(vh, a, Vector2.one * radius, grey); Oval(vh, b, Vector2.one * radius, grey);
        }
        private static void Oval(VertexHelper vh, Vector2 centre, Vector2 radii, Color grey)
        {
            const int segments = 32, rings = 6;
            int start = vh.currentVertCount;
            for (int ring = 0; ring <= rings; ring++)
            {
                float r = (float)ring / rings;
                for (int s = 0; s <= segments; s++)
                {
                    float angle = s * Mathf.PI * 2 / segments;
                    float x = Mathf.Cos(angle) * r, y = Mathf.Sin(angle) * r;
                    vh.AddVert(centre + new Vector2(x * radii.x, y * radii.y), Shade(grey, x, y), Uv);
                }
            }
            for (int ring = 0; ring < rings; ring++) for (int s = 0; s < segments; s++)
            {
                int i = start + ring * (segments + 1) + s, next = i + segments + 1;
                vh.AddTriangle(i, next + 1, next); vh.AddTriangle(i, i + 1, next + 1);
            }
        }
    }
}
