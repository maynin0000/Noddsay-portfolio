using UnityEngine;

namespace Noddsay.Motion
{
    public enum VisionFeedSource { None, Module, LocalWebcam }

    /// <summary>Shares a Unity source's texture. Local webcam preview is permitted only with fake input.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(VisionInputRouter))]
    public sealed class VisionCameraFeed : MonoBehaviour
    {
        [SerializeField, Tooltip("가짜 입력에서만 웹캠 영상을 미리 봅니다. 실제 노젓기 인식은 하지 않습니다.")]
        private bool useLocalWebcamWhenNoModule;
        [SerializeField] private int localWebcamWidth = 640, localWebcamHeight = 360, localWebcamFps = 30;
        [SerializeField] private bool localWebcamIsMirrored;
        private VisionInputRouter router;
        private WebCamTexture localWebcam;
        private string webcamError;
        private IMotionPreviewSource Preview => router != null ? router.Source as IMotionPreviewSource : null;
        private bool HasPreview => Preview != null && Preview.PreviewTexture != null;
        public Texture Current => HasPreview ? Preview.PreviewTexture : localWebcam != null && localWebcam.isPlaying && localWebcam.width > 16 ? localWebcam : null;
        public VisionFeedSource Source => HasPreview ? VisionFeedSource.Module : Current != null ? VisionFeedSource.LocalWebcam : VisionFeedSource.None;
        public bool IsMirrored => HasPreview ? Preview.PreviewMirrored : localWebcamIsMirrored;
        public string StatusText => HasPreview ? "인식 모듈 공유 영상" : Source == VisionFeedSource.LocalWebcam ? "웹캠 미리보기 · 입력은 키보드(인식 아님)"
            : !string.IsNullOrEmpty(webcamError) ? webcamError : router != null && router.HasSource ? "영상 없음 · 미리보기 제공 안 됨" : "영상 없음 · 입력 소스 없음";
        private void Awake() => router = GetComponent<VisionInputRouter>();
        private void Update()
        {
            // A real CameraMotionSource owns its capture. Do not contend for its webcam.
            bool want = useLocalWebcamWhenNoModule && router.Source is FakeMotionSource && !HasPreview;
            if (!want) { StopWebcam(); return; }
            if (localWebcam != null || webcamError != null) return;
            if (WebCamTexture.devices.Length == 0) { webcamError = "웹캠 장치 없음"; return; }
            try
            {
                localWebcam = new WebCamTexture(CameraDevicePreference.Resolve(WebCamTexture.devices), localWebcamWidth, localWebcamHeight, localWebcamFps);
                localWebcam.Play();
            }
            catch (System.Exception e) { webcamError = "웹캠 열기 실패: " + e.Message; StopWebcam(); }
        }
        private void OnDisable() { StopWebcam(); webcamError = null; }
        private void StopWebcam()
        {
            if (localWebcam == null) return;
            localWebcam.Stop();
            Destroy(localWebcam);
            localWebcam = null;
        }
        public static Rect ToUv(Rect mirrorRegion, bool mirrored) => mirrored
            ? new Rect(mirrorRegion.xMin, 1 - mirrorRegion.yMax, mirrorRegion.width, mirrorRegion.height)
            : new Rect(1 - mirrorRegion.xMin, 1 - mirrorRegion.yMax, -mirrorRegion.width, mirrorRegion.height);
        public float RegionAspect(Rect region, float fallback)
        {
            var texture = Current;
            return texture != null && texture.height > 0 && region.height > 0 ? texture.width / (float)texture.height * region.width / region.height : fallback;
        }
    }
}
