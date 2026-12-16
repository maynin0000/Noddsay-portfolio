using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using static Noddsay.Nodleihi.UI.NodleihiUi;

namespace Noddsay.Nodleihi.Editor
{
    public static class NodleihiOpeningVideoInstaller
    {
        private const string Art = "Assets/_Project/Art/UI/Nodleihi/";
        [MenuItem("noddsay/Nodleihi/Apply Opening Video")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Stop Play first.");
            string path = NodleihiSandboxBuilder.Prefabs + "/NodleihiUIRoot.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try { Configure(root.GetComponent<NodleihiFlow>()); PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
        }
        public static void Configure(NodleihiFlow flow)
        {
            var clip = AssetDatabase.LoadAssetAtPath<VideoClip>(Art + "Video/Opening.mp4");
            var poster = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "Video/OpeningPoster.png");
            var shader = Shader.Find("Noddsay/Nodleihi/OpeningZoom");
            if (!clip || !poster || !shader) throw new System.InvalidOperationException("Import opening video, poster and shader first.");
            string materialPath = Art + "Video/OpeningZoom.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material) { material = new Material(shader); AssetDatabase.CreateAsset(material, materialPath); }
            var controller = flow.GetComponent<NodleihiOpeningVideo>();
            if (!controller) controller = flow.gameObject.AddComponent<NodleihiOpeningVideo>();
            var overlay = flow.canvasRoot.Find("OpeningVideo") as RectTransform;
            if (!overlay) overlay = Node(flow.canvasRoot, "OpeningVideo", 0, 0, 1280, 720);
            overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one;
            overlay.offsetMin = overlay.offsetMax = Vector2.zero; overlay.SetAsLastSibling();
            var shade = overlay.GetComponent<Image>();
            if (!shade) shade = overlay.gameObject.AddComponent<Image>();
            shade.color = Color.black; shade.raycastTarget = true;
            var group = overlay.GetComponent<CanvasGroup>();
            if (!group) group = overlay.gameObject.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            var frame = overlay.Find("Frame") as RectTransform;
            if (!frame) frame = Node(overlay, "Frame", 0, 0, 1280, 720);
            frame.pivot = new Vector2(.5f, .5f);
            var aspect = frame.GetComponent<AspectRatioFitter>();
            if (!aspect) aspect = frame.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent; aspect.aspectRatio = 16f / 9;
            var surface = frame.GetComponent<RawImage>();
            if (!surface) surface = frame.gameObject.AddComponent<RawImage>();
            surface.texture = poster; surface.raycastTarget = false;
            var white = overlay.Find("WhiteReveal") as RectTransform;
            if (!white) white = Node(overlay, "WhiteReveal", 0, 0, 1280, 720);
            white.anchorMin = Vector2.zero; white.anchorMax = Vector2.one;
            white.offsetMin = white.offsetMax = Vector2.zero;
            var reveal = white.GetComponent<RawImage>();
            if (!reveal) reveal = white.gameObject.AddComponent<RawImage>();
            reveal.texture = Texture2D.whiteTexture; reveal.raycastTarget = false;
            white.gameObject.SetActive(false);
            var logoFrame = overlay.Find("LogoFrame") as RectTransform;
            if (!logoFrame) logoFrame = Node(overlay, "LogoFrame", 0, 0, 1280, 720);
            logoFrame.pivot = new Vector2(.5f, .5f);
            var logoAspect = logoFrame.GetComponent<AspectRatioFitter>();
            if (!logoAspect) logoAspect = logoFrame.gameObject.AddComponent<AspectRatioFitter>();
            logoAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent; logoAspect.aspectRatio = 16f / 9;
            logoFrame.SetAsLastSibling();
            var logo = logoFrame.Find("MovingLogo");
            if (!logo) logo = frame.Find("MovingLogo");
            var logoBounds = controller.openingLogo;
            var logoImage = logo ? logo.GetComponent<Image>() : Image(overlay, "MovingLogo", flow.gameLogo,
                logoBounds.x, logoBounds.y, logoBounds.width, logoBounds.height);
            // Reparent into the fitted video frame so the source logo aligns at every aspect ratio.
            logoImage.transform.SetParent(logoFrame, false);
            logoImage.rectTransform.anchorMin = logoImage.rectTransform.anchorMax = new Vector2(0, 1);
            logoImage.rectTransform.pivot = new Vector2(.5f, .5f);
            // White reveal must sit below the independent logo while covering the entire video.
            var logoCanvas = logoImage.GetComponent<Canvas>();
            if (logoCanvas) Object.DestroyImmediate(logoCanvas);
            logoImage.gameObject.SetActive(false);
            var skip = overlay.Find("Skip") as RectTransform;
            if (!skip) skip = Node(overlay, "Skip", 28, 0, 112, 44);
            skip.anchorMin = skip.anchorMax = skip.pivot = Vector2.zero;
            skip.anchoredPosition = new Vector2(28, 24);
            var face = skip.GetComponent<Noddsay.StartScreen.RoundedPanel>();
            if (!face) face = skip.gameObject.AddComponent<Noddsay.StartScreen.RoundedPanel>();
            face.radius = 14; face.color = face.bottomColor = Color.white; face.raycastTarget = true;
            var button = skip.GetComponent<Button>();
            if (!button) button = skip.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            var colors = button.colors;
            colors.normalColor = new Color(1, 1, 1, .14f); colors.highlightedColor = new Color(1, 1, 1, .26f);
            colors.selectedColor = colors.highlightedColor; colors.pressedColor = new Color(1, 1, 1, .38f);
            colors.disabledColor = Color.clear; button.colors = colors;
            var label = skip.Find("Label");
            Noddsay.Nodleihi.UI.NodleihiUi.Font = flow.bodyFont;
            if (!label) Text(skip, "Label", "skip >", 0, 0, 112, 44, 21, new Color(1, 1, 1, .85f));
            skip.SetAsLastSibling();
            controller.clip = clip; controller.poster = poster; controller.overlay = overlay.gameObject;
            controller.surface = surface; controller.overlayGroup = group; controller.zoomMaterial = material;
            controller.whiteReveal = reveal; controller.movingLogo = logoImage; controller.skipButton = button;
            var player = flow.GetComponent<VideoPlayer>();
            player.clip = clip; player.playOnAwake = false; player.isLooping = false;
            player.renderMode = VideoRenderMode.APIOnly; player.audioOutputMode = VideoAudioOutputMode.Direct;
            overlay.gameObject.SetActive(false);
            EditorUtility.SetDirty(flow); EditorUtility.SetDirty(controller);
        }
    }
}
