using Noddsay.Gameplay;
using Noddsay.EnvironmentSandbox;
using UnityEngine;

namespace Noddsay.UI
{
    /// <summary>Small, asset-free HUD for the keyboard playtest: section, speed, minimap, duck prompts, checkpoint splits, escape and respawn feedback.</summary>
    public sealed class RowingPrototypeHud : MonoBehaviour
    {
        [SerializeField] private KeyboardRowingBoat boat;
        private GUIStyle title, label, key, small, warning, smallKey;
        private Vector2[] mapPoints;
        private Vector2 mapMin, mapSize;
        private Texture2D mapTexture;
        private int mappedProgress = -1;
        private int shownCheckpoint = -1;
        private string toast = "";
        private float toastUntil = -100f;
        private static readonly Color Passed = new Color(0.35f, 0.95f, 0.5f);
        private const int MapWidth = 224, MapHeight = 176;
        private static readonly Color Panel = new Color(0.035f, 0.12f, 0.16f, 0.9f);
        private static readonly Color Teal = new Color(0.35f, 0.93f, 0.86f);
        private static readonly Color Gold = new Color(1f, 0.8f, 0.35f);
        private static readonly Color Ember = new Color(1f, 0.45f, 0.25f);
        private static readonly Color CaveInk = new Color(0.45f, 0.35f, 0.7f);
        public KeyboardRowingBoat Boat { get => boat; set => boat = value; }

        private void OnGUI()
        {
            if (boat == null || !Application.isPlaying) return;
            if (title == null)
            {
                title = MakeStyle(23, FontStyle.Bold);
                label = MakeStyle(17, FontStyle.Normal);
                key = MakeStyle(28, FontStyle.Bold);
                key.alignment = TextAnchor.MiddleCenter;
                small = MakeStyle(14, FontStyle.Normal);
                warning = MakeStyle(26, FontStyle.Bold);
                warning.alignment = TextAnchor.MiddleCenter;
            }
            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            float scale = Screen.height / 810f;
            float width = Screen.width / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            DrawRect(new Rect(24, 24, 302, 88), Panel);
            GUI.Label(new Rect(42, 36, 270, 28), TropicalRiverCourse.SectionName(boat.Progress), title);
            GUI.Label(new Rect(42, 72, 270, 24), $"{boat.Speed:0.0} m/s    |    {boat.ElapsedSeconds:0.0}s", label);
            DrawRect(new Rect(width - 276, 24, 252, 272), Panel);
            GUI.Label(new Rect(width - 258, 37, 220, 25), $"RIVER PROGRESS   {boat.Progress:P0}", label);
            DrawRect(new Rect(width - 258, 78, 214, 8), new Color(1, 1, 1, 0.18f));
            DrawRect(new Rect(width - 258, 78, 214 * boat.Progress, 8), Teal);
            DrawCourseMap(new Rect(width - 252, 102, 200, 160));
            GUI.Label(new Rect(width - 258, 268, 220, 20), "S-FOLD RIVER  /  TARGET 1:30", small);

            DrawHazardPrompts(width);
            DrawCheckpointFeedback(width);

            float x = (width - 640) * 0.5f;
            DrawRect(new Rect(x, 664, 640, 128), Panel);
            bool leftBack = boat.LeftStrokeDirection == KeyboardRowingBoat.StrokeDirection.Backward;
            bool rightBack = boat.RightStrokeDirection == KeyboardRowingBoat.StrokeDirection.Backward;
            DrawKey(new Rect(x + 18, 676, 52, 52), "A", "LEFT OAR", leftBack ? 0f : boat.LeftStrokePulse, Teal);
            DrawKey(new Rect(x + 232, 676, 52, 52), "S", boat.IsDucking ? "DUCKING" : "HOLD: DUCK", boat.IsDucking ? 1f : 0f, Ember);
            DrawKey(new Rect(x + 428, 676, 52, 52), "D", "RIGHT OAR", rightBack ? 0f : boat.RightStrokePulse, Gold);
            // Each rower backs water with the key under their oar key.
            DrawSmallKey(new Rect(x + 18, 736, 36, 30), "Z", "LEFT BACK", leftBack ? boat.LeftStrokePulse : 0f, Teal);
            DrawSmallKey(new Rect(x + 428, 736, 36, 30), "C", "RIGHT BACK", rightBack ? boat.RightStrokePulse : 0f, Gold);
            string escape = boat.IsEscapeHeld ? $"E  Escape ({boat.EscapeHoldRemaining:0.0}s)"
                : boat.EscapeCooldownRemaining > 0 ? $"E  Escape ready in {boat.EscapeCooldownRemaining:0}s" : "E  Emergency escape";
            GUI.Label(new Rect(x + 176, 740, 246, 22), $"{escape}    R  Restart", small);
            GUI.Label(new Rect(x + 18, 768, 610, 22), "Tap once per stroke. Pair A + D to go straight, Z + C to back up. Stop rowing to drift to a halt. Hold S under logs.", small);

            if (boat.HasFinished)
            {
                DrawRect(new Rect(width / 2 - 220, 286, 440, 142), Panel);
                GUI.Label(new Rect(width / 2 - 198, 305, 400, 32), "FINISH!", title);
                GUI.Label(new Rect(width / 2 - 198, 350, 400, 24), $"{boat.ElapsedSeconds:0.0}s  |  {boat.LeftStrokes + boat.RightStrokes} strokes  |  {boat.LogHits} log hits", label);
                GUI.Label(new Rect(width / 2 - 198, 389, 400, 22), "Press R to row again", small);
            }
            else if (!boat.IsAfloat)
            {
                bool plunging = boat.Progress > TropicalRiverCourse.OpenReachEnd - 0.01f && boat.Progress < TropicalRiverCourse.CaveStart;
                GUI.Label(new Rect(width / 2 - 200, 642, 430, 24), plunging ? "Hold on - over the falls!" : "Away from the water - press R to restart", label);
            }
            GUI.color = oldColor;
            GUI.matrix = oldMatrix;
        }

