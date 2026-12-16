using UnityEngine;
using UnityEngine.InputSystem;

namespace Noddsay.UI.Flow.Screens
{
    /// <summary>
    /// 샌드박스용 키보드 노 젓기. 모션 인식이 붙으면 이 컴포넌트를 끄고 RaceScreen.Stroke(player)를 불러요.
    /// 1P Q · 2P W · 3P O · 4P P / SOS 1팀 A · 2팀 L / B 2팀 자동 젓기 켜기·끄기 / End 결승 직전으로.
    /// </summary>
    public sealed class RaceKeyboardInput : MonoBehaviour
    {
        public RaceScreen race;
        public Key[] strokeKeys = { Key.Q, Key.W, Key.O, Key.P };
        public Key[] sosKeys = { Key.A, Key.L };
        public Key toggleBotKey = Key.B;
        public Key jumpKey = Key.End;
        [Tooltip("혼자 테스트할 때 2팀(3P·4P)을 자동으로 저어요.")]
        public bool autoRowTeam2 = true;
        public float botInterval = .85f;
        [Range(0f, 1f)] public float botSyncChance = .8f;

        private float botTimer;
        private float botPartnerAt = -1f;

        private void Update()
        {
            if (!race || !race.Running || !race.IsSimulation) return;
            var kb = Keyboard.current;
            if (kb != null)
            {
                for (int p = 0; p < strokeKeys.Length; p++)
                    if (kb[strokeKeys[p]].wasPressedThisFrame) race.Stroke(p);
                for (int t = 0; t < sosKeys.Length; t++)
                    if (kb[sosKeys[t]].wasPressedThisFrame) race.Sos(t);
                if (kb[toggleBotKey].wasPressedThisFrame) autoRowTeam2 = !autoRowTeam2;
                if (kb[jumpKey].wasPressedThisFrame) race.JumpNearFinish();
            }
            if (autoRowTeam2) Bot();
        }

        private void Bot()
        {
            botTimer += Time.deltaTime;
            if (botPartnerAt >= 0f && botTimer >= botPartnerAt)
            {
                race.Stroke(3);
                botPartnerAt = -1f;
            }
            if (botTimer < botInterval) return;
            botTimer = 0f;
            race.Stroke(2);
            bool sync = Random.value < botSyncChance;
            botPartnerAt = sync ? Random.Range(.05f, race.syncWindow * .8f) : race.syncWindow + .25f;
        }
    }
}
