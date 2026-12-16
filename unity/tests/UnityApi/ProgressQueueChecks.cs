using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;

static class ProgressQueueChecks
{
    static int checks;
    static void Check(bool value,string name) { if(!value) throw new Exception(name); checks++; }
    public static async Task<int> Run()
    {
        foreach(var rejection in new[]{(409,"CONTENT_VERSION_MISMATCH"),(409,"IDEMPOTENCY_CONFLICT"),
            (422,"MAP_NOT_AVAILABLE"),(422,"ITEM_NOT_AVAILABLE"),(422,"VALIDATION_FAILED")})
        {
            using var f=await Fixture.Create();
            var first=f.Round(); f.Game.Retry(); var second=f.Round();
            f.Replies.Enqueue((id,ct)=>Task.FromResult(Error(rejection.Item1,rejection.Item2)));
            await f.Game.SavePendingAsync();
            Check(f.Submitted.SequenceEqual(new[]{first,second}) && f.Game.PendingCount==0,"terminal rejection does not block next round: "+rejection.Item2);
            Check(f.Game.LastReceipt.eventId==second.ToString("D") && f.Game.LastRejectionCode==null && f.Game.LastSaveRejectedCount==1,"old rejection cannot replace current receipt");
            f.Game.Retry(); f.Round();
            f.Replies.Enqueue((id,ct)=>Task.FromResult(Error(rejection.Item1,rejection.Item2)));
            await f.Game.SavePendingAsync();
            Check(f.Game.LastReceipt==null && f.Game.LastRejectionCode==rejection.Item2 && f.Game.PendingCount==0,"current rejection stays distinguishable from saved");
            await f.Game.SavePendingAsync();
            Check(f.Game.LastRejectionCode==rejection.Item2,"empty retry cannot erase current rejection");
        }
        foreach(var status in new[]{429,500,503,409,422})
        {
            using var f=await Fixture.Create(); var id=f.Round();
            f.Replies.Enqueue((_,ct)=>Task.FromResult(Error(status,"UNKNOWN_OR_TRANSIENT")));
            try { await f.Game.SavePendingAsync(); throw new Exception("expected failure"); } catch(ApiException e) when(e.StatusCode==status) { }
            Check(f.Game.PendingCount==1 && f.Game.LastRejectionCode==null,"unknown/transient response preserved: "+status);
            await f.Game.SavePendingAsync();
            Check(f.Submitted.SequenceEqual(new[]{id,id}) && f.Bodies[0]==f.Bodies[1],"retry preserves ID and payload");
        }
        using(var f=await Fixture.Create())
        {
            f.Round(); f.Replies.Enqueue((id,ct)=>throw new HttpRequestException("offline"));
            try { await f.Game.SavePendingAsync(); throw new Exception("expected network error"); } catch(HttpRequestException) { }
            Check(f.Game.PendingCount==1,"network failure retained");
            using var cancel=new CancellationTokenSource();
            f.Replies.Enqueue((id,ct)=>{cancel.Cancel(); throw new OperationCanceledException(ct);});
            try { await f.Game.SavePendingAsync(cancel.Token); throw new Exception("expected cancel"); } catch(OperationCanceledException) { }
            Check(f.Game.PendingCount==1 && f.Game.LastSaveRejectedCount==0,"cancellation never discards progress");
        }
        using(var f=await Fixture.Create())
        {
            for(int i=0;i<20;i++) { if(i>0) f.Game.Retry(); f.Round(); f.Replies.Enqueue((id,ct)=>Task.FromResult(Error(409,"CONTENT_VERSION_MISMATCH"))); }
            await f.Game.SavePendingAsync();
            Check(f.Game.PendingCount==0 && f.Game.LastSaveRejectedCount==20,"twenty rejected rounds release queue capacity");
            f.Game.Retry(); f.Round(); Check(f.Game.Phase==LocalPlayPhase.Result,"new round starts after rejection cleanup");
        }
        using(var f=await Fixture.Create())
        {
            f.Round(); f.Replies.Enqueue((id,ct)=>Task.FromResult(Error(401,"AUTHENTICATION_REQUIRED")));
            try { await f.Game.SavePendingAsync(); throw new Exception("expected authentication failure"); } catch(ApiException e) when(e.StatusCode==401) { }
            Check(f.Auth.CurrentUser==null && f.Game.LastSaveRejectedCount==0,"401 follows session invalidation, not progress rejection");
        }
        using(var f=await Fixture.Create())
        {
            f.Round();
            f.Replies.Enqueue(async(id,ct)=>{await f.Auth.LoginAsync(new LoginRequest()); return Error(409,"IDEMPOTENCY_CONFLICT");});
            try { await f.Game.SavePendingAsync(); throw new Exception("stale owner accepted"); } catch(ApiException e) when(e.StatusCode==401) { }
            Check(f.Game.PendingCount==0 && f.Game.LastRejectionCode==null,"late rejection from old identity cannot update new account");
        }
        return checks;
    }
    static HttpResponseMessage Error(int status,string code)=>Json(new ApiError {code=code,message=code},status);
    static HttpResponseMessage Json(object body,int status=200)=>new HttpResponseMessage((HttpStatusCode)status){Content=new StringContent(JsonConvert.SerializeObject(body))};
    sealed class Fixture : HttpMessageHandler
    {
        public ApiClient Api; public AuthSessionManager Auth; public LocalGameClient Game;
        public readonly Queue<Func<Guid,CancellationToken,Task<HttpResponseMessage>>> Replies=new Queue<Func<Guid,CancellationToken,Task<HttpResponseMessage>>>();
        public readonly List<Guid> Submitted=new List<Guid>(); public readonly List<string> Bodies=new List<string>();
        static readonly string[] Characters={"a","b","c","d"};
        int identity;
        public static async Task<Fixture> Create()
        {
            var f=new Fixture(); f.Api=new ApiClient("https://fixture.invalid/api/v1",f); f.Auth=new AuthSessionManager(f.Api);
            await f.Auth.LoginAsync(new LoginRequest()); f.Game=new LocalGameClient(f.Auth); await f.Game.LoadAsync(); f.Game.Prepare("river",Characters); return f;
        }
        public Guid Round(){var id=Game.Begin(true,4); Game.Finish(true); return id;}
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            var path=request.RequestUri.AbsolutePath;
            if(path.EndsWith("/login")) return Json(new AuthSession{user=new User{userId="user"+(++identity)},tokenType="Bearer",accessToken="access",refreshToken="refresh"});
            if(path.EndsWith("/maps")) return Json(new MapList{maps=new[]{new GameMap{mapId="river",mapVersion="1",rulesVersion="1",active=true}}});
            if(path.EndsWith("/characters")) return Json(new CharacterList{characters=Characters.Select(id=>new GameCharacter{characterId=id,active=true,unlocked=true}).ToArray()});
            if(path.EndsWith("/items")) return Json(new ItemList{items=Array.Empty<GameItem>()});
            if(path.EndsWith("/motions")) return Json(new MotionList{motions=Array.Empty<GameMotion>()});
            if(path.EndsWith("/achievements")) return Json(new AchievementList{achievements=Array.Empty<AchievementProgress>()});
            if(path.Contains("/progress-events/"))
            {
                var id=Guid.Parse(path.Substring(path.LastIndexOf('/')+1)); Submitted.Add(id); Bodies.Add(await request.Content.ReadAsStringAsync());
                if(Replies.Count>0) return await Replies.Dequeue()(id,ct);
                return Json(new ProgressReceipt{eventId=id.ToString("D"),achievements=Array.Empty<AchievementProgress>(),unlockedCharacterIds=Array.Empty<string>()});
            }
            throw new Exception("Unexpected path: "+path);
        }
    }
}
