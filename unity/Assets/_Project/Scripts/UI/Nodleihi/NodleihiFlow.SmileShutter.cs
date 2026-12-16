using Noddsay.Nodleihi.UI;
using UnityEngine;
using Noddsay.Motion;

namespace Noddsay.Nodleihi
{
    public sealed partial class NodleihiFlow
    {
        // Older prefab compatibility only; production capture belongs to RaceSession/CameraMotionSource.
        [HideInInspector] public SmileShutterRecorder smileShutter;
        public ResultPresentationSettings resultPresentation;
        private Coroutine resultTransition;
        private CameraMotionSource resultCameraSource;
        private void CancelResultTransition(){if(resultTransition!=null)StopCoroutine(resultTransition);resultTransition=null;}
        public int ResultMediaCount
        {
            get
            {
                int count = 0;
                if (pages == null || pages.Length <= (int)NodleihiPage.Result || !pages[(int)NodleihiPage.Result]) return count;
                foreach (var album in pages[(int)NodleihiPage.Result].GetComponentsInChildren<ResultTeamMediaView>(true)) count += album.Count;
                return count;
            }
        }
        private void ShowTeamMemories()
        {
            ClearTeamMemories();
            resultCameraSource = Stage ? Stage.CameraSource : null;
            foreach(var album in pages[(int)NodleihiPage.Result].GetComponentsInChildren<ResultTeamMediaView>(true))
                album.Populate(resultCameraSource,photos,photoTeams);
        }
        private void ClearTeamMemories()
        {
            if(pages!=null&&pages.Length>(int)NodleihiPage.Result&&pages[(int)NodleihiPage.Result])
                foreach(var album in pages[(int)NodleihiPage.Result].GetComponentsInChildren<ResultTeamMediaView>(true))album.Clear();
            if (resultCameraSource) resultCameraSource.StopHighlights();
            resultCameraSource = null;
        }
    }
}
