using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow
{
    /// <summary>
    /// 카메라 미리보기 칸. 웹캠 하나를 여러 칸이 같이 써요(같은 장치를 두 번 열 수 없어서).
    /// 카메라가 없거나 꺼져 있으면 안내 문구를 보여줘요.
    /// </summary>
    public sealed class WebcamView : MonoBehaviour
    {
        public RawImage target;
        public GameObject offlineNotice;
        public bool mirror = true;

        private static WebCamTexture shared;
        private static int users;
        private static bool globalOn = true;
        private static readonly List<WebcamView> Active = new List<WebcamView>();
        private bool using_;
        private Texture external;
        private Rect externalUv = new Rect(0f, 0f, 1f, 1f);

        public static bool CameraOn => globalOn;
        /// <summary>바깥 영상(카메라 모듈 프레임)을 보여주는 중이면 true.</summary>
        public bool HasExternalFeed => external != null;

        /// <summary>
        /// 카메라 모듈이 보낸 영상처럼 바깥에서 받은 텍스처를 대신 보여줘요. uv로 팀 영역을 잘라요(가로가 음수면 좌우 반전).
        /// null을 주면 다시 로컬 웹캠으로 돌아가요. 바깥 영상을 쓰는 동안은 웹캠 장치를 열지 않아요.
        /// </summary>
        public void SetExternalFeed(Texture texture, Rect uv)
        {
            external = texture;
            externalUv = uv;
            if (isActiveAndEnabled) Refresh();
        }

        public static void SetCameraOn(bool on)
        {
            globalOn = on;
            foreach (var view in Active.ToArray()) view.Refresh();
        }

        private void OnEnable() { Active.Add(this); Refresh(); }
        private void OnDisable() { Active.Remove(this); Release(); }

        public void Refresh()
        {
            if (external == null && globalOn && WebCamTexture.devices.Length > 0) Acquire(); else Release();
            bool live = external != null || (using_ && shared != null);
            target.gameObject.SetActive(live);
            if (live)
            {
                target.texture = external != null ? external : shared;
                target.uvRect = external != null ? externalUv : (mirror ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f));
            }
            if (offlineNotice) offlineNotice.SetActive(!live);
        }

        private void Acquire()
        {
            if (using_) return;
            if (shared == null) shared = new WebCamTexture(Noddsay.Motion.CameraDevicePreference.Resolve(WebCamTexture.devices), 640, 360, 30);
            if (users++ == 0) shared.Play();
            using_ = true;
        }

        private void Release()
        {
            if (!using_) return;
            using_ = false;
            if (--users <= 0 && shared != null) { users = 0; shared.Stop(); }
        }
    }
}
