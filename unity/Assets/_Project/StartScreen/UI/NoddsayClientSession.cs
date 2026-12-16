using System;
using System.IO;
using Noddsay.Networking;
using Noddsay.Core;
using UnityEngine;

namespace Noddsay.StartScreen
{
    // Shared by subsequent lobby/game scenes; never create a second login state for gameplay.
    public sealed class NoddsayClientSession : MonoBehaviour
    {
        public static NoddsayClientSession Instance { get; private set; }
        public ApiClient Api => AppSession.Api;
        public AuthSessionManager Auth => AppSession.Auth;
        public GoogleLoginClient Google => AppSession.Google;
        [Serializable] private sealed class Settings { public string apiBaseUrl; }

        public static NoddsayClientSession GetOrCreate()
        {
            if (Instance) return Instance;
            return new GameObject("NoddsayClientSession").AddComponent<NoddsayClientSession>();
        }
        private void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            var file = Resources.Load<TextAsset>("noddsay-api");
            if (!file) throw new InvalidOperationException("Missing noddsay-api settings.");
            string baseUrl = JsonUtility.FromJson<Settings>(file.text).apiBaseUrl;
            AppSession.Configure(baseUrl);
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        private void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null; // AppSession owns the one shared client until application shutdown.
        }
    }
}
