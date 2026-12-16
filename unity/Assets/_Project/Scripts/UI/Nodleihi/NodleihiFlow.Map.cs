using System;
using Noddsay.Nodleihi.MapSelection;

namespace Noddsay.Nodleihi
{
    public sealed partial class NodleihiFlow
    {
        private MapSelectionPresentation mapPresentation;
        private void WireMapPresentation()
        {
            mapPresentation = pages[(int)NodleihiPage.Map].GetComponent<MapSelectionPresentation>();
            if (!mapPresentation)
            {
                Bind(NodleihiPage.Map, "Desert", () => Notify("사막 맵은 아직 준비 중이에요."));
                Bind(NodleihiPage.Map, "River", () => SelectStage(0));
                return;
            }
            mapPresentation.SelectionChanged += SelectMapDestination;
            unbind.Add(() => { if (mapPresentation) mapPresentation.SelectionChanged -= SelectMapDestination; });
        }
        private void SelectMapDestination(MapDestination destination)
        {
            selectedStage = destination && destination.stage && stages ? Array.IndexOf(stages.Stages, destination.stage) : -1;
            RefreshMapAvailability();
        }
        private void RefreshMapAvailability()
        {
            var stage = SelectedStage;
            bool available = stage && (IsOffline || Service.FindMap(stage.serverSceneKey) != null);
            mapPresentation.SetAvailability(available);
        }
    }
}
