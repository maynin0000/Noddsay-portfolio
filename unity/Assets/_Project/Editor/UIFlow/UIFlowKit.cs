using System.IO;
using Noddsay.StartScreen;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Editor
{
    /// <summary>
    /// 3차 화면 프리팹을 코드로 그리는 도구 모음.
    /// 좌표는 와이어프레임과 같은 1280×720 기준이고, At(...)은 부모의 왼쪽 위에서부터 x·y(아래로 +)를 써요.
    /// </summary>
    internal static class UIFlowKit
    {
        public const string Root = "Assets/_Project";
        public const string GeneratedArt = Root + "/Art/Textures/UIFlow";

        public enum Style { Primary, Dark, Light, Ghost, Danger }

        // 팔레트 — 시작 화면(남색·크림)과 맞췄어요.
        public static readonly Color Navy = Hex("13314D");
        public static readonly Color NavyDeep = Hex("0B2236");
        public static readonly Color Cream = Hex("FFF6E6");
        public static readonly Color CreamDeep = Hex("FFE6BF");
        public static readonly Color Orange = Hex("F28C28");
        public static readonly Color OrangeDeep = Hex("DD6E14");
        public static readonly Color Red = Hex("C62828");
        public static readonly Color Green = Hex("2E9E5B");
        public static readonly Color Gray = Hex("6B7280");
        public static readonly Color Line = Hex("D4D4D8");
        public static readonly Color Team1 = Hex("2973D1");
        public static readonly Color Team2 = Hex("E2572B");
        public static readonly Color White = Color.white;
        public static readonly Color Clear = new Color(1f, 1f, 1f, 0f);

        public static TMP_FontAsset Headline, Body, BodyBold;
        public static Sprite White1, CircleSprite, RingSprite, CheckSprite;

        public static Color Hex(string hex)
        {
            Color c;
            ColorUtility.TryParseHtmlString("#" + hex, out c);
            return c;
        }

        public static Color Alpha(Color c, float a) { c.a = a; return c; }

        // ───────────────────────── 에셋 준비 ─────────────────────────

        public static void LoadAssets()
        {
            const string fonts = Root + "/StartScreen/UI/Fonts/";
            Headline = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fonts + "Jalnan2TTF SDF.asset");
            Body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fonts + "MalgunGothic SDF.asset");
            BodyBold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fonts + "MalgunGothicBold SDF.asset");
            if (!Body) Body = TMP_Settings.defaultFontAsset;
            if (!BodyBold) BodyBold = Body;
            if (!Headline) Headline = BodyBold;

            Directory.CreateDirectory(GeneratedArt);
            White1 = MakeSprite("White.png", 8, 0f, 0f);
            CircleSprite = MakeSprite("Circle.png", 256, 0f, 0f);
            RingSprite = MakeSprite("Ring.png", 256, .80f, 0f);
            CheckSprite = MakeSprite("Check.png", 128, 0f, 1f);
        }

        /// <summary>단색 사각형(ring=0, check=0, size 8) · 원 · 링 · 체크 표시 스프라이트를 한 번만 만들어 저장해요.</summary>
        private static Sprite MakeSprite(string file, int size, float ringInner, float check)
        {
            string path = GeneratedArt + "/" + file;
            if (!File.Exists(path))
            {
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                float half = size * .5f;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float a = 1f;
                        if (size > 8)
                        {
                            float dx = (x + .5f - half) / half, dy = (y + .5f - half) / half;
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            float px = 1f / half;
                            if (check > 0f)
                            {
                                // 체크 표시: 두 선분까지의 거리
                                float u = (x + .5f) / size, v = (y + .5f) / size;
                                float d1 = SegmentDistance(u, v, .18f, .52f, .42f, .28f);
                                float d2 = SegmentDistance(u, v, .42f, .28f, .84f, .74f);
                                a = Mathf.Clamp01((.075f - Mathf.Min(d1, d2)) * size * .5f);
                            }
                            else
                            {
                                a = Mathf.Clamp01((1f - d) / px);
                                if (ringInner > 0f) a *= Mathf.Clamp01((d - ringInner) / px);
                            }
                        }
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            EnsureSprite(path);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static float SegmentDistance(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay;
            float t = Mathf.Clamp01(((px - ax) * vx + (py - ay) * vy) / (vx * vx + vy * vy));
            float dx = px - (ax + vx * t), dy = py - (ay + vy * t);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        public static void EnsureSprite(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) return;
            if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }

        public static Sprite LoadSprite(string path)
        {
            if (!File.Exists(path)) return null;
            EnsureSprite(path);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // ───────────────────────── 배치 ─────────────────────────

        public static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>부모 왼쪽 위 기준 (x, y는 아래로 +).</summary>
        public static RectTransform At(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>부모 가운데 기준 (x 오른쪽 +, y 위쪽 +). 회전·움직임이 있는 요소에 써요.</summary>
        public static RectTransform Mid(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.pivot = new Vector2(.5f, .5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        public static RectTransform Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(.5f, .5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        // ───────────────────────── 요소 ─────────────────────────

        public static RoundedPanel Panel(Transform parent, string name, float x, float y, float w, float h, Color color, float radius = 16f)
        {
            return Panel(parent, name, x, y, w, h, color, color, radius);
        }

        /// <summary>둥근 사각형. top → bottom 세로 그라데이션.</summary>
        public static RoundedPanel Panel(Transform parent, string name, float x, float y, float w, float h, Color top, Color bottom, float radius)
        {
            var rt = At(Node(parent, name), x, y, w, h);
            var panel = rt.gameObject.AddComponent<RoundedPanel>();
            panel.color = top;
            panel.bottomColor = bottom;
            panel.radius = radius;
            panel.raycastTarget = false;
            return panel;
        }

        /// <summary>화면 전체를 덮는 그라데이션 배경.</summary>
        public static RoundedPanel Background(Transform parent, Color top, Color bottom)
        {
            var panel = Panel(parent, "Background", 0, 0, 0, 0, top, bottom, 0f);
            Stretch(panel.rectTransform);
            return panel;
        }

        public static Image Img(Transform parent, string name, float x, float y, float w, float h, Sprite sprite, Color color, bool preserveAspect = false)
        {
            var rt = At(Node(parent, name), x, y, w, h);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.preserveAspect = preserveAspect;
            image.raycastTarget = false;
            return image;
        }

        public static Image Box(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            return Img(parent, name, x, y, w, h, White1, color);
        }

        public static Image Circle(Transform parent, string name, float x, float y, float d, Color color)
        {
            return Img(parent, name, x, y, d, d, CircleSprite, color);
        }

        public static TextMeshProUGUI Label(Transform parent, string name, string text, float x, float y, float w, float h, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center, TMP_FontAsset font = null)
        {
            var rt = At(Node(parent, name), x, y, w, h);
            var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font ? font : Body;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.raycastTarget = false;
            return label;
        }

        public static TextMeshProUGUI Fill(TextMeshProUGUI label)
        {
            Stretch(label.rectTransform);
            return label;
        }

        public static Button Btn(Transform parent, string name, string text, float x, float y, float w, float h, Style style, float size = 20f, float radius = 12f)
        {
            Color fill, ink, bottom;
            switch (style)
            {
                case Style.Primary: fill = Orange; bottom = OrangeDeep; ink = White; break;
                case Style.Dark: fill = Hex("1D4468"); bottom = Navy; ink = White; break;
                case Style.Danger: fill = Hex("E04848"); bottom = Red; ink = White; break;
                case Style.Ghost: fill = bottom = Clear; ink = Navy; break;
                default: fill = White; bottom = Hex("F4F4F5"); ink = Navy; break;
            }

            RoundedPanel target;
            Transform host;
            if (style == Style.Light)
            {
                var border = Panel(parent, name, x, y, w, h, Navy, radius);
                target = Panel(border.transform, "Fill", 0, 0, 0, 0, fill, bottom, Mathf.Max(0f, radius - 2f));
                Stretch(target.rectTransform, 2, 2, 2, 2);
                host = border.transform;
            }
            else
            {
                target = Panel(parent, name, x, y, w, h, fill, bottom, radius);
                host = target.transform;
            }
            target.raycastTarget = true;
            var button = host.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            var colors = ColorBlock.defaultColorBlock;
            colors.highlightedColor = new Color(.94f, .94f, .94f, 1f);
            colors.pressedColor = new Color(.8f, .8f, .8f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(.7f, .7f, .72f, .55f);
            button.colors = colors;
            if (!string.IsNullOrEmpty(text))
            {
                var label = Fill(Label(host, "Label", text, 0, 0, w, h, size, ink, TextAlignmentOptions.Center, style == Style.Ghost ? BodyBold : Headline));
                label.rectTransform.offsetMin = new Vector2(6, 0);
                label.rectTransform.offsetMax = new Vector2(-6, 0);
            }
            return button;
        }

        /// <summary>둥근 아이콘 버튼 (흰 아이콘 + 남색 바탕).</summary>
        public static Button IconBtn(Transform parent, string name, float x, float y, float d, Sprite icon, string fallback)
        {
            var button = Btn(parent, name, icon ? "" : fallback, x, y, d, d, Style.Dark, 16f, d * .5f);
            if (icon) Img(button.transform, "Icon", d * .2f, d * .2f, d * .6f, d * .6f, icon, White, true);
            return button;
        }

        public static TMP_InputField Field(Transform parent, string name, string placeholder, float x, float y, float w, float h, bool password = false)
        {
            var border = Panel(parent, name, x, y, w, h, Hex("3F3F46"), 10f);
            var fill = Panel(border.transform, "Fill", 0, 0, 0, 0, White, 8f);
            Stretch(fill.rectTransform, 2, 2, 2, 2);
            fill.raycastTarget = true;

            var area = Stretch(Node(border.transform, "Text Area"), 16, 4, 16, 4);
            area.gameObject.AddComponent<RectMask2D>();
            var hint = Fill(Label(area, "Placeholder", placeholder, 0, 0, w, h, 18, Hex("A1A1AA"), TextAlignmentOptions.MidlineLeft));
            var value = Fill(Label(area, "Text", "", 0, 0, w, h, 18, Hex("18181B"), TextAlignmentOptions.MidlineLeft));

            var input = border.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = fill;
            input.textViewport = area;
            input.textComponent = value;
            input.placeholder = hint;
            input.fontAsset = Body;
            input.pointSize = 18;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.contentType = password ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
            if (password) input.asteriskChar = '•';
            return input;
        }

        public static Toggle Check(Transform parent, string name, string label, float x, float y, float w, float h, float size = 16f)
        {
            var rt = At(Node(parent, name), x, y, w, h);
            var box = Panel(rt, "Box", 0, (h - 24) * .5f, 24, 24, Hex("3F3F46"), 6f);
            var inner = Panel(box.transform, "Fill", 0, 0, 0, 0, White, 4f);
            Stretch(inner.rectTransform, 2, 2, 2, 2);
            inner.raycastTarget = true;
            var mark = Img(box.transform, "Checkmark", 2, 2, 20, 20, CheckSprite, Orange);
            Label(rt, "Label", label, 34, 0, w - 34, h, size, Hex("27272A"), TextAlignmentOptions.MidlineLeft);
            var toggle = rt.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = inner;
            toggle.graphic = mark;
            toggle.isOn = false;
            return toggle;
        }

        public static GameObject NewScreen<T>(Transform canvas, string name, out T screen) where T : FlowScreen
        {
            var rt = Stretch(Node(canvas, name));
            rt.gameObject.AddComponent<CanvasGroup>();
            screen = rt.gameObject.AddComponent<T>();
            return rt.gameObject;
        }
    }
}
