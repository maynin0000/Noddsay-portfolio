// 웃음 하이라이트 재생: 한 팀의 하이라이트(Highlight)를 텍스처 하나(Texture)에 이어서 튼다 — 결과 화면 RawImage.texture에 그대로 넣으면 된다.
//   화면은 그 팀 쪽 절반(게임 화면처럼 거울: 1팀 = 왼쪽 절반, 2팀 = 오른쪽 절반), 클립 사이는 바로 넘김, 끝나면 처음부터 다시(Loop).
//   장면 시각대로 틀어서(웹캠 장면 간격 그대로) 실제 빠르기와 같다. JPG는 보여 줄 장면만 그때 푼다(한 장 약 3ms).
// 보통은 CameraMotionSource.PlayHighlight(팀)으로 쓴다. 다른 곳에서 쓰려면 아무 GameObject에 붙이고 Play(하이라이트).
using System;
using UnityEngine;

namespace Noddsay.Motion
{
    public sealed class HighlightPlayer : MonoBehaviour
    {
        Highlight m_Hl;
        Texture2D m_Decoded;
        RenderTexture m_Rt;
        int m_Clip, m_Frame = -1, m_Shown = -1, m_ShownClip = -1;
        double m_ClipTime; // 지금 클립 안에서 흐른 시간(초)

        public Highlight Current => m_Hl;
        public bool IsPlaying { get; private set; }
        public bool Loop { get; set; } = true;
        public Texture Texture => m_Rt;           // 재생 화면(Play 전에는 null)
        public event Action Finished;             // Loop가 꺼져 있을 때 끝까지 틀면

        // 한 팀의 하이라이트를 처음부터 튼다. 틀 장면이 없으면 false(Texture도 비움).
        public bool Play(Highlight highlight, bool loop = true)
        {
            Stop();
            if (highlight == null || highlight.Clips.Count == 0 || highlight.Clips[0].Frames.Count == 0) return false;
            m_Hl = highlight;
            Loop = loop;
            m_Clip = 0;
            m_ClipTime = 0;
            m_Frame = 0;
            IsPlaying = true;
            Show();
            return true;
        }

        // 멈추고 재생 화면 · 풀어 둔 그림을 놓는다(하이라이트 자체는 그대로)
        public void Stop()
        {
            IsPlaying = false;
            m_Hl = null;
            m_Shown = m_ShownClip = -1;
            if (m_Rt != null) { m_Rt.Release(); Kill(m_Rt); m_Rt = null; }
            if (m_Decoded != null) { Kill(m_Decoded); m_Decoded = null; }
        }

        static void Kill(UnityEngine.Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); } // 에디터 시험에서도 쓰려고

        void Update() => Advance(Time.unscaledDeltaTime);
        void OnDestroy() => Stop();

        // 시간을 seconds만큼 흘린다(Update가 부름. 시험 · 저장할 때는 직접 불러 장면을 하나씩 넘길 수 있다)
        public void Advance(float seconds)
        {
            if (!IsPlaying || m_Hl == null) return;
            m_ClipTime += seconds;
            while (true)
            {
                var clip = m_Hl.Clips[m_Clip];
                var t = clip.StartMs + m_ClipTime * 1000;
                // 지금 시각에 보여 줄 장면: 시각이 지난 장면 중 마지막
                while (m_Frame + 1 < clip.Frames.Count && clip.Frames[m_Frame + 1].TimeMs <= t) m_Frame++;
                if (t <= clip.EndMs + FrameGap(clip)) break;
                // 다음 클립으로(넘친 시간은 이어서)
                m_ClipTime -= (clip.EndMs - clip.StartMs) / 1000.0 + FrameGap(clip) / 1000.0;
                m_Clip++;
                m_Frame = 0;
                if (m_Clip >= m_Hl.Clips.Count)
                {
                    if (!Loop) { m_Clip = m_Hl.Clips.Count - 1; m_Frame = m_Hl.Clips[m_Clip].Frames.Count - 1; IsPlaying = false; Show(); Finished?.Invoke(); return; }
                    m_Clip = 0;
                }
            }
            Show();
        }

        // 마지막 장면도 앞 장면들과 같은 간격만큼 보여 준다
        static double FrameGap(HighlightClip c) => c.Frames.Count > 1 ? (c.EndMs - c.StartMs) / (c.Frames.Count - 1) : 33;

        void Show()
        {
            if (m_Shown == m_Frame && m_ShownClip == m_Clip) return;
            var clip = m_Hl.Clips[m_Clip];
            if (m_Decoded == null) m_Decoded = new Texture2D(2, 2, TextureFormat.RGB24, false);
            m_Decoded.LoadImage(clip.Frames[m_Frame].Jpg);
            int w = m_Decoded.width / 2, h = m_Decoded.height;
            if (m_Rt == null || m_Rt.width != w || m_Rt.height != h)
            {
                if (m_Rt != null) { m_Rt.Release(); Kill(m_Rt); }
                m_Rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = $"Highlight {m_Hl.Team + 1}팀" };
            }
            // 거울(좌우 뒤집기) + 그 팀 절반: 거울 화면 왼쪽 절반(1팀) = 원본 오른쪽 절반, 오른쪽 절반(2팀) = 원본 왼쪽 절반
            Graphics.Blit(m_Decoded, m_Rt, new Vector2(-0.5f, 1f), new Vector2(m_Hl.Team == 0 ? 1f : 0.5f, 0f));
            m_Shown = m_Frame;
            m_ShownClip = m_Clip;
        }
    }
}
