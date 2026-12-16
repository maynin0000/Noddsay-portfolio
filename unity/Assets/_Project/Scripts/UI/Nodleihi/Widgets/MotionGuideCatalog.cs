using System;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Presentation vocabulary only. Obstacles and events decide when a motion is requested.</summary>
    [CreateAssetMenu(menuName = "noddsay/UI/Motion Guide Catalog")]
    public sealed class MotionGuideCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public MotionCode motion;
            public string title;
            [TextArea] public string instruction;
            public bool isPaired;
            [Tooltip("When several requests target one team, the highest priority is shown first.")]
            public int priority;
            [Tooltip("Optional transparent animation views, played in order. Empty keeps the vector fallback.")]
            public MotionGuideAnimationClip[] animations;

            public Entry(MotionCode motion, string title, string instruction, bool isPaired, int priority)
            {
                this.motion = motion; this.title = title; this.instruction = instruction;
                this.isPaired = isPaired; this.priority = priority;
            }
        }

        public Entry[] entries = CreateDefaults();

        public bool TryGet(MotionCode motion, out Entry entry)
        {
            if (entries != null)
                foreach (var item in entries)
                    if (item != null && item.motion == motion) { entry = item; return true; }
            entry = null;
            return false;
        }

        public static Entry[] CreateDefaults() => new[]
        {
            new Entry(MotionCode.EscapeX, "탈출 X", "두 팔을 가슴 앞에서 X로 교차해 주세요", false, 100),
            new Entry(MotionCode.CrocClap, "악어 박수", "팔을 위아래로 벌렸다가 짝! 모아 주세요", false, 90),
            new Entry(MotionCode.DodgeLeft, "왼쪽으로 피하기", "몸을 왼쪽으로 기울여 주세요", false, 80),
            new Entry(MotionCode.DodgeRight, "오른쪽으로 피하기", "몸을 오른쪽으로 기울여 주세요", false, 80),
            new Entry(MotionCode.Bow, "숙이기", "상체를 앞으로 숙여 주세요", false, 80),
            new Entry(MotionCode.CircleO, "O 만들기", "두 팔로 머리 위에 동그라미를 만들어 주세요", false, 50),
            new Entry(MotionCode.Eagle, "독수리", "팔꿈치를 벌리고 손끝을 바깥으로 꺾어 들어 주세요", false, 50),
            new Entry(MotionCode.Peek, "눈 가리기", "두 손으로 눈을 가려 주세요", false, 50),
            new Entry(MotionCode.Hula, "울라울라", "둘이 함께 팔을 앞으로 들고 흔들어 주세요", true, 60),
            new Entry(MotionCode.Surprise, "상상도 못한 정체", "한 팔은 위로, 다른 팔은 아래로 꺾어 주세요", true, 60),
            new Entry(MotionCode.Patmat, "패트와 매트", "둘 다 팔을 곧게 뻗어 주먹을 맞대 주세요", true, 60),
            new Entry(MotionCode.Fusion, "퓨전", "기울이며 위아래 손을 모두 맞대 주세요", true, 60),
            new Entry(MotionCode.Tada, "짜란", "그림처럼 두 사람의 서로 다른 자세를 따라 해요", true, 60)
        };
    }
}
