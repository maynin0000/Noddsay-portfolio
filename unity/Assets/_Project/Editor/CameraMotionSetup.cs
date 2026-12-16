using System;
using System.Linq;
using Noddsay.Motion;
using Unity.InferenceEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>
    /// 실제 카메라 모듈(CameraMotionSource)을 열린 씬의 Vision Input(VisionInputRouter)에 붙이고, 키보드(FakeMotionSource) ↔ 카메라를 한 번에 바꾼다.
    /// TropicalRiverSandbox는 키보드가 기본으로 저장된다(Review Vision Race · 키 회귀 검사가 FakeMotionSource를 전제로 함). 웹캠으로 할 때만 Use Camera Module.
    /// </summary>
    public static class CameraMotionSetup
    {
        public const string SandboxScenePath = "Assets/_Project/Scenes/Stage01_River.unity";
        private const string ModelDir = "Assets/_Project/Models/Motion/";

        [MenuItem("noddsay/Motion/Use Camera Module (open scene)")]
        public static void UseCamera() => Switch(true);

        [MenuItem("noddsay/Motion/Use Keyboard Fake (open scene)")]
        public static void UseKeyboard() => Switch(false);

        /// <summary>배치: TropicalRiverSandbox의 Vision Input에 카메라 모듈을 꺼진 채로 붙이고(키보드 그대로) 저장한다.</summary>
        public static void AddToSandbox()
        {
            try
            {
                var scene = EditorSceneManager.OpenScene(SandboxScenePath, OpenSceneMode.Single);
                var router = SingleRouter();
                var camera = Ensure(router);
                camera.enabled = false;
                Record(router.gameObject);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("CAMERA_MOTION_ADDED: CameraMotionSource added (disabled), router keeps " + router.MotionSourceComponent.GetType().Name);
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(1); }
        }

        /// <summary>배치 검사: 저장된 씬이 키보드 기본 · 카메라 모듈 참조가 다 있고, 카메라로 바꾸면 라우터가 카메라를 본다(씬은 저장하지 않음).</summary>
        public static void Verify()
        {
            try
            {
                EditorSceneManager.OpenScene(SandboxScenePath, OpenSceneMode.Single);
                var router = SingleRouter();
                var camera = router.GetComponent<CameraMotionSource>() ?? throw new Exception("CameraMotionSource가 없어요");
                if (!(router.MotionSourceComponent is FakeMotionSource) || camera.enabled) throw new Exception("저장된 씬은 키보드가 기본이어야 해요");
                var so = new SerializedObject(camera);
                foreach (var name in new[] { "poseDetector", "poseLandmarker", "anchorsCsv", "rowingModel" })
                    if (so.FindProperty(name).objectReferenceValue == null) throw new Exception(name + " 참조가 비었어요");
                Switch(true);
                if (!ReferenceEquals(router.MotionSourceComponent, camera) || !camera.enabled || router.GetComponent<FakeMotionSource>().enabled) throw new Exception("카메라로 바꾸기 실패");
                Switch(false);
                if (!(router.MotionSourceComponent is FakeMotionSource) || camera.enabled) throw new Exception("키보드로 되돌리기 실패");
                Debug.Log("CAMERA_MOTION_VERIFY_PASS: saved scene uses keyboard; camera module references set; switch both ways.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(1); }
        }

        private static void Switch(bool useCamera)
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Play를 끈 뒤 바꿔 주세요.");
            var router = SingleRouter();
            var camera = Ensure(router);
            var fake = router.GetComponent<FakeMotionSource>();
            if (!useCamera && fake == null) throw new InvalidOperationException("이 Vision Input에는 FakeMotionSource가 없어요.");
            camera.enabled = useCamera;
            if (fake != null) fake.enabled = !useCamera;
            router.MotionSourceComponent = useCamera ? camera : fake;
            Record(router.gameObject);
            EditorSceneManager.MarkSceneDirty(router.gameObject.scene);
            Debug.Log(useCamera ? "Vision Input → CameraMotionSource(웹캠 인식). 씬을 저장하면 키보드 검사 도구는 다시 키보드로 바꾼 뒤 쓰세요."
                                : "Vision Input → FakeMotionSource(키보드).");
        }

        private static VisionInputRouter SingleRouter()
        {
            var routers = Object.FindObjectsByType<VisionInputRouter>(FindObjectsInactive.Include)
                .Where(r => r.gameObject.activeInHierarchy).ToArray();
            if (routers.Length != 1) throw new InvalidOperationException("열린 씬에 활성 VisionInputRouter가 하나여야 해요(지금 " + routers.Length + "개).");
            return routers[0];
        }

        // 라우터와 같은 오브젝트에 CameraMotionSource를 두고 모델 · 자료 참조를 채운다
        private static CameraMotionSource Ensure(VisionInputRouter router)
        {
            var camera = router.GetComponent<CameraMotionSource>() ?? router.gameObject.AddComponent<CameraMotionSource>();
            var so = new SerializedObject(camera);
            void Set<T>(string field, string file) where T : Object
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>(ModelDir + file) ?? throw new InvalidOperationException(ModelDir + file + "을 찾지 못했어요");
                so.FindProperty(field).objectReferenceValue = asset;
            }
            Set<ModelAsset>("poseDetector", "pose_detection.onnx");
            Set<ModelAsset>("poseLandmarker", "pose_landmarks_detector_full.onnx");
            Set<TextAsset>("anchorsCsv", "anchors.csv");
            Set<TextAsset>("rowingModel", "rowing-model.json");
            so.ApplyModifiedPropertiesWithoutUndo();
            return camera;
        }

        private static void Record(GameObject host)
        {
            foreach (var c in host.GetComponents<MonoBehaviour>())
            {
                EditorUtility.SetDirty(c);
                if (PrefabUtility.IsPartOfPrefabInstance(c)) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            }
        }
    }
}
