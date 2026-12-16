using System.Collections;
using Noddsay.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Screens
{
    /// <summary>
    /// 07 게임 플레이 (2팀 분할 화면).
    /// RiverStage가 켜져 있으면 실제 강 맵의 뗏목 2대(KeyboardRowingBoat)를 움직이고 진행도·도착을 거기서 읽어요.
    /// 없으면 샌드박스용 간단한 레이스 계산(2D 그림)으로 돌아가요. HUD는 두 경우 모두 같아요.
    ///
    /// 부스터 콤보: 같은 팀 두 사람이 syncWindow 안에 노를 저으면 +1, 혼자 저으면(박자 어긋남) -1.
    /// 10칸이 차면 boostSeconds 동안 무지개빛 + 빠르게.
    /// </summary>
    public sealed class RaceScreen : FlowScreen
    {
        public override FlowScreenId Id => FlowScreenId.Race;

        [Header("HUD")]
        public RaceTeamView[] teams = new RaceTeamView[2];
        public RectTransform progressTrack;
        public RectTransform[] progressMarkers = new RectTransform[2];
        public TMP_Text timerLabel;
        public GameObject photoPill;
        public Image flash;
        public TMP_Text finishBanner;
        public Sprite[] characterSprites = new Sprite[MatchSession.CharacterCount];

        [Header("실제 맵 모드")]
        [Tooltip("부스터 MAX 동안 뗏목에 더해 주는 가속(m/s²)")]
        public float riverBoostAcceleration = 6f;
        [Tooltip("물대포를 맞으면 속도가 이 비율로 줄어요")]
        [Range(0f, 1f)] public float riverCannonSlow = .35f;

        [Header("샌드박스 레이스 값")]
        public float syncWindow = .35f;
        public float syncImpulse = .0065f;
        public float soloImpulse = .0025f;
        public float drag = .6f;
        public float maxSpeed = .03f;
        public int comboMax = 10;
        public float boostSeconds = 3f;
        public float boostMultiplier = 1.9f;
        public float waitAfterWinner = 12f;
        [Tooltip("이 진행도(선두 기준)를 지나면 자동으로 사진을 찍어요.")]
        public float[] photoZones = { .35f, .7f };
        public string[] photoZoneNames = { "폭포 구간", "숲 구간" };

        private static readonly string[] ItemPool = { "순풍", "물대포", "소용돌이" };

        private sealed class TeamState
        {
            public float progress, velocity, boostTimer, slowTimer, finishTime = -1f;
            public int combo, pendingSide = -1, nextCheckpoint = 1, strokes, synced;
            public float pendingTime;
            public readonly string[] items = new string[3];
        }

        private readonly TeamState[] state = { new TeamState(), new TeamState() };
        private float elapsed;
        private int nextPhoto;
        private bool running;
        private float firstFinishAt = -1f;
        private RiverStage stage;
        private bool riverActive;
        private bool River => riverActive;
        private bool RiverReady => stage != null && stage.IsLoaded && stage.Boats[0] && stage.Boats[1];

        public bool IsSimulation => Flow.IsSimulation;
        public bool Running => running;
        public float Elapsed => elapsed;
        public float ProgressOf(int team) => state[team].progress;

        protected override void OnBind()
        {
            for (int t = 0; t < 2; t++)
            {
                int team = t;
                teams[t].sosButton.onClick.AddListener(() => Sos(team));
                for (int s = 0; s < 3; s++)
                {
                    int slot = s;
                    teams[t].itemSlots[s].onClick.AddListener(() => UseItem(team, slot));
                }
            }
        }

        public override void OnEnter()
        {
            if(!Flow.useServerAuth) Flow.Match.EnsurePicks(); // 샌드박스에서 F8로 바로 왔을 때
            stage = Flow.Stage;
            riverActive = false;
            if (stage != null && !stage.IsLoaded && !stage.IsLoading) StartCoroutine(stage.LoadRoutine());
            for (int t = 0; t < 2; t++)
            {
                state[t] = new TeamState();
                var view = teams[t];
                view.SetScenery(true);
                for (int side = 0; side < 2; side++)
                {
                    int pick = Flow.Match.picks[t * 2 + side];
                    if (pick >= 0 && pick < characterSprites.Length && characterSprites[pick]) view.rowers[side].sprite = characterSprites[pick];
                }
                for (int s = 0; s < 3; s++) view.SetItem(s, null);
                view.gauge.Set(0, false);
                view.callout.gameObject.SetActive(false);
            }
            elapsed = 0f;
            nextPhoto = 0;
            firstFinishAt = -1f;
            photoPill.SetActive(false);
            flash.gameObject.SetActive(false);
            finishBanner.gameObject.SetActive(false);
            running = true;
            if (RiverReady) ActivateRiver();
            UpdateHud();
        }

        /// <summary>실제 맵이 준비되면(06에서 미리 로드됐거나 F8로 바로 와서 방금 로드됐거나) 2D 그림을 끄고 뗏목을 출발선에 세워요.</summary>
        private void ActivateRiver()
        {
            riverActive = true;
            stage.ResetBoats();
            stage.SetSplit(true);
            foreach (var view in teams) view.SetScenery(false);
        }

        public override void OnExit() { running = false; StopAllCoroutines(); }

        /// <summary>플레이어(0=1P … 3=4P)가 노를 한 번 저었어요. 모션 인식/키보드가 불러요.</summary>
        public void Stroke(int player)
        {
            TryStroke(player);
        }

        /// <summary>Returns whether this simulation actually accepted the stroke.</summary>
        public bool TryStroke(int player)
        {
            if (!IsSimulation || !running || player < 0 || player > 3) return false;
            int team = MatchSession.TeamOf(player), side = player % 2;
            var s = state[team];
            if (s.finishTime >= 0f) return false;
            if (River)
            {
                var oar = side == 0 ? KeyboardRowingBoat.OarSide.Left : KeyboardRowingBoat.OarSide.Right;
                if (!stage.Boats[team].TryStroke(oar)) return false; // 쿨타임·기절 중이면 박자로 치지 않아요
            }
            teams[team].KickOar(side);
            s.strokes++;
            if (s.pendingSide >= 0 && s.pendingSide != side && elapsed - s.pendingTime <= syncWindow)
            {
                s.pendingSide = -1;
                s.synced += 2;
                s.velocity += syncImpulse;
                if (s.boostTimer <= 0f) AddCombo(team, +1);
            }
            else
            {
                if (s.pendingSide >= 0) Miss(team);
                s.pendingSide = side;
                s.pendingTime = elapsed;
            }
            return true;
        }

        /// <summary>SOS 긴급 탈출(두 사람이 X자세). 샌드박스에서는 멈춘 배를 다시 밀어줘요.</summary>
        public void Sos(int team)
        {
            if (!IsSimulation || !running) return;
            var s = state[team];
            if (River)
            {
                if (stage.Boats[team].TryEscape()) teams[team].ShowCallout("SOS! 트랙으로 복귀");
                else teams[team].ShowCallout("SOS 준비 중…", .6f);
                return;
            }
            s.velocity = Mathf.Max(s.velocity, syncImpulse * 2f);
            teams[team].ShowCallout("SOS! 트랙으로 복귀");
        }

        /// <summary>샌드박스: 두 팀을 결승선 바로 앞으로 옮겨요.</summary>
        public void JumpNearFinish()
        {
            if(!IsSimulation) return;
            if (River) { Flow.Toast("실제 맵에서는 건너뛰기를 쓸 수 없어요 (체크포인트를 순서대로 지나야 해요)"); return; }
            foreach (var s in state) if (s.finishTime < 0f) s.progress = Mathf.Max(s.progress, .9f);
        }

        private void AddCombo(int team, int delta)
        {
            var s = state[team];
            s.combo = Mathf.Clamp(s.combo + delta, 0, comboMax);
            if (delta > 0) teams[team].ShowCallout("박자 딱!", .5f);
            if (s.combo >= comboMax)
            {
                s.boostTimer = boostSeconds;
                teams[team].ShowCallout("부스터 MAX · 휘리릭!", boostSeconds);
            }
        }

        private void Miss(int team)
        {
            var s = state[team];
            s.velocity += soloImpulse;
            if (s.boostTimer <= 0f) AddCombo(team, -1);
        }

        private void Update()
        {
            if (!IsSimulation || !running) return;
            if (!riverActive && RiverReady) ActivateRiver();
            float dt = Time.deltaTime;
            elapsed += dt;
            for (int t = 0; t < 2; t++) { if (River) ReadBoat(t, dt); else Simulate(t, dt); }
            CheckPhoto();
            CheckFinish();
            UpdateHud();
            for (int t = 0; t < 2; t++) teams[t].Animate(Mathf.Clamp01(state[t].velocity / maxSpeed), dt);
        }

        /// <summary>실제 맵 모드: 뗏목에서 진행도·도착을 읽고, 박자 판정과 아이템 타이머만 우리가 돌려요.</summary>
        private void ReadBoat(int team, float dt)
        {
            var s = state[team];
            var boat = stage.Boats[team];
            if (s.finishTime >= 0f) return;
            if (s.pendingSide >= 0 && elapsed - s.pendingTime > syncWindow) { s.pendingSide = -1; Miss(team); }
            if (s.boostTimer > 0f) { s.boostTimer -= dt; if (s.boostTimer <= 0f) s.combo = 0; }
            if (s.slowTimer > 0f) s.slowTimer -= dt;
            s.velocity = boat.Speed / 8f * maxSpeed; // 물결 애니메이션용 상대 속도
            s.progress = boat.Progress;

            int checkpoint = Mathf.FloorToInt(s.progress * 8f);
            if (checkpoint >= s.nextCheckpoint && s.nextCheckpoint < 8)
            {
                s.nextCheckpoint = checkpoint + 1;
                GiveItem(team);
            }
            if (boat.HasFinished)
            {
                s.finishTime = elapsed;
                if (firstFinishAt < 0f) firstFinishAt = elapsed;
                teams[team].ShowCallout("도착!", 3f);
            }
        }

        private void FixedUpdate()
        {
            if (!running || !River) return;
            for (int t = 0; t < 2; t++)
            {
                var s = state[t];
                if (s.boostTimer <= 0f || s.finishTime >= 0f) continue;
                var body = stage.Boats[t].Body;
                body.AddForce(stage.Boats[t].transform.forward * riverBoostAcceleration, ForceMode.Acceleration);
            }
        }

        private void Simulate(int team, float dt)
        {
            var s = state[team];
            if (s.finishTime >= 0f) { s.velocity = 0f; return; }
            if (s.pendingSide >= 0 && elapsed - s.pendingTime > syncWindow) { s.pendingSide = -1; Miss(team); }
            s.velocity = Mathf.Min(s.velocity, maxSpeed) * Mathf.Exp(-drag * dt);
            float multiplier = 1f;
            if (s.boostTimer > 0f)
            {
                s.boostTimer -= dt;
                multiplier *= boostMultiplier;
                if (s.boostTimer <= 0f) s.combo = 0;
            }
            if (s.slowTimer > 0f) { s.slowTimer -= dt; multiplier *= .5f; }
            s.progress = Mathf.Min(1f, s.progress + s.velocity * multiplier * dt);

            int checkpoint = Mathf.FloorToInt(s.progress * 8f);
            if (checkpoint >= s.nextCheckpoint && s.nextCheckpoint < 8)
            {
                s.nextCheckpoint = checkpoint + 1;
                GiveItem(team);
            }
            if (s.progress >= 1f)
            {
                s.finishTime = elapsed;
                if (firstFinishAt < 0f) firstFinishAt = elapsed;
                teams[team].ShowCallout("도착!", 3f);
            }
        }

        private void GiveItem(int team)
        {
            var s = state[team];
            for (int i = 0; i < s.items.Length; i++)
            {
                if (!string.IsNullOrEmpty(s.items[i])) continue;
                s.items[i] = ItemPool[Random.Range(0, ItemPool.Length)];
                teams[team].SetItem(i, s.items[i]);
                teams[team].ShowCallout("아이템 획득: " + s.items[i], .9f);
                return;
            }
        }

        private void UseItem(int team, int slot)
        {
            var s = state[team];
            string item = s.items[slot];
            if (!IsSimulation || !running || string.IsNullOrEmpty(item)) return;
            s.items[slot] = null;
            teams[team].SetItem(slot, null);
            int other = 1 - team;
            switch (item)
            {
                case "순풍": s.boostTimer = Mathf.Max(s.boostTimer, 1.5f); teams[team].ShowCallout("순풍! 쭉쭉"); break;
                case "물대포":
                    state[other].slowTimer = 1.5f;
                    if (River) stage.Boats[other].Body.linearVelocity *= riverCannonSlow;
                    teams[other].ShowCallout("물대포 맞았어요!");
                    break;
                default: AddCombo(other, -3); teams[other].ShowCallout("소용돌이! 콤보 -3"); break;
            }
        }

        private void CheckPhoto()
        {
            if (Flow.Match.photos.Count>0 || nextPhoto >= photoZones.Length) return;
            float leader = Mathf.Max(state[0].progress, state[1].progress);
            if (leader < photoZones[nextPhoto]) return;
            string zone = nextPhoto < photoZoneNames.Length ? photoZoneNames[nextPhoto] : "사진 구간";
            nextPhoto++;
            StartCoroutine(TakePhoto(zone));
        }

        private IEnumerator TakePhoto(string zone)
        {
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            if (shot) Flow.Match.photos.Add(new RacePhoto { texture = shot, zoneName = zone, takenAt = System.DateTime.Now });
            photoPill.SetActive(true);
            flash.gameObject.SetActive(true);
            for (float t = 0f; t < .3f; t += Time.deltaTime)
            {
                flash.color = new Color(1f, 1f, 1f, .8f * (1f - t / .3f));
                yield return null;
            }
            flash.gameObject.SetActive(false);
            yield return new WaitForSeconds(1.2f);
            photoPill.SetActive(false);
        }

        private void CheckFinish()
        {
            bool both = state[0].finishTime >= 0f && state[1].finishTime >= 0f;
            bool timeout = firstFinishAt >= 0f && elapsed - firstFinishAt > waitAfterWinner;
            if (!both && !timeout) return;
            running = false;
            var match = Flow.Match;
            for (int t = 0; t < 2; t++)
            {
                match.finishTimes[t] = state[t].finishTime;
                match.syncRates[t] = state[t].strokes > 0 ? (float)state[t].synced / state[t].strokes : 0f;
            }
            match.winnerTeam = Leader();
            finishBanner.text = MatchSession.TeamName(match.winnerTeam) + " 우승!";
            finishBanner.gameObject.SetActive(true);
            StartCoroutine(GoResult());
        }

        private IEnumerator GoResult()
        {
            yield return new WaitForSeconds(1.4f);
            Flow.EndRound(true);
        }

        // Real gameplay supplies HUD state; this does not infer a finish or submit progress.
        public void SetGameState(int team,float progress,float speed,float elapsedSeconds,int combo,bool boosting)
        {
            if(IsSimulation || !running || team<0 || team>1 || float.IsNaN(progress) || float.IsInfinity(progress)) return;
            state[team].progress=Mathf.Clamp01(progress); state[team].velocity=Mathf.Max(0,speed);
            state[team].combo=Mathf.Clamp(combo,0,comboMax); state[team].boostTimer=boosting ? 1f : 0f;
            elapsed=Mathf.Max(0,elapsedSeconds); UpdateHud();
        }

        private int Leader()
        {
            var a = state[0];
            var b = state[1];
            if (a.finishTime >= 0f && b.finishTime >= 0f) return a.finishTime <= b.finishTime ? 0 : 1;
            if (a.finishTime >= 0f) return 0;
            if (b.finishTime >= 0f) return 1;
            return a.progress >= b.progress ? 0 : 1;
        }

        private void UpdateHud()
        {
            int leader = Leader();
            float width = progressTrack.rect.width;
            for (int t = 0; t < 2; t++)
            {
                var s = state[t];
                teams[t].rankLabel.text = t == leader ? "1st" : "2nd";
                teams[t].gauge.Set(s.combo, s.boostTimer > 0f);
                var marker = progressMarkers[t];
                marker.anchoredPosition = new Vector2((s.progress - .5f) * width, marker.anchoredPosition.y);
            }
            timerLabel.text = MatchSession.FormatTime(elapsed, ':');
        }
    }
}
