using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Noddsay.Nodleihi
{
    /// <summary>Plays the authored title movie underneath the existing menu's clickable controls.</summary>
    [RequireComponent(typeof(VideoPlayer))]
    public sealed class NodleihiTitleVideo : MonoBehaviour
    {
        public VideoClip clip;
        public Texture2D poster;
        public RawImage surface;
        [Tooltip("Use editable menu artwork over the title movie instead of its baked button hit areas.")]
        public bool useAuthoredMenu;
        private VideoPlayer player;
        public bool IsPlaying => player && player.isPlaying;

        private void OnEnable()
        {
            RefreshMuteState();
            if (!Application.isPlaying || !surface || !clip) return;
            surface.texture = poster;
            player = GetComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.VideoClip;
            player.clip = clip;
            player.renderMode = VideoRenderMode.APIOnly;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.isLooping = true;
            player.waitForFirstFrame = true;
            player.skipOnDrop = true;
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            player.prepareCompleted += Prepared;
            player.errorReceived += Failed;
            player.Prepare();
        }

        private void Prepared(VideoPlayer source)
        {
            if (isActiveAndEnabled) source.Play();
        }

        private void Update()
        {
            // Keep the poster until an actual decoded frame is available.
            if (player && player.isPrepared && player.frame >= 0 && player.texture)
                surface.texture = player.texture;
        }

        private void Failed(VideoPlayer source, string message)
        {
            source.Stop();
            if (surface) surface.texture = poster;
            Debug.LogWarning("[Nodleihi] Title video unavailable; showing poster. " + message, this);
        }

        private void OnDisable()
        {
            if (player)
            {
                player.prepareCompleted -= Prepared;
                player.errorReceived -= Failed;
                player.Stop();
            }
            if (surface) surface.texture = poster;
        }

        public static void ConfigurePage(GameObject page, VideoClip video, Texture2D still)
        {
            var old = page.GetComponent<NodleihiAnimatedTitle>();
            if (old) old.enabled = false;
            foreach (string name in new[] { "AnimatedCharacters", "GameLogo" })
            {
                var child = page.transform.Find(name);
                if (child) child.gameObject.SetActive(false);
            }
            var rect = page.transform.Find("TitleVideo") as RectTransform;
            if (!rect) rect = UI.NodleihiUi.Node(page.transform, "TitleVideo", 0, 0, 1280, 720);
            rect.SetSiblingIndex(1);
            var image = rect.GetComponent<RawImage>();
            if (!image) image = rect.gameObject.AddComponent<RawImage>();
            image.texture = still; image.color = Color.white; image.raycastTarget = false;
            var controller = page.GetComponent<NodleihiTitleVideo>();
            if (!controller) controller = page.AddComponent<NodleihiTitleVideo>();
            controller.clip = video; controller.poster = still; controller.surface = image;
            var player = page.GetComponent<VideoPlayer>();
            player.clip = video; player.playOnAwake = false; player.isLooping = true;
            player.renderMode = VideoRenderMode.APIOnly; player.audioOutputMode = VideoAudioOutputMode.None;

            // Only the legacy movie uses transparent hit areas for its baked controls.
            if (controller.useAuthoredMenu) return;
            HitArea(page, "Start", 438, 523, 415, 91);
            HitArea(page, "Sound", 1124, 27, 65, 65);
            HitArea(page, "Settings", 1197, 27, 65, 65);
            var sound = page.transform.Find("Sound");
            if (sound)
            {
                var slash = sound.Find("MutedIndicator") as RectTransform;
                if (!slash) slash = UI.NodleihiUi.Node(sound, "MutedIndicator", 14, 31, 38, 5);
                slash.localRotation = Quaternion.Euler(0, 0, 45);
                var ink = slash.GetComponent<Image>();
                if (!ink) ink = slash.gameObject.AddComponent<Image>();
                ink.enabled = true; ink.raycastTarget = false;
                ink.color = new Color(.9f, .12f, .1f);
                slash.SetAsLastSibling();
            }
            controller.RefreshMuteState();
        }

        public void RefreshMuteState()
        {
            var slash = transform.Find("Sound/MutedIndicator");
            if (slash) slash.gameObject.SetActive(AudioListener.volume <= 0);
        }

        private static void HitArea(GameObject page, string name, float x, float y, float w, float h)
        {
            var root = page.transform.Find(name) as RectTransform;
            if (!root) return;
            root.anchorMin = root.anchorMax = new Vector2(0, 1); root.pivot = new Vector2(0, 1);
            root.anchoredPosition = new Vector2(x, -y); root.sizeDelta = new Vector2(w, h);
            foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
            {
                graphic.enabled = false; graphic.raycastTarget = false;
            }
            var hit = root.Find("VideoHitArea") as RectTransform;
            if (!hit) hit = UI.NodleihiUi.Node(root, "VideoHitArea", 0, 0, w, h);
            hit.anchorMin = Vector2.zero; hit.anchorMax = Vector2.one;
            hit.offsetMin = hit.offsetMax = Vector2.zero;
            var target = hit.GetComponent<Image>();
            if (!target) target = hit.gameObject.AddComponent<Image>();
            target.enabled = true; target.raycastTarget = true; target.color = Color.white;
            var button = root.GetComponent<Button>(); button.targetGraphic = target;
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = Color.clear;
            colors.highlightedColor = new Color(1, 1, 1, .12f);
            colors.selectedColor = new Color(1, 1, 1, .12f);
            colors.pressedColor = new Color(.05f, .16f, .25f, .22f);
            colors.disabledColor = Color.clear; colors.fadeDuration = .12f; button.colors = colors;
        }
    }
}
