using UnityEngine;

namespace Noddsay.Core
{
    /// <summary>
    /// One playable map. The scene name, the server sceneKey and the display name are explicit data here;
    /// nothing is parsed from the "Stage01_River" naming convention, which exists only for file ordering.
    /// </summary>
    [CreateAssetMenu(fileName = "Stage", menuName = "noddsay/Stage Definition")]
    public sealed class StageDefinition : ScriptableObject
    {
        [Tooltip("Shown on the map card and the result screen.")]
        public string displayName = "강";
        [Tooltip("Scene name in Build Settings, loaded additively during preparation.")]
        public string sceneName = "Stage01_River";
        [Tooltip("Editor fallback when the scene is not in Build Settings (never used in a player build).")]
        public string scenePath = "Assets/_Project/Scenes/Stage01_River.unity";
        [Tooltip("sceneKey of the server map catalog entry that plays on this scene. Empty = not registered on the server yet; " +
                 "the map then cannot be prepared in server mode and the UI says so instead of inventing an id.")]
        public string serverSceneKey = "";
        [Tooltip("Course note shown under the map card (not a rule).")]
        public string courseNote = "코스 길이 약 2분";
        [Tooltip("The course has the sphinx quiz instead of the crocodile: the tutorial's last step teaches its O/X answers.")]
        public bool sphinxQuiz;

        public bool IsRegisteredOnServer => !string.IsNullOrWhiteSpace(serverSceneKey);
    }
}
