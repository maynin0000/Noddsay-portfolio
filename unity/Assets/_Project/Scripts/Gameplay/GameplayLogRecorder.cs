using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using Noddsay.Core;
using Noddsay.Networking;
using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>Observes the real race clock/effects. No physics or outcome is decided here.</summary>
    public sealed class GameplayLogRecorder : MonoBehaviour
    {
        public string EventId { get; private set; }
        public JObject LastSnapshot { get; private set; }
#if UNITY_EDITOR
        public static bool AutomatedTest;
#endif
        RaceSession race;
        RaceItemEffects items;
        JObject body;
        string owner;
        double startedRealtime;
        float checkpointAt;
        bool active;
        LiveGameplayRecorder live;
        readonly string[] pendingLightning=new string[2];
        readonly Dictionary<string,float> contacts=new Dictionary<string,float>();

        public void Begin(RaceSession source)
        {
            if(active)Finish("INTERRUPTED");
            race=source;owner=AppSession.Auth?.CurrentUser?.userId;contacts.Clear();
            Array.Clear(pendingLightning,0,2);
            var asset=Resources.Load<TextAsset>("gameplay-content");
            var manifest=asset?JObject.Parse(asset.text):null;
            var map=manifest?["maps"]?.FirstOrDefault(m=>(string)m["sceneKey"]==gameObject.scene.name);
            if(map==null) { Debug.LogWarning("[GameplayLog] no catalog entry for "+gameObject.scene.name);return; }
            EventId=source.EventId.ToString("D");startedRealtime=Time.realtimeSinceStartupAsDouble;
            string input=source.Stage.IsKeyboardInput?"KEYBOARD":"CAMERA";
#if UNITY_EDITOR
            if(AutomatedTest)input="AUTOMATED_TEST";
#endif
            var match=UnityEngine.Object.FindFirstObjectByType<Noddsay.Nodleihi.NodleihiFlow>()?.Match;
            var selected=match?.characterIds;
            var teams=new JArray();
            for(int team=0;team<2;team++) teams.Add(new JObject {
                ["teamId"]=team+1,["teamName"]=match!=null?new JValue(match.GetTeamName(team)):JValue.CreateNull(),
                ["characterIds"]=new JArray(selected?[team*2],selected?[team*2+1]),
                ["completed"]=false,["finishTimeMs"]=JValue.CreateNull(),["result"]="DNF" });
            body=new JObject { ["schema"]=1,["clientVersion"]=Application.version,["mapId"]=map["mapId"].DeepClone(),
                ["mapName"]=map["name"].DeepClone(),["mapVersion"]=map["mapVersion"].DeepClone(),["rulesVersion"]=map["rulesVersion"].DeepClone(),
                ["startedAt"]=DateTimeOffset.UtcNow.ToString("O"),["inputMode"]=input,["teams"]=teams,
                ["itemEvents"]=new JArray(),["collisionEvents"]=new JArray(),["rules"]=Rules(source.Rules) };
            items=source.Stage.Items;
            if(items) { items.Used+=Used;items.Countered+=Countered;items.CounterFailed+=CounterFailed; }
            active=true;checkpointAt=Time.realtimeSinceStartup+5;Snapshot(false,"INTERRUPTED");
            live=GetComponent<LiveGameplayRecorder>() ?? gameObject.AddComponent<LiveGameplayRecorder>();
            live.Begin(source,owner,EventId,body);
        }
        static JObject Rules(GameRules r)
        {
            if(!r)return new JObject { ["rulesUnavailable"]=1 };
            return new JObject { ["wingsDurationMs"]=Ms(r.WingsDurationSeconds),["wingsCruiseSpeed"]=r.WingsCruiseSpeed,
                ["sirenStunMs"]=Ms(r.SirenStunSeconds),["lightningDefenseWindowMs"]=Ms(r.LightningDefenseWindowSeconds),
                ["lightningRetryDelayMs"]=Ms(r.LightningRetryDelaySeconds),["itemUseCooldownMs"]=Ms(r.ItemUseCooldownSeconds),
                ["secondTeamGraceMs"]=Ms(r.SecondTeamGraceSeconds),["raceTimeLimitMs"]=Ms(r.RaceTimeLimitSeconds),
                ["comboCapacity"]=r.ComboCapacity,["comboPairWindowMs"]=Ms(r.ComboPairWindowSeconds),
                ["comboBoostSpeedMultiplier"]=r.ComboBoostSpeedMultiplier,["comboBoostDurationMs"]=Ms(r.ComboBoostDurationSeconds),
                ["emergencyStopMs"]=Ms(r.EmergencyStopSeconds),["emergencyCooldownMs"]=Ms(r.EmergencyCooldownSeconds) };
        }
        static long Ms(double seconds)=>Math.Max(0,(long)Math.Round(seconds*1000));
        public void Finish(string reason)
        {
            if(!active)return;
            Snapshot(true,reason);active=false;
            if(live)live.Finish(reason=="INTERRUPTED" || reason=="ABORTED"?"INTERRUPTED":"FINISHED");
            if(items) { items.Used-=Used;items.Countered-=Countered;items.CounterFailed-=CounterFailed; }
        }
        void Snapshot(bool final,string reason)
        {
            if(body==null || !race)return;
            long duration=Ms(race.Elapsed);
            body["endedAt"]=DateTimeOffset.UtcNow.ToString("O");body["playDurationMs"]=duration;
            body["pausedDurationMs"]=Math.Max(0,Ms(Time.realtimeSinceStartupAsDouble-startedRealtime)-duration);
            body["endReason"]=reason;body["winnerTeam"]=race.Winner<0?JValue.CreateNull():new JValue(race.Winner+1);
            for(int team=0;team<2;team++) {
                var t=(JObject)body["teams"][team];float finish=race.FinishTime(team);bool done=finish>=0;
                t["completed"]=done;t["finishTimeMs"]=done?new JValue(Ms(finish)):JValue.CreateNull();
                t["result"]=!done?"DNF":race.Winner<0?"DRAW":race.Winner==team?"WIN":"LOSS";
            }
            LastSnapshot=(JObject)body.DeepClone();
            GameplayLogOutbox.Save(owner,EventId,body,final);
            if(final)Debug.Log("[GameplayLog] captured "+EventId+" "+(string)body["mapId"]+" "+reason);
        }
        void Update()
        {
            if(active && Time.realtimeSinceStartup>=checkpointAt) {checkpointAt=Time.realtimeSinceStartup+5;Snapshot(false,"INTERRUPTED");}
        }
        void OnDisable() { if(active)Finish("INTERRUPTED"); }
        void Used(int team,RaceItemType item)
        {
            if(!active || !race.IsRacing)return;
            string id=item==RaceItemType.Wings?race.Rules.WingsItemId:item==RaceItemType.Siren?race.Rules.SirenItemId:race.Rules.LightningArrowItemId;
            if(string.IsNullOrWhiteSpace(id)) {Debug.LogWarning("[GameplayLog] missing item id");return;}
            string key=Guid.NewGuid().ToString("D");int target=item==RaceItemType.Wings?team:1-team;
            ((JArray)body["itemEvents"]).Add(new JObject { ["id"]=key,["relatedUseId"]=JValue.CreateNull(),["elapsedMs"]=Ms(race.Elapsed),
                ["actorTeam"]=team+1,["targetTeam"]=target+1,["itemId"]=id,["itemName"]=item==RaceItemType.Wings?"날개":item==RaceItemType.Siren?"세이렌":"번개 화살",
                ["eventType"]="USE",["effectType"]=item==RaceItemType.Wings?"FLIGHT":item==RaceItemType.Siren?"STUN":"LIGHTNING_CHALLENGE",
                ["effectDurationMs"]=Ms(item==RaceItemType.Wings?race.Rules.WingsDurationSeconds:item==RaceItemType.Siren?race.Rules.SirenStunSeconds:race.Rules.LightningDefenseWindowSeconds) });
            if(item==RaceItemType.LightningArrow)pendingLightning[target]=key;
            Snapshot(false,"INTERRUPTED");
        }
        void Countered(int team)=>Counter(team,true);
        void CounterFailed(int team)=>Counter(team,false);
        void Counter(int team,bool success)
        {
            if(!active || pendingLightning[team]==null)return;
            ((JArray)body["itemEvents"]).Add(new JObject { ["id"]=Guid.NewGuid().ToString("D"),["relatedUseId"]=pendingLightning[team],
                ["elapsedMs"]=Ms(race.Elapsed),["actorTeam"]=team+1,["targetTeam"]=2-team,["itemId"]=race.Rules.LightningArrowItemId,
                ["itemName"]="번개 화살",["eventType"]=success?"COUNTER_SUCCESS":"COUNTER_FAILED",["effectType"]=success?"RELEASE":"STUN",
                ["effectDurationMs"]=success?0:Ms(race.Rules.SirenStunSeconds) });
            pendingLightning[team]=null;Snapshot(false,"INTERRUPTED");
        }
        public static void Touch(KeyboardRowingBoat boat,Transform target,string category=null,string code=null)
        {
            if(!boat)return;
            var stage=RaceStageRoot.FindIn(boat.gameObject.scene);var recorder=stage?stage.Race?.Telemetry:null;
            if(!recorder || !recorder.active || !stage.Race.IsRacing || boat.HasFinished)return;
            int team=stage.Boat(0)==boat?0:stage.Boat(1)==boat?1:-1;if(team<0)return;
            if(target && target.GetComponentInParent<KeyboardRowingBoat>())return; // another team is not terrain
            if(target) {
                var low=target.GetComponentInParent<LowLogObstacle>();if(low){target=low.transform;category="OBSTACLE";}
                else {
                    // Use the closest authored object, grouping its child colliders under one identifier.
                    for(var p=target;p;p=p.parent) {
                        string name=p.name.ToLowerInvariant();
                        if(name=="chest" || name.Contains("rock") || name.Contains("boulder")) {target=p;category=category??"OBSTACLE";break;}
                        if(name.Contains("boundary") || name.Contains("bank") || name.Contains("wall")) {target=p;category=category??"TERRAIN";break;}
                    }
                }
            }
            category=category??"TERRAIN";
            string label=target?target.name:code??"course-boundary";
            string path=target?target.name+"["+target.GetSiblingIndex()+"]":label;
            if(target)for(var p=target.parent;p;p=p.parent)path=p.name+"["+p.GetSiblingIndex()+"]/"+path;
            if(code==null)using(var sha=SHA256.Create())code=category.ToLowerInvariant()+"-"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path))).Replace("-","").ToLowerInvariant().Substring(0,24);
            recorder.Contact(team,category,code,label);
        }
        void Contact(int team,string category,string code,string label)
        {
            string key=team+":"+code;float now=Time.fixedTime;
            bool continued=contacts.TryGetValue(key,out var last) && now-last<=.15f;
            contacts[key]=now;if(continued)return;
            ((JArray)body["collisionEvents"]).Add(new JObject { ["id"]=Guid.NewGuid().ToString("D"),["elapsedMs"]=Ms(race.Elapsed),
                ["teamId"]=team+1,["category"]=category,["targetCode"]=code,["targetName"]=label.Length>128?label.Substring(0,128):label });
            Snapshot(false,"INTERRUPTED");
        }
    }
}