        private void DrawHazardPrompts(float width)
        {
            float sinceBump = Time.time - boat.LastWallHitTime;
            if (sinceBump < 1.2f && Time.time - boat.LastLogHitTime > 1.6f)
            {
                float alpha = Mathf.Clamp01((1.2f - sinceBump) / 0.6f);
                DrawRect(new Rect(width / 2 - 230, 150, 460, 56), new Color(0.45f, 0.25f, 0.05f, 0.85f * alpha));
                GUI.color = new Color(1, 1, 1, alpha);
                GUI.Label(new Rect(width / 2 - 230, 150, 460, 56), "BOUNCED OFF THE BANK!", warning);
                GUI.color = Color.white;
                return;
            }
            float sinceHit = Time.time - boat.LastLogHitTime;
            if (sinceHit < 1.6f)
            {
                float alpha = Mathf.Clamp01(1.6f - sinceHit);
                DrawRect(new Rect(width / 2 - 230, 150, 460, 56), new Color(0.5f, 0.05f, 0.05f, 0.85f * alpha));
                GUI.color = new Color(1, 1, 1, alpha);
                GUI.Label(new Rect(width / 2 - 230, 150, 460, 56), "HIT A LOG!  DUCK NEXT TIME (hold S)", warning);
                GUI.color = Color.white;
                return;
            }
            LowLogObstacle log = LowLogObstacle.NextAfter(boat.RouteDistance, 38f);
            if (log != null)
            {
                float ahead = log.RouteDistance - boat.RouteDistance;
                Color tint = boat.IsDucking ? new Color(0.05f, 0.35f, 0.2f, 0.85f) : new Color(0.55f, 0.3f, 0.02f, 0.85f);
                DrawRect(new Rect(width / 2 - 230, 150, 460, 56), tint);
                string text = ahead > 0 ? $"LOW LOG IN {ahead:0} m  -  HOLD S TO DUCK" : (boat.IsDucking ? "DUCKING - STAY LOW" : "DUCK NOW!");
                GUI.Label(new Rect(width / 2 - 230, 150, 460, 56), text, warning);
                return;
            }
            float t = boat.Progress;
            string hint = null;
            if (t > TropicalRiverCourse.RapidsStart && t < TropicalRiverCourse.RapidsEnd) hint = "UPHILL RAPIDS - the current pushes back, keep rowing";
            else if (t > TropicalRiverCourse.OpenReachStart && t < TropicalRiverCourse.OpenReachEnd) hint = "SKY RIVER - no banks, stay centred";
            else if (t > TropicalRiverCourse.CaveStart && t < TropicalRiverCourse.CaveEnd) hint = "DARK CAVE - follow the torches round the left bend";
            if (hint == null) return;
            DrawRect(new Rect(width / 2 - 260, 150, 520, 36), new Color(0.03f, 0.08f, 0.12f, 0.75f));
            GUI.Label(new Rect(width / 2 - 260, 156, 520, 24), hint, label);
        }

