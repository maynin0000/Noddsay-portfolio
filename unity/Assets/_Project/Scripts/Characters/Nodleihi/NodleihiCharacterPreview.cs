using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;

namespace Noddsay.Nodleihi.Characters
{
    /// <summary>Independent model turntables, with bounded cameras and local lighting.</summary>
    public sealed class NodleihiCharacterPreview : MonoBehaviour, IDragHandler, ICanvasRaycastFilter
    {
        public RawImage viewport;
        public Image portrait;
        [Tooltip("Presentation-only facing offset for opposing teams.")]
        public float facingYaw;
        [Range(0, 360)] public float revealSpinDegrees = 360;
        [Min(.1f)] public float revealSpinSeconds = .7f;
        [Range(.65f,.95f)] public float heightFill = .88f;
        [Range(0,.15f)] public float groundLine = .035f;
        [Tooltip("Optional isolated studio lighting used only by selection previews.")]
        public Shader studioShader;
        private readonly List<Material> studioMaterials = new List<Material>();
        private static readonly HashSet<int> occupied = new HashSet<int>();
        private GameObject stage, model;
        private Camera lens;
        private RenderTexture texture;
        private float spinAge = 1;
        private Quaternion spinStart;
        private int bay = -1;
        private NodleihiCharacter current;

