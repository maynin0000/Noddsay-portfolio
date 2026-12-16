using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Copies the existing preview using exactly the same mirror-view convention as the camera HUD.</summary>
    public static class PlayerPhotoCapture
    {
        public static Texture2D Capture(Texture source, Rect mirrorRegion, bool mirrored, int maximumDimension)
        {
            if (!source || source.width <= 0 || source.height <= 0 || mirrorRegion.width <= 0 || mirrorRegion.height <= 0)
                return null;
            float left = Mathf.Clamp01(mirrorRegion.xMin), top = Mathf.Clamp01(mirrorRegion.yMin);
            float right = Mathf.Clamp01(mirrorRegion.xMax), bottom = Mathf.Clamp01(mirrorRegion.yMax);
            if (right <= left || bottom <= top) return null;
            var region = Rect.MinMaxRect(left, top, right, bottom);
            float width = source.width * region.width, height = source.height * region.height;
            float scale = Mathf.Min(1f, Mathf.Max(1, maximumDimension) / Mathf.Max(width, height));
            int w = Mathf.Max(1, Mathf.RoundToInt(width * scale)), h = Mathf.Max(1, Mathf.RoundToInt(height * scale));
            var uv = VisionCameraFeed.ToUv(region, mirrored);
            var previous = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D shot = null;
            try
            {
                Graphics.Blit(source, rt, new Vector2(uv.width, uv.height), new Vector2(uv.x, uv.y));
                RenderTexture.active = rt;
                shot = new Texture2D(w, h, TextureFormat.RGB24, false) { name = "Temporary player webcam photo" };
                shot.ReadPixels(new Rect(0, 0, w, h), 0, 0); shot.Apply(false, false);
                return shot;
            }
            catch { if (shot) Object.Destroy(shot); throw; }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); }
        }
    }
}
