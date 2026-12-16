using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Noddsay.Core;
using UnityEngine;

namespace Noddsay.Networking
{
    /// <summary>Latest cumulative state per race, durable final state, original-account ownership.</summary>
    public sealed class LiveGameplayOutbox : MonoBehaviour
    {
        public static string Root=>Path.Combine(Application.persistentDataPath,"gameplay-live");
        public static string LastResult {get;private set;}
        public static string LastUploadedEventId {get;private set;}
        static LiveGameplayOutbox instance;
        readonly Dictionary<string,long> acknowledged=new Dictionary<string,long>();
        bool sending;
        float next;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()=>Ensure();
        static void Ensure()
        {
            if(instance)return;
            var go=new GameObject("Live gameplay outbox");DontDestroyOnLoad(go);instance=go.AddComponent<LiveGameplayOutbox>();
            if(Directory.Exists(Root))foreach(string path in Directory.GetFiles(Root,"*.active",SearchOption.AllDirectories))try {
                var b=GameplayLogJson.Parse(File.ReadAllText(path));b["sequence"]=(long)b["sequence"]+1;b["state"]="INTERRUPTED";
                if(b["requests"] is JArray requests)foreach(var r in requests){r["cancelled"]=(long)r["cancelled"]+(long)r["pending"];r["pending"]=0;}
                Atomic(Path.ChangeExtension(path,"json"),b);File.Delete(path);
            }catch(Exception e){Debug.LogWarning("[LiveGameplay] recovery: "+e.GetType().Name);}
        }
        static void Atomic(string path,JObject body)
        {
            string temp=path+".tmp";File.WriteAllText(temp,body.ToString(Formatting.None),new System.Text.UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }
        public static void Save(string owner,string id,JObject body,bool final)
        {
            Ensure();try {
                string folder=Path.Combine(Root,Guid.TryParse(owner,out var user)?user.ToString("D"):"local");Directory.CreateDirectory(folder);
                string active=Path.Combine(folder,Guid.Parse(id).ToString("D")+".active");
                Atomic(final?Path.ChangeExtension(active,"json"):active,body);
                if(final && File.Exists(active))File.Delete(active);
                instance.next=Math.Min(instance.next,Time.realtimeSinceStartup);
            }catch(Exception e){LastResult="로컬 저장 실패: "+e.GetType().Name;}
        }
        void Update(){if(!sending && Time.realtimeSinceStartup>=next)_=Flush();}
        async Task Flush()
        {
            next=Time.realtimeSinceStartup+3;var auth=AppSession.Auth;string owner=auth?.CurrentUser?.userId;
            if(!Guid.TryParse(owner,out var user))return;
            string folder=Path.Combine(Root,user.ToString("D"));if(!Directory.Exists(folder))return;
            sending=true;
            try {
                foreach(string path in Directory.GetFiles(folder).Where(p=>p.EndsWith(".json") || p.EndsWith(".active")).OrderByDescending(File.GetLastWriteTimeUtc)) {
                    if(auth!=AppSession.Auth || auth.CurrentUser?.userId!=owner)break;
                    JObject b=null;
                    try {
                        b=GameplayLogJson.Parse(File.ReadAllText(path));long sequence=(long)b["sequence"];
                        if(path.EndsWith(".active") && acknowledged.TryGetValue(path,out var ack) && ack>=sequence)continue;
                        string id=Path.GetFileNameWithoutExtension(path);
                        var receipt=await auth.SendForUserAsync<JObject>(owner,"PUT","/users/me/gameplay-live/"+id,b);
                        if((string)receipt["eventId"]!=id || (long)receipt["sequence"]<sequence)throw new InvalidDataException("Invalid live receipt");
                        if(auth.CurrentUser?.userId!=owner)break;
                        LastResult="전송 완료";
                        if(path.EndsWith(".json")) {
                            LastUploadedEventId=id;
                            acknowledged.Remove(Path.ChangeExtension(path,"active"));
                            if(File.Exists(path) && (long)GameplayLogJson.Parse(File.ReadAllText(path))["sequence"]==sequence)File.Delete(path);
                        }
                        else acknowledged[path]=sequence;
                    }catch(ApiException e)when(e.StatusCode==400 || e.StatusCode==409 || e.StatusCode==413 || e.StatusCode==422) {
                        // Only reject the exact version attempted; a newer snapshot may already be queued.
                        if(File.Exists(path) && (b==null || File.ReadAllText(path)==b.ToString(Formatting.None))) {File.Move(path,path+".rejected");File.WriteAllText(path+".reason",e.Error?.code??e.StatusCode.ToString());}
                        LastResult="전송 거절: "+e.Error?.code;
                    }catch(JsonException) {if(File.Exists(path))File.Move(path,path+".rejected");LastResult="잘못된 로컬 기록";}
                }
            }catch(Exception e){LastResult="전송 대기: "+e.GetType().Name;next=Time.realtimeSinceStartup+15;}
            finally{sending=false;}
        }
    }
}
