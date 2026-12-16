using System;
using Noddsay.Nodleihi.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Updates demonstration figures only, preserving the authored tutorial layout.</summary>
    public static class TutorialMotionGuideInstaller
    {
        private const string Page = "Assets/_Project/Prefabs/UI/Nodleihi/Screens/04_Tutorial.prefab";
        private const string Clips = "Assets/_Project/Settings/UI/MotionGuideAnimations/";

        [MenuItem("noddsay/UI/Apply Tutorial Balloon Animations")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            var page = PrefabUtility.LoadPrefabContents(Page);
            try
            {
                Configure(page.transform.Find("VideoBoard"));
                PrefabUtility.SaveAsPrefabAsset(page, Page);
            }
            finally { PrefabUtility.UnloadPrefabContents(page); }
        }

        public static void Configure(Transform board)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(board)) return;
            ConfigureRowing(board, 0, false);
            ConfigureRowing(board, 1, true);
            string[][] steps = {
                new[] { "01-escape-x" },
                new[] { "06-bow-front", "07-bow-side" }, new[] { "02-croc-open" }
            };
            for (int i = 0; i < steps.Length; i++)
            {
                int index = i + 2;
                var step = board.Find("TutorialStep" + index);
                var pose = step.Find("DemoPose" + index);
                pose.gameObject.SetActive(false);
                Add(step, "BalloonAnimation", (RectTransform)pose, steps[i]);
            }
            var sphinx = board.Find(NodleihiFlow.SphinxStepName);
            foreach (string letter in new[] { "O", "X" })
            {
                var pose = sphinx.Find("SphinxPose" + letter);
                pose.gameObject.SetActive(false);
                Add(sphinx, "BalloonAnimation" + letter, (RectTransform)pose,
                    new[] { letter == "O" ? "08-circle-o" : "01-escape-x" });
            }
        }

        private static void ConfigureRowing(Transform board, int index, bool backward)
        {
            var step = board.Find("TutorialStep" + index);
            var pose = (RectTransform)step.Find("DemoPose" + index);
            pose.gameObject.SetActive(false);
            step.Find("Video" + index).gameObject.SetActive(false);
            var clip = AssetDatabase.LoadAssetAtPath<MotionGuideAnimationClip>(Clips + "17-rowing-front.asset");
            if (!clip) throw new InvalidOperationException("Missing rowing practice clip.");
            var player = ConfigureFrames(step, "BalloonAnimation", pose, clip);
            var auto = player.GetComponent<TutorialMotionGuidePlayer>();
            if (auto) UnityEngine.Object.DestroyImmediate(auto);
            var sequence = step.GetComponent<TutorialRowingSequence>() ?? step.gameObject.AddComponent<TutorialRowingSequence>();
            sequence.stroke = clip;
            sequence.player = player;
            sequence.backward = backward;
            step.Find("Action").GetComponent<TMP_Text>().text = backward ? "뒤로 3번 저어 보세요" : "앞으로 3번 저어 보세요";
            sequence.count = step.Find("Tip").GetComponent<TMP_Text>();
            sequence.Sample(0);
            step.gameObject.SetActive(index == 0);
        }

        private static void Add(Transform parent, string name, RectTransform template, string[] names)
        {
            var clips = new MotionGuideAnimationClip[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                clips[i] = AssetDatabase.LoadAssetAtPath<MotionGuideAnimationClip>(Clips + names[i] + ".asset");
                if (!clips[i]) throw new InvalidOperationException("Missing tutorial animation: " + names[i]);
            }
            var player = ConfigureFrames(parent, name, template, clips[0]);
            var demo = player.GetComponent<TutorialMotionGuidePlayer>() ?? player.gameObject.AddComponent<TutorialMotionGuidePlayer>();
            demo.clips = clips;
        }

        private static MotionGuideSpritePlayer ConfigureFrames(Transform parent, string name, RectTransform template, MotionGuideAnimationClip clip)
        {
            var container = parent.Find(name) as RectTransform;
            if (!container) container = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            container.SetParent(parent, false); container.gameObject.layer = 5;
            container.anchorMin = template.anchorMin; container.anchorMax = template.anchorMax;
            container.pivot = template.pivot; container.offsetMin = template.offsetMin; container.offsetMax = template.offsetMax;
            var imageNode = container.Find("Frames") as RectTransform;
            if (!imageNode) imageNode = new GameObject("Frames", typeof(RectTransform)).GetComponent<RectTransform>();
            imageNode.SetParent(container, false); imageNode.gameObject.layer = 5;
            imageNode.anchorMin = Vector2.zero; imageNode.anchorMax = Vector2.one;
            imageNode.offsetMin = imageNode.offsetMax = Vector2.zero;
            var image = imageNode.GetComponent<RawImage>() ?? imageNode.gameObject.AddComponent<RawImage>();
            image.color = Color.white; image.raycastTarget = false;
            var fit = imageNode.GetComponent<AspectRatioFitter>() ?? imageNode.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = clip.AspectRatio;
            var player = imageNode.GetComponent<MotionGuideSpritePlayer>() ?? imageNode.gameObject.AddComponent<MotionGuideSpritePlayer>();
            player.image = image;
            // Show a representative pose in Edit mode as well.
            clip.TryGetFrame(clip.startFrame, out var texture, out var uv);
            image.texture = texture; image.uvRect = uv; image.enabled = true;
            return player;
        }
    }
}
