using System;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    [CreateAssetMenu(menuName = "Noddsay/UI/Race Photo Settings")]
    public sealed class RacePhotoSettings : ScriptableObject
    {
        [Serializable] public sealed class Checkpoint
        {
            public string title;
            [Range(0, 1)] public float progress;
        }
        public Checkpoint[] checkpoints = {
            new Checkpoint { title = "급류 구간", progress = .25f },
            new Checkpoint { title = "동굴 구간", progress = .65f }
        };
        [Range(128, 1920)] public int maximumDimension = 960;
        [Min(0)] public float previewWaitSeconds = 1f;
        [Min(0)] public float noticeSeconds = 1.8f;
        public bool includeFullHeight = true;
        public string capturedNotice = "찰칵! 플레이어 사진을 찍었어요";
        public string unavailableNotice = "카메라를 연결해 주세요";
    }
}
