// 카메라 모듈 공통 자료(UnityEngine 없이 — 규칙 · 판정을 Unity 밖 시험 프로그램에서도 같은 파일로 돌린다).
namespace Noddsay.Motion
{
    // 관절 하나: 영상 전체 기준 비율(0~1), 위가 0(MediaPipe · 실험실 판정 규칙과 같은 좌표), 보임 0~1.
    // double인 까닭: 판정 규칙을 실험실 JS(배정밀도)와 같은 계산으로 맞춰, 기준값 근처에서 결과가 갈리지 않게.
    public struct PoseLandmark
    {
        public double x, y, visibility;
    }

    // 3D 관절 하나(미터, 엉덩이 가운데 원점, MediaPipe world landmark와 같은 방향).
    public struct Joint3
    {
        public double x, y, z;
        public Joint3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
    }

    // 자리 하나의 결과. landmarks = MediaPipe 33관절, world = 3D 관절(노 젓기 판정에 씀).
    public sealed class SeatPose
    {
        public bool present;
        public readonly PoseLandmark[] landmarks = new PoseLandmark[33];
        public readonly Joint3[] world = new Joint3[33];
    }
}
