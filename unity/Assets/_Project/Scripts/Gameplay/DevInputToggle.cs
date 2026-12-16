// 개발용 입력 전환 버튼(키보드 ↔ 카메라). 2026-11-04 팀 협의: 개발 중에만 쓰고 빌드에서는 뺀다.
// 파일 전체가 UNITY_EDITOR · DEVELOPMENT_BUILD일 때만 컴파일되므로 출시 빌드에는 코드째 들어가지 않는다(씬 · 프리팹에 붙이지 않고 실행 때 스스로 생긴다).
// 경기 중에도 바로 바꾼다(RaceStageRoot.SelectInputSource). 다음 경기에도 이어지도록 AppBootstrap.InputMode도 같이 바꾼다.
// 화면 왼쪽 위 버튼 또는 F11. 에디터 맵 바로 플레이(Playtest)는 시작할 때 키보드로 정해지므로 필요하면 이 버튼으로 카메라로 바꾼다.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Noddsay.Core;
using UnityEngine;

namespace Noddsay.Gameplay
{
    public sealed class DevInputToggle : MonoBehaviour
    {
        GUIStyle m_Style;
        RaceStageRoot m_Stage;
        float m_FindAt;

        // 경기 무대(Stage 씬이 바뀌면 다시 찾는다, 없을 때는 1초마다만 찾음)
        RaceStageRoot Stage
        {
            get
            {
                if (m_Stage == null && Time.unscaledTime >= m_FindAt) { m_Stage = FindAnyObjectByType<RaceStageRoot>(); m_FindAt = Time.unscaledTime + 1f; }
                return m_Stage;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindAnyObjectByType<DevInputToggle>() != null) return;
            var go = new GameObject("DevInputToggle (개발용)");
            DontDestroyOnLoad(go);
            go.AddComponent<DevInputToggle>();
        }

        // 지금 키보드 입력인가: 경기 무대가 있으면 그 무대의 실제 입력, 없으면 다음 경기에 쓸 설정
        static bool KeyboardNow(RaceStageRoot stage)
        {
            if (stage != null && stage.CameraSource != null) return !stage.CameraSource.enabled;
            return AppBootstrap.Instance != null && AppBootstrap.Instance.InputMode == MotionInputMode.Keyboard;
        }

        void Toggle()
        {
            var stage = Stage;
            var toKeyboard = !KeyboardNow(stage);
            if (AppBootstrap.Instance != null) AppBootstrap.Instance.InputMode = toKeyboard ? MotionInputMode.Keyboard : MotionInputMode.Camera;
            if (stage != null) stage.SelectInputSource(toKeyboard);
        }

        void OnGUI()
        {
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F11) { Toggle(); e.Use(); return; }
            m_Style ??= new GUIStyle(GUI.skin.button) { fontSize = 14, fontStyle = FontStyle.Bold };
            var keyboard = KeyboardNow(Stage);
            GUI.color = keyboard ? new Color(1f, 0.85f, 0.5f) : new Color(0.6f, 1f, 0.7f);
            if (GUI.Button(new Rect(10, 10, 230, 30), keyboard ? "입력: 키보드 → 카메라로 (F11)" : "입력: 카메라 → 키보드로 (F11)", m_Style)) Toggle();
            GUI.color = Color.white;
        }
    }
}
#endif
