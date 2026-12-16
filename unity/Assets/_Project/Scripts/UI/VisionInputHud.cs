using Noddsay.Gameplay;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.UI
{
    /// <summary>
    /// 팀별 카메라 화면과 인식·입력 확인 표시. 에셋 없이 IMGUI로 그려서 어느 씬에나 붙일 수 있어요(RowingPrototypeHud와 같은 방식).
    /// 왼쪽 아래 1팀(1P·2P), 오른쪽 아래 2팀(3P·4P). 각 칸에 그 팀 영역으로 잘라낸 카메라 영상(항상 거울 방향)과
    /// 사람마다 "1P / 인식됨 / 전진" 한 줄을 보여줘요. 입력 칸은 드라이버가 보트에 실제로 넣은 값(<see cref="VisionInputRouter.ReportApplied"/>)이에요.
    /// </summary>
    public sealed class VisionInputHud : MonoBehaviour
    {
        [SerializeField] private VisionInputRouter router;
        [SerializeField] private VisionCameraFeed feed;
        [SerializeField, Tooltip("있으면 팀 보트 이름을 표시하고, 보트가 비어 있으면 알려줘요. UI Flow 샌드박스처럼 3D 보트가 없으면 비워 둬요.")]
        private VisionTeamBoatDriver driver;

        [Header("배치 (화면 높이 810 기준 단위)")]
        [SerializeField, Min(160f)] private float panelWidth = 336f;
        [SerializeField, Min(0f)] private float margin = 24f;
        [SerializeField, Min(0f)] private float bottomMargin = 20f;
        [SerializeField, Min(0.3f), Tooltip("영상이 없을 때 영상 칸의 가로세로 비율.")] private float fallbackAspect = 16f / 9f;
        [SerializeField, Min(60f)] private float maximumVideoHeight = 260f;

        public VisionInputRouter Router { get => router; set => router = value; }
        public VisionCameraFeed Feed { get => feed; set => feed = value; }
        public VisionTeamBoatDriver Driver { get => driver; set => driver = value; }

        private GUIStyle title, label, small, center;
        private static readonly Color Panel = new Color(0.035f, 0.12f, 0.16f, 0.9f);
        private static readonly Color VideoBack = new Color(0.02f, 0.05f, 0.07f, 1f);
        private static readonly Color Teal = new Color(0.35f, 0.93f, 0.86f);
        private static readonly Color Gold = new Color(1f, 0.8f, 0.35f);
        private static readonly Color Ember = new Color(1f, 0.45f, 0.25f);
        private static readonly Color Dim = new Color(0.75f, 0.8f, 0.82f);
        private const float Pad = 8f, HeaderHeight = 24f, LineHeight = 21f, FooterLine = 17f;

        private void Awake()
        {
            if (router == null) router = GetComponent<VisionInputRouter>();
            if (feed == null && router != null) feed = router.GetComponent<VisionCameraFeed>();
            if (driver == null) driver = GetComponent<VisionTeamBoatDriver>();
        }

        private void OnGUI()
        {
            if (router == null || !Application.isPlaying) return;
            EnsureStyles();
            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            float scale = Screen.height / 810f;
            float width = Screen.width / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            DrawTeam(0, margin);
            DrawTeam(1, width - margin - panelWidth);
            if (router.Source is FakeMotionSource fake)
            {
                GUI.color = Gold;
                GUI.Label(new Rect(margin, 12f, width - margin * 2, 24),
                    "가짜 입력 | " + fake.KeyboardSummary + " | 모션: " + fake.SimulatedGesture, small);
            }
            GUI.color = oldColor;
            GUI.matrix = oldMatrix;
        }

        private void DrawTeam(int team, float x)
        {
            Rect region = router.TeamRegionMirrorView(team);
            Texture texture = feed != null ? feed.Current : null;
            float aspect = feed != null ? feed.RegionAspect(region, fallbackAspect) : fallbackAspect;
            float videoWidth = panelWidth - Pad * 2f;
            float videoHeight = Mathf.Min(maximumVideoHeight, videoWidth / Mathf.Max(0.3f, aspect));
            float height = Pad + HeaderHeight + 4f + videoHeight + 6f + LineHeight * 2f + FooterLine * 2f + Pad;
            float y = 810f - bottomMargin - height;
            DrawRect(new Rect(x, y, panelWidth, height), Panel);

            // 머리말: 팀 · 사람, 오른쪽에 보트 이름
            float cursor = y + Pad;
            GUI.Label(new Rect(x + Pad, cursor, 180f, HeaderHeight), VisionPlayerState.TeamLabel(team) + " · " + VisionPlayerState.TeamPlayersLabel(team), title);
            if (driver != null)
            {
                var boat = driver.BoatOf(team);
                string name = boat != null ? Shorten(boat.gameObject.name, 22) : "보트 없음";
                GUI.color = boat != null ? Dim : Ember;
                GUI.Label(new Rect(x + Pad + 120f, cursor + 4f, panelWidth - Pad * 2f - 120f, HeaderHeight), name, SmallRight());
                GUI.color = Color.white;
            }
            cursor += HeaderHeight + 4f;

            // 영상 칸: 팀 영역을 비율 그대로 잘라 넣고(남는 곳은 검정), 없으면 이유를 적어요.
            var box = new Rect(x + Pad, cursor, videoWidth, videoHeight);
            DrawRect(box, VideoBack);
            if (texture != null)
            {
                Rect fit = Fit(box, aspect);
                Rect uv = VisionCameraFeed.ToUv(region, feed.IsMirrored);
                if (uv.width < 0f)
                {
                    // 거울 반전은 UV를 양수로 되돌리고 GUI 행렬을 칸의 가운데 기준으로 좌우 뒤집어서 그려요.
                    uv = new Rect(uv.x + uv.width, uv.y, -uv.width, uv.height);
                    Matrix4x4 before = GUI.matrix;
                    GUIUtility.ScaleAroundPivot(new Vector2(-1f, 1f), fit.center);
                    GUI.DrawTextureWithTexCoords(fit, texture, uv);
                    GUI.matrix = before;
                }
                else GUI.DrawTextureWithTexCoords(fit, texture, uv);
            }
            else
            {
                GUI.color = Dim;
                GUI.Label(box, feed != null ? feed.StatusText : "영상 없음 · VisionCameraFeed 없음", center);
                GUI.color = Color.white;
            }
            cursor += videoHeight + 6f;

            var passage = driver != null ? driver.GetComponent<VisionLowLogPassage>() : null;
            bool bow = passage != null && passage.IsPassing(team);

            // 사람마다 한 줄: 번호 / 인식 여부 / 보트에 적용된 입력
            for (int side = 0; side < 2; side++)
            {
                var p = router.Player(team * 2 + side);
                bool recognized = router.IsRecognized(p);
                AppliedInput input = router.DisplayedInput(p);
                GUI.color = input != AppliedInput.None ? Gold : recognized ? Teal : Ember;
                GUI.Label(new Rect(x + Pad, cursor, panelWidth - Pad * 2f, LineHeight),
                    p.Label + " / " + router.TrackingLabel(p) + " / " +
                    (bow ? passage.BowConfirmed(team, side) ? "숙이기 확인" : "숙여 주세요" : VisionPlayerState.InputLabel(input)), label);
                GUI.color = Color.white;
                cursor += LineHeight;
            }

            // 바닥: 연결 상태와 영상 상태
            GUI.color = router.HasSource ? Dim : Ember;
            GUI.Label(new Rect(x + Pad, cursor, panelWidth - Pad * 2f, FooterLine),
                bow ? (router.Source is FakeMotionSource source ? source.GestureKeyLabel(team * 2 + 1) + " · " + source.GestureKeyLabel(team * 2 + 2) + " 숙이기 · 자동 이동"
                    : "숙이기 구간 · 두 사람 모두 숙여 주세요 · 자동 이동") : Shorten(router.ConnectionLabel(), 46), small);
            cursor += FooterLine;
            GUI.color = texture != null ? Dim : Ember;
            GUI.Label(new Rect(x + Pad, cursor, panelWidth - Pad * 2f, FooterLine), Shorten(feed != null ? feed.StatusText : "", 46), small);
            GUI.color = Color.white;
        }

        /// <summary>비율을 지키며 상자 안에 가운데 맞춰요.</summary>
        private static Rect Fit(Rect box, float aspect)
        {
            float w = box.width, h = w / aspect;
            if (h > box.height) { h = box.height; w = h * aspect; }
            return new Rect(box.x + (box.width - w) * 0.5f, box.y + (box.height - h) * 0.5f, w, h);
        }

        private void EnsureStyles()
        {
            if (title != null) return;
            title = MakeStyle(18, FontStyle.Bold);
            label = MakeStyle(16, FontStyle.Bold);
            small = MakeStyle(12, FontStyle.Normal);
            center = MakeStyle(13, FontStyle.Normal);
            center.alignment = TextAnchor.MiddleCenter;
            center.wordWrap = true;
        }

        private GUIStyle smallRight;
        private GUIStyle SmallRight()
        {
            if (smallRight == null) { smallRight = MakeStyle(12, FontStyle.Normal); smallRight.alignment = TextAnchor.MiddleRight; }
            return smallRight;
        }

        private static string Shorten(string text, int max) => string.IsNullOrEmpty(text) || text.Length <= max ? text : text.Substring(0, max - 1) + "…";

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
