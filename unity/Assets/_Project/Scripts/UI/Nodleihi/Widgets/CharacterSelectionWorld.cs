using Noddsay.Nodleihi.MapSelection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Uses the product's map world and hands its live camera image to the next page.</summary>
    public sealed class CharacterSelectionWorld : MonoBehaviour
    {
        public MapDioramaRig worldPrefab;
        public CharacterSelectionBackdrop backdrop;
        private MapDioramaRig world;
        private RenderTexture target;
        private bool ownsWorld, sceneWorldWasActive;
        public MapDioramaRig World => world;
        public RenderTexture Target => target;
        private void OnEnable() { if (Application.isPlaying) CreatePreview(); }
        public void CreatePreview()
        {
            if (world || !backdrop) return;
            var flow = GetComponentInParent<NodleihiFlow>();
            var map = flow ? flow.pages[(int)NodleihiPage.Map].GetComponent<MapSelectionPresentation>() : null;
            var authoredWorld = map ? map.sceneWorld : null;
            if (!authoredWorld && !worldPrefab) return;
            ownsWorld = !authoredWorld;
            if (ownsWorld)
            {
                world = Instantiate(worldPrefab, new Vector3(0,-1800,0), Quaternion.identity);
                SceneManager.MoveGameObjectToScene(world.gameObject, gameObject.scene);
                world.name = "Character selection · map overview";
                world.gameObject.hideFlags = HideFlags.DontSave;
            }
            else { world = authoredWorld; sceneWorldWasActive = world.gameObject.activeSelf; }
            world.lens.enabled = false;
            world.gameObject.SetActive(true);
            world.lens.transform.SetPositionAndRotation(world.overview.position, world.overview.rotation);
            EnsureTarget();
            world.lens.enabled = Application.isPlaying;
        }
        private void LateUpdate() { if (world) EnsureTarget(); }
        private void EnsureTarget()
        {
            var rect = backdrop.rectTransform.rect;
            float aspect = rect.height > 0 ? rect.width / rect.height : 16f/9;
            // Match the map viewport exactly so the handoff never reallocates a blank image.
            int width = Mathf.Clamp(Screen.width, 1280, 1920);
            int height = Mathf.Max(1,Mathf.RoundToInt(width/aspect));
            if (target && target.width == width && target.height == height) return;
            if (target) { world.lens.targetTexture = null; target.Release(); Destroy(target); }
            target = new RenderTexture(width,height,24,RenderTextureFormat.ARGB32)
            { name = "Character selection · live world", antiAliasing = 2, hideFlags = HideFlags.DontSave };
            target.Create(); world.lens.targetTexture = target; world.lens.aspect = aspect;
            backdrop.SetLiveSource(target);
        }
        private void OnDisable() => Release();
        private void OnDestroy() => Release();
        public bool TransferTo(MapSelectionPresentation destination)
        {
            if (!world || !target || !destination) return false;
            destination.ReceivePreview(world, target, ownsWorld, sceneWorldWasActive);
            world = null; target = null; ownsWorld = false;
            return true;
        }
        private void Release()
        {
            if (backdrop) backdrop.SetLiveSource(null);
            if (world)
            {
                world.lens.enabled = false; world.lens.targetTexture = null;
                world.gameObject.SetActive(false);
                if (ownsWorld) Destroy(world.gameObject);
                world = null;
            }
            ownsWorld = false;
            if (target) { target.Release(); Destroy(target); target = null; }
        }
    }
}
