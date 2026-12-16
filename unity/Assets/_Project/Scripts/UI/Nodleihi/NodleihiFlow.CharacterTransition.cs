using System.Collections.Generic;
using Noddsay.Nodleihi.UI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Noddsay.Nodleihi
{
    public sealed partial class NodleihiFlow
    {
        private const float CharacterExitSeconds = .72f, MapEnterSeconds = .30f;
        private readonly List<PageFadeState> characterExitGroups = new List<PageFadeState>();
        private readonly List<PageFadeState> mapEnterGroups = new List<PageFadeState>();
        private CharacterSelectionBackdrop transitioningBackdrop;
        private CharacterSelectionWorld transitioningWorld;
        private float characterMapTime;
        private bool characterMapTransition, characterMapHandedOff, characterMapNavigation;
        public bool IsCharacterMapTransitioning => characterMapTransition;

        private sealed class PageFadeState
        {
            public CanvasGroup group;
            public float alpha;
            public bool interactable, blocksRaycasts, foreground;
            public void Restore()
            {
                if (!group) return;
                group.alpha = alpha; group.interactable = interactable; group.blocksRaycasts = blocksRaycasts;
            }
        }

        public void BeginCharacterMapNavigation()
        {
            if (characterMapTransition || Current != NodleihiPage.Character) return;
            if (!contentLoaded) { LoadContent(); return; }
            if (Session.Count != 4) return;
            // Commit a team-name edit before disabling the controls.
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            var page = pages[(int)NodleihiPage.Character];
            transitioningWorld = page.GetComponentInChildren<CharacterSelectionWorld>();
            transitioningBackdrop = page.GetComponentInChildren<CharacterSelectionBackdrop>();
            if (!transitioningWorld || !transitioningBackdrop || !mapPresentation)
            {
                Navigate(NodleihiPage.Map);
                return;
            }
            characterMapTime = 0;
            characterMapHandedOff = false;
            characterMapTransition = true;
            CapturePageFade(page, transitioningBackdrop.transform, characterExitGroups);
            CapturePageFade(pages[(int)NodleihiPage.Map], mapPresentation.viewport.transform, mapEnterGroups);
            FadeForeground(mapEnterGroups, 0);
            mapPresentation.SetEntryReveal(0);
        }

        /// <summary>Unscaled, deterministic page transition; called by the flow's Update.</summary>
        public void TickCharacterMapTransition(float deltaTime)
        {
            if (!characterMapTransition) return;
            characterMapTime += Mathf.Max(0, deltaTime);
            if (!characterMapHandedOff)
            {
                float reveal = Mathf.SmoothStep(0, 1, characterMapTime / CharacterExitSeconds);
                transitioningBackdrop.SetMapReveal(reveal);
                FadeForeground(characterExitGroups, 1 - Mathf.SmoothStep(0, 1, characterMapTime / .30f));
                if (characterMapTime < CharacterExitSeconds) return;
                transitioningWorld.TransferTo(mapPresentation);
                characterMapHandedOff = true;
                // Navigate owns the normal page lifecycle. Suppress cancellation only for this handoff.
                characterMapNavigation = true;
                try { Navigate(NodleihiPage.Map); }
                finally { characterMapNavigation = false; }
            }
            float entry = Mathf.SmoothStep(0, 1, (characterMapTime - CharacterExitSeconds) / MapEnterSeconds);
            FadeForeground(mapEnterGroups, entry);
            mapPresentation.SetEntryReveal(entry);
            if (characterMapTime >= CharacterExitSeconds + MapEnterSeconds) CancelCharacterMapTransition();
        }

        private static void CapturePageFade(GameObject page, Transform background, List<PageFadeState> states)
        {
            states.Clear();
            AddFadeState(page, false, states);
            foreach (Transform child in page.transform)
                if (child != background) AddFadeState(child.gameObject, true, states);
        }
        private static void AddFadeState(GameObject node, bool foreground, List<PageFadeState> states)
        {
            var group = node.GetComponent<CanvasGroup>();
            if (!group) group = node.AddComponent<CanvasGroup>();
            states.Add(new PageFadeState { group = group, alpha = group.alpha, interactable = group.interactable,
                blocksRaycasts = group.blocksRaycasts, foreground = foreground });
            group.interactable = false;
        }
        private static void FadeForeground(List<PageFadeState> states, float alpha)
        {
            foreach (var state in states)
                if (state.foreground && state.group) state.group.alpha = state.alpha * alpha;
        }
        private void CancelCharacterMapTransition()
        {
            if (!characterMapTransition) return;
            characterMapTransition = false;
            foreach (var state in characterExitGroups) state.Restore();
            foreach (var state in mapEnterGroups) state.Restore();
            characterExitGroups.Clear(); mapEnterGroups.Clear();
            if (transitioningBackdrop) transitioningBackdrop.SetMapReveal(0);
            if (mapPresentation) mapPresentation.SetEntryReveal(1);
            transitioningBackdrop = null; transitioningWorld = null;
        }
    }
}
