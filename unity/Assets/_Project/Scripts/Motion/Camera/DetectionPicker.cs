// 사람 찾기 후보 고르기(UnityEngine 없이 — Unity 밖 시험 프로그램에서도 같은 파일로 돌린다).
// 예전에는 칸마다 사람 찾기 결과 중 '가장 확실한(점수 높은) 한 명'만 골랐다. 플레이어를 잠깐 놓친 순간(깊이 숙이기 · 가림)
// 뒤에 선 사람이 더 또렷하면 뒷사람을 잡았고, 뒷사람으로 걸러 1초마다 다시 찾아도 또 뒷사람을 골라 그 자리 인식이 끊겼다
// (11-10 운영 10:45 강 경기 2P 약 12초 — 플레이어 크기 0.30, 잡힌 사람 0.10~0.16).
// 이제는 점수가 충분한 후보들을 같은 사람끼리 묶은 뒤, 칸 몫 안에 있는 사람 중 화면에서 가장 크게 보이는(카메라에 가장 가까운) 사람을 고른다.
// 칸 몫 안 후보가 없으면 예전처럼 점수가 가장 높은 후보(그 뒤 관절 단계가 몫 밖이면 놓는다).
// 화면보다 큰 후보(녹화 재생에서 크기가 화면 높이의 1.6~2.3배인 헛잡힘이 나왔다)는 가까운 사람으로 고르지 않는다(maxSize).
using System;
using System.Collections.Generic;

namespace Noddsay.Motion
{
    public static class DetectionPicker
    {
        // 후보 점수: 0.3 이상이면서 가장 높은 점수의 절반 이상(뭉개진 형체 · 헛잡힘을 빼려고). 같은 사람: 상자 겹침(IoU) 0.3 넘음
        public const float MinScore = 0.3f, RelativeScore = 0.5f, SameIoU = 0.3f;

        public struct Result
        {
            public int Anchor;          // 고른 후보(앵커 번호), 없으면 -1
            public int People;          // 점수가 충분한 서로 다른 사람 수
            public int InShare;         // 그중 칸 몫 안에 있는 사람 수
            public float Score, Size;   // 고른 사람의 점수 · 크기(검출기 그림 픽셀, 몸 중심 ~ 크기 기준점 거리)
            public int TopAnchor;       // 점수가 가장 높은 후보(예전 방식이 골랐을 사람)
            public float TopScore, TopSize;
            public bool ByOwner;        // 자리 주인과 가장 닮은 후보로 골랐나(S15P31A206-268). 맞는 후보가 없으면 Anchor = -1
            public int[] Ranked;        // 주인과 닮은 순서의 후보(앵커, 최대 3명) — 추적기가 같은 장면에서 다음 후보를 볼 때
            public bool Switched => Anchor >= 0 && Anchor != TopAnchor; // 예전 방식과 다른 사람을 골랐나
        }

        struct Cand
        {
            public int Anchor;
            public float Score, Cx, Cy, W, H, K1x, K1y, Size;
        }

