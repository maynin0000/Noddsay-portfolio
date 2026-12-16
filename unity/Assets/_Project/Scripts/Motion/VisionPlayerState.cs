namespace Noddsay.Motion
{
    /// <summary>보트에 실제로 적용된 입력. HUD는 이 값만 표시해요(표시용으로 따로 계산하지 않아요).</summary>
    public enum AppliedInput { None, Forward, Backward }

    /// <summary>
    /// 입력 자리(playerSlot 1~4) 하나의 게임 상태. 자리 번호가 곧 플레이어 번호라서
    /// 프레임마다 검출 순서가 바뀌어도 사람이 뒤바뀌지 않아요(자리 배정·추적은 카메라 모듈 몫).
    /// 시각은 수신 코어가 넣어 주는 단조 증가 초 단위 값이며 UnityEngine 없이도 검사할 수 있어요.
    /// </summary>
    public sealed class VisionPlayerState
    {
        public const int PlayerCount = 4;
        public const int TeamCount = 2;

        /// <summary>0=1P … 3=4P.</summary>
        public readonly int Player;
        /// <summary>계약의 playerSlot(1~4). 거울 화면 왼쪽부터.</summary>
        public int PlayerSlot => Player + 1;
        /// <summary>0=1팀(A: 1P·2P), 1=2팀(B: 3P·4P).</summary>
        public int Team => Player / 2;
        /// <summary>노는 자리로 고정: 1P·3P 왼쪽 노, 2P·4P 오른쪽 노(게임 설계 v1 §자리 배정).</summary>
        public OarSide Side => Player % 2 == 0 ? OarSide.Left : OarSide.Right;
        public string Label => PlayerSlot + "P";

        public TrackingState Tracking = TrackingState.Lost;
        public float TrackingConfidence;
        public float TrackingUpdatedAt = float.NegativeInfinity;
        /// <summary>마지막 이벤트의 로그용 sequence. v0.1에서는 수신 차단 기준으로 쓰지 않아요.</summary>
        public long LastSequence = -1;
        public RowState HeldRow = RowState.None;
        public float HeldRowSince = float.NegativeInfinity;
        public StrokeDirection LastStrokeDirection = StrokeDirection.Forward;
        public float LastStrokeAt = float.NegativeInfinity;
        public int StrokeCount;

        /// <summary>드라이버가 보트에 넣은 입력. 한 번짜리 스트로크는 AppliedIsHeld=false, RowStateChanged 유지 상태는 true.</summary>
        public AppliedInput Applied = AppliedInput.None;
        public float AppliedAt = float.NegativeInfinity;
        public bool AppliedIsHeld;

        public VisionPlayerState(int player)
        {
            if (player < 0 || player >= PlayerCount) throw new System.ArgumentOutOfRangeException(nameof(player));
            Player = player;
        }

        /// <summary>playerSlot(1~4) → 플레이어 번호(0~3). 범위 밖이면 -1.</summary>
        public static int PlayerOfSlot(int playerSlot) => playerSlot >= 1 && playerSlot <= PlayerCount ? playerSlot - 1 : -1;

        /// <summary>
        /// 입력 소스가 교체될 때: 카메라의 sequence가 처음부터 다시 시작하고,
        /// 이전 세션의 유지 입력·적용 표시·인식 상태는 모두 이전 연결 것이라 지워요. 누적 통계(StrokeCount 등)는 남겨요.
        /// </summary>
        public void ResetSignal()
        {
            LastSequence = -1;
            HeldRow = RowState.None;
            HeldRowSince = float.NegativeInfinity;
            Tracking = TrackingState.Lost;
            TrackingConfidence = 0f;
            TrackingUpdatedAt = float.NegativeInfinity;
            LastStrokeAt = float.NegativeInfinity;
            Applied = AppliedInput.None;
            AppliedAt = float.NegativeInfinity;
            AppliedIsHeld = false;
        }

        public void SetApplied(AppliedInput input, bool held, float now)
        {
            Applied = input;
            AppliedAt = now;
            AppliedIsHeld = held;
        }

        /// <summary>지금 화면에 보여줄 적용 입력: 유지 상태는 해제될 때까지, 한 번짜리 스트로크는 displaySeconds 동안.</summary>
        public AppliedInput DisplayedInput(float now, float displaySeconds)
        {
            if (Applied == AppliedInput.None) return AppliedInput.None;
            if (AppliedIsHeld) return Applied;
            return now - AppliedAt <= displaySeconds ? Applied : AppliedInput.None;
        }

        public static AppliedInput ToApplied(StrokeDirection direction) =>
            direction == StrokeDirection.Backward ? AppliedInput.Backward : AppliedInput.Forward;

        public static AppliedInput ToApplied(RowState state) =>
            state == RowState.Forward ? AppliedInput.Forward : state == RowState.Backward ? AppliedInput.Backward : AppliedInput.None;

        public static string InputLabel(AppliedInput input) =>
            input == AppliedInput.Forward ? "전진" : input == AppliedInput.Backward ? "후진" : "입력 없음";

        public static string TeamLabel(int team) => team == 0 ? "1팀" : "2팀";
        public static string TeamPlayersLabel(int team) => team == 0 ? "1P·2P" : "3P·4P";
    }
}
