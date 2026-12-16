using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Native sprite crops of the reference-based transparent head atlas.</summary>
    public static class CharacterSelectionConcepts
    {
        public const string Source = "Assets/_Project/Art/UI/Nodleihi/CharacterSelection/ConceptFacesClean.png";
        public static Sprite Portrait(int index) => AssetDatabase.LoadAllAssetsAtPath(Source)
            .OfType<Sprite>().First(s => s.name == $"Concept{index + 1:00}");

        public static void Ensure()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(Source);
            const string framingVersion="character-head-atlas-v3-clean-cutouts";
            if (importer.userData==framingVersion && AssetDatabase.LoadAllAssetsAtPath(Source).OfType<Sprite>().Count()==8) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 2048; importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            // Individual cutout bounds keep neighboring ears and hats out of each sprite.
            // Coordinates are measured from the top-left of the 1774 x 887 source atlas.
            Rect[] bounds = {
                new Rect(48,10,370,422), new Rect(432,42,478,373),
                new Rect(910,18,404,400), new Rect(1335,8,430,420),
                new Rect(10,447,436,421), new Rect(450,444,425,420),
                new Rect(888,450,439,410), new Rect(1330,454,437,409)
            };
            var sprites = new SpriteMetaData[8];
            for (int i = 0; i < sprites.Length; i++)
            {
                Rect b = bounds[i];
                var crop = new Rect(b.x * width/1774f, (887-b.yMax)*height/887f,
                    b.width*width/1774f, b.height*height/887f);
                sprites[i] = new SpriteMetaData { name = $"Concept{i + 1:00}", rect = crop,
                    alignment = (int)SpriteAlignment.Center, pivot = new Vector2(.5f,.5f) };
            }
            // This project has no optional 2D Sprite editor package; use the built-in importer API.
#pragma warning disable CS0618
            importer.spritesheet = sprites;
#pragma warning restore CS0618
            importer.userData=framingVersion;
            importer.SaveAndReimport();
        }
    }
}
