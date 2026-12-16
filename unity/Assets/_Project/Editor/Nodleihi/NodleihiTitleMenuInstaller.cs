using Noddsay.Nodleihi.MapSelection;
using Noddsay.Nodleihi.UI;
using Noddsay.StartScreen;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using static Noddsay.Nodleihi.UI.NodleihiUi;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Place the editable Start button, and the smaller cream Ranking button beneath it, over the title movie.</summary>
    public static class NodleihiTitleMenuInstaller
    {
        private const float StartY = 148.5f, StartWidth = 444, StartHeight = 103;
        private const float RankingWidth = 388, RankingHeight = 78;
        // Wider than Ranking's hover lift (2 px plus 2.5 % growth), so its face never rides over Start's rim.
        private const float ActionGap = 4;
        private const float RankingY = StartY - StartHeight / 2 - ActionGap - RankingHeight / 2;

        [MenuItem("noddsay/Nodleihi/Match Title Buttons to Map Selection")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Stop Play first.");
            foreach (string path in new[] { NodleihiSandboxBuilder.Prefabs + "/Screens/00_Title.prefab", NodleihiSandboxBuilder.Prefabs + "/NodleihiUIRoot.prefab" })
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var flow = root.GetComponent<NodleihiFlow>();
                    var font = flow ? flow.titleFont : AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Art/UI/Nodleihi/Fonts/Jalnan2.asset");
                    if (flow)
                    {
                        RestoreInheritedActions(flow.pages[(int)NodleihiPage.Title]);
                        var video = flow.pages[(int)NodleihiPage.Title].GetComponent<NodleihiTitleVideo>();
                        flow.titleVideoClip = video.clip;
                        flow.titleVideoPoster = video.poster;
                    }
                    else Configure(root, font);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
        }

        public static void Configure(GameObject page, TMP_FontAsset font)
        {
            var video = page.GetComponent<NodleihiTitleVideo>();
            if (video)
            {
                var clip = AssetDatabase.LoadAssetAtPath<VideoClip>(NodleihiTitleVideoInstaller.CleanClipPath);
                var poster = AssetDatabase.LoadAssetAtPath<Texture2D>(NodleihiTitleVideoInstaller.CleanPosterPath);
                if (!clip || !poster) throw new System.InvalidOperationException("Import the clean title movie and poster first.");
                video.useAuthoredMenu = true;
                NodleihiTitleVideo.ConfigurePage(page, clip, poster);
                video.surface.material = null;
                EditorUtility.SetDirty(video);
            }
            Heading = font;
            var panel = page.transform.Find("TitleMenuPanel");
            if (panel) Object.DestroyImmediate(panel.gameObject);
            // Unity can promote added children when their old nested-prefab parent is removed.
            foreach (string name in new[] { "Sound", "Paper rim", "Cream inset", "Lift shadow", "CleanVideoMenu", "CleanVideoCorner" })
            {
                var remnant = page.transform.Find(name);
                if (remnant) Object.DestroyImmediate(remnant.gameObject);
            }
            ConfigureAction(page.transform.Find("Start").GetComponent<Button>(), "게임 시작", StartY, StartWidth, StartHeight, 32, true, font);
            ConfigureRanking(page, font);
        }

        /// <summary>Adds or restyles only the Ranking action, leaving the rest of the title page untouched.</summary>
        public static void ConfigureRanking(GameObject page, TMP_FontAsset font)
        {
            Heading = font;
            var ranking = page.transform.Find("Ranking");
            if (!ranking) ranking = Node(page.transform, "Ranking", 0, 0, RankingWidth, RankingHeight);
            var button = ranking.GetComponent<Button>();
            if (!button) button = ranking.gameObject.AddComponent<Button>();
            ConfigureAction(button, "랭킹 보기", RankingY, RankingWidth, RankingHeight, 25, false, font);
        }

        private static void RestoreInheritedActions(GameObject page)
        {
            var start = page.transform.Find("Start");
            // Older UI roots have local copies of the action artwork. Removing the Ranking
            // source promotes its added children to the title page.
            foreach (var added in PrefabUtility.GetAddedGameObjects(page))
            {
                var child = added.instanceGameObject;
                if (!child || (child.transform.parent != page.transform && child.transform.parent != start)) continue;
                if (child.name == "Button depth" || child.name == "Visual" || child.name == "CleanVideoMenu" || child.name == "CleanVideoCorner")
                    PrefabUtility.RevertAddedGameObject(child, InteractionMode.AutomatedAction);
            }
            var feedback = start.GetComponent<MapButtonFeedback>();
            PrefabUtility.RevertObjectOverride(feedback, InteractionMode.AutomatedAction);
            var button = start.GetComponent<Button>();
            var target = new SerializedObject(button).FindProperty("m_TargetGraphic");
            if (target.prefabOverride)
                PrefabUtility.RevertPropertyOverride(target, InteractionMode.AutomatedAction);
        }

        private static void ConfigureAction(Button button, string label, float y, float width, float height, float labelSize, bool primary, TMP_FontAsset font)
        {
            var root = (RectTransform)button.transform;
            root.anchorMin = root.anchorMax = new Vector2(.5f, 0);
            root.pivot = new Vector2(.5f, .5f);
            root.anchoredPosition = new Vector2(0, y);
            root.sizeDelta = new Vector2(width, height);
            root.localScale = Vector3.one;
            // Retain the Button and its listeners, replacing only its old visual children.
            foreach (var graphic in button.GetComponents<Graphic>()) Object.DestroyImmediate(graphic);
            for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);
            var visual = Node(root, "Visual", 0, 0, width, height);
            visual.pivot = new Vector2(.5f, .5f); visual.anchoredPosition = new Vector2(width / 2, -height / 2);
            var focus = Panel(visual, "Focus rim", -2, -2, width + 4, height + 4, Color.clear, (height + 4) / 2);
            var face = Image(visual, "Button face", null, 0, 0, width, height);
            var text = Text(visual, "Label", label, 20, 0, width - 40, height - 4, labelSize, Navy, true);
            text.font = font; text.textWrappingMode = TextWrappingModes.NoWrap;
            var feedback = button.GetComponent<MapButtonFeedback>();
            if (!feedback) feedback = button.gameObject.AddComponent<MapButtonFeedback>();
            feedback.Configure(button, face, focus, null, visual);
            feedback.hoverOffset = new Vector2(0, 2); feedback.pressedOffset = new Vector2(0, -2);
            feedback.hoverScale = 1.025f; feedback.pressedScale = .975f;
            feedback.selectedScale = 1; feedback.selectedOffset = Vector2.zero;
            feedback.normalBorder = Color.clear; feedback.hoverBorder = Hex("FFE3A0");
            // Secondary actions take the palette's cream, the same as the menu pages' Back buttons.
            MapSelectionButtonPalette.Apply(button, primary);
            // Keep a fixed depth layer beneath the moving button face.
            var cover = Image(root, "Button depth", feedback.normalSprite, 0, 0, width, height);
            cover.preserveAspect = false; cover.type = UnityEngine.UI.Image.Type.Sliced;
            cover.pixelsPerUnitMultiplier = feedback.normalSprite.rect.height / height;
            cover.material = feedback.normalMaterial; cover.transform.SetAsFirstSibling();
            root.SetAsLastSibling();
            EditorUtility.SetDirty(button); EditorUtility.SetDirty(feedback);
        }
    }
}
