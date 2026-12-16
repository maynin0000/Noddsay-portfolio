using System;
using System.Collections.Generic;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    public sealed class SmileClip
    {
        public readonly Color32[][] Frames;
        public readonly int Width, Height, FramesPerSecond, PlayerSlot;
        public int TeamIndex => (PlayerSlot - 1) / 2;
        public float Duration => Frames.Length/(float)FramesPerSecond;
        internal SmileClip(List<Color32[]> frames,int width,int height,int fps,int player)
        { Frames=frames.ToArray();Width=width;Height=height;FramesPerSecond=fps;PlayerSlot=player; }
    }

    /// <summary>Bounded, memory-only pre/post-roll from the existing shared feed. Never opens a camera.</summary>
    public sealed class SmileShutterRecorder : MonoBehaviour
    {
        public SmileShutterSettings settings;
        private VisionInputRouter router;
        private VisionCameraFeed feed;
        private ISmileSource source;
        private readonly Queue<Color32[]> preRoll=new Queue<Color32[]>();
        private readonly List<SmileClip> clips=new List<SmileClip>();
        private sealed class PendingCapture
        {
            public List<Color32[]> frames;
            public int player;
            public Rect region;
            public double until;
        }
        private readonly PendingCapture[] pending=new PendingCapture[VisionInputRouter.TeamCount];
        private readonly double[] readyAt=new double[VisionInputRouter.TeamCount];
        private int width,height;
        private double nextFrame;
        private bool recording;
        public IReadOnlyList<SmileClip> Clips=>clips;
        public event Action ClipAdded;

        public void Begin(VisionInputRouter input,VisionCameraFeed sharedFeed)
        {
            Clear();router=input;feed=sharedFeed;recording=true;nextFrame=0;Array.Clear(readyAt,0,readyAt.Length);Bind();
        }
        public void Stop()
        {
            recording=false;Unbind();for(int team=0;team<pending.Length;team++)FinishPending(team);preRoll.Clear();router=null;feed=null;
        }
        public void Clear() { Stop();clips.Clear();Array.Clear(pending,0,pending.Length);width=height=0; }
        private void Bind()
        {
            var current=router ? router.Source as ISmileSource : null;
            if(ReferenceEquals(current,source))return;
            Unbind();source=current;if(source!=null)source.SmileDetected+=OnSmile;
        }
        private void Unbind(){if(source!=null)source.SmileDetected-=OnSmile;source=null;}
        private void OnSmile(SmileEvent e)=>ReportSmile(e.PlayerSlot,e.Confidence);

        /// <summary>Alternate UnityEvent entry point for the AI adapter. Must be called on the main thread.</summary>
        public bool ReportSmile(int playerSlot,float confidence)
        {
            double now=Time.realtimeSinceStartupAsDouble;
            if(!recording||!settings||!feed||!feed.Current||playerSlot<1||playerSlot>4||float.IsNaN(confidence)
                ||float.IsInfinity(confidence)||preRoll.Count==0||confidence<settings.minimumConfidence)return false;
            int team=(playerSlot-1)/2,count=0;foreach(var clip in clips)if(clip.TeamIndex==team)count++;
            if(pending[team]!=null||now<readyAt[team]||count>=settings.maximumClips)return false;
            Rect region=router?router.TeamRegionMirrorView(team):new Rect(team*.5f,0,.5f,1);
            region=Rect.MinMaxRect(Mathf.Max(region.xMin,team*.5f),0,Mathf.Min(region.xMax,(team+1)*.5f),1);
            if(region.width<=0)return false;
            pending[team]=new PendingCapture{frames=new List<Color32[]>(preRoll),player=playerSlot,region=region,until=now+settings.secondsAfter};
            readyAt[team]=now+settings.captureInterval;return true;
        }
        private void Update()
        {
            if(!recording||!settings)return;
            Bind();double now=Time.realtimeSinceStartupAsDouble;
            for(int team=0;team<pending.Length;team++)if(pending[team]!=null&&now>=pending[team].until)FinishPending(team);
            if(clips.Count>=settings.maximumClips*VisionInputRouter.TeamCount||now<nextFrame)return;
            nextFrame=now+1.0/Mathf.Max(1,settings.framesPerSecond);
            if(!feed||!feed.Current){preRoll.Clear();return;}
            Texture2D shot=null;
            try
            {
                shot=PlayerPhotoCapture.Capture(feed.Current,new Rect(0,0,1,1),feed.IsMirrored,settings.maximumDimension);
                if(!shot)return;
                if(width!=shot.width||height!=shot.height)
                {
                    // Device/resolution changes must never mix incompatible frames in a GIF.
                    preRoll.Clear();Array.Clear(pending,0,pending.Length);width=shot.width;height=shot.height;
                }
                var pixels=shot.GetPixels32();
                foreach(var capture in pending)if(capture!=null)capture.frames.Add(pixels);
                preRoll.Enqueue(pixels);
                int limit=Mathf.Max(1,Mathf.CeilToInt(settings.secondsBefore*settings.framesPerSecond));
                while(preRoll.Count>limit)preRoll.Dequeue();
            }
            catch(Exception error){Debug.LogWarning("Smile shutter preview unavailable: "+error.Message);preRoll.Clear();Array.Clear(pending,0,pending.Length);}
            finally{if(shot)Destroy(shot);}
        }
        private void FinishPending(int team)
        {
            var capture=pending[team];if(capture==null)return;
            if(capture.frames.Count>=2&&width>0&&height>0)
            {
                // Frames are already mirrored for the player view. Crop the team's region once,
                // before publication, so display and GIF download contain the identical two players.
                int left=Mathf.Clamp(Mathf.RoundToInt(capture.region.xMin*width),0,width-1);
                int right=Mathf.Clamp(Mathf.RoundToInt(capture.region.xMax*width),left+1,width);
                int cropWidth=right-left;
                var frames=new List<Color32[]>(capture.frames.Count);
                foreach(var sourceFrame in capture.frames)
                {
                    var crop=new Color32[cropWidth*height];
                    for(int y=0;y<height;y++)Array.Copy(sourceFrame,y*width+left,crop,y*cropWidth,cropWidth);
                    frames.Add(crop);
                }
                clips.Add(new SmileClip(frames,cropWidth,height,settings.framesPerSecond,capture.player));
                ClipAdded?.Invoke();
            }
            pending[team]=null;
        }
        private void OnDisable()=>Stop();
        private void OnDestroy()=>Clear();
    }
}
