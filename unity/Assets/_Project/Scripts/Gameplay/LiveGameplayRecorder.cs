using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Noddsay.Motion;
using Noddsay.Networking;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>Cumulative accepted game inputs; these are not physical arm cycles.</summary>
    public sealed class LiveGameplayRecorder : MonoBehaviour
    {
        RaceSession race;
        VisionInputRouter router;
        readonly KeyboardRowingBoat[] boats=new KeyboardRowingBoat[2];
        readonly Dictionary<string,JObject> groups=new Dictionary<string,JObject>();
        readonly Dictionary<int,string> pending=new Dictionary<int,string>();
        JObject body;
        readonly string[] teamNames=new string[2];
        string owner,id,lastState;
        bool active;
        float next;
        long sequence;
        public JObject LastSnapshot { get; private set; }
        public void Begin(RaceSession source,string user,string eventId,JObject metadata)
        {
            if(active)Finish("INTERRUPTED");
            race=source;router=source.Stage.Router;owner=user;id=eventId;sequence=0;groups.Clear();pending.Clear();
            body=new JObject { ["schema"]=1,["sequence"]=0,["motionCollected"]=router && router.HasSource };
            foreach(string key in new[]{"mapId","mapName","mapVersion","rulesVersion","clientVersion","inputMode","startedAt"})body[key]=metadata[key].DeepClone();
            for(int t=0;t<2;t++)teamNames[t]=(string)metadata["teams"]?[t]?["teamName"];
            var seats=new JArray();
            for(int i=0;i<4;i++)seats.Add(new JObject { ["slot"]=i+1,["forward"]=0,["backward"]=0,["present"]=JValue.CreateNull(),["rejected"]=new JObject { ["STUNNED"]=0,["COOLDOWN"]=0,["AIRBORNE"]=0,["COURSE_BLOCKED"]=0,["ESCAPE_HELD"]=0 } });
            body["seats"]=seats;
            for(int t=0;t<2;t++) {boats[t]=source.Stage.Boat(t);if(boats[t]){boats[t].StrokeAccepted+=Accepted;boats[t].StrokeRejected+=Rejected;}}
            if(router) {router.RequestStarted+=Requested;router.RequestResolved+=Resolved;}
            active=true;Capture("PLAYING");next=Time.realtimeSinceStartup+3;
        }
        int Slot(KeyboardRowingBoat boat,KeyboardRowingBoat.OarSide side) {int t=Array.IndexOf(boats,boat);return t<0?-1:t*2+(side==KeyboardRowingBoat.OarSide.Left?0:1);}
        void Accepted(KeyboardRowingBoat boat,KeyboardRowingBoat.OarSide side,KeyboardRowingBoat.StrokeDirection direction)
        {
            if(!active || !race.IsRacing || Time.timeScale==0)return;int slot=Slot(boat,side);if(slot<0)return;
            string key=direction==KeyboardRowingBoat.StrokeDirection.Forward?"forward":"backward";var seat=(JObject)body["seats"][slot];seat[key]=(long)seat[key]+1;
        }
        void Rejected(KeyboardRowingBoat boat,KeyboardRowingBoat.OarSide side,string reason)
        {
            if(!active || !race.IsRacing || Time.timeScale==0)return;int slot=Slot(boat,side);if(slot<0)return;
            var counts=(JObject)body["seats"][slot]["rejected"];counts[reason]=(long)counts[reason]+1;
        }
        void Requested(MotionRequest request)
        {
            if(!active || !(bool)body["motionCollected"])return;
            string motion=string.Join("|",request.motionCodes.Select(c=>c.ToString()).OrderBy(c=>c));
            string target=request.playerSlot>0?"slot":"team";int targetId=request.playerSlot>0?request.playerSlot:(int)request.team+1;
            string key=target+":"+targetId+":"+motion;
            if(!groups.TryGetValue(key,out var group))groups[key]=group=new JObject { ["motion"]=motion,["target"]=target,["targetId"]=targetId,["asked"]=0,["recognized"]=0,["timedOut"]=0,["cancelled"]=0,["pending"]=0 };
            group["asked"]=(long)group["asked"]+1;group["pending"]=(long)group["pending"]+1;pending[request.requestId]=key;
        }
        void Resolved(MotionRequest request,string result)
        {
            if(!active || !pending.TryGetValue(request.requestId,out var key))return;pending.Remove(request.requestId);
            var group=groups[key];group["pending"]=(long)group["pending"]-1;group[result]=(long)group[result]+1;
        }
        void Update()
        {
            if(!active)return;
            string state=Time.timeScale==0?"PAUSED":"PLAYING";
            if(state!=lastState || Time.realtimeSinceStartup>=next) {Capture(state);next=Time.realtimeSinceStartup+3;}
        }
        void Capture(string state)
        {
            body["sequence"]=sequence++;body["state"]=state;lastState=state;
            body["elapsedMs"]=Math.Max(0,(long)Math.Round(race.Elapsed*1000));
            for(int i=0;i<4;i++)body["seats"][i]["present"]=(bool)body["motionCollected"] && router?new JValue(router.IsRecognized(router.Player(i))):JValue.CreateNull();
            body["requests"]=(bool)body["motionCollected"]?new JArray(groups.OrderBy(p=>p.Key).Select(p=>p.Value.DeepClone())):JValue.CreateNull();
            var teams=new JArray();var log=race.Telemetry.LastSnapshot;
            for(int t=0;t<2;t++) {int team=t+1;teams.Add(new JObject { ["teamId"]=team,["progress"]=boats[t]?Mathf.Clamp01(boats[t].Progress):0,
                ["teamName"]=teamNames[t]!=null?new JValue(teamNames[t]):JValue.CreateNull(),
                ["itemsUsed"]=log?["itemEvents"]?.Count(e=>(int)e["actorTeam"]==team && (string)e["eventType"]=="USE")??0,
                ["obstacleCollisions"]=log?["collisionEvents"]?.Count(e=>(int)e["teamId"]==team && (string)e["category"]=="OBSTACLE")??0,
                ["terrainCollisions"]=log?["collisionEvents"]?.Count(e=>(int)e["teamId"]==team && (string)e["category"]=="TERRAIN")??0 });}
            body["teams"]=teams;LastSnapshot=(JObject)body.DeepClone();LiveGameplayOutbox.Save(owner,id,LastSnapshot,state=="FINISHED" || state=="INTERRUPTED");
        }
        public void Finish(string state)
        {
            if(!active)return;
            foreach(var group in groups.Values) {group["cancelled"]=(long)group["cancelled"]+(long)group["pending"];group["pending"]=0;}
            pending.Clear();Capture(state);active=false;
            foreach(var boat in boats)if(boat){boat.StrokeAccepted-=Accepted;boat.StrokeRejected-=Rejected;}
            if(router){router.RequestStarted-=Requested;router.RequestResolved-=Resolved;}
        }
        void OnDisable() {if(active)Finish("INTERRUPTED");}
    }
}
