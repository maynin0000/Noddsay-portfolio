using System.Collections.Generic;
using Noddsay.Nodleihi;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.Gameplay
{
    public sealed class GameAudio : MonoBehaviour
    {
        private static GameAudio instance;
        private AudioSource music, effects, waterfall, stun, countdown, victory;
        private float duckUntil, musicDuck = 1f;
        private int clickMutedFrame = -1;
        private string musicKey = "";
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private readonly HashSet<Button> buttons = new HashSet<Button>();
        private readonly HashSet<KeyboardRowingBoat> falling = new HashSet<KeyboardRowingBoat>();
        private NodleihiFlow flow;
        private float nextButtonScan;
        public string MusicName => musicKey;
        public float MusicVolume => music.volume;
        public bool WaterfallPlaying => waterfall.isPlaying;
        public int EffectCount { get; private set; }
        public string LastEffect { get; private set; }
        public static GameAudio Instance
        {
            get
            {
                if (!instance && Application.isPlaying)
                    new GameObject("Game Audio").AddComponent<GameAudio>();
                return instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => instance = null;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize() { _ = Instance; }
        private void Awake()
        {
            if (instance && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            music = Source(true, .55f);
            effects = Source(false, .8f);
            waterfall = Source(true, .65f);
            waterfall.clip = Clip("Waterfall");
            stun = Source(false, .8f);
            // Own voices so a cancelled countdown or a left result page can stop just that sound.
            countdown = Source(false, .8f);
            victory = Source(false, .8f);
        }
        private AudioSource Source(bool loop, float volume)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0;
            source.volume = volume;
            return source;
        }
        private AudioClip Clip(string key)
        {
            if (!clips.TryGetValue(key, out var clip))
            {
                // Map songs play their seamless loop edits (the tail cross-faded into the intro).
                clip = Resources.Load<AudioClip>("Audio/" + (key == "Desert" ? "DesertLoop" : key == "Christmas" ? "ChristmasLoop" : key));
                clips[key] = clip;
            }
            return clip;
        }
        public static void Play(string key)
        {
            var audio = Instance;
            if (!audio) return;
            var clip = audio.Clip(key);
            if (!clip) return;
            if (key == "Stun")
            {
                // Restart one voice instead of stacking simultaneous team hits.
                audio.stun.Stop();
                audio.stun.PlayOneShot(clip, 3f);
                audio.duckUntil = Mathf.Max(audio.duckUntil, Time.unscaledTime + clip.length);
                audio.music.volume *= .7f / audio.musicDuck;
                audio.musicDuck = .7f;
            }
            else if (key == "Countdown" || key == "Victory")
            {
                var voice = key == "Countdown" ? audio.countdown : audio.victory;
                // The result fanfare replaces the arrival jingle of the team that ended the race in the same frame.
                // It also ends the music dip that the cut clip started.
                if (key == "Victory") { audio.effects.Stop(); audio.duckUntil = 0f; }
                voice.Stop();
                voice.clip = clip;
                voice.Play();
            }
            else
            {
                float gain = Gain(key);
                audio.effects.PlayOneShot(clip, gain);
                // A lifted clip also dips the music the way a stun does, so it stands out without the sum clipping.
                if (gain > 1f)
                {
                    audio.duckUntil = Mathf.Max(audio.duckUntil, Time.unscaledTime + clip.length);
                    audio.music.volume *= .7f / audio.musicDuck;
                    audio.musicDuck = .7f;
                }
            }
            // The character pick is the button's own feedback; skip the generic click of the same press.
            if (key == "CharacterSelect") audio.clickMutedFrame = Time.frameCount;
            audio.LastEffect = key;
            audio.EffectCount++;
        }
        // Clips mastered quieter than the item sounds. Bounded by the summed peak with the race music, measured in Play.
        private static float Gain(string key) => key == "QuizCorrect" ? 3f : key == "Finish" ? 1.6f : key == "QuizWrong" ? 1.25f : 1f;
        /// <summary>Stops a sound that has its own voice ("Countdown", "Victory").</summary>
        public static void Stop(string key)
        {
            if (!instance) return;
            if (key == "Countdown") instance.countdown.Stop();
            else if (key == "Victory") instance.victory.Stop();
        }
        private static void Click()
        {
            if (instance && instance.clickMutedFrame == Time.frameCount) return;
            Play("Click");
        }
        public static void SetFalling(KeyboardRowingBoat boat, bool value)
        {
            var audio = value ? Instance : instance;
            if (!audio) return;
            if (value) audio.falling.Add(boat); else audio.falling.Remove(boat);
            audio.RefreshWaterfall();
        }
        private void RefreshWaterfall()
        {
            falling.RemoveWhere(boat => !boat || !boat.isActiveAndEnabled);
            if (falling.Count > 0 && !waterfall.isPlaying) waterfall.Play();
            else if (falling.Count == 0 && waterfall.isPlaying) waterfall.Stop();
        }
        private void Update()
        {
            if (!flow) flow = FindAnyObjectByType<NodleihiFlow>();
            SyncMusic(flow);
            RefreshWaterfall();
            if (Time.unscaledTime < nextButtonScan) return;
            nextButtonScan = Time.unscaledTime + .25f;
            buttons.RemoveWhere(button => !button);
            foreach (var button in FindObjectsByType<Button>(FindObjectsInactive.Include))
                if (buttons.Add(button)) button.onClick.AddListener(Click);
        }
        public void SyncMusic(NodleihiFlow currentFlow)
        {
            string key = null;
            float volume = .55f;
            if (currentFlow)
            {
                var page = currentFlow.Current;
                if (page == NodleihiPage.Race || currentFlow.IsStartCountdown)
                {
                    var motor = currentFlow.Stage && currentFlow.Stage.Boat(0) ? currentFlow.Stage.Boat(0).CourseMotor : null;
                    key = motor is Noddsay.Desert.DesertCarpetController ? "Desert" : motor is Noddsay.Christmas.ChristmasBoatMotor ? "Christmas" : "River";
                    if (currentFlow.IsStartCountdown) volume = .32f;
                }
                else if (page == NodleihiPage.Character || page == NodleihiPage.Map
                    || page == NodleihiPage.Tutorial || page == NodleihiPage.Camera) key = "Lobby";
            }
            if (victory.isPlaying && (!currentFlow || currentFlow.Current != NodleihiPage.Result)) victory.Stop();
            var clip = key != null ? Clip(key) : null;
            musicKey = key ?? "";
            if (music.clip != clip)
            {
                music.Stop();
                music.clip = clip;
                if (clip) music.Play();
            }
            musicDuck = Time.unscaledTime < duckUntil ? .7f
                : Mathf.MoveTowards(musicDuck, 1f, Time.unscaledDeltaTime * 2f);
            music.volume = volume * musicDuck;
        }
        private void OnDestroy()
        {
            foreach (var button in buttons)
                if (button) button.onClick.RemoveListener(Click);
            if (instance == this) instance = null;
        }
    }
}
