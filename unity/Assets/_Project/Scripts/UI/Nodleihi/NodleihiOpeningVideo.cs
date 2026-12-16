using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Noddsay.Nodleihi
{
    /// <summary>One opening per frontend lifetime, then match the movie's corner logo to the title logo.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(VideoPlayer))]
    public sealed class NodleihiOpeningVideo : MonoBehaviour
    {
        public VideoClip clip;
        public Texture2D poster;
        public GameObject overlay;
        public RawImage surface;
        public CanvasGroup overlayGroup;
        public Material zoomMaterial;
        public RawImage whiteReveal;
        public Image movingLogo;
        public Button skipButton;
        [Min(.1f)] public float skipSpreadDuration = .75f;
        [Min(.1f)] public float skipFadeDuration = .55f;
        [Min(.1f)] public float zoomDuration = 1.15f;
        [Min(.1f)] public float dissolveDuration = .35f;
        // Authored logo bounds, measured in the two 1280 x 720 movies (top-left coordinates).
        public Rect openingLogo = new Rect(1067, 541, 182, 94);
        public Rect titleLogo = new Rect(410, 30, 475, 238);
        public bool IsPlaying { get; private set; }
        public bool HasPlayed { get; private set; }
        public bool IsTransitioning { get; private set; }
        private VideoPlayer player;
        private NodleihiTitleVideo title;
        private CanvasGroup inputGroup;
        private Material material;
        private Material videoMaterial;
        private Coroutine routine;
        private bool ended, failed, skipped, wasInteractable, wasBlocking, titleWasEnabled;
        private Image shade;
        private GameObject previousSelection;
        private static readonly Vector2 LogoReferenceSize = new Vector2(1280, 720);
        private static readonly int Progress = Shader.PropertyToID("_Progress");

        public void Play()
        {
            if (HasPlayed || IsPlaying || !clip || !overlay || !surface || !zoomMaterial) return;
            HasPlayed = IsPlaying = true;
            var flow = GetComponent<NodleihiFlow>();
            title = flow.pages[(int)NodleihiPage.Title].GetComponent<NodleihiTitleVideo>();
            if (title) { titleWasEnabled = title.enabled; title.enabled = false; }
            inputGroup = flow.canvasRoot.GetComponent<CanvasGroup>();
            if (!inputGroup) inputGroup = flow.canvasRoot.gameObject.AddComponent<CanvasGroup>();
            wasInteractable = inputGroup.interactable; wasBlocking = inputGroup.blocksRaycasts;
            inputGroup.interactable = false; inputGroup.blocksRaycasts = false;
            if (EventSystem.current)
            {
                previousSelection = EventSystem.current.currentSelectedGameObject;
                EventSystem.current.SetSelectedGameObject(null);
            }
            material = new Material(zoomMaterial);
            videoMaterial = new Material(zoomMaterial);
            videoMaterial.SetFloat("_Mode", 1);
            videoMaterial.SetFloat("_EraseLogo", 0);
            // Pad the measured outline for the shader feather, then flip Y into video UVs.
            var eraseMin = new Vector2(openingLogo.xMin - 12, LogoReferenceSize.y - openingLogo.yMax - 13) / LogoReferenceSize;
            var eraseMax = new Vector2(openingLogo.xMax + 12, LogoReferenceSize.y - openingLogo.yMin + 15) / LogoReferenceSize;
            videoMaterial.SetVector("_LogoRect", new Vector4(eraseMin.x, eraseMin.y, eraseMax.x, eraseMax.y));
            surface.material = videoMaterial; surface.texture = poster; surface.enabled = true;
            shade = overlay.GetComponent<Image>(); shade.enabled = true;
            whiteReveal.material = material; whiteReveal.color = Color.white;
            whiteReveal.gameObject.SetActive(false); material.SetFloat(Progress, 0);
            movingLogo.gameObject.SetActive(false); movingLogo.color = Color.white;
            skipButton.gameObject.SetActive(true); skipButton.interactable = true;
            skipButton.onClick.AddListener(Skip);
            overlayGroup.ignoreParentGroups = true;
            overlayGroup.alpha = 1; overlay.SetActive(true); overlay.transform.SetAsLastSibling();
            player = GetComponent<VideoPlayer>();
            player.playOnAwake = false; player.source = VideoSource.VideoClip; player.clip = clip;
            player.isLooping = false; player.waitForFirstFrame = true; player.skipOnDrop = true;
            player.renderMode = VideoRenderMode.APIOnly;
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            player.audioOutputMode = VideoAudioOutputMode.Direct;
            player.loopPointReached += Ended; player.errorReceived += Failed;
            routine = StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            ended = failed = skipped = false;
            player.Prepare();
            float deadline = Time.realtimeSinceStartup + 12;
            while (!failed && !skipped && !player.isPrepared && Time.realtimeSinceStartup < deadline) yield return null;
            if (!failed && !skipped && player.isPrepared)
            {
                RefreshAudio(); player.Play();
                deadline = Time.realtimeSinceStartup + (float)clip.length + 8;
                while (!ended && !failed && !skipped && Time.realtimeSinceStartup < deadline)
                {
                    if (player.texture && player.frame >= 0) surface.texture = player.texture;
                    RefreshAudio();
                    // Begin lifting the logo during the final second; the movie itself keeps playing.
                    if (player.frame >= 0 && player.time >= clip.length - .9) break;
                    yield return null;
                }
            }
            else if (!skipped) failed = true;
            if ((skipped || failed) && player.isPlaying) player.Pause();
            IsTransitioning = true;
            skipButton.interactable = false; skipButton.gameObject.SetActive(false);
            if (title && titleWasEnabled) title.enabled = true;
            if (skipped)
            {
                whiteReveal.gameObject.SetActive(true);
                var bounds = ((RectTransform)overlay.transform).rect;
                Vector2 origin = overlay.transform.InverseTransformPoint(skipButton.transform.TransformPoint(((RectTransform)skipButton.transform).rect.center));
                material.SetVector("_Origin", new Vector4((origin.x - bounds.xMin) / bounds.width, (origin.y - bounds.yMin) / bounds.height, bounds.width / bounds.height, 0));
                float spread = 0;
                while (spread < skipSpreadDuration)
                {
                    material.SetFloat(Progress, Mathf.SmoothStep(0, 1, spread / skipSpreadDuration));
                    spread += Time.unscaledDeltaTime; yield return null;
                }
                material.SetFloat(Progress, 1);
                surface.enabled = false; shade.enabled = false;
                yield return null;
                yield return FadeWhite(skipFadeDuration);
            }
            else if (!failed)
            {
                // Only the logo moves. Retain the movie's original framing and final background.
                movingLogo.preserveAspect = false;
                movingLogo.gameObject.SetActive(true); SetLogo(openingLogo);
                // The supplied movie has a baked-in logo. Reconstruct only the water beneath that mark.
                videoMaterial.SetFloat("_EraseLogo", 1);
                yield return MoveLogo(openingLogo, titleLogo, zoomDuration);
                yield return new WaitForSecondsRealtime(.12f);
                yield return FadeOverlay();
            }
            else yield return FadeOverlay();
            routine = null; Release();
        }

        public void Skip()
        {
            if (!IsPlaying || IsTransitioning || skipped) return;
            skipped = true; skipButton.interactable = false;
            if (player && player.isPlaying) player.Pause();
            if (player && player.isPrepared)
                for (ushort i = 0; i < player.audioTrackCount; i++) player.SetDirectAudioVolume(i, 0);
        }
        private void SetLogo(Rect bounds)
        {
            var parent = (RectTransform)movingLogo.transform.parent;
            Vector2 scale = parent.rect.size / LogoReferenceSize;
            movingLogo.rectTransform.anchoredPosition = new Vector2(bounds.center.x * scale.x, -bounds.center.y * scale.y);
            movingLogo.rectTransform.sizeDelta = bounds.size * scale;
        }
        private IEnumerator MoveLogo(Rect from, Rect to, float duration)
        {
            float elapsed = 0;
            while (elapsed < duration)
            {
                float p = Mathf.SmoothStep(0, 1, elapsed / duration);
                SetLogo(new Rect(Vector2.Lerp(from.position, to.position, p), Vector2.Lerp(from.size, to.size, p)));
                elapsed += Time.unscaledDeltaTime; yield return null;
            }
            SetLogo(to);
        }
        private IEnumerator FadeWhite(float duration)
        {
            float elapsed = 0;
            while (elapsed < duration)
            {
                float alpha = 1 - Mathf.SmoothStep(0, 1, elapsed / duration);
                whiteReveal.color = new Color(1, 1, 1, alpha);
                elapsed += Time.unscaledDeltaTime; yield return null;
            }
        }
        private IEnumerator FadeOverlay()
        {
            float elapsed = 0;
            while (elapsed < dissolveDuration)
            {
                overlayGroup.alpha = 1 - Mathf.SmoothStep(0, 1, elapsed / dissolveDuration);
                elapsed += Time.unscaledDeltaTime; yield return null;
            }
        }

        private void RefreshAudio()
        {
            for (ushort i = 0; i < player.audioTrackCount; i++)
                player.SetDirectAudioVolume(i, AudioListener.volume);
        }
        private void Ended(VideoPlayer source) => ended = true;
        private void Failed(VideoPlayer source, string message)
        {
            failed = true;
            Debug.LogWarning("[Nodleihi] Opening unavailable; continuing to title. " + message, this);
        }
        private void OnDisable()
        {
            if (routine != null) { StopCoroutine(routine); routine = null; }
            Release();
        }
        private void Release()
        {
            if (!IsPlaying) return;
            if (player) { player.loopPointReached -= Ended; player.errorReceived -= Failed; player.Stop(); }
            if (skipButton) skipButton.onClick.RemoveListener(Skip);
            if (title && titleWasEnabled) title.enabled = true;
            if (inputGroup) { inputGroup.interactable = wasInteractable; inputGroup.blocksRaycasts = wasBlocking; }
            if (overlay) overlay.SetActive(false);
            if (surface) { surface.texture = poster; surface.material = null; }
            if (whiteReveal) whiteReveal.material = null;
            if (material) Destroy(material);
            if (videoMaterial) Destroy(videoMaterial);
            IsPlaying = IsTransitioning = false;
            if (EventSystem.current && previousSelection && previousSelection.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(previousSelection);
        }
    }
}
