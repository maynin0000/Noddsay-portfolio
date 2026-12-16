using Noddsay.Gameplay;
using UnityEngine;

namespace Noddsay.UI
{
    /// <summary>Asset-backed horizontal item roulette for the keyboard river-race prototype.</summary>
    [DisallowMultipleComponent]
    public sealed class ItemRouletteHud : MonoBehaviour
    {
        [SerializeField] private ItemInventory inventory;
        [SerializeField] private Sprite wingsIcon;
        [SerializeField] private Sprite sirenIcon;
        [SerializeField] private Sprite lightningArrowIcon;

        private GUIStyle title, label;
        private static readonly Color Panel = new Color(.025f, .11f, .15f, .92f);
        private static readonly Color Cell = new Color(.07f, .23f, .28f, .96f);
        private static readonly Color Accent = new Color(.98f, .77f, .20f, 1f);

        public void Configure(ItemInventory targetInventory, Sprite wings, Sprite siren, Sprite lightningArrow)
        {
            inventory = targetInventory;
            wingsIcon = wings;
            sirenIcon = siren;
            lightningArrowIcon = lightningArrow;
        }

        private void OnGUI()
        {
            if (!Application.isPlaying || inventory == null) return;
            EnsureStyles();
            float scale = Screen.height / 810f;
            float width = Screen.width / scale;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            try
            {
                if (inventory.IsRouletteRolling) DrawRoulette(width);
                else if (inventory.Count > 0) DrawInventory(width);
            }
            finally { GUI.matrix = oldMatrix; }
        }

        private void DrawRoulette(float width)
        {
            const float panelWidth = 646f;
            const float panelHeight = 166f;
            float x = (width - panelWidth) * .5f;
            const float y = 286f;
            DrawRect(new Rect(x, y, panelWidth, panelHeight), Panel);
            GUI.Label(new Rect(x, y + 10f, panelWidth, 30f), "ITEM ROULETTE", title);
            RaceItemType center = inventory.RoulettePreviewItem;
            for (int i = -2; i <= 2; i++)
            {
                RaceItemType item = RaceItems.Offset(center, i);
                float cellX = x + 24f + (i + 2) * 120f;
                Rect cell = new Rect(cellX, y + 47f, 106f, 106f);
                DrawRect(cell, Cell);
                if (i == 0)
                {
                    DrawBorder(cell, Accent, 5f);
                    GUI.Label(new Rect(cellX, y + 39f, 106f, 16f), "▼", title);
                }
                DrawIcon(IconFor(item), new Rect(cellX + 9f, y + 56f, 88f, 88f));
            }
            GUI.Label(new Rect(x, y + 151f, panelWidth, 18f), "Mystery box opened — choosing an item", label);
        }

        private void DrawInventory(float width)
        {
            float panelWidth = 26f + inventory.Capacity * 94f;
            float x = width - panelWidth - 26f;
            DrawRect(new Rect(x, 312f, panelWidth, 130f), Panel);
            GUI.Label(new Rect(x + 12f, 322f, panelWidth - 24f, 22f), $"ITEM STORAGE  {inventory.Count} / {inventory.Capacity}", title);
            for (int i = 0; i < inventory.Capacity; i++)
            {
                float slotX = x + 18f + i * 94f;
                Rect slot = new Rect(slotX, 352f, 82f, 72f);
                DrawRect(slot, i < inventory.Count ? Cell : new Color(.04f, .11f, .14f, .88f));
                DrawBorder(slot, i == inventory.Count - 1 ? Accent : new Color(1f, 1f, 1f, .18f), i == inventory.Count - 1 ? 3f : 1f);
                if (i < inventory.Count) DrawIcon(IconFor(inventory.ItemAt(i)), new Rect(slotX + 7f, 355f, 68f, 68f));
            }
        }

        private void EnsureStyles()
        {
            if (title != null) return;
            title = MakeStyle(22, FontStyle.Bold, TextAnchor.MiddleCenter);
            label = MakeStyle(13, FontStyle.Normal, TextAnchor.MiddleCenter);
        }

        private Sprite IconFor(RaceItemType item)
        {
            switch (item)
            {
                case RaceItemType.Wings: return wingsIcon;
                case RaceItemType.Siren: return sirenIcon;
                case RaceItemType.LightningArrow: return lightningArrowIcon;
                default: return null;
            }
        }

        private static void DrawIcon(Sprite sprite, Rect destination)
        {
            if (sprite == null || sprite.texture == null) return;
            Rect source = sprite.textureRect;
            Texture texture = sprite.texture;
            Rect uv = new Rect(source.x / texture.width, source.y / texture.height, source.width / texture.width, source.height / texture.height);
            GUI.DrawTextureWithTexCoords(destination, texture, uv, true);
        }

        private static GUIStyle MakeStyle(int size, FontStyle weight, TextAnchor alignment)
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = weight, alignment = alignment };
            style.normal.textColor = Color.white;
            return style;
        }

        private static void DrawRect(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private static void DrawBorder(Rect rect, Color color, float thickness)
        {
            DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

    }
}
