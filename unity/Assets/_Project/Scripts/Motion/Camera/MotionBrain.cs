// 4자리 · 2팀 판정을 한 장면씩 함께 돌린다(UnityEngine 없이). 실험실 4명 인식 시험(people-test.mjs judgeMoves · judgeRowing)과 같은 흐름:
//   자리마다 혼자 동작(MoveJudge: 탈출 X 포함) → 팀마다 두 명 동작(PairJudge) → 자리마다 노 젓기(RowingLive, 그 사람 혼자 동작이나 그 팀 두 명 동작이 켜져 있으면 안 함).
// 판정기는 요청과 상관없이 늘 돈다(켜지기까지 0.4~1초 쌓아 봐야 해서). 무엇을 게임에 알릴지는 CameraMotionCore가 요청을 보고 정한다.
// 자리: Seats[i] = 원본 영상 왼쪽부터 i번째 칸 = 화면(거울) 4 - i번 자리. 1팀(A) = 1P · 2P, 2팀(B) = 3P · 4P.
namespace Noddsay.Motion
{
    public sealed class MotionBrain
    {
        public const int Seats = 4;
        // 팀마다 pairs.mjs A(원본 영상 왼쪽 사람) · B(오른쪽 사람) 칸: 1팀 = 2P(칸 2) · 1P(칸 3), 2팀 = 4P(칸 0) · 3P(칸 1)
        static readonly int[][] k_TeamTiles = { new[] { 2, 3 }, new[] { 0, 1 } };

        readonly RowingModel m_Model;
        readonly MoveJudge[] m_Solo = new MoveJudge[Seats];
        readonly PairJudge[] m_Pair = { new(), new() };
        readonly RowingLive[] m_Row = new RowingLive[Seats];
        readonly PoseLandmark[][] m_Lm = new PoseLandmark[Seats][];
        readonly Joint3[][] m_World = new Joint3[Seats][];

        // thresholds: 한 사람 동작 기준값(null = 기본값. 재생 벤치 · 그림자 판정만 다른 묶음을 준다, S15P31A206-258)
        public MotionBrain(RowingModel model, MoveThresholds thresholds = null)
        {
            m_Model = model;
            for (var i = 0; i < Seats; i++)
            {
                m_Solo[i] = new MoveJudge(thresholds);
                m_Row[i] = new RowingLive(model);
            }
        }

        public static int TileOfSlot(int slot) => Seats - slot;   // 1P = 칸 3 … 4P = 칸 0
        public static int SlotOfTile(int tile) => Seats - tile;
        public static int TeamOfSlot(int slot) => (slot - 1) / 2; // 0 = A, 1 = B
        public static int PairSlot(int team, int person) => SlotOfTile(k_TeamTiles[team][person]); // 두 사람 판정(PairJudge)의 A(0) · B(1)가 몇 P인가

        public bool Present(int slot) => m_Lm[TileOfSlot(slot)] != null;
        public MoveJudge Solo(int slot) => m_Solo[TileOfSlot(slot)];
        public PairJudge Pair(int team) => m_Pair[team];
        public RowDir Row(int slot) => m_Row[TileOfSlot(slot)].Current;
        public RowingLive RowJudge(int slot) => m_Row[TileOfSlot(slot)]; // 기록 · 조정용(확률 · 움직임 크기)
        public PoseLandmark[] Landmarks(int slot) => m_Lm[TileOfSlot(slot)];

        // 이 자리 노 젓기 판정을 처음부터(사람을 놓쳤다 다시 잡았을 때 놓치기 전 움직임으로 젓기를 이어 가지 않게)
        public void ResetRowing(int slot) => m_Row[TileOfSlot(slot)] = new RowingLive(m_Model);

        // 한 장면. tMs = 그 장면을 받은 시각(ms), seats = 원본 영상 왼쪽부터 4칸(present가 false면 사람 없음), ar = 영상 세로 ÷ 가로.
        public void Step(double tMs, SeatPose[] seats, double ar)
        {
            for (var i = 0; i < Seats; i++)
            {
                var s = seats[i];
                m_Lm[i] = s != null && s.present ? s.landmarks : null;
                m_World[i] = s != null && s.present ? s.world : null;
                m_Solo[i].Step(tMs, m_Lm[i], ar);
            }
            for (var k = 0; k < 2; k++)
            {
                int a = k_TeamTiles[k][0], b = k_TeamTiles[k][1];
                m_Pair[k].Step(tMs, m_Lm[a], m_Lm[b], ar, m_Solo[a].On[(int)MoveKind.Surprise], m_Solo[b].On[(int)MoveKind.Surprise]);
            }
            for (var i = 0; i < Seats; i++)
            {
                var busy = m_Solo[i].Any || m_Pair[TeamOfSlot(SlotOfTile(i))].Any;
                m_Row[i].Step(tMs, m_Lm[i], m_World[i], busy);
            }
        }
    }
}
