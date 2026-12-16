// 웹캠마다 '느려서 내린 해상도 단계'를 기억하는 값(UnityEngine 없이 — 저장은 CameraDevicePreference의 PlayerPrefs).
// CameraMotionSource는 1280×720으로 열고 첫 3초가 초당 15장보다 느리면 낮은 해상도로 다시 연다. 다시 여는 동안 WebCamTexture.Play가
// 게임을 약 2.8초 멈춰서(2026-11-17, 이 팀 웹캠은 1280×720에서 초당 10장이라 매번 다시 열었다) 내린 단계를 기억해 다음부터 바로 그 단계로 연다.
// 예전에는 7일마다 기본 해상도로 다시 재 봤는데, 그때마다 카메라 켤 때 또 멈췄다(2026-11-23 사용자). 운영 경기는 모두 800×448로 돌아
// 다시 잴 까닭이 작아서, 한 번 내린 단계는 계속 쓴다(다른 웹캠은 이름이 달라 따로 잰다). 날짜는 언제 내렸는지 기록으로만 남긴다.
using System;
using System.Globalization;

namespace Noddsay.Motion
{
    public static class CameraResolutionMemory
    {
        static readonly CultureInfo k_Inv = CultureInfo.InvariantCulture;

        // 저장 문자열 "단계|yyyy-MM-dd". 비었거나 깨졌거나 날짜가 앞날이면 0(기본 해상도부터). 오래된 것도 그대로 쓴다.
        public static int Parse(string stored, DateTime today, int maxLevel)
        {
            if (string.IsNullOrEmpty(stored)) return 0;
            var parts = stored.Split('|');
            if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer, k_Inv, out var level)
                || !DateTime.TryParseExact(parts[1], "yyyy-MM-dd", k_Inv, DateTimeStyles.None, out var at)) return 0;
            if (at.Date > today.Date) return 0;
            return Math.Max(0, Math.Min(level, maxLevel));
        }

        public static string Format(int level, DateTime today) => level.ToString(k_Inv) + "|" + today.ToString("yyyy-MM-dd", k_Inv);
    }
}
