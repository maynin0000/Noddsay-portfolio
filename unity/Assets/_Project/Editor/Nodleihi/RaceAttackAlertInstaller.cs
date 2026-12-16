using System;
using Noddsay.Nodleihi.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Adds the team-local "under attack" banner to the race page; preserves the rest of the hand-edited flow.</summary>
    public static class RaceAttackAlertInstaller
    {
        public const string StylePath = "Assets/_Project/Settings/UI/RaceAttackAlert.asset";
        public const string TextMaterialPath = "Assets/_Project/Settings/UI/RaceAttackAlert_Jalnan2.mat";
        private const string RootPath = "Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab";

        [MenuItem("noddsay/UI/Apply Attack Alert Banner")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play before editing the prefab.");
            var root = PrefabUtility.LoadPrefabContents(RootPath);
            try { Configure(root.GetComponent<NodleihiFlow>()); PrefabUtility.SaveAsPrefabAsset(root, RootPath); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void Configure(NodleihiFlow flow)
        {
            var style = AssetDatabase.LoadAssetAtPath<RaceAttackAlertStyle>(StylePath);
            if (!style) { style = ScriptableObject.CreateInstance<RaceAttackAlertStyle>(); AssetDatabase.CreateAsset(style, StylePath); }
            var page = flow.pages[(int)NodleihiPage.Race].transform;
            if (flow.raceAttackAlert) UnityEngine.Object.DestroyImmediate(flow.raceAttackAlert.gameObject); // rebuild from the style

            var root = Stretch(page, "AttackAlerts", Vector2.zero, Vector2.one);
            root.SetAsLastSibling(); // above the motion guide and HUD
            var alert = root.gameObject.AddComponent<RaceAttackAlert>();
            alert.style = style;
            var font = flow.titleFont ? flow.titleFont : flow.bodyFont;
            var material = TextMaterial(font);
            for (int team = 0; team < alert.teams.Length; team++)
            {
                var half = Stretch(root, "Team" + (team + 1), new Vector2(team * .5f, 0), new Vector2((team + 1) * .5f, 1));
                var group = half.gameObject.AddComponent<CanvasGroup>();
                group.interactable = group.blocksRaycasts = false; group.alpha = 0;

                var edgeRect = Stretch(half, "EdgeFlash", Vector2.zero, Vector2.one);
                var edge = edgeRect.gameObject.AddComponent<AttackAlertEdgeGraphic>();
                edge.color = style.edgeColor; edge.thickness = style.edgeThickness;

                var banner = Stretch(half, "Banner", new Vector2(0, style.bannerHeight01), new Vector2(1, style.bannerHeight01));
                banner.pivot = new Vector2(.5f, .5f);
                banner.sizeDelta = new Vector2(0, style.bannerHeight); banner.anchoredPosition = Vector2.zero;
                var fill = banner.gameObject.AddComponent<Image>(); fill.color = style.bannerColor;
                var stripes = new[] { Stripe(banner, "StripeTop", 1, style), Stripe(banner, "StripeBottom", 0, style) };

                var labelRect = Stretch(banner, "Label", Vector2.zero, Vector2.one);
                var label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
                label.font = font; label.fontSharedMaterial = material;
                label.fontSize = style.fontSize; label.alignment = TextAlignmentOptions.Center;
                label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Overflow;
                label.color = style.textColor; label.text = style.lightningText;

                foreach (var graphic in half.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                alert.teams[team] = new RaceAttackAlert.TeamView { group = group, banner = banner, bannerFill = fill, stripes = stripes, label = label, edge = edge };
            }
            flow.raceAttackAlert = alert;
            EditorUtility.SetDirty(flow); EditorUtility.SetDirty(alert);
        }

        private static Image Stripe(RectTransform banner, string name, float edge, RaceAttackAlertStyle style)
        {
            var r = Stretch(banner, name, new Vector2(0, edge), new Vector2(1, edge));
            r.pivot = new Vector2(.5f, edge); r.sizeDelta = new Vector2(0, style.stripeHeight); r.anchoredPosition = Vector2.zero;
            var image = r.gameObject.AddComponent<Image>(); image.color = style.stripeColor;
            return image;
        }

        /// <summary>Thick dark-red outline and a drop shadow so the white/yellow copy reads over any scenery.</summary>
        private static Material TextMaterial(TMP_FontAsset font)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(TextMaterialPath);
            if (!material) { material = new Material(font.material) { name = "RaceAttackAlert_" + font.name }; AssetDatabase.CreateAsset(material, TextMaterialPath); }
            material.EnableKeyword("OUTLINE_ON");
            material.SetColor("_OutlineColor", new Color(.25f, 0f, .03f, 1f));
            material.SetFloat("_OutlineWidth", .3f);
            material.SetFloat("_FaceDilate", .1f);
            material.EnableKeyword("UNDERLAY_ON");
            material.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, .8f));
            material.SetFloat("_UnderlayOffsetX", .6f); material.SetFloat("_UnderlayOffsetY", -.6f);
            material.SetFloat("_UnderlayDilate", .4f); material.SetFloat("_UnderlaySoftness", .3f);
            EditorUtility.SetDirty(material); AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static RectTransform Stretch(Transform parent, string name, Vector2 min, Vector2 max)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.gameObject.layer = 5; r.SetParent(parent, false);
            r.anchorMin = min; r.anchorMax = max; r.offsetMin = r.offsetMax = Vector2.zero;
            return r;
        }
    }
}
