using Noddsay.Motion;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>
    /// Illustrated, rounded motion silhouettes; presentation never classifies a player's pose.
    /// Uses local mesh geometry, so it stays independent of the real camera preview and its material.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MotionGuidePoseGraphic : MaskableGraphic
    {
        public MotionCode motion;
        public bool paired;
        public Color partnerColor = new Color(1f, .64f, .28f, 1f);
        [Min(0)] public float animationSpeed = 1;
        public override Texture mainTexture => Texture2D.whiteTexture;

        private const int CircleSegments = 20;
        private const float ArmRadius = .033f, LegRadius = .038f, HeadRadius = .085f;
        private VertexHelper mesh;
        private Vector2 origin;
        private float units;

        private struct Pose
        {
            public Vector2 head, neck, hip, shoulderL, shoulderR;
            public Vector2 elbowL, elbowR, handL, handR;
            public Vector2 hipL, hipR, kneeL, kneeR, footL, footR;
        }

        private void Update()
        {
            if (Application.isPlaying && animationSpeed > 0) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            mesh = vh;
            var r = rectTransform.rect;
            units = Mathf.Min(r.height / 1.03f, r.width / (paired ? 1.40f : .72f));
            origin = r.center - Vector2.up * units * .50f;
            float phase = Application.isPlaying ? Time.unscaledTime * animationSpeed * 2.3f : .8f;
            float cycle = Mathf.Sin(phase);
            if (paired)
            {
                DrawPerson(CreatePose(motion, cycle, 0, true), -.32f, color);
                DrawPerson(CreatePose(motion, cycle, 1, true), .32f, partnerColor);
            }
            else DrawPerson(CreatePose(motion, cycle, 0, false), 0, color);
            mesh = null;
        }

        private static Pose Neutral()
        {
            return new Pose
            {
                head = new Vector2(0, .835f), neck = new Vector2(0, .703f), hip = new Vector2(0, .445f),
                shoulderL = new Vector2(-.09f, .665f), shoulderR = new Vector2(.09f, .665f),
                elbowL = new Vector2(-.145f, .52f), elbowR = new Vector2(.145f, .52f),
                handL = new Vector2(-.17f, .395f), handR = new Vector2(.17f, .395f),
                hipL = new Vector2(-.054f, .43f), hipR = new Vector2(.054f, .43f),
                kneeL = new Vector2(-.062f, .245f), kneeR = new Vector2(.062f, .245f),
                footL = new Vector2(-.075f, .065f), footR = new Vector2(.075f, .065f)
            };
        }

        private static Pose CreatePose(MotionCode code, float cycle, int person, bool duo)
        {
            var p = Neutral();
            switch (code)
            {
                case MotionCode.EscapeX:
                    p.elbowL = new Vector2(-.13f, .51f); p.elbowR = new Vector2(.13f, .51f);
                    p.handL = new Vector2(.105f, .69f); p.handR = new Vector2(-.105f, .69f);
                    break;
                case MotionCode.CrocClap:
                    // Forearms form the crocodile's open jaws, then meet at chest height.
                    float open = Mathf.SmoothStep(0, 1, (cycle + 1) * .5f);
                    p.elbowL = new Vector2(-.11f, .56f); p.handL = new Vector2(.20f, .58f);
                    p.elbowR = new Vector2(.19f, .68f + .11f * open);
                    p.handR = new Vector2(.20f, .60f + .27f * open);
                    break;
                case MotionCode.DodgeLeft:
                case MotionCode.DodgeRight:
                    float side = code == MotionCode.DodgeLeft ? -1 : 1;
                    Lean(ref p, side * (.11f + cycle * .015f));
                    p.elbowL += new Vector2(side * .06f, -.025f);
                    p.elbowR += new Vector2(side * .06f, -.025f);
                    p.handL += new Vector2(side * .07f, .005f);
                    p.handR += new Vector2(side * .07f, .005f);
                    p.kneeL += new Vector2(-side * .035f, .01f);
                    p.kneeR += new Vector2(-side * .035f, .01f);
                    break;
                case MotionCode.Bow:
                    // Three-quarter silhouette makes lowering the torso visible even in a small HUD.
                    float depth = .012f * cycle;
                    p.head = new Vector2(.15f, .595f + depth);
                    p.neck = new Vector2(.075f, .57f + depth);
                    p.shoulderL = new Vector2(-.015f, .555f + depth); p.shoulderR = new Vector2(.13f, .535f + depth);
                    p.hip = new Vector2(-.045f, .445f);
                    p.hipL = new Vector2(-.10f, .435f); p.hipR = new Vector2(.005f, .435f);
                    p.elbowL = new Vector2(-.02f, .385f); p.elbowR = new Vector2(.13f, .365f);
                    p.handL = new Vector2(-.005f, .26f); p.handR = new Vector2(.145f, .245f);
                    p.kneeL = new Vector2(-.04f, .235f); p.kneeR = new Vector2(.095f, .23f);
                    p.footL = new Vector2(-.105f, .065f); p.footR = new Vector2(.05f, .065f);
                    break;
                case MotionCode.CircleO:
                    p.elbowL = new Vector2(-.185f, .815f); p.elbowR = new Vector2(.185f, .815f);
                    p.handL = new Vector2(-.045f, .975f); p.handR = new Vector2(.045f, .975f);
                    break;
                case MotionCode.Eagle:
                    p.elbowL = new Vector2(-.225f, .60f); p.elbowR = new Vector2(.225f, .60f);
                    p.handL = new Vector2(-.255f, .745f + cycle * .025f); p.handR = new Vector2(.255f, .745f + cycle * .025f);
                    break;
                case MotionCode.Peek:
                    p.elbowL = new Vector2(-.12f, .61f); p.elbowR = new Vector2(.12f, .61f);
                    p.handL = new Vector2(-.035f, .823f); p.handR = new Vector2(.035f, .823f);
                    break;
                case MotionCode.Hula:
                    Lean(ref p, cycle * .025f);
                    p.elbowL = new Vector2(-.09f, .555f); p.elbowR = new Vector2(.14f, .555f);
                    p.handL = new Vector2(.02f + cycle * .035f, .68f); p.handR = new Vector2(.22f + cycle * .035f, .68f);
                    p.kneeL.x += cycle * .018f; p.kneeR.x += cycle * .018f;
                    break;
                case MotionCode.Surprise:
                    p.elbowL = new Vector2(-.205f, .575f); p.handL = new Vector2(-.17f, .47f);
                    p.elbowR = new Vector2(.21f, .67f); p.handR = new Vector2(.22f, .82f);
                    Lean(ref p, person == 0 ? -.025f : .025f);
                    break;
                case MotionCode.Patmat:
                    if (person == 0)
                    {
                        p.elbowL = new Vector2(-.10f, .55f); p.handL = new Vector2(.035f, .52f);
                        p.elbowR = new Vector2(.15f, .585f); p.handR = new Vector2(.31f, .675f);
                    }
                    else
                    {
                        Lean(ref p, -.065f);
                        p.elbowL = new Vector2(-.19f, .65f); p.handL = new Vector2(-.31f, .675f);
                        p.elbowR = new Vector2(.17f, .53f); p.handR = new Vector2(.24f, .41f);
                        p.footR.x = .16f;
                    }
                    break;
                case MotionCode.Fusion:
                    float toward = person == 0 ? 1 : -1;
                    Lean(ref p, toward * .115f);
                    if (person == 0)
                    {
                        p.elbowL = new Vector2(-.105f, .845f); p.handL = new Vector2(.30f, .975f);
                        p.elbowR = new Vector2(.135f, .51f); p.handR = new Vector2(.30f, .60f);
                    }
                    else
                    {
                        p.elbowR = new Vector2(.105f, .845f); p.handR = new Vector2(-.30f, .975f);
                        p.elbowL = new Vector2(-.135f, .51f); p.handL = new Vector2(-.30f, .60f);
                    }
                    p.kneeL.x -= toward * .045f; p.kneeR.x -= toward * .045f;
                    p.footL.x -= toward * .075f; p.footR.x -= toward * .075f;
                    break;
                case MotionCode.Tada:
                    if (person == 0)
                    {
                        Lean(ref p, .08f);
                        p.elbowL = new Vector2(-.08f, .85f); p.handL = new Vector2(.045f, .94f);
                        p.elbowR = new Vector2(.17f, .565f); p.handR = new Vector2(.30f, .52f);
                        p.footR.x = .18f;
                    }
                    else
                    {
                        p.elbowL = new Vector2(-.245f, .735f); p.handL = new Vector2(-.065f, .85f);
                        p.elbowR = new Vector2(.245f, .735f); p.handR = new Vector2(.065f, .85f);
                    }
                    break;
            }
            return p;
        }

        private static void Lean(ref Pose p, float amount)
        {
            p.head.x += amount; p.neck.x += amount * .72f;
            p.shoulderL.x += amount * .64f; p.shoulderR.x += amount * .64f;
            p.elbowL.x += amount * .4f; p.elbowR.x += amount * .4f;
            p.handL.x += amount * .2f; p.handR.x += amount * .2f;
        }

        private void DrawPerson(Pose p, float x, Color body)
        {
            // Dark silhouette under the whole figure, then the coloured volumes. No rectangular card.
            var rim = new Color(.025f, .11f, .19f, body.a * .88f);
            DrawShape(p, x, rim, .012f, false);
            DrawShape(p, x, body, 0, true);
        }

        private void DrawShape(Pose p, float x, Color body, float expand, bool shaded)
        {
            var shift = new Vector2(x, 0);
            Capsule(p.hipL + shift, p.kneeL + shift, LegRadius + expand, body, shaded);
            Capsule(p.kneeL + shift, p.footL + shift, LegRadius + expand, body, shaded);
            Capsule(p.hipR + shift, p.kneeR + shift, LegRadius + expand, body, shaded);
            Capsule(p.kneeR + shift, p.footR + shift, LegRadius + expand, body, shaded);
            Capsule(p.neck + shift, p.hip + shift, .083f + expand, body, shaded);
            Capsule(p.shoulderL + shift, p.shoulderR + shift, .057f + expand, body, shaded);
            Capsule(p.neck + shift, p.head + shift, .036f + expand, body, shaded);
            Disc(p.head + shift, HeadRadius + expand, body, shaded);
            Capsule(p.shoulderL + shift, p.elbowL + shift, ArmRadius + expand, body, shaded);
            Capsule(p.elbowL + shift, p.handL + shift, ArmRadius + expand, body, shaded);
            Capsule(p.shoulderR + shift, p.elbowR + shift, ArmRadius + expand, body, shaded);
            Capsule(p.elbowR + shift, p.handR + shift, ArmRadius + expand, body, shaded);
            Disc(p.handL + shift, ArmRadius * 1.12f + expand, body, shaded);
            Disc(p.handR + shift, ArmRadius * 1.12f + expand, body, shaded);
        }

        private Vector3 ToVertex(Vector2 p) => origin + p * units;
        private static Color Lit(Color c, float amount)
        {
            float alpha = c.a;
            c = amount >= 0 ? Color.Lerp(c, Color.white, amount) : Color.Lerp(c, new Color(.025f, .10f, .18f), -amount);
            c.a = alpha;
            return c;
        }

        private void Disc(Vector2 center, float radius, Color body, bool shaded)
        {
            int start = mesh.currentVertCount;
            var highlight = center + new Vector2(-.20f, .22f) * radius;
            mesh.AddVert(ToVertex(highlight), shaded ? Lit(body, .48f) : body, Vector2.zero);
            for (int i = 0; i <= CircleSegments; i++)
            {
                float a = 2 * Mathf.PI * i / CircleSegments;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Color edge = shaded ? Lit(body, -.28f + .32f * Mathf.Clamp01((-d.x + d.y) * .5f + .5f)) : body;
                mesh.AddVert(ToVertex(center + d * radius), edge, Vector2.zero);
                if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
            }
        }

        private void Capsule(Vector2 a, Vector2 b, float radius, Color body, bool shaded)
        {
            Vector2 axis = b - a;
            if (axis.sqrMagnitude < .000001f) { Disc(a, radius, body, shaded); return; }
            axis.Normalize();
            Vector2 normal = new Vector2(-axis.y, axis.x) * radius;
            int start = mesh.currentVertCount;
            Color edge = shaded ? Lit(body, -.20f) : body;
            Color center = shaded ? Lit(body, .28f) : body;
            mesh.AddVert(ToVertex(a - normal), edge, Vector2.zero);
            mesh.AddVert(ToVertex(b - normal), edge, Vector2.zero);
            mesh.AddVert(ToVertex(a), center, Vector2.zero);
            mesh.AddVert(ToVertex(b), center, Vector2.zero);
            mesh.AddVert(ToVertex(a + normal), edge, Vector2.zero);
            mesh.AddVert(ToVertex(b + normal), edge, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start + 1, start + 3, start + 2);
            mesh.AddTriangle(start + 2, start + 3, start + 4); mesh.AddTriangle(start + 3, start + 5, start + 4);
            Disc(a, radius, body, shaded); Disc(b, radius, body, shaded);
        }
    }
}