        // scores[a] = 앵커 a의 점수(0~1), boxes[a * stride + …] = 검출기 원본 출력(가운데 x · y, 너비, 높이, 기준점 1 x · y, 기준점 2 x · y, …: 앵커 기준 검출기 그림 픽셀),
        // anchors[a, 0..1] = 앵커 가운데(0~1), detectorSize = 검출기 그림 한 변(224), inShare(x, y) = 검출기 그림 픽셀 점이 이 칸 몫 안인가,
        // maxSize = 이보다 큰(검출기 그림 픽셀) 후보는 가까운 사람으로 고르지 않음(헛잡힘).
        // ownerCost(엉덩이 x, y, 크기 — 검출기 그림 픽셀) = 자리 주인과 다른 정도(작을수록 닮음, 무한대 = 주인일 수 없음). 주면 칸 몫 · 크기 대신
        // 이 값이 가장 작은 후보를 고르고, 모두 무한대면 아무도 고르지 않는다(주인이 아닌 사람을 대신 잡지 않게, S15P31A206-268).
        public static Result Pick(float[] scores, float[] boxes, int stride, float[,] anchors, int detectorSize, Func<float, float, bool> inShare,
            bool preferNearest = true, float maxSize = float.MaxValue, Func<float, float, float, float> ownerCost = null)
        {
            var r = new Result { Anchor = -1, TopAnchor = -1 };
            if (scores == null || boxes == null || stride < 8) return r;
            var n = Math.Min(scores.Length, Math.Min(anchors.GetLength(0), boxes.Length / stride));
            var best = -1;
            for (var a = 0; a < n; a++)
                if (best < 0 || scores[a] > scores[best]) best = a;
            if (best < 0 || scores[best] < MinScore) return r;
            var cut = Math.Max(MinScore, RelativeScore * scores[best]);

            var cands = new List<Cand>();
            for (var a = 0; a < n; a++)
            {
                if (scores[a] < cut) continue;
                float ax = detectorSize * anchors[a, 0], ay = detectorSize * anchors[a, 1];
                var o = a * stride;
                float k1x = ax + boxes[o + 4], k1y = ay + boxes[o + 5], k2x = ax + boxes[o + 6], k2y = ay + boxes[o + 7];
                cands.Add(new Cand
                {
                    Anchor = a, Score = scores[a], Cx = ax + boxes[o], Cy = ay + boxes[o + 1], W = Math.Abs(boxes[o + 2]), H = Math.Abs(boxes[o + 3]),
                    K1x = k1x, K1y = k1y, Size = (float)Math.Sqrt((k2x - k1x) * (k2x - k1x) + (k2y - k1y) * (k2y - k1y)),
                });
            }
            cands.Sort((x, y) => y.Score.CompareTo(x.Score));
            var people = new List<Cand>(); // 같은 사람끼리 묶어 점수가 가장 높은 것만
            foreach (var c in cands)
            {
                var same = false;
                foreach (var p in people)
                    if (IoU(c, p) > SameIoU) { same = true; break; }
                if (!same) people.Add(c);
            }

            var top = people[0];
            r.TopAnchor = top.Anchor;
            r.TopScore = top.Score;
            r.TopSize = top.Size;
            r.People = people.Count;
            var pick = -1;
            for (var i = 0; i < people.Count; i++)
            {
                if (inShare != null && !inShare(people[i].K1x, people[i].K1y)) continue;
                r.InShare++;
                if (people[i].Size > maxSize) continue;
                if (pick < 0 || people[i].Size > people[pick].Size) pick = i;
            }
            var chosen = !preferNearest || pick < 0 ? top : people[pick];
            if (ownerCost != null)
            {
                r.ByOwner = true;
                var ranked = new List<(float cost, int i)>();
                for (var i = 0; i < people.Count; i++)
                {
                    var c = ownerCost(people[i].K1x, people[i].K1y, people[i].Size);
                    if (!float.IsPositiveInfinity(c)) ranked.Add((c, i));
                }
                if (ranked.Count == 0) return r; // 주인과 맞는 후보 없음: 비워 둔다
                ranked.Sort((a, b) => a.cost.CompareTo(b.cost));
                r.Ranked = new int[Math.Min(3, ranked.Count)];
                for (var k = 0; k < r.Ranked.Length; k++) r.Ranked[k] = people[ranked[k].i].Anchor;
                chosen = people[ranked[0].i];
            }
            r.Anchor = chosen.Anchor;
            r.Score = chosen.Score;
            r.Size = chosen.Size;
            return r;
        }

        static float IoU(Cand a, Cand b)
        {
            float ax0 = a.Cx - a.W / 2, ax1 = a.Cx + a.W / 2, ay0 = a.Cy - a.H / 2, ay1 = a.Cy + a.H / 2;
            float bx0 = b.Cx - b.W / 2, bx1 = b.Cx + b.W / 2, by0 = b.Cy - b.H / 2, by1 = b.Cy + b.H / 2;
            var iw = Math.Max(0, Math.Min(ax1, bx1) - Math.Max(ax0, bx0));
            var ih = Math.Max(0, Math.Min(ay1, by1) - Math.Max(ay0, by0));
            var inter = iw * ih;
            var union = a.W * a.H + b.W * b.H - inter;
            return union > 0 ? inter / union : 0;
        }
    }
}
