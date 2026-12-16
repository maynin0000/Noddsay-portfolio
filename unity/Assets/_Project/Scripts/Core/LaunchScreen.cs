using UnityEngine;

namespace Noddsay.Core
{
    /// <summary>
    /// The look of the screens shown before the game's own UI loads (WebLaunchGate, ClientUpdateGate; S15P31A206-264):
    /// the title key art, the game logo and the game font from Resources/LaunchScreen, a message card, an optional
    /// progress bar and up to two buttons. Drawn with IMGUI so it needs no scene or prefab. Missing resources fall back
    /// to a plain dark screen with the default font.
    /// </summary>
    public static class LaunchScreen
    {
        // Website palette: amber button with a darker edge, dark brown ink, cream card, warm dark veil (#1F1A14).
        private static readonly Color Amber = new Color32(0xFB, 0xBF, 0x24, 0xFF);
        private static readonly Color AmberEdge = new Color32(0xD9, 0x77, 0x06, 0xFF);
        private static readonly Color Ink = new Color32(0x3B, 0x2A, 0x12, 0xFF);
        private static readonly Color Card = new Color32(0xFF, 0xF8, 0xEC, 0xF2);
        private static readonly Color Quiet = new Color32(0xEF, 0xE4, 0xD2, 0xFF);
        private static readonly Color Veil = new Color32(0x1F, 0x1A, 0x14, 0x80);

        private static bool loaded;
        private static Texture2D background, logo;
        private static Font font;
        // Created once (GUI.skin exists only inside OnGUI); the frame rate is uncapped, so no per-call allocations.
        private static GUIStyle messageStyle, percentStyle, buttonStyle;

        /// <summary>Draws the screen; returns 1 when the primary button was clicked, 2 for the secondary, otherwise 0.</summary>
        public static int Draw(string message, float progress = -1f, string primary = null, string secondary = null)
        {
            Load();
            float w = Screen.width, h = Screen.height;
            // Layout is designed at 1280x720 and scaled to fit the window.
            float s = Mathf.Max(0.5f, Mathf.Min(w / 1280f, h / 720f));
            var screen = new Rect(0, 0, w, h);

            // Opaque first, every frame: no camera renders yet, so nothing else clears what the last frame drew.
            Fill(screen, Color.black, 0);
            if (background != null) GUI.DrawTexture(screen, background, ScaleMode.ScaleAndCrop);
            Fill(screen, Veil, 0);

            float logoWidth = 440 * s;
            if (logo != null)
            {
                float logoHeight = logoWidth * logo.height / logo.width;
                GUI.DrawTexture(new Rect((w - logoWidth) / 2, h * 0.07f, logoWidth, logoHeight), logo, ScaleMode.ScaleToFit);
            }

            bool hasBar = progress >= 0, hasButtons = primary != null;
            float cardWidth = 720 * s;
            float cardHeight = (hasBar || hasButtons ? 250 : 170) * s;
            var card = new Rect((w - cardWidth) / 2, h * 0.5f, cardWidth, cardHeight);
            if (card.yMax > h - 16 * s) card.y = h - 16 * s - card.height;
            Fill(card, Card, 28 * s);

            float textHeight = (hasBar || hasButtons ? 120 : cardHeight / s - 30) * s;
            GUI.Label(new Rect(card.x + 32 * s, card.y + 18 * s, card.width - 64 * s, textHeight), message, Sized(messageStyle, 30 * s));

            int choice = 0;
            float row = card.y + 18 * s + textHeight + 14 * s;
            if (hasBar)
            {
                var track = new Rect(card.x + 60 * s, row + 12 * s, card.width - 120 * s, 22 * s);
                Fill(track, Quiet, 11 * s);
                float done = Mathf.Clamp01(progress);
                if (done > 0) Fill(new Rect(track.x, track.y, Mathf.Max(track.height, track.width * done), track.height), Amber, 11 * s);
                GUI.Label(new Rect(track.x, track.yMax + 4 * s, track.width, 30 * s), Mathf.FloorToInt(done * 100) + "%", Sized(percentStyle, 22 * s));
            }
            else if (hasButtons)
            {
                float bw = 220 * s, bh = 58 * s, gap = 24 * s;
                bool two = secondary != null;
                float x = two ? card.center.x - bw - gap / 2 : card.center.x - bw / 2;
                if (Button(new Rect(x, row, bw, bh), primary, true, s)) choice = 1;
                if (two && Button(new Rect(card.center.x + gap / 2, row, bw, bh), secondary, false, s)) choice = 2;
            }
            return choice;
        }

        private static bool Button(Rect r, string label, bool primary, float s)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            if (primary) Fill(new Rect(r.x, r.y + 5 * s, r.width, r.height), AmberEdge, r.height / 2);
            Color face = primary ? Amber : Quiet;
            Fill(r, hover ? Color.Lerp(face, Color.white, 0.25f) : face, r.height / 2);
            GUI.Label(r, label, Sized(buttonStyle, 26 * s));
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private static void Fill(Rect r, Color color, float radius) =>
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);

        private static GUIStyle Sized(GUIStyle style, float size)
        {
            style.fontSize = Mathf.RoundToInt(size);
            return style;
        }

        private static GUIStyle Label()
        {
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true, font = font };
            style.normal.textColor = Ink;
            return style;
        }

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            background = Resources.Load<Texture2D>("LaunchScreen/Background");
            logo = Resources.Load<Texture2D>("LaunchScreen/Logo");
            font = Resources.Load<Font>("LaunchScreen/Jua-Regular");
            messageStyle = Label();
            percentStyle = Label();
            buttonStyle = Label();
        }
    }
}
