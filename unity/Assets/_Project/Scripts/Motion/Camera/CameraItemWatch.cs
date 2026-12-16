// 팀 아이템 보유 기록(ITEM 줄, 카메라 로그 재생 · 인식 문제 장면용). 게임 코드는 건드리지 않고 카메라 모듈이 경기 중 두 팀 보관함을 읽어
// 바뀐 때만 줄을 낸다. 독수리(아이템 쓰는 팀 동작)는 아이템이 있을 때만 의미가 있어서, 로그만 보고도 그 순간 팀이 아이템을 가졌는지 알게 한다.
// 줄: ITEM,팀(1 · 2),종류,아이템,보유(오래된 것부터 | 구분, 없으면 -)
//   종류 start(경기 출발 때 지금 보유) · roll(룰렛 시작 — 도는 동안 게임은 독수리를 무시) · got(룰렛 끝, 새 아이템) · used(가장 오래된 것을 씀) · set(그 밖의 변화)
using System.Collections.Generic;

namespace Noddsay.Motion
{
    public sealed class CameraItemWatch
    {
        public const string Kind = "ITEM";
        readonly List<string>[] m_Held = { new List<string>(), new List<string>() };
        readonly bool[] m_Known = new bool[2], m_Rolling = new bool[2];

        // 경기마다 새로(다음 Observe가 start 줄을 낸다)
        public void Reset()
        {
            for (var t = 0; t < 2; t++) { m_Known[t] = false; m_Rolling[t] = false; m_Held[t].Clear(); }
        }

        // team 0 · 1, held = 지금 보유(오래된 것부터), rolling = 룰렛이 도는 중. 바뀐 것이 있으면 줄 본문("ITEM," 뒤)을 emit으로
        public void Observe(int team, IReadOnlyList<string> held, bool rolling, System.Action<string> emit)
        {
            if (team < 0 || team > 1 || held == null || emit == null) return;
            var prev = m_Held[team];
            if (!m_Known[team])
            {
                m_Known[team] = true;
                Copy(held, prev);
                emit(Line(team, "start", "-", prev));
                if (rolling) emit(Line(team, "roll", "-", prev));
                m_Rolling[team] = rolling;
                return;
            }
            if (rolling && !m_Rolling[team]) emit(Line(team, "roll", "-", held));
            m_Rolling[team] = rolling;
            if (Same(held, prev)) return;
            string kind, item;
            if (held.Count > prev.Count) { kind = "got"; item = held[held.Count - 1]; }
            else if (held.Count < prev.Count) { kind = "used"; item = prev.Count > 0 ? prev[0] : "-"; }
            else { kind = "set"; item = "-"; }
            Copy(held, prev);
            emit(Line(team, kind, item, prev));
        }

        static string Line(int team, string kind, string item, IReadOnlyList<string> held)
        {
            var parts = new string[held.Count];
            for (var i = 0; i < held.Count; i++) parts[i] = held[i];
            return (team + 1) + "," + kind + "," + item + "," + (held.Count == 0 ? "-" : string.Join("|", parts));
        }

        static bool Same(IReadOnlyList<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static void Copy(IReadOnlyList<string> from, List<string> to)
        {
            to.Clear();
            for (var i = 0; i < from.Count; i++) to.Add(from[i]);
        }
    }
}
