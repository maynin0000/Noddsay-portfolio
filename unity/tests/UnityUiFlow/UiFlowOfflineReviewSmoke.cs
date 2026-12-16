// Copy into Assets/Editor of an isolated project. No HTTP, account creation or camera access.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Threading.Tasks;
using Noddsay.Core;
using Noddsay.Networking;
using Noddsay.UI.Flow;
using Noddsay.UI.Flow.Screens;
using Noddsay.UI.Flow.Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class UiFlowOfflineReviewSmoke
{
    const string Key="noddsay.uiflow.offline.review";
    static int checks;
    static UiFlowOfflineReviewSmoke()
    {
        EditorApplication.playModeStateChanged += state => {
            if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false)) Run();
        };
    }
    public static void Start()
    {
        if(!File.Exists("UIFLOW_SMOKE_ONLY")) throw new InvalidOperationException("Isolated project marker required.");
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/Sandbox/Sandbox_UIFlow.unity");
        var flow=UnityEngine.Object.FindFirstObjectByType<UIFlowController>();
        flow.useServerAuth=false; flow.simulateGameplay=true; flow.useWebcam=false; flow.fadeSeconds=0;
        flow.startScreen=FlowScreenId.Title;
        EditorSceneManager.SaveScene(flow.gameObject.scene);
        SessionState.SetBool(Key,true); EditorApplication.isPlaying=true;
    }
    static void Check(bool value,string label)
    {if(!value) throw new Exception(label); checks++; Debug.Log("UIFLOW_OFFLINE_CHECK "+label);}
    static async void Run()
    {
        SessionState.SetBool(Key,false);
        try
        {
            await Task.Delay(100);
            var flow=UnityEngine.Object.FindFirstObjectByType<UIFlowController>();
            Check(!flow.useServerAuth && AppSession.Api==null,"sandbox makes no API client");
            Check(!ServerAuthService.Describe(new ApiException(409,new ApiError{code="EMAIL_ALREADY_EXISTS"})).Contains("Google"),"email conflict excludes Google guidance");
            foreach(string code in new[]{"CONTENT_VERSION_MISMATCH","IDEMPOTENCY_CONFLICT","MAP_NOT_AVAILABLE","ITEM_NOT_AVAILABLE"})
                Check(ServerAuthService.Describe(new ApiException(409,new ApiError{code=code})).Contains("저장할 수 없어요"),"progress message "+code);
            Check(ServerAuthService.Describe(new ApiException(409,new ApiError{code="FUTURE_CONFLICT",message="서버 안내"}))=="서버 안내","unknown conflict preserves server message");
            Check(ServerAuthService.Describe(new ApiException(409,new ApiError{code="GOOGLE_ACCOUNT_LINK_REQUIRED"})).Contains("Google"),"link conflict explains Google linking");
            flow.Go(FlowScreenId.MotionCheck);
            var motion=flow.Get<MotionCheckScreen>();
            Check(motion.backButton!=null && motion.backButton.gameObject.activeInHierarchy,"serialized back button visible");
            motion.backButton.onClick.Invoke();
            Check(flow.Current==FlowScreenId.MapSelect,"back opens map selection");
            flow.Go(FlowScreenId.MotionCheck);
            for(int p=0;p<4;p++) motion.MarkCircleDone(p);
            motion.backButton.onClick.Invoke(); await Task.Delay(5500);
            Check(flow.Current==FlowScreenId.MapSelect,"back cancels pending countdown");
            Check(AppSession.Api==null,"all offline checks leave server disconnected");
            Debug.Log("UIFLOW_OFFLINE_PASS checks="+checks); EditorApplication.Exit(0);
        }
        catch(Exception e) {Debug.LogException(e); Debug.LogError("UIFLOW_OFFLINE_FAIL "+e.Message); EditorApplication.Exit(1);}
    }
}
#endif
