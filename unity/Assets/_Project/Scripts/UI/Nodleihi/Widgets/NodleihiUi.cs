using Noddsay.StartScreen;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.UI
{
    public static class NodleihiUi
    {
        public const float RaceProgressMarkerStartX = 58f;
        public const float RaceProgressMarkerEndX = 500f;
        public static TMP_FontAsset Font, Heading;
        public static readonly Color Navy = Hex("102C48"), Cream = Hex("FFF5DC"), Cyan = Hex("15C9EB"), Gold = Hex("FFBA22"), Green = Hex("13875D");
        public static Color Hex(string s) { ColorUtility.TryParseHtmlString("#" + s, out var c); return c; }
        public static RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.layer = 5; go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h); return r;
        }
        public static RoundedPanel Panel(Transform parent, string name, float x, float y, float w, float h, Color color, float radius = 16)
        {
            var p = Node(parent, name, x, y, w, h).gameObject.AddComponent<RoundedPanel>();
            p.color = color; p.bottomColor = color * new Color(.94f, .94f, .94f, 1); p.radius = radius; p.raycastTarget = false; return p;
        }
        public static RectTransform Board(Transform parent, string name, float x, float y, float w, float h, bool dark = false)
        {
            var root = Panel(parent, name, x, y, w, h, Hex("6C351B"), 22).rectTransform;
            Panel(root, "Wood", 2, 2, w - 4, h - 4, Hex("D78738"), 21);
            Panel(root, "Wood highlight", 6, 6, w - 12, h - 12, Hex("F4BE70"), 18);
            Panel(root, "Face", 12, 12, w - 24, h - 24, dark ? Navy : Cream, 12);
            for (int i = 0; i < 4; i++) Panel(root, "Wood peg " + i, i % 2 == 0 ? 5 : w - 11, i < 2 ? 5 : h - 11, 6, 6, Hex("975421"), 3);
            if (w >= 180 && h >= 50)
            {
                var trim = Node(root, "Rope and grain", 0, 0, w, h).gameObject.AddComponent<NodleihiWoodTrim>();
                trim.raycastTarget = false;
            }
            return root;
        }
        public static TextMeshProUGUI Text(Transform p, string name, string text, float x, float y, float w, float h, float size = 20, Color? color = null, bool headline = false, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var t = Node(p, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = headline ? Heading : Font; t.text = text; t.fontSize = size; t.color = color ?? Navy;
            t.alignment = align; t.raycastTarget = false; t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Ellipsis; return t;
        }
        public static Image Image(Transform p, string name, Sprite sprite, float x, float y, float w, float h)
        {
            var r = Node(p, name, x, y, w, h);
            // Image preserves aspect around the RectTransform pivot, so use its centre.
            r.pivot = new Vector2(.5f, .5f); r.anchoredPosition += new Vector2(w / 2, -h / 2);
            var i = r.gameObject.AddComponent<Image>(); i.sprite = sprite; i.preserveAspect = true; i.raycastTarget = false; return i;
        }
        public static RawImage Raw(Transform p, string name, float x, float y, float w, float h)
        {
            var i = Node(p, name, x, y, w, h).gameObject.AddComponent<RawImage>(); i.raycastTarget = false; return i;
        }
        public static Button Button(Transform p, string name, string label, float x, float y, float w, float h, bool primary = false)
        {
            var r = Board(p, name, x, y, w, h);
            var face = r.Find("Face").GetComponent<RoundedPanel>();
            face.color = primary ? Hex("FFE767") : Cream; face.bottomColor = primary ? Hex("FFAC12") : Hex("F8E6C8"); face.raycastTarget = true;
            var b = r.gameObject.AddComponent<Button>(); b.targetGraphic = face;
            var c = b.colors; c.highlightedColor = new Color(1, .95f, .8f); c.pressedColor = new Color(.8f, .9f, 1); c.disabledColor = new Color(.57f, .59f, .61f, .75f); b.colors = c;
            Text(r, "Label", label, 13, 8, w - 26, h - 16, h > 58 ? 24 : 17, null, true);
            return b;
        }
        public static TMP_InputField Input(Transform p, string name, string hint, float x, float y, float w, bool password = false)
        {
            var r = Panel(p, name, x, y, w, 48, Hex("B78A50"), 9).rectTransform;
            var face = Panel(r, "Fill", 2, 2, w - 4, 44, Color.white, 7); face.raycastTarget = true;
            var area = Node(r, "Area", 12, 3, w - 24, 42); area.gameObject.AddComponent<RectMask2D>();
            var text = Text(area, "Value", "", 0, 0, w - 24, 42, 20, null, false, TextAlignmentOptions.MidlineLeft);
            var placeholder = Text(area, "Placeholder", hint, 0, 0, w - 24, 42, 17, Color.gray, false, TextAlignmentOptions.MidlineLeft);
            var input = r.gameObject.AddComponent<TMP_InputField>(); input.textViewport = area; input.textComponent = text; input.placeholder = placeholder; input.targetGraphic = face;
            input.contentType = password ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard; input.characterLimit = 128; input.fontAsset = Font;
            return input;
        }
        public static NodleihiPoseGraphic Pose(Transform p, string name, int player, int motion, float x, float y, float w, float h)
        {
            var g = Node(p, name, x, y, w, h).gameObject.AddComponent<NodleihiPoseGraphic>();
            g.player = player; g.motion = motion; g.color = Cyan; g.raycastTarget = false; return g;
        }
        /// <summary>Shared camera content geometry for the docking preview and the race HUD.</summary>
        public static void LayoutTeamCamera(RectTransform card, int firstPlayer)
        {
            float width = card.rect.width, height = card.rect.height;
            // The whole card is a half-frame. Labels overlay it without changing the video aspect.
            PlaceCameraChild(card, "Feed", 0, 0, width, height);
            PlaceCameraChild(card, "Camera well", 0, 0, width, height);
            PlaceCameraChild(card, "Caption", 8, 8, width - 16, 25);
            for (int side = 0; side < 2; side++)
            {
                float cell = width * .5f;
                PlaceCameraChild(card, "Pose" + (firstPlayer + side), side * cell, 0, cell, height);
                PlaceCameraChild(card, "Player" + side, side * cell, height - 30, cell, 24);
            }
        }
        private static void PlaceCameraChild(RectTransform parent, string name, float x, float y, float width, float height)
        {
            var child = parent.Find(name) as RectTransform;
            if (!child) return;
            child.anchorMin = child.anchorMax = child.pivot = new Vector2(0, 1);
            child.anchoredPosition = new Vector2(x, -y);
            child.sizeDelta = new Vector2(Mathf.Max(1, width), Mathf.Max(1, height));
            child.localScale = Vector3.one;
        }
        public static RectTransform CameraCard(Transform p, string name, int firstPlayer, int count, float x, float y, float w, float h)
        {
            var r = Board(p, name, x, y, w, h, true);
            Raw(r, "Feed", 14, 34, w - 28, h - 48).color = new Color(1, 1, 1, .45f);
            for (int i = 0; i < count; i++)
            {
                float cell = (w - 28) / count;
                Pose(r, "Pose" + (firstPlayer + i), firstPlayer + i, 0, 14 + i * cell, 34, cell, h - 48);
                Text(r, "Player" + i, (firstPlayer + i + 1) + "P", 14 + i * cell, h - 39, cell, 24, 17, Cream, true);
            }
            Text(r, "Caption", count == 2 ? (firstPlayer / 2 + 1) + "팀 카메라" : (firstPlayer + 1) + "P", 18, 10, w - 36, 25, 17, Cream, true);
            return r;
        }
    }
}
