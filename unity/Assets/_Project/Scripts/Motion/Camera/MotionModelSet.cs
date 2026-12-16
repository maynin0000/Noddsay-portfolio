// 관절 인식 모델 묶음(Resources/Models/MotionModels.asset). 게임을 켤 때 맵 장면 없이도 모델을 읽어 미리 데우려고(CameraWarm.Prewarm) 둔다.
// 맵 장면의 CameraMotionSource가 참조하는 것과 같은 모델 파일이어야 이어 쓴다(PoseWorkers.Matches).
using Unity.InferenceEngine;
using UnityEngine;

namespace Noddsay.Motion
{
    [CreateAssetMenu(fileName = "MotionModels", menuName = "noddsay/Motion Model Set")]
    public sealed class MotionModelSet : ScriptableObject
    {
        public const string ResourcePath = "Models/MotionModels";
        public ModelAsset poseDetector;
        public ModelAsset poseLandmarker;
    }
}
