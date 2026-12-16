namespace Noddsay.UI.Flow
{
    /// <summary>MVP 3차 화면 흐름 순서. 숫자는 와이어프레임 보드 번호와 같아요.</summary>
    public enum FlowScreenId
    {
        Splash = 0,          // 00 스플래시
        Title = 1,           // 01 타이틀
        Login = 2,           // 02 로그인
        Signup = 3,          // 03 회원가입
        CharacterSelect = 4, // 04 / 04-1 캐릭터 선택
        MapSelect = 5,       // 05 맵 선택
        MotionCheck = 6,     // 06 카메라 및 모션 연결 확인
        Race = 7,            // 07 게임 플레이
        Result = 8           // 08 결과
    }
}
