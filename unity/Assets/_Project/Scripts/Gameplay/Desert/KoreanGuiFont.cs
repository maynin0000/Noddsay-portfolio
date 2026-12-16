using UnityEngine;

namespace Noddsay.Desert
{
    // OnGUI 한글 글꼴. Windows는 맑은 고딕(시스템 글꼴, 예전 그대로).
    // 폰에는 맑은 고딕이 없고 Unity 기본 글꼴에는 한글이 없어 글자가 비어 보였다(2026-11-12 스핑크스 퀴즈) → 게임에 든 Jua(OFL, 시작 화면 글꼴)를 쓴다.
    internal static class KoreanGuiFont
    {
        static bool Windows => Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;

        public static Font Create(int size) =>
            Windows ? Font.CreateDynamicFontFromOSFont("Malgun Gothic", size) : Resources.Load<Font>("LaunchScreen/Jua-Regular");

        // Create로 받은 글꼴을 놓는다. 시스템 글꼴로 만든 것만 지우고, Resources 글꼴(공유 자산)은 지우지 않는다.
        public static void Release(Font font)
        {
            if (font != null && Windows) Object.Destroy(font);
        }
    }
}
