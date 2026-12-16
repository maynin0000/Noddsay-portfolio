using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Noddsay.Core;
using UnityEngine;

namespace Noddsay.Networking
{
    /// <summary>Owner-bound durable JSON queue. The game never waits for an HTTP request.</summary>
    public sealed class GameplayLogOutbox : MonoBehaviour
    {
        public static string Root => Path.Combine(Application.persistentDataPath, "gameplay-logs");
        public static string LastResult { get; private set; }
        public static string LastUploadedEventId { get; private set; }
        static GameplayLogOutbox instance;
        bool sending;
        float retryAt;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize() => Ensure();
        static void Ensure()
        {
            if (instance) return;
            var go=new GameObject("Gameplay log outbox"); DontDestroyOnLoad(go);
            instance=go.AddComponent<GameplayLogOutbox>();
            // A crash leaves the latest five-second snapshot marked INTERRUPTED.
            if (Directory.Exists(Root)) foreach(var path in Directory.GetFiles(Root,"*.active",SearchOption.AllDirectories))
                try { File.Move(path,Path.ChangeExtension(path,"json")); } catch(Exception e) { Debug.LogWarning("[GameplayLog] recovery: "+e.GetType().Name); }
        }
        public static void Save(string owner, string id, JObject body, bool final)
        {
            Ensure();
            try
            {
                string account=Guid.TryParse(owner,out var user)?user.ToString("D"):"local";
                string folder=Path.Combine(Root,account);Directory.CreateDirectory(folder);
                string active=Path.Combine(folder,Guid.Parse(id).ToString("D")+".active");
                string path=final?Path.ChangeExtension(active,"json"):active;
                string tmp=path+".tmp";
                File.WriteAllText(tmp,body.ToString(Formatting.None),new System.Text.UTF8Encoding(false));
                if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
                if(final && File.Exists(active)) File.Delete(active);
                if(final) instance.retryAt=0;
            }
            catch(Exception e) { LastResult="저장 실패: "+e.GetType().Name;Debug.LogWarning("[GameplayLog] "+LastResult); }
        }
        void Update()
        {
            if(!sending && Time.realtimeSinceStartup>=retryAt) _=FlushAsync();
        }
        public static Task FlushNowAsync() { Ensure(); return instance.FlushAsync(); }
        async Task FlushAsync()
        {
            if(sending) return;
            retryAt=Time.realtimeSinceStartup+30;
            var auth=AppSession.Auth;string owner=auth?.CurrentUser?.userId;
            if(!Guid.TryParse(owner,out var user)) return;
            string folder=Path.Combine(Root,user.ToString("D"));if(!Directory.Exists(folder))return;
            sending=true;
            try
            {
                foreach(var path in Directory.GetFiles(folder,"*.json").OrderBy(File.GetLastWriteTimeUtc))
                {
                    if(auth!=AppSession.Auth || auth.CurrentUser?.userId!=owner)break;
                    string id=Path.GetFileNameWithoutExtension(path);
                    try
                    {
                        // Keep ISO date strings byte-for-byte stable across retries/time-zone changes.
                        var body=GameplayLogJson.Parse(File.ReadAllText(path));
                        var response=await auth.SendForUserAsync<JObject>(owner,"PUT","/users/me/gameplay-logs/"+id,body);
                        if((string)response["eventId"]!=id) throw new InvalidDataException("Unexpected log receipt");
                        if(auth.CurrentUser?.userId!=owner)break;
                        File.Delete(path);LastUploadedEventId=id;LastResult="저장 완료: "+id;
                        Debug.Log("[GameplayLog] stored "+id);
                    }
                    catch(ApiException e) when(e.StatusCode==400 || e.StatusCode==409 || e.StatusCode==413 || e.StatusCode==422)
                    {
                        Reject(path,e.Error?.code??e.StatusCode.ToString());
                    }
                    catch(JsonException) { Reject(path,"INVALID_LOCAL_JSON"); }
                }
            }
            catch(ApiException e)
            {
                LastResult="전송 대기: "+e.Error?.code;retryAt=Time.realtimeSinceStartup+(e.StatusCode==429?60:30);
                Debug.LogWarning("[GameplayLog] "+LastResult);
            }
            catch(Exception e) { LastResult="전송 대기: "+e.GetType().Name;Debug.LogWarning("[GameplayLog] "+LastResult); }
            finally { sending=false; }
        }
        static void Reject(string path,string reason)
        {
            // Preserve terminal rejections for inspection without blocking later valid rounds.
            File.Move(path,path+".rejected");
            File.WriteAllText(path+".reason.txt",reason);
            LastResult="검토 필요: "+reason;Debug.LogWarning("[GameplayLog] "+LastResult);
        }
        void OnDestroy() { if(instance==this)instance=null; }
    }
}
