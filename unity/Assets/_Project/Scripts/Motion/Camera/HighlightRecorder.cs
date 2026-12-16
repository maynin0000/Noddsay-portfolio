// 웃음 하이라이트: 경기 동안 웹캠 장면을 JPG로 최근 8초만 들고 있다가, 플레이어들이 웃은 '웃음 덩어리'마다 가장 크게 웃은 때 앞뒤 3초를 후보로 떼어 두고,
// 경기가 끝나면 가장 크게 웃은 순간 4개로 2초 · 3초 · 2초 · 3초(최대 10초)를 만든다. 영상은 메모리에만 있다(파일로 남기지 않음, 다음 경기 시작 때 지움).
//   팀마다 따로 본다(1팀 1P · 2P, 2팀 3P · 4P). 웃음 합 = 그 팀 두 사람 웃음 점수(SmileScorer, 0~1) 합, SmileOn 이상이면 웃는 중.
//   웃음 덩어리 = 웃는 순간이 1초 안으로 이어진 묶음. 점수 = 덩어리의 가장 큰 웃음 합(그때 둘 다 웃었으면 +0.5 — 같이 웃은 장면 먼저).
//   고르기: 팀마다 따로 10초 — 그 팀 후보 중 점수 순으로, 이미 고른 순간과 6초 이상 떨어진 것만 4개 → 시간 순서로 2초 · 3초 · 2초 · 3초,
//   가장 크게 웃은 때 앞 60% · 뒤 40%. 장면은 화면 전체(재생 · 저장할 때 그 팀 쪽 절반을 보여 줌).
//   (2026-11-05 녹화로 두 방식을 비교해 사용자가 고름: 웃기 전 상황까지 길게 3개보다, 짧게 자주 바뀌는 4개가 더 재밌었음)
// 게임 쪽 부담: 장면마다 웹캠을 800px 이하로 줄여 GPU에서 비동기로 읽고(AsyncGPUReadback), JPG 압축은 별도 스레드. 메모리는 최근 8초 + 후보 10개(약 50MB 이하).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Noddsay.Motion
{
    // 장면 하나(웹캠 원본 방향, 거울 아님, 위아래 바로 선 JPG)
    public readonly struct HighlightFrame
    {
        public readonly double TimeMs;
        public readonly byte[] Jpg;
        public HighlightFrame(double timeMs, byte[] jpg) { TimeMs = timeMs; Jpg = jpg; }
    }

    // 클립 하나: 장면들(시간 순서, 화면 전체), 클립 구간, 웃은 팀(0 = 1팀 1P · 2P, 1 = 2팀 3P · 4P), 가장 크게 웃은 때와 그때 점수,
    // 웃은 자리(비트, 1P = 1 · 2P = 2 · 3P = 4 · 4P = 8)
    public sealed class HighlightClip
    {
        public double StartMs, EndMs, PeakMs;
        public int Team;
        public float Peak;
        public int Smilers;
        public List<HighlightFrame> Frames = new();
        public double Seconds => (EndMs - StartMs) / 1000.0;
    }

    // 한 팀의 하이라이트(최대 10초). 경기 하나에 팀마다 하나(Highlight[2], 0 = 1팀 · 1 = 2팀). Clips가 비면 그 팀은 웃은 순간이 없었던 것.
    public sealed class Highlight
    {
        public int Team;
        public readonly List<HighlightClip> Clips = new();
        public double Seconds { get { double s = 0; foreach (var c in Clips) s += c.Seconds; return s; } }
        public int FrameCount { get { var n = 0; foreach (var c in Clips) n += c.Frames.Count; return n; } }
    }

    public sealed class HighlightRecorder : IDisposable
    {
        public const float SmileOn = 0.6f, SmilerOn = 0.5f;
        const float TogetherBonus = 0.5f;
        static readonly double[] ClipMs = { 2000, 3000, 2000, 3000 };          // 고른 순간(시간 순서)마다 길이
        const double Before = 0.6, JoinMs = 1000, SeparateMs = 6000;            // 가장 크게 웃은 때 앞 60%, 덩어리 잇기 1초, 순간끼리 6초 이상
        const double PeakPreMs = 1800, PeakPostMs = 1200;                       // 후보로 떼어 두는 구간(가장 긴 3초 클립의 앞 60% · 뒤 40%)
        const double BufferMs = 8000, EncodeLagMs = 300;
        const int MaxCandidates = 6, MaxWidth = 800, Quality = 80, MaxPending = 8; // 후보는 팀마다 6개

        sealed class Episode
        {
            public int Team;
            public double LastOn, PeakT;
            public float Peak;
            public int Smilers;
            public List<HighlightFrame> PeakFrames; // 가장 크게 웃은 때 앞뒤를 지나가기 전에 떼어 둔 것
        }

        struct Raw { public double t; public byte[] rgba; public int w, h; }

        readonly List<HighlightFrame> m_Ring = new();
        readonly object m_Lock = new();
        readonly List<HighlightClip>[] m_Candidates = { new(), new() }; // 팀마다(한 팀이 많이 웃어도 다른 팀 후보가 밀리지 않게)
        readonly Queue<(AsyncGPUReadbackRequest req, double t, int w, int h)> m_Pending = new();
        readonly BlockingCollection<Raw> m_Encode = new(new ConcurrentQueue<Raw>(), 30);
        readonly ConcurrentBag<byte[]> m_Pool = new();
        readonly Thread m_Thread;
        RenderTexture m_Rt;
        readonly Episode[] m_Cur = new Episode[2]; // 팀마다 지금 웃는 덩어리

        public bool Recording { get; private set; }
        public Highlight[] Last { get; private set; } // 팀마다(0 = 1팀 · 1 = 2팀), 경기 끝에 고름
        public int Dropped { get; private set; } // 밀려서 못 담은 장면 수(기록용)
        public Action<string> Log;               // 기록용(카메라 인식 로그 HL 줄)

        public HighlightRecorder()
        {
            m_Thread = new Thread(EncodeLoop) { IsBackground = true, Name = "HighlightEncode" };
            m_Thread.Start();
        }

        // 경기 출발: 지난 하이라이트 · 후보를 지우고 새로 담기 시작
        public void Begin()
        {
            Clear();
            Last = null;
            Dropped = 0;
            Recording = true;
            Log?.Invoke("begin");
        }

        void Clear()
        {
            lock (m_Lock) m_Ring.Clear();
            m_Candidates[0].Clear();
            m_Candidates[1].Clear();
            m_Pending.Clear();
            m_Cur[0] = m_Cur[1] = null;
        }

        // 경기 끝: 담기를 멈추고 하이라이트를 고른다(Last). 웃는 중이던 덩어리도 지금까지 담긴 장면으로 넣는다.
        public Highlight[] End(double nowMs)
        {
            if (!Recording) return Last;
            Recording = false;
            DrainPending(true);
            Thread.Sleep(50); // 압축 중인 마지막 장면들
            for (var team = 0; team < 2; team++)
                if (m_Cur[team] != null) Close(m_Cur[team], true);
            Last = new[] { Select(0), Select(1) };
            Clear();
            Log?.Invoke($"end,{Last[0].Clips.Count},{Last[0].Seconds:0.0},{Last[1].Clips.Count},{Last[1].Seconds:0.0},{Dropped}");
            return Last;
        }

        // 경기를 그만둠(결과 없음): 담은 것을 버린다
        public void Cancel()
        {
            Recording = false;
            Clear();
        }

        // 웹캠 새 장면마다(카메라 모듈 Update). smile[자리 - 1] = 그 자리 플레이어 웃음 점수(0~1, 못 봤으면 음수).
        public void AddFrame(Texture cam, bool flipY, double tMs, IReadOnlyList<float> smile)
        {
            if (!Recording) return;
            DrainPending(false);
            Capture(cam, flipY, tMs);
            lock (m_Lock)
                while (m_Ring.Count > 0 && m_Ring[0].TimeMs < tMs - BufferMs) m_Ring.RemoveAt(0);
            for (var team = 0; team < 2; team++)
            {
                float sum = 0;
                var smilers = 0;
                for (var k = 0; k < 2; k++)
                {
                    var slot = team * 2 + k + 1;
                    var s = smile[slot - 1];
                    if (s > 0) sum += s;
                    if (s >= SmilerOn) smilers |= 1 << (slot - 1);
                }
                Track(team, tMs, sum, smilers);
            }
        }

        // ---- 장면 담기: 줄여서 GPU에서 비동기로 읽고, 다 읽힌 것부터 압축 스레드로 ----
        void Capture(Texture cam, bool flipY, double tMs)
        {
            if (m_Pending.Count >= MaxPending) { Dropped++; return; }
            var w = Mathf.Min(MaxWidth, cam.width);
            var h = Mathf.RoundToInt(cam.height * (w / (float)cam.width)) & ~1;
            if (m_Rt == null || m_Rt.width != w || m_Rt.height != h)
            {
                if (m_Rt != null) m_Rt.Release();
                m_Rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            }
            // 위아래 바로 세운다(웹캠이 뒤집혀 오면 뒤집음). 좌우는 원본 그대로(재생할 때 거울로 보여 줌).
            Graphics.Blit(cam, m_Rt, new Vector2(1, flipY ? -1 : 1), new Vector2(0, flipY ? 1 : 0));
            m_Pending.Enqueue((AsyncGPUReadback.Request(m_Rt, 0, TextureFormat.RGBA32), tMs, w, h));
        }

        void DrainPending(bool wait)
        {
            while (m_Pending.Count > 0)
            {
                var (req, t, w, h) = m_Pending.Peek();
                if (!req.done)
                {
                    if (!wait) return;
                    req.WaitForCompletion();
                }
                m_Pending.Dequeue();
                if (req.hasError) { Dropped++; continue; }
                var data = req.GetData<byte>();
                if (!m_Pool.TryTake(out var buf) || buf.Length != data.Length) buf = new byte[data.Length];
                NativeArray<byte>.Copy(data, buf, data.Length);
                if (!m_Encode.TryAdd(new Raw { t = t, rgba = buf, w = w, h = h })) { m_Pool.Add(buf); Dropped++; }
            }
        }

        void EncodeLoop()
        {
            foreach (var r in m_Encode.GetConsumingEnumerable())
            {
                try
                {
                    var jpg = ImageConversion.EncodeArrayToJPG(r.rgba, GraphicsFormat.R8G8B8A8_SRGB, (uint)r.w, (uint)r.h, 0, Quality);
                    lock (m_Lock)
                    {
                        // 시간 순서를 지킨다(GPU 읽기는 순서대로 끝나서 대개 맨 뒤)
                        var i = m_Ring.Count;
                        while (i > 0 && m_Ring[i - 1].TimeMs > r.t) i--;
                        m_Ring.Insert(i, new HighlightFrame(r.t, jpg));
                    }
                }
                catch (Exception) { }
                finally { m_Pool.Add(r.rgba); }
            }
        }

        List<HighlightFrame> Copy(double from, double to)
        {
            var list = new List<HighlightFrame>();
            lock (m_Lock)
                foreach (var f in m_Ring)
                    if (f.TimeMs >= from && f.TimeMs <= to) list.Add(f);
            return list;
        }

        // ---- 팀마다 웃음 덩어리 → 후보 ----
        void Track(int team, double t, float sum, int smilers)
        {
            var cur = m_Cur[team];
            if (cur != null && t - cur.LastOn > JoinMs && cur.PeakFrames != null)
            {
                Close(cur, false); // 웃음이 1초 넘게 끊겼다: 한 덩어리 끝
                cur = m_Cur[team] = null;
            }
            if (sum >= SmileOn)
            {
                var score = sum + (Bits(smilers) >= 2 ? TogetherBonus : 0);
                if (cur == null) cur = m_Cur[team] = new Episode { Team = team, LastOn = t, PeakT = t, Peak = score, Smilers = smilers };
                else
                {
                    cur.LastOn = t;
                    cur.Smilers |= smilers;
                    if (score > cur.Peak) { cur.Peak = score; cur.PeakT = t; cur.PeakFrames = null; }
                }
            }
            if (cur == null) return;
            // 가장 크게 웃은 때 앞뒤 3초가 다 담기면 떼어 둔다(최근 8초만 들고 있어서). 더 크게 웃으면 다시 뗀다.
            if (cur.PeakFrames == null && t >= cur.PeakT + PeakPostMs + EncodeLagMs)
                cur.PeakFrames = Copy(cur.PeakT - PeakPreMs, cur.PeakT + PeakPostMs);
        }

        static int Bits(int v) { var n = 0; for (; v != 0; v &= v - 1) n++; return n; }

        void Close(Episode e, bool atEnd)
        {
            var frames = e.PeakFrames ?? Copy(e.PeakT - PeakPreMs, e.PeakT + PeakPostMs); // 경기 끝에 웃는 중이었으면 지금 있는 장면으로
            if (frames.Count < 10) return; // 장면이 거의 없음(막 시작함 · 밀림)
            var clip = new HighlightClip { StartMs = frames[0].TimeMs, EndMs = frames[^1].TimeMs, PeakMs = e.PeakT, Team = e.Team, Peak = e.Peak, Smilers = e.Smilers, Frames = frames };
            var list = m_Candidates[e.Team];
            list.Add(clip);
            list.Sort((a, b) => b.Peak.CompareTo(a.Peak));
            if (list.Count > MaxCandidates) list.RemoveAt(list.Count - 1);
            Log?.Invoke($"cand,{e.Team + 1},{clip.StartMs / 1000:0.00},{clip.EndMs / 1000:0.00},{clip.Peak:0.00},{clip.Smilers}{(atEnd ? ",atEnd" : "")}");
        }

        // ---- 경기 끝: 한 팀의 10초 — 그 팀 후보 중 점수 순으로 6초 이상 떨어진 순간 4개 → 시간 순서로 2초 · 3초 · 2초 · 3초 ----
        Highlight Select(int team)
        {
            var picked = new List<HighlightClip>();
            foreach (var c in m_Candidates[team]) // 이미 점수 높은 순
            {
                if (picked.Exists(o => Math.Abs(o.PeakMs - c.PeakMs) < SeparateMs)) continue;
                picked.Add(c);
                if (picked.Count == ClipMs.Length) break;
            }
            picked.Sort((a, b) => a.PeakMs.CompareTo(b.PeakMs));
            var hl = new Highlight { Team = team };
            for (var i = 0; i < picked.Count; i++)
            {
                var c = picked[i];
                double s = c.PeakMs - ClipMs[i] * Before, z = s + ClipMs[i];
                var frames = c.Frames.FindAll(f => f.TimeMs >= s && f.TimeMs <= z);
                if (frames.Count == 0) continue;
                hl.Clips.Add(new HighlightClip { StartMs = frames[0].TimeMs, EndMs = frames[^1].TimeMs, PeakMs = c.PeakMs, Team = team, Peak = c.Peak, Smilers = c.Smilers, Frames = frames });
            }
            return hl;
        }

        public void Dispose()
        {
            Recording = false;
            m_Encode.CompleteAdding();
            m_Thread.Join(500);
            if (m_Rt != null) m_Rt.Release();
            m_Rt = null;
        }
    }
}
