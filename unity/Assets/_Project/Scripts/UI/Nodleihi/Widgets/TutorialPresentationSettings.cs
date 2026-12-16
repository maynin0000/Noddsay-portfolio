using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    [CreateAssetMenu(menuName = "noddsay/UI/Tutorial Presentation")]
    public sealed class TutorialPresentationSettings : ScriptableObject
    {
        [Header("Playback")]
        [Range(3, 6)] public float secondsPerStep = 6;
        public Vector2Int videoResolution = new Vector2Int(1280, 720);

        [Header("Rowing check (camera-check page, after the circle)")]
        [Tooltip("출발 준비 화면에서 화면 분할 뒤 \"앞으로 3번 · 뒤로 3번\" 노 젓기 지시(가운데 카드 · RREQ 로그)를 할지. 2026-11-17 끔 → 11-18 다시 켬 → 11-20 팀 결정으로 다시 꺼 둠(화면에서 뺌). 코드는 그대로이며 이 값만 켜면 다시 동작한다. 끄면 O 확인 → 화면 분할 → 바로 카운트다운(S15P31A206-284)")]
        public bool rowingCheckEnabled = false;
        [Tooltip("출발 준비 화면의 노 젓기 지시는 횟수로 넘어간다(보이는 플레이어가 모두 횟수를 채우면 바로 다음). 이 값은 끝까지 인식이 안 될 때 멈추지 않게 하는 안전 상한(초)일 뿐이며 화면에 시간으로 보이지 않는다(S15P31A206-284)")]
        [Range(10, 120)] public float rowingWindowSeconds = 30;
        [Tooltip("앞으로 · 뒤로 각각 자리마다 채우면 그 자리 지시가 끝나는 노 젓기 횟수. 기본 3번")]
        [Range(1, 10)] public int rowingStrokes = 3;

        [Header("Authoring layout")]
        public Vector2 panelSize = new Vector2(1080, 492);
        public Vector2 panelAnchor = new Vector2(.5f, .48f);
        public Vector2 contentMin = new Vector2(.1f, .23f);
        public Vector2 contentMax = new Vector2(.9f, .84f);
        public float arrowSize = 64, arrowInset = 42;
        public float progressHeight = 10, progressInset = 80, progressBottom = 30;
        public Vector2 skipSize = new Vector2(180, 54), skipInset = new Vector2(28, 20);
        public float descriptionSize = 26, titleSize = 28;
        [Range(.1f, 4)] public float backgroundBlurRadius = .65f;
        public Color backgroundTint = Color.white;

    }
}