        /// <summary>Split time toast when a gate is earned, the escape hold countdown, and a short fade after any respawn.</summary>
        private void DrawCheckpointFeedback(float width)
        {
            int earned = boat.LastCheckpointIndex;
            if (earned > shownCheckpoint)
            {
                int count = TropicalRiverCourse.Checkpoints.Length;
                toast = (earned == count - 1 ? "FINISH LINE" : $"CHECKPOINT {earned + 1} / {count}") + $"   {boat.ElapsedSeconds:0.0}s";
                toastUntil = Time.time + 2.5f;
            }
            else if (earned < shownCheckpoint)
            {
                toastUntil = -100f;
            }
            shownCheckpoint = earned;
            if (Time.time < toastUntil && !boat.HasFinished)
            {
                float alpha = Mathf.Clamp01((toastUntil - Time.time) / 0.5f);
                DrawRect(new Rect(width / 2 - 230, 214, 460, 44), new Color(0.05f, 0.3f, 0.18f, 0.85f * alpha));
                GUI.color = new Color(1, 1, 1, alpha);
                GUI.Label(new Rect(width / 2 - 230, 214, 460, 44), toast, warning);
                GUI.color = Color.white;
            }
            if (boat.IsEscapeHeld)
            {
                DrawRect(new Rect(width / 2 - 230, 286, 460, 56), new Color(0.45f, 0.1f, 0.05f, 0.85f));
                GUI.Label(new Rect(width / 2 - 230, 286, 460, 56), $"EMERGENCY ESCAPE   {boat.EscapeHoldRemaining:0.0}s", warning);
            }
            float sinceRespawn = Time.time - boat.LastRespawnTime;
            if (sinceRespawn < 0.7f)
                DrawRect(new Rect(-10, -10, width + 20, 830), new Color(0, 0, 0, 0.85f * (1f - sinceRespawn / 0.7f)));
            if (sinceRespawn < 2f && !boat.IsEscapeHeld)
            {
                float alpha = Mathf.Clamp01(2f - sinceRespawn);
                GUI.color = new Color(1, 1, 1, alpha);
                GUI.Label(new Rect(width / 2 - 230, 350, 460, 30), boat.LastCheckpointNumber == 0 ? "BACK TO START" : $"BACK TO CHECKPOINT {boat.LastCheckpointNumber}", warning);
                GUI.color = Color.white;
            }
        }

        private void DrawKey(Rect rect, string letter, string text, float pulse, Color accent)
        {
            DrawRect(rect, Color.Lerp(new Color(0.12f, 0.25f, 0.29f), accent, pulse));
            GUI.Label(rect, letter, key);
            GUI.Label(new Rect(rect.xMax + 14, rect.y + 15, 150, 24), text, label);
        }

        private void DrawSmallKey(Rect rect, string letter, string text, float pulse, Color accent)
        {
            DrawRect(rect, Color.Lerp(new Color(0.12f, 0.25f, 0.29f), accent, pulse));
            if (smallKey == null) { smallKey = MakeStyle(17, FontStyle.Bold); smallKey.alignment = TextAnchor.MiddleCenter; }
            GUI.Label(rect, letter, smallKey);
            GUI.Label(new Rect(rect.xMax + 10, rect.y + 5, 150, 22), text, small);
        }

