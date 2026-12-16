#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using Noddsay.Core;
using UnityEngine;

namespace Noddsay.Nodleihi
{
    public sealed partial class NodleihiFlow
    {
        public string EditorPlaytestError { get; private set; }

        /// <summary>Editor launcher only: prepare the real match using local content and the existing fake-input path.</summary>
        public IEnumerator EnterEditorPlaytest(StageDefinition definition)
        {
            EditorPlaytestError = null;
            if (!definition || characters == null) { EditorPlaytestError = "맵과 캐릭터 정의가 필요합니다."; yield break; }
            int index = stages && stages.Stages != null ? Array.IndexOf(stages.Stages, definition) : -1;
            if (index < 0) { EditorPlaytestError = "선택한 맵이 Frontend의 StageCatalog에 등록되어 있지 않습니다."; yield break; }
            int[] picks = Enumerable.Range(0, characters.Length)
                .Where(c => characters[c] && characters[c].rowerPrefab && characters[c].modelPrefab)
                .Take(Match.picks.Length).ToArray();
            if (picks.Length != Match.picks.Length) { EditorPlaytestError = "플레이어 수만큼 탑승 가능한 캐릭터 정의가 필요합니다."; yield break; }

            if (AppBootstrap.Instance) AppBootstrap.Instance.InputMode = MotionInputMode.Keyboard;
            else editorInputMode = MotionInputMode.Keyboard;
            Service = offlineService;
            Session.Reset();
            selectedStage = index;
            for (int player = 0; player < picks.Length; player++) Session.Select(picks[player]);
            CommitPicks();
            Match.mapId = definition.sceneName;
            Match.mapName = definition.displayName;
            // Offline preparation is synchronous and performs no HTTP request.
            try { Service.PrepareAsync(System.Threading.CancellationToken.None).GetAwaiter().GetResult(); }
            catch (Exception e) { EditorPlaytestError = e.Message; }
            if (EditorPlaytestError != null) yield break;
            Navigate(NodleihiPage.Camera);
            int version = pageVersion;
            float deadline = Time.realtimeSinceStartup + 60f;
            while (!stageReady && stageLoadError == null && IsCurrent(version) && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (!IsCurrent(version)) { EditorPlaytestError = "화면 이동으로 맵 테스트 시작이 취소되었습니다."; yield break; }
            if (!stageReady || !KeyboardInput || !Stage.KeyboardSource || !Stage.KeyboardSource.HasValidKeyboardBindings)
            { EditorPlaytestError = stageLoadError ?? "맵 또는 키보드 입력 설정을 준비하지 못했습니다."; yield break; }

            // Ready gestures travel through FakeMotionSource -> router, just as in an offline manual run.
            DevConfirmAll();
            while (!CanStartRace && IsCurrent(version) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!IsCurrent(version) || !CanStartRace)
            { EditorPlaytestError = "경기 준비에 실패했습니다. 입력·보트 연결을 확인하세요."; yield break; }
            // The direct-map shortcut skips tutorials, not the shared traffic-light countdown.
            StartCountdown();
            while (IsCurrent(version) && !RaceRunning && Time.realtimeSinceStartup < deadline) yield return null;
            if (!RaceRunning)
                EditorPlaytestError = "경기 준비에 실패했습니다. 입력·보트 연결을 확인하세요.";
        }
    }
}
#endif
