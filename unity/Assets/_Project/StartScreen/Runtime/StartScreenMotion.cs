using UnityEngine;

namespace Noddsay.StartScreen
{
    /// <summary>Small ambient movements and a reversible river preview for the title scene.</summary>
    public sealed class StartScreenMotion : MonoBehaviour
    {
        public Transform boat;
        public Transform leftOar;
        public Transform rightOar;
        public Camera titleCamera;
        public StartScreenMenu menu;
        private Vector3 boatOrigin;
        private Vector3 cameraOrigin;
        private Quaternion cameraRotation;
        private Quaternion leftOrigin;
        private Quaternion rightOrigin;
        private float previewBlend;
        private float previewTime;
        private bool preview;

        private void Awake()
        {
            boatOrigin = boat.localPosition;
            cameraOrigin = titleCamera.transform.position;
            cameraRotation = titleCamera.transform.rotation;
            leftOrigin = leftOar.localRotation;
            rightOrigin = rightOar.localRotation;
        }

        public void BeginRiverPreview()
        {
            // Re-entering during the return blend continues smoothly from the current position.
            if (previewBlend <= .001f) previewTime = 0f;
            preview = true;
        }
        public void ReturnToTitle() { preview = false; }

        private void Update()
        {
            float t = Time.time;
            if (preview) previewTime += Time.deltaTime;
            previewBlend = Mathf.MoveTowards(previewBlend, preview ? 1f : 0f, Time.deltaTime * .55f);
            float travel = (1f - Mathf.Exp(-previewTime * .025f)) * 24f * previewBlend;
            Vector3 drift = new Vector3(-3.5f * previewBlend, 0, travel);
            boat.localPosition = boatOrigin + drift + new Vector3(Mathf.Sin(t * .35f) * .06f, Mathf.Sin(t * 1.25f) * .08f, 0);
            boat.localRotation = Quaternion.Euler(Mathf.Sin(t * .9f) * 1.4f, -8f + previewBlend * 8f, Mathf.Sin(t * 1.1f + 1f) * 1.2f);
            float stroke = Mathf.Sin(t * (preview ? 2.3f : 1.35f));
            leftOar.localRotation = leftOrigin * Quaternion.Euler(stroke * 7f, stroke * 12f, stroke * 3f);
            rightOar.localRotation = rightOrigin * Quaternion.Euler(stroke * 7f, -stroke * 12f, -stroke * 3f);
            Vector3 followPosition = boat.position + new Vector3(-1.5f, 4.1f, -11f);
            Vector3 idlePosition = cameraOrigin + new Vector3(Mathf.Sin(t * .14f) * .12f, Mathf.Sin(t * .22f) * .045f, 0);
            titleCamera.transform.position = Vector3.Lerp(idlePosition, followPosition, previewBlend);
            Quaternion followRotation = Quaternion.LookRotation(boat.position + new Vector3(0, 1.8f, 13) - followPosition);
            titleCamera.transform.rotation = Quaternion.Slerp(cameraRotation, followRotation, previewBlend);
        }
    }
}
