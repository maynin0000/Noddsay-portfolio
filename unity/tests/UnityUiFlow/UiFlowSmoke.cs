// Copy into Assets/Editor of an isolated Unity project, never the working game project.
// Run -batchmode -executeMethod UiFlowSmoke.Start (without -quit).
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Noddsay.Core;
using Noddsay.Networking;
using Noddsay.UI.Flow;
using Noddsay.UI.Flow.Editor;
using Noddsay.UI.Flow.Screens;
using Noddsay.UI.Flow.Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class UiFlowSmoke
{
    const string Key = "noddsay.uiflow.smoke";
    static int checks;
    static UiFlowSmoke()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if(state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false)) Run();
        };
    }
    public static void Start()
    {
        if(!File.Exists("UIFLOW_SMOKE_ONLY")) throw new InvalidOperationException("Isolated test project marker required.");
        PlayerSettings.companyName="noddsay-test"; PlayerSettings.productName="uiflow-smoke";
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/Sandbox/Sandbox_UIFlow.unity");
        var flow=UnityEngine.Object.FindFirstObjectByType<UIFlowController>();
        var socket=new TcpListener(IPAddress.Loopback,0); socket.Start();
        int port=((IPEndPoint)socket.LocalEndpoint).Port; socket.Stop();
        SessionState.SetInt(Key+".port",port);
        flow.apiUrl="http://127.0.0.1:"+port+"/api/v1";
        flow.useServerAuth=true; flow.simulateGameplay=false; flow.useWebcam=false;
        flow.startScreen=FlowScreenId.Login; flow.fadeSeconds=0;
        EditorSceneManager.SaveScene(flow.gameObject.scene);
        SessionState.SetBool(Key,true);
        EditorApplication.isPlaying=true;
    }
    static void Check(bool value,string label)
    { if(!value) throw new Exception(label); checks++; Debug.Log("UIFLOW_CHECK "+label); }
    static async Task Until(Func<bool> ready,string label)
    {
        var end=DateTime.UtcNow.AddSeconds(12);
        while(!ready()) { if(DateTime.UtcNow>end) throw new TimeoutException(label); await Task.Delay(50); }
    }
    static async Task Shot(string name)
    {
        Directory.CreateDirectory("UiFlowEvidence");
        await Task.Delay(150);
        var canvas=UnityEngine.Object.FindFirstObjectByType<Canvas>();
        var camera=Camera.main;
        var previousMode=canvas.renderMode; var previousCamera=canvas.worldCamera;
        var render=new RenderTexture(1280,720,24);
        var previousActive=RenderTexture.active;
        try
        {
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera; canvas.planeDistance=1;
            camera.targetTexture=render; Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active=render;
            var texture=new Texture2D(1280,720,TextureFormat.RGB24,false);
            texture.ReadPixels(new Rect(0,0,1280,720),0,0); texture.Apply();
            File.WriteAllBytes("UiFlowEvidence/"+name+".png",texture.EncodeToPNG()); UnityEngine.Object.Destroy(texture);
        }
        finally
        {
            camera.targetTexture=null; RenderTexture.active=previousActive;
            canvas.renderMode=previousMode; canvas.worldCamera=previousCamera; render.Release(); UnityEngine.Object.Destroy(render);
        }
    }
    static async void Run()
    {
        SessionState.SetBool(Key,false);
        try
        {
            using var server=new Fixture(SessionState.GetInt(Key+".port",0));
            await Task.Delay(200);
            var flow=UnityEngine.Object.FindFirstObjectByType<UIFlowController>();
            Check(!ServerAuthService.Describe(new ApiException(409,new ApiError{code="EMAIL_ALREADY_EXISTS"})).Contains("Google"),"duplicate email does not suggest Google linking");
            foreach(string code in new[]{"CONTENT_VERSION_MISMATCH","IDEMPOTENCY_CONFLICT","MAP_NOT_AVAILABLE","ITEM_NOT_AVAILABLE"})
                Check(ServerAuthService.Describe(new ApiException(409,new ApiError{code=code})).Contains("저장할 수 없어요"),"progress error explained: "+code);
            Check(ServerAuthService.Describe(new ApiException(409,new ApiError{code="FUTURE_CONFLICT",message="서버 안내"}))=="서버 안내","unknown conflict preserves server message");
            AppSession.KeepLogin=false;
            flow.Go(FlowScreenId.Login);
            var login=flow.Get<LoginScreen>();
            Check(!login.kakaoButton.gameObject.activeSelf && !login.findButton.gameObject.activeSelf,"unsupported login controls hidden");
            await Shot("login");
            login.signupButton.onClick.Invoke();
            var signup=flow.Get<SignupScreen>();
            signup.emailInput.text="uiflow@example.test"; signup.nicknameInput.text="로컬 네 명";
            signup.passwordInput.text=signup.passwordConfirmInput.text="abcdefghijkl";
            foreach(var agreement in signup.agreements) agreement.isOn=true;
            Check(signup.submitButton.interactable && !signup.idInput.gameObject.activeSelf,"email signup accepts server password policy without fake ID check");
            await Shot("signup");
            signup.submitButton.onClick.Invoke();
            var chars=flow.Get<CharacterSelectScreen>();
            await Until(()=>flow.Current==FlowScreenId.CharacterSelect && chars.mapButtonLabel.text=="다시 불러오기","catalog error state");
            Check(server.Signups==1 && flow.Auth.IsLoggedIn,"signup automatically logs into shared session");
            server.FailCatalog=false; chars.mapButton.onClick.Invoke();
            await Until(()=>chars.cards[0].button.interactable,"catalog retry");
            Check(!chars.cards[4].button.interactable,"locked character cannot be selected");
            for(int i=0;i<4;i++) chars.cards[i].button.onClick.Invoke();
            Check(flow.Match.characterIds.SequenceEqual(new[]{"char-0","char-1","char-2","char-3"}),"server asset keys map independently of API order");
            await Shot("characters");
            chars.mapButton.onClick.Invoke();
            var maps=flow.Get<MapSelectScreen>();
            Check(!maps.startButton.interactable && flow.Match.mapId==null,"empty maps block game start");
            server.EmptyMaps=false; maps.backButton.onClick.Invoke();
            await Until(()=>chars.mapButton.interactable,"reload maps");
            chars.mapButton.onClick.Invoke();
            maps.riverCard.onClick.Invoke();
            Check(flow.Match.mapId=="map-b","map selection uses server IDs");
            await Shot("maps");
            maps.startButton.onClick.Invoke();
            await Until(()=>flow.Current==FlowScreenId.MotionCheck,"prepare map detail");
            Check(flow.Content.SelectedMap.mapVersion=="2.0.0","start obtains latest map detail");
            Check(!flow.BeginRound(),"real game requires four tracked people");
            var motion=flow.Get<MotionCheckScreen>();
            flow.SetTrackingStatus(true,3);
            Check(!flow.BeginRound(),"three people cannot start a real round");
            motion.backButton.onClick.Invoke();
            Check(flow.Current==FlowScreenId.MapSelect && flow.Content.Phase==LocalPlayPhase.Selection && flow.Match.PickedCount==4,"back preserves characters and resets content selection phase");
            maps.startButton.onClick.Invoke(); await Until(()=>flow.Current==FlowScreenId.MotionCheck,"prepare again after back");
            flow.simulateGameplay=true;
            for(int p=0;p<4;p++) motion.MarkCircleDone(p);
            motion.backButton.onClick.Invoke(); await Task.Delay(5500);
            Check(flow.Current==FlowScreenId.MapSelect && flow.Content.EventId==Guid.Empty,"back cancels countdown without starting a round");
            await Shot("motion-back");
            flow.simulateGameplay=false;
            maps.startButton.onClick.Invoke(); await Until(()=>flow.Current==FlowScreenId.MotionCheck,"real prepare after canceled countdown");
            string startedMap=null;
            flow.GameStartRequested+=(map,ids)=>startedMap=map.mapId;
            flow.SetTrackingStatus(true,4);
            Check(flow.BeginRound() && startedMap=="map-b","real adapter receives prepared map and selected characters");
            Check(flow.ReportItem("WINGS") && flow.ReportItem("WINGS",true),"real item use and counter accepted");
            var texture=new Texture2D(2,2); byte[] png=texture.EncodeToPNG(); UnityEngine.Object.Destroy(texture);
            Check(flow.ReportPhoto(png) && !flow.ReportPhoto(png),"one local photo per play");
            Check(flow.ReportGameFinished(true,0,new[]{20f,21f},new[]{.8f,.7f}),"real finish opens result");
            await Until(()=>server.ProgressBodies.Count==1,"first save attempted"); await Task.Delay(250);
            Check(flow.Content.PendingCount==1,"failed progress save stays retryable");
            flow.Get<ResultScreen>().SendMessage("SaveProgress");
            await Until(()=>flow.Content.PendingCount==0,"save retry");
            Check(server.ProgressBodies[0]==server.ProgressBodies[1] && server.ProgressPaths[0]==server.ProgressPaths[1],"result retry uses identical event ID and body");
            Check(!server.ProgressBodies[0].Contains("photo") && !server.ProgressBodies[0].Contains("winner"),"photo and ranking stay local");
            Check(flow.Content.Characters.characters.Single(c=>c.characterId=="char-4").unlocked,"receipt updates unlocks");
            await Shot("result");
            flow.RetryRound(); flow.SetTrackingStatus(true,4); Check(flow.BeginRound(),"start rejection scenario");
            server.NextProgressError="CONTENT_VERSION_MISMATCH";
            flow.ReportGameFinished(true,0,new[]{20f,21f},new[]{.8f,.7f});
            var result=flow.Get<ResultScreen>();
            await Until(()=>result.ProgressStatus.Contains("이번 경기는 저장할 수 없어요"),"terminal rejection shown");
            Check(flow.Content.PendingCount==0 && !result.ProgressStatus.Contains("저장 완료"),"rejected current round is never labeled saved");
            result.SendMessage("SaveProgress"); await Task.Delay(150);
            Check(result.ProgressStatus.Contains("이번 경기는 저장할 수 없어요"),"empty retry keeps rejection notice");
            flow.RetryRound(); flow.SetTrackingStatus(true,4); Check(flow.BeginRound(),"next round starts after permanent failure");
            flow.ReportGameFinished(true,0,new[]{20f,21f},new[]{.8f,.7f});
            await Until(()=>result.ProgressStatus.Contains("이번 경기 업적 저장 완료"),"later round saves after rejection");
            int beforeSimulation=server.ProgressBodies.Count;
            flow.Get<ResultScreen>().retryButton.onClick.Invoke();
            Check(flow.Current==FlowScreenId.MotionCheck && flow.Match.PickedCount==4 && flow.Match.mapId=="map-b" && flow.Match.photos.Count==0,"retry retains selection and clears photo");
            flow.simulateGameplay=true;
            Check(flow.BeginRound(),"preview can run without tracker");
            // Drive the preview's own result coroutine, not the real gameplay finish callback.
            flow.Get<RaceScreen>().StartCoroutine("GoResult");
            await Until(()=>flow.Current==FlowScreenId.Result,"preview result"); await Task.Delay(150);
            Check(server.ProgressBodies.Count==beforeSimulation && flow.Content.PendingCount==0,"preview awards no progress");
            flow.Get<ResultScreen>().homeButton.onClick.Invoke();
            await Until(()=>flow.Current==FlowScreenId.CharacterSelect && chars.mapButton.interactable,"return selection");
            Check(flow.Match.PickedCount==4,"return retains valid character picks");
            flow.SendMessage("Logout"); await Until(()=>flow.Current==FlowScreenId.Title,"logout");
            Check(!flow.Auth.IsLoggedIn && flow.Match.PickedCount==0 && flow.Content.Characters==null,"logout clears account data and picks");
            flow.Go(FlowScreenId.CharacterSelect); Check(flow.Current==FlowScreenId.Login,"logged-out screen guard");
            server.DelayLogin=true;
            login.idInput.text="other@example.test"; login.passwordInput.text="abcdefghijkl";
            login.loginButton.onClick.Invoke(); login.backButton.onClick.Invoke();
            await Task.Delay(700);
            Check(flow.Current==FlowScreenId.Title && !flow.Auth.IsLoggedIn,"canceled login cannot navigate or adopt late session");
            Debug.Log("UIFLOW_SMOKE_PASS checks="+checks);
            EditorApplication.Exit(0);
        }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    sealed class Fixture : IDisposable
    {
        public string NextProgressError;
        readonly HttpListener listener=new HttpListener();
        public volatile bool FailCatalog=true,EmptyMaps=true,DelayLogin;
        public int Signups;
        public readonly List<string> ProgressBodies=new List<string>(),ProgressPaths=new List<string>();
        public Fixture(int port) { listener.Prefixes.Add("http://127.0.0.1:"+port+"/"); listener.Start(); _=Loop(); }
        async Task Loop()
        {
            while(listener.IsListening)
            {
                HttpListenerContext context;
                try { context=await listener.GetContextAsync(); } catch { return; }
                _=Handle(context);
            }
        }
        async Task Handle(HttpListenerContext c)
        {
            try
            {
                string path=c.Request.Url.AbsolutePath; object body;
                if(path.EndsWith("/register")) { Signups++; body=new {userId="owner",displayName="로컬 네 명"}; }
                else if(path.EndsWith("/login"))
                {
                    if(DelayLogin) await Task.Delay(400);
                    body=new {user=new {userId="owner",displayName="로컬 네 명"},tokenType="Bearer",accessToken="fixture-access",refreshToken="fixture-refresh"};
                }
                else if(path.EndsWith("/logout")) { c.Response.StatusCode=204; c.Response.Close(); return; }
                else if(path.EndsWith("/maps")) body=new {maps=EmptyMaps ? new object[0] : new[]{Map("map-a","1.0.0"),Map("map-b","1.0.0")}};
                else if(path.Contains("/maps/")) body=Map(path.Split('/').Last(),"2.0.0");
                else if(path.EndsWith("/characters"))
                {
                    if(FailCatalog) { c.Response.StatusCode=503; body=new {code="CATALOG_UNAVAILABLE"}; }
                    else
                    {
                        string[] keys={"wing_band","ribbon","rope_knot","shell_band","wave_band","sun_medallion"};
                        body=new {characters=Enumerable.Range(0,6).Reverse().Select(i=>new {characterId="char-"+i,assetKey=keys[i],name="캐릭터 "+(i+1),active=true,unlocked=i<4})};
                    }
                }
                else if(path.EndsWith("/items")) body=new {items=new[]{new {itemId="WINGS",active=true,motionRules=new object[0]}}};
                else if(path.EndsWith("/motions")) body=new {motions=new object[0]};
                else if(path.EndsWith("/achievements")) body=new {achievements=new object[0]};
                else if(path.Contains("/progress-events/"))
                {
                    using var reader=new StreamReader(c.Request.InputStream);
                    string submitted=await reader.ReadToEndAsync();
                    ProgressBodies.Add(submitted); ProgressPaths.Add(path);
                    if(NextProgressError!=null) { c.Response.StatusCode=409; body=new {code=NextProgressError}; NextProgressError=null; }
                    else if(ProgressBodies.Count==1) { c.Response.StatusCode=503; body=new {code="TEMPORARY_FAILURE"}; }
                    else body=new {eventId=path.Split('/').Last(),acceptedAt="2030-01-01T00:00:00Z",achievements=new object[0],unlockedCharacterIds=new[]{"char-4"}};
                }
                else { c.Response.StatusCode=404; body=new {code="UNEXPECTED_PATH"}; }
                byte[] json=Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(body));
                c.Response.ContentType="application/json"; c.Response.ContentLength64=json.Length;
                await c.Response.OutputStream.WriteAsync(json,0,json.Length); c.Response.Close();
            }
            catch(Exception) { c.Response.Abort(); }
        }
        static object Map(string id,string version)=>new {mapId=id,name=id=="map-a"?"첫 번째 강":"두 번째 강",mapVersion=version,rulesVersion="1.0.0",sceneKey="FixtureRiver",active=true,checkpoints=new object[0]};
        public void Dispose() { listener.Stop(); listener.Close(); }
    }
}
#endif
