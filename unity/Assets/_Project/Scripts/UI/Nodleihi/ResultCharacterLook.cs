using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Matte result-screen copies; gameplay and imported source materials are never changed.</summary>
    public static class ResultCharacterLook
    {
        public static void Apply(GameObject model, List<Material> ownedMaterials)
        {
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (!materials[i]) continue;
                    var copy = new Material(materials[i]) { name = materials[i].name + " (result matte)" };
                    if (copy.HasProperty("_Smoothness")) copy.SetFloat("_Smoothness", .24f);
                    if (copy.HasProperty("_SpecularHighlights")) copy.SetFloat("_SpecularHighlights", 0);
                    if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", copy.GetColor("_BaseColor") * new Color(.90f, .90f, .90f, 1));
                    copy.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                    materials[i] = copy; ownedMaterials.Add(copy);
                }
                renderer.sharedMaterials = materials;
            }
        }
    }
}
