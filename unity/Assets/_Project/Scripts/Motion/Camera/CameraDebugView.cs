// 개발용 관절 보기(에디터 · 개발 빌드에서만 CameraMotionSource가 붙인다, 기본 숨김 · F10으로 켜고 끔).
// 화면 위 가운데에 웹캠 전체(거울)를 띄우고, 자리마다 추적기가 따라가는 사람의 관절 뼈대를 거르기 판정 색으로 그린다:
//   초록 = 플레이어(판정에 들어감), 회색 = 뒷사람, 주황 = 앉음(서 있지 않음), 빨강 = 너무 가까움. 뼈대가 다른 사람에게 붙어 있으면 추적기가 그 사람을 따라가는 것.
// 자리 이름 옆에는 노 젓기 판정(앞 · 뒤)과 켜진 명령 동작(켜져 있는 동안은 노 젓기를 안 봄)을 쓴다.
using UnityEngine;

namespace Noddsay.Motion
{
    [DisallowMultipleComponent]
    public sealed class CameraDebugView : MonoBehaviour
    {
        // 제품 튜토리얼의 시범 영역을 가리지 않도록 개발자가 F10을 눌렀을 때만 표시한다.
        // 씬 저장이나 스크립트 리로드가 이전의 표시 상태를 되살리지 않게 한다.
        [System.NonSerialized] bool visible;
        [SerializeField, Range(0.2f, 0.9f)] float widthFraction = 0.42f;

        // BlazePose 33관절 중 몸통 · 팔 · 다리 연결(얼굴은 코 점만)
        static readonly int[] k_Bones =
        {
            11, 12, 11, 13, 13, 15, 12, 14, 14, 16, 15, 17, 15, 19, 16, 18, 16, 20,
            11, 23, 12, 24, 23, 24, 23, 25, 25, 27, 24, 26, 26, 28,
        };

        CameraMotionSource m_Source;
        GUIStyle m_Label;

        void Awake() => m_Source = GetComponent<CameraMotionSource>();

        void OnEnable() => visible = false;

        void OnGUI()
        {
            if (m_Source == null || !m_Source.isActiveAndEnabled) return;
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F10) { visible = !visible; e.Use(); }
            if (!visible || m_Source == null || e.type != EventType.Repaint) return;
            var cam = m_Source.Webcam;
            if (cam == null || !cam.isPlaying || cam.width < 100) return;

            var w = Screen.width * widthFraction;
            var h = w * cam.height / cam.width;
            var r = new Rect((Screen.width - w) / 2, 8, w, h);
            m_Label ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(11, Mathf.RoundToInt(h / 22)), fontStyle = FontStyle.Bold };

            GUI.color = Color.white;
            // 거울로(좌우 뒤집기). 웹캠이 위아래로 뒤집혀 오면 위아래도.
            GUI.DrawTextureWithTexCoords(r, cam, cam.videoVerticallyMirrored ? new Rect(1, 1, -1, -1) : new Rect(1, 0, -1, 1));

            // 4자리 칸 구분(가운데 = 팀 경계)
            for (var k = 1; k < 4; k++)
            {
                var x = r.x + r.width * k / 4f;
                Line(new Vector2(x, r.y), new Vector2(x, r.yMax), new Color(1, 1, 1, k == 2 ? 0.9f : 0.5f), k == 2 ? 3 : 1);
            }

            var seats = m_Source.Seats;
            var gate = m_Source.Gate;
            for (var slot = 1; slot <= 4; slot++)
            {
                var tile = 4 - slot; // 원본 영상 왼쪽부터 칸 → 거울 화면에서는 오른쪽부터
                var verdict = gate.Verdict[tile];
                var color = ColorOf(verdict);
                var s = seats != null ? seats[tile] : null;
                if (s != null && s.present)
                {
                    var lm = s.landmarks;
                    Vector2 P(int i) => new Vector2(r.x + (1 - (float)lm[i].x) * r.width, r.y + (float)lm[i].y * r.height);
                    for (var b = 0; b < k_Bones.Length; b += 2) Line(P(k_Bones[b]), P(k_Bones[b + 1]), color, 3);
                    Dot(P(0), color, 9);  // 코
                    Dot(P(15), color, 11); // 손목(노 젓기는 손목 움직임을 본다)
                    Dot(P(16), color, 11);
                }

                // 자리 이름 · 판정
                var text = $"{slot}P {NameOf(verdict)}";
                if (verdict == SeatVerdict.Player)
                {
                    var row = m_Source.Brain.Row(slot);
                    if (row != RowDir.None) text += row == RowDir.Forward ? " 앞으로" : " 뒤로";
                    var j = m_Source.Brain.Solo(slot);
                    if (j.Escape) text += " X";
                    for (var k = 0; k < j.On.Length; k++) if (j.On[k]) text += " " + (MoveKind)k;
                }
                var lr = new Rect(r.x + r.width * (slot - 1) / 4f + 4, r.y + 2, r.width / 4f - 8, m_Label.fontSize * 2.4f);
                Shadowed(lr, text, color);
            }

            var st = m_Source.Status;
            Shadowed(new Rect(r.x + 4, r.yMax - m_Label.fontSize * 1.6f, r.width - 8, m_Label.fontSize * 1.6f),
                $"{cam.width}×{cam.height} 카메라 {st.fps:0}fps · 인식 {st.msPerFrame:0}ms · 사람 {st.people}   [F10 끄기]", Color.white);
            GUI.color = Color.white;
        }

        static Color ColorOf(SeatVerdict v) => v switch
        {
            SeatVerdict.Player => new Color(0.2f, 1f, 0.3f),
            SeatVerdict.Background => new Color(0.65f, 0.65f, 0.65f),
            SeatVerdict.NotStanding => new Color(1f, 0.6f, 0.1f),
            SeatVerdict.TooClose => new Color(1f, 0.25f, 0.25f),
            _ => new Color(1, 1, 1, 0.6f),
        };

        static string NameOf(SeatVerdict v) => v switch
        {
            SeatVerdict.Player => "플레이어",
            SeatVerdict.Background => "뒷사람",
            SeatVerdict.NotStanding => "앉음",
            SeatVerdict.TooClose => "너무 가까움",
            _ => "없음",
        };

        void Shadowed(Rect r, string text, Color c)
        {
            m_Label.normal.textColor = Color.black;
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, m_Label);
            m_Label.normal.textColor = c;
            GUI.Label(r, text, m_Label);
        }

        static void Line(Vector2 a, Vector2 b, Color c, float width)
        {
            var d = b - a;
            var len = d.magnitude;
            if (len < 0.5f) return;
            var keep = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.color = c;
            GUI.DrawTexture(new Rect(a.x, a.y - width / 2, len, width), Texture2D.whiteTexture);
            GUI.matrix = keep;
        }

        static void Dot(Vector2 p, Color c, float size)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(p.x - size / 2, p.y - size / 2, size, size), Texture2D.whiteTexture);
        }
    }
}