        public bool HasModel => model;
        public bool IsRevealing => model && revealSpinDegrees > 0 && spinAge < revealSpinSeconds;
        public Vector2 GroundViewportPoint { get; private set; } = new Vector2(.5f,.05f);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPreviewSlots()
        {
            occupied.Clear();
            // Old DontSave previews can survive an editor reload with no valid scene.
            foreach (var orphan in Resources.FindObjectsOfTypeAll<GameObject>())
                if (!orphan.scene.IsValid() && !orphan.transform.parent && orphan.name.StartsWith("Character preview stage ") && (orphan.hideFlags & HideFlags.DontSave) != 0)
                    DestroyImmediate(orphan);
        }
        public void Show(NodleihiCharacter definition)
        {
            if (definition == current && model) return;
            Release();
            portrait.gameObject.SetActive(definition && !definition.modelPrefab);
            if (!definition) { viewport.gameObject.SetActive(false); return; }
            portrait.sprite = definition.portrait;
            portrait.gameObject.SetActive(!definition.modelPrefab);
            viewport.gameObject.SetActive(definition.modelPrefab);
            if (!definition.modelPrefab) return;
            current = definition;
            bay = 0; while (occupied.Contains(bay)) bay++; occupied.Add(bay);
            stage = new GameObject("Character preview stage " + bay);
            stage.transform.position = new Vector3(1000 + bay * 40, -1000, 1000);
            stage.hideFlags = HideFlags.DontSaveInEditor;
            model = Instantiate(definition.modelPrefab, stage.transform);
            model.transform.localPosition = Vector3.zero;
            model.transform.localEulerAngles = definition.previewEuler + Vector3.up * facingYaw;
            model.transform.localScale *= definition.previewScale;
            foreach (var c in model.GetComponentsInChildren<Collider>()) c.enabled = false;
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
            foreach (var body in model.GetComponentsInChildren<Rigidbody>()) body.isKinematic = true;
            if (studioShader) studioMaterials.AddRange(ApplyStudioMaterials(model, studioShader));
            else
            {
                LocalLight("Key", new Vector3(-3, 4, 4), 24, Color.white);
                LocalLight("Fill", new Vector3(3, 2, -2), 12, new Color(.8f, .9f, 1));
            }
            var cameraGo = new GameObject("Turntable camera", typeof(Camera));
            cameraGo.transform.SetParent(stage.transform, false);
            lens = cameraGo.GetComponent<Camera>();
            lens.cullingMask = 1 << 30;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = Color.clear;
            lens.allowHDR = false;
            var cameraData = lens.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = false; cameraData.volumeLayerMask = 0; cameraData.renderShadows = false;
            lens.orthographic = true; lens.nearClipPlane = .1f; lens.farClipPlane = 18;
            var bounds = new Bounds(model.transform.position + Vector3.up, Vector3.one * 2);
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0) { bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds); }
            if (definition.previewBounds.size.y > .01f)
                bounds = new Bounds(model.transform.TransformPoint(definition.previewBounds.center), definition.previewBounds.size * definition.previewScale);
            var viewRect = viewport.rectTransform.rect;
            float aspect = viewRect.height > 0 ? viewRect.width/viewRect.height : 240f/265;
            // Use a shared visible height and foot line. Width must not shrink broad-headed characters.
            lens.orthographicSize = bounds.extents.y / heightFill;
            Vector3 centre = new Vector3(bounds.center.x, bounds.min.y + lens.orthographicSize*(1-2*groundLine), bounds.center.z);
            lens.transform.position = centre + new Vector3(0, 0, 9);
            lens.transform.LookAt(centre);
            texture = new RenderTexture(Mathf.RoundToInt(720*aspect), 720, 24) { name = "Character turntable " + bay, antiAliasing = 4 };
            lens.targetTexture = texture;
            lens.aspect = aspect;
            Vector3 ground = lens.WorldToViewportPoint(new Vector3(bounds.center.x,bounds.min.y,bounds.center.z));
            GroundViewportPoint = new Vector2(ground.x,ground.y);
            viewport.texture = texture;
            ReplayReveal();
        }
        private void LocalLight(string label, Vector3 position, float intensity, Color color)
        {
            var go = new GameObject(label, typeof(Light)); go.transform.SetParent(stage.transform, false);
            go.transform.localPosition = position;
            var light = go.GetComponent<Light>(); light.type = LightType.Point; light.range = 14;
            light.intensity = intensity; light.color = color; light.cullingMask = 1 << 30; light.shadows = LightShadows.None;
        }
        public void ReplayReveal()
        {
            if (!model) return;
            spinStart = model.transform.localRotation;
            spinAge = 0;
        }
        private void Update() => TickReveal(Time.unscaledDeltaTime);
        public void TickReveal(float seconds)
        {
            if (!IsRevealing) return;
            spinAge = Mathf.Min(revealSpinSeconds, spinAge + Mathf.Max(0,seconds));
            float t = Mathf.SmoothStep(0, 1, spinAge/revealSpinSeconds);
            model.transform.localRotation = spinStart * Quaternion.Euler(0,revealSpinDegrees*t,0);
            if (spinAge >= revealSpinSeconds && Mathf.Approximately(revealSpinDegrees,360))
                model.transform.localRotation = spinStart;
        }
        public void OnDrag(PointerEventData e) { if (model) { spinAge = revealSpinSeconds; model.transform.Rotate(0, -e.delta.x * .65f, 0); } }
        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            // The wider render frame may overlap its neighbour, but its input must stay in this seat.
            var seat = transform.parent as RectTransform;
            return !seat || RectTransformUtility.RectangleContainsScreenPoint(seat,screenPoint,eventCamera);
        }
        private void OnDisable() => Release();
        private void OnDestroy() => Release();
        public static List<Material> ApplyStudioMaterials(GameObject figure, Shader shader)
        {
            var cache = new Dictionary<Material, Material>();
            foreach (var renderer in figure.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i=0;i<materials.Length;i++)
                {
                    var source=materials[i]; if(!source) continue;
                    if(!cache.TryGetValue(source,out var studio))
                    {
                        studio=new Material(shader){name=source.name+" (selection studio)",hideFlags=HideFlags.HideAndDontSave};
                        string map=source.HasProperty("_BaseMap")?"_BaseMap":"_MainTex";
                        if(source.HasProperty(map))
                        {
                            studio.SetTexture("_BaseMap",source.GetTexture(map));
                            studio.SetTextureScale("_BaseMap",source.GetTextureScale(map));studio.SetTextureOffset("_BaseMap",source.GetTextureOffset(map));
                        }
                        studio.SetColor("_BaseColor",source.HasProperty("_BaseColor")?source.GetColor("_BaseColor"):source.HasProperty("_Color")?source.GetColor("_Color"):Color.white);
                        if (source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap"))
                        {
                            studio.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
                            studio.SetFloat("_BumpScale", source.HasProperty("_BumpScale") ? Mathf.Min(.65f, source.GetFloat("_BumpScale")) : .65f);
                        }
                        else studio.SetFloat("_BumpScale", 0);
                        studio.SetFloat("_Cutoff",source.HasProperty("_AlphaClip")&&source.GetFloat("_AlphaClip")>0&&source.HasProperty("_Cutoff")?source.GetFloat("_Cutoff"):0);
                        cache.Add(source,studio);
                    }
                    materials[i]=studio;
                }
                renderer.sharedMaterials=materials;
            }
            return new List<Material>(cache.Values);
        }
        private void Release()
        {
            if (lens) lens.targetTexture = null;
            if (viewport) viewport.texture = null;
            if (stage) { stage.SetActive(false); Destroy(stage); }
            if (texture) { texture.Release(); Destroy(texture); }
            foreach(var material in studioMaterials) if(material) Destroy(material);
            studioMaterials.Clear();
            if (bay >= 0) occupied.Remove(bay);
            bay = -1; current = null; stage = model = null; texture = null; lens = null;
        }
    }
}
