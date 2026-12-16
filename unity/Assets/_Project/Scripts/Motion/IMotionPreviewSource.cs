using UnityEngine;

namespace Noddsay.Motion
{
    /// <summary>Optional preview extension, separate from v0.1 IMotionSource. Shares the inference capture, never opens another webcam.</summary>
    public interface IMotionPreviewSource
    {
        Texture PreviewTexture { get; }
        bool PreviewMirrored { get; }
        // Normalized mirror-view coordinates, top-left origin. Return false to use the configured team crop.
        bool TryGetPlayerRegion(int playerSlot, out Rect region);
    }
}
