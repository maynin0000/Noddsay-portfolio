using System;
using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Explicit placement of the mist-covered next stop on the horizontal map route.</summary>
    public static class MapSelectionFutureRegion
    {
        public static void Apply(MapDioramaRig rig)
        {
            if (!rig) throw new ArgumentNullException(nameof(rig));
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before moving the future region.");
            var future = rig.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("03 • An undiscovered coast", StringComparison.Ordinal));
            if (!future) throw new InvalidOperationException("The map world is missing its undiscovered coast.");
            // Map progression runs along local +X. Camera anchors and the distant nearshore stay authored.
            // x=62 now holds the Christmas island; the mist waits one slot further along the route.
            float x = Noddsay.Editor.ChristmasMapBuilder.FutureRegionX;
            future.localPosition = new Vector3(x, MapSelectionComposition.OceanHeight(x,19) + .22f, 19);
            future.localScale = Vector3.one;
            future.localRotation = Quaternion.identity;
            Persist(future);
            var coast = future.Find("Only the distant coastline is visible");
            if (coast) { coast.gameObject.SetActive(false); Persist(coast.gameObject); }
            var clouds = future.Cast<Transform>().Where(t => t.name.StartsWith("Soft fog bank", StringComparison.Ordinal)).ToArray();
            if (clouds.Length == 0) throw new InvalidOperationException("The future region is missing its fog renderer.");
            var proxy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh volumeMesh = proxy.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(proxy);
            // A single depth-aware volume replaces the overlapping flat ellipses. Retain the old
            // objects/file IDs so this migration does not break scene overrides or prefab links.
            for (int i=0; i<clouds.Length; i++)
            {
                clouds[i].gameObject.SetActive(i==0);
                Persist(clouds[i].gameObject);
                if(i!=0) continue;
                clouds[i].localPosition = new Vector3(4,3.8f,3);
                clouds[i].localScale = new Vector3(48,17,34);
                clouds[i].localRotation = Quaternion.identity;
                Persist(clouds[i]);
                var filter = clouds[i].GetComponent<MeshFilter>();
                filter.sharedMesh = volumeMesh;
                Persist(filter);
                var renderer = clouds[i].GetComponent<Renderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sharedMaterial.SetColor("_BaseColor",new Color(.98f,1.04f,1.12f,1));
                EditorUtility.SetDirty(renderer.sharedMaterial);
            }
            rig.browseEnd = future;
            Persist(rig);
            if (rig.TryGetComponent<MapDioramaPicking>(out var picking)) picking.InvalidateCache();
        }

        private static void Persist(UnityEngine.Object target)
        {
            EditorUtility.SetDirty(target);
            if (PrefabUtility.IsPartOfPrefabInstance(target)) PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }
    }
}
