using System;
using System.Collections.Generic;
using System.IO;
using Noddsay.Motion;
using Noddsay.Nodleihi.UI;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Imports the approved animation manifest and upgrades only the shared guide widget.</summary>
    public static class MotionGuideAnimationInstaller
    {
        private const string Folder = "Assets/_Project/Settings/UI/MotionGuideAnimations";
        [Serializable] private sealed class Manifest { public int version; public ClipSpec[] clips; }
        [Serializable] private sealed class ClipSpec
        {
            public int number, frameCount, columns, rows, frameSize, contentWidth, contentHeight, padding;
            public int startFrame = 18;
            public float framesPerSecond;
            public string key, motion, label;
            public string[] pages;
        }

        [MenuItem("noddsay/UI/Apply Animated Motion Guides")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play before importing guides.");
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Folder + "/manifest.json"));
            if (manifest?.clips == null || manifest.clips.Length == 0) throw new InvalidDataException("Motion animation manifest is empty.");
            var grouped = new Dictionary<MotionCode, List<MotionGuideAnimationClip>>();
            var catalog = AssetDatabase.LoadAssetAtPath<MotionGuideCatalog>(RaceMotionGuideInstaller.CatalogPath);
            if (!catalog) throw new InvalidOperationException("Install the shared motion guide first.");
            foreach (var spec in manifest.clips)
            {
                if (!Enum.TryParse(spec.motion, out MotionCode motion) || !catalog.TryGet(motion, out _))
                    throw new InvalidDataException("Unknown motion in manifest: " + spec.motion);
                string path = Folder + "/" + spec.key + ".asset";
                var clip = AssetDatabase.LoadAssetAtPath<MotionGuideAnimationClip>(path);
                if (!clip) { clip = ScriptableObject.CreateInstance<MotionGuideAnimationClip>(); AssetDatabase.CreateAsset(clip, path); }
                clip.name = spec.key; clip.viewLabel = spec.label;
                clip.frameCount = spec.frameCount; clip.framesPerSecond = spec.framesPerSecond;
                clip.startFrame = spec.startFrame;
                clip.columns = spec.columns; clip.rows = spec.rows; clip.frameSize = spec.frameSize; clip.padding = spec.padding;
                clip.contentWidth = spec.contentWidth; clip.contentHeight = spec.contentHeight;
                clip.pages = new Texture2D[spec.pages.Length];
                for (int i = 0; i < spec.pages.Length; i++)
                {
                    string atlas = spec.pages[i];
                    var importer = AssetImporter.GetAtPath(atlas) as TextureImporter;
                    if (!importer) throw new InvalidDataException("Missing atlas: " + atlas);
                    importer.textureType = TextureImporterType.Default;
                    importer.alphaSource = TextureImporterAlphaSource.FromInput;
                    importer.alphaIsTransparency = true; importer.isReadable = false;
                    importer.mipmapEnabled = false; importer.sRGBTexture = true;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.wrapMode = TextureWrapMode.Clamp; importer.filterMode = FilterMode.Bilinear;
                    importer.maxTextureSize = 1024;
                    importer.textureCompression = TextureImporterCompression.Compressed;
                    importer.compressionQuality = 50;
                    importer.SaveAndReimport();
                    clip.pages[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(atlas);
                }
                if (!clip.TryGetFrame(0, out _, out _) || !clip.TryGetFrame(clip.frameCount - 1, out _, out _))
                    throw new InvalidDataException("Invalid first/last atlas frame: " + spec.key);
                EditorUtility.SetDirty(clip); AssetDatabase.SaveAssetIfDirty(clip);
                if (!grouped.TryGetValue(motion, out var sequence)) grouped[motion] = sequence = new List<MotionGuideAnimationClip>();
                sequence.Add(clip);
            }
            foreach (var entry in catalog.entries)
            {
                if (entry == null) continue;
                if (grouped.TryGetValue(entry.motion, out var sequence)) entry.animations = sequence.ToArray();
                if (entry.motion == MotionCode.Patmat) entry.instruction = "둘 다 팔을 곧게 뻗어 주먹을 맞대 주세요";
                if (entry.motion == MotionCode.Fusion) entry.instruction = "기울이며 위아래 손을 모두 맞대 주세요";
                if (entry.motion == MotionCode.Bow) entry.instruction = "상체를 숙여 주세요 · 정면/옆모습";
            }
            EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssetIfDirty(catalog);
            RaceMotionGuideInstaller.Apply();
            Debug.Log("Installed " + manifest.clips.Length + " balloon animation views for " + grouped.Count + " motion codes; shared HUD only.");
        }
    }
}
