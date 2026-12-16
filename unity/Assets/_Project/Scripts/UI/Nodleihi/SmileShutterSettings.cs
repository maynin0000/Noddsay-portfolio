using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    [CreateAssetMenu(menuName="Noddsay/UI/Smile Shutter Settings")]
    public sealed class SmileShutterSettings : ScriptableObject
    {
        [Range(.1f,1)] public float minimumConfidence=.75f;
        [Range(4,15)] public int framesPerSecond=8;
        [Range(128,640)] public int maximumDimension=480;
        [Range(.25f,2)] public float secondsBefore=1;
        [Range(.5f,3)] public float secondsAfter=1.5f;
        [Min(2)] public float captureInterval=8;
        [Range(1,8),Tooltip("Maximum retained clips per team; one team cannot consume the other team's album capacity.")] public int maximumClips=4;
    }
}