        private void DrawCourseMap(Rect rect)
        {
            if (mapPoints == null)
            {
                mapPoints = new Vector2[97];
                Vector2 max = new Vector2(float.MinValue, float.MinValue);
                mapMin = new Vector2(float.MaxValue, float.MaxValue);
                for (int i = 0; i < mapPoints.Length; i++)
                {
                    Vector3 p = TropicalRiverCourse.Center(i / (float)(mapPoints.Length - 1));
                    mapPoints[i] = new Vector2(p.x, -p.z);
                    mapMin = Vector2.Min(mapMin, mapPoints[i]); max = Vector2.Max(max, mapPoints[i]);
                }
                mapSize = max - mapMin;
            }
            float zoom = Mathf.Min((MapWidth - 8) / Mathf.Max(1, mapSize.x), (MapHeight - 8) / Mathf.Max(1, mapSize.y));
            Vector2 origin = (new Vector2(MapWidth, MapHeight) - mapSize * zoom) * 0.5f;
            Vector2 Pixel(Vector2 p) => origin + (p - mapMin) * zoom;
            Vector2 Point(Vector2 p) => rect.position + Vector2.Scale(Pixel(p), new Vector2(rect.width / MapWidth, rect.height / MapHeight));
            int passed = Mathf.FloorToInt(boat.Progress * (mapPoints.Length - 1));
            if (mapTexture == null)
            {
                mapTexture = new Texture2D(MapWidth, MapHeight, TextureFormat.RGBA32, false)
                {
                    name = "Runtime river minimap", hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                mappedProgress = -1;
            }
            // Cache the thin path as one texture. Rotating individual GUI rectangles
            // loses their screen-space clipping when the HUD uses a scaled matrix.
            if (mappedProgress != passed)
            {
                var pixels = new Color32[MapWidth * MapHeight];
                for (int i = 0; i < mapPoints.Length - 1; i++)
                {
                    float t = i / (float)(mapPoints.Length - 1);
                    Color color = i < passed ? Teal : new Color(0.73f, 0.83f, 0.82f, 0.85f);
                    if (t >= TropicalRiverCourse.RapidsStart && t < TropicalRiverCourse.OpenReachStart) color = Ember;
                    else if (t >= TropicalRiverCourse.OpenReachStart && t <= TropicalRiverCourse.PlungeEnd) color = Gold;
                    else if (t >= TropicalRiverCourse.CaveStart && t <= TropicalRiverCourse.CaveEnd) color = CaveInk;
                    Vector2 a = Pixel(mapPoints[i]), b = Pixel(mapPoints[i + 1]);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) * 2));
                    for (int step = 0; step <= steps; step++)
                    {
                        Vector2 p = Vector2.Lerp(a, b, step / (float)steps);
                        int x = Mathf.RoundToInt(p.x), y = MapHeight - 1 - Mathf.RoundToInt(p.y);
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                if (x + dx >= 0 && x + dx < MapWidth && y + dy >= 0 && y + dy < MapHeight)
                                    pixels[(y + dy) * MapWidth + x + dx] = color;
                    }
                }
                foreach (float logT in TropicalRiverCourse.LowLogParameters)
                {
                    Vector3 p = TropicalRiverCourse.Center(logT);
                    Vector2 pixel = Pixel(new Vector2(p.x, -p.z));
                    int x = Mathf.RoundToInt(pixel.x), y = MapHeight - 1 - Mathf.RoundToInt(pixel.y);
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                            if (Mathf.Abs(dx) + Mathf.Abs(dy) <= 2 && x + dx >= 0 && x + dx < MapWidth && y + dy >= 0 && y + dy < MapHeight)
                                pixels[(y + dy) * MapWidth + x + dx] = new Color(0.55f, 0.35f, 0.15f);
                }
                mapTexture.SetPixels32(pixels);
                mapTexture.Apply(false);
                mappedProgress = passed;
            }
            GUI.DrawTexture(rect, mapTexture, ScaleMode.StretchToFill, true);
            Vector3 position = boat.transform.position;
            Vector2 marker = Point(new Vector2(position.x, -position.z));
            DrawRect(new Rect(marker.x - 4, marker.y - 4, 8, 8), Color.white);
            var checkpoints = TropicalRiverCourse.Checkpoints;
            for (int i = 0; i < checkpoints.Length; i++)
            {
                Vector3 p = TropicalRiverCourse.Center(checkpoints[i].Parameter);
                Vector2 dot = Point(new Vector2(p.x, -p.z));
                Color color = i <= boat.LastCheckpointIndex ? Passed : i == boat.LastCheckpointIndex + 1 ? Gold : new Color(1f, 1f, 1f, 0.8f);
                DrawRect(new Rect(dot.x - 3, dot.y - 3, 6, 6), color);
            }
        }

        private void OnDestroy()
        {
            if (mapTexture != null) Destroy(mapTexture);
        }

        private static GUIStyle MakeStyle(int size, FontStyle weight)
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = weight };
            style.normal.textColor = Color.white;
            return style;
        }

        private static void DrawRect(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
