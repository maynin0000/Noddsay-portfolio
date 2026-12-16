using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Core;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;
using Noddsay.UI.Flow.Services;

namespace Noddsay.UI.Flow
{
    /// <summary>
    /// Account + content + one-round state for the local four-player match, shared by every UI (sandbox UIFlow and
    /// the product Frontend). It wraps the existing <see cref="AppSession"/> / <see cref="LocalGameClient"/> contracts:
    /// catalogs and the once-per-play summary cross the API; camera frames, motion, winner and photos never do.
    /// <see cref="MatchSession"/> is the single source of the selection and the result of the current round.
    /// </summary>
    public sealed class MatchService
    {
        public IAuthService Auth { get; }
        public MatchSession Match { get; }
        public bool UseServerAuth { get; }
        /// <summary>Screen preview races: no progress summary is created even when signed in.</summary>
        public bool SimulateGameplay { get; set; }
        public bool IsSimulation => !UseServerAuth || SimulateGameplay;
        public LocalGameClient Content => UseServerAuth ? AppSession.LocalGame : null;
        public bool IsLoggedIn => Auth.IsLoggedIn;
        /// <summary>Server mode only: the session vanished (expired, logged out elsewhere) while a screen past login was open.</summary>
        public bool SessionLost => UseServerAuth && !Auth.IsLoggedIn;

        public MatchService(IAuthService auth, bool useServerAuth, bool simulateGameplay, MatchSession match = null)
        {
            Auth = auth ?? throw new ArgumentNullException(nameof(auth));
            UseServerAuth = useServerAuth;
            SimulateGameplay = simulateGameplay;
            Match = match ?? new MatchSession();
        }

        /// <summary>Loads characters/maps/items/motions/achievements for the signed-in account (server mode).</summary>
        public async Task LoadContentAsync(CancellationToken ct)
        {
            if (!UseServerAuth) return;
            if (Content.Phase != LocalPlayPhase.Selection) Content.BackToSelection();
            await Content.LoadAsync(ct);
        }

        /// <summary>Server character for a local definition's assetKey; null when not registered, inactive or unknown.</summary>
        public GameCharacter FindCharacter(string assetKey)
        {
            if (!UseServerAuth || string.IsNullOrWhiteSpace(assetKey)) return null;
            return Content.Characters?.characters?.FirstOrDefault(c => c.assetKey == assetKey && c.active);
        }

        /// <summary>Active server map that plays on a local stage (by sceneKey); null when the content is not registered.</summary>
        public GameMap FindMap(string serverSceneKey)
        {
            if (!UseServerAuth || string.IsNullOrWhiteSpace(serverSceneKey)) return null;
            return Content.Maps?.maps?.FirstOrDefault(m => m.active && m.sceneKey == serverSceneKey);
        }

        /// <summary>Map select → preparation: refreshes the chosen map and locks the four characters (server), then resets the round.</summary>
        public async Task PrepareAsync(CancellationToken ct)
        {
            if (UseServerAuth)
            {
                if (string.IsNullOrEmpty(Match.mapId)) throw new InvalidOperationException("선택한 맵이 서버에 등록되어 있지 않아요.");
                await Content.RefreshMapAsync(Match.mapId, ct);
                ct.ThrowIfCancellationRequested();
                Content.Prepare(Match.mapId, Match.characterIds);
            }
            Match.ResetRace();
        }

        /// <summary>Countdown reached "go". Server mode records the start of a play (new eventId).</summary>
        public void BeginRound(bool trackingReady)
        {
            if (UseServerAuth) Content.Begin(IsSimulation || trackingReady, 4, IsSimulation);
        }

        /// <summary>Only for a real, successful item use or counter; display clicks never reach here.</summary>
        public bool ReportItem(string itemId, bool counter = false)
        {
            if (IsSimulation) return false;
            Content.RecordItem(itemId, counter);
            return true;
        }

        /// <summary>Stores the result of the current round and closes the play on the server (Playing → Result).</summary>
        public bool RecordFinish(bool completed, int winner, float[] finishTimes, float[] syncRates)
        {
            if (winner < Noddsay.Gameplay.RaceOutcome.NoWinner || winner > 1 || finishTimes?.Length != 2 || syncRates?.Length != 2) return false;
            if (finishTimes.Any(t => float.IsNaN(t) || float.IsInfinity(t) || t < -1f) || syncRates.Any(r => float.IsNaN(r) || float.IsInfinity(r) || r < 0f || r > 1f)) return false;
            Match.winnerTeam = winner;
            Array.Copy(finishTimes, Match.finishTimes, 2);
            Array.Copy(syncRates, Match.syncRates, 2);
            if (UseServerAuth) Content.Finish(completed);
            return true;
        }

        /// <summary>Round ended without a reported result (sandbox simulation, abort).</summary>
        public void FinishRound(bool completed) { if (UseServerAuth) Content.Finish(completed); }

        /// <summary>Start was interrupted (countdown cancelled, back during a race): returns the server play to camera check.</summary>
        public void CancelStart() { if (UseServerAuth && Auth.IsLoggedIn) Content.CancelStart(); }

        public Task SavePendingAsync(CancellationToken ct) => UseServerAuth ? Content.SavePendingAsync(ct) : Task.CompletedTask;

        /// <summary>Result → camera check with the same map version and characters; the next start gets a new eventId.</summary>
        public void RetryRound()
        {
            if (UseServerAuth) Content.Retry();
            Match.ResetRace();
        }

        /// <summary>Result/camera check → character or map selection, keeping valid picks.</summary>
        public void ReturnToSelection()
        {
            if (UseServerAuth)
            {
                if (Content.Phase == LocalPlayPhase.Playing) Content.CancelStart();
                Content.BackToSelection();
            }
            Match.ResetRace();
        }

        public async Task LogoutAsync(CancellationToken ct = default)
        {
            try { await Auth.LogoutAsync(ct); }
            finally { Match.ResetRace(); Match.ResetPicks(); }
        }

        /// <summary>The account changed or expired: drop every cached content and selection.</summary>
        public void ResetAfterSessionLoss()
        {
            Content?.Reset();
            Match.ResetRace();
            Match.ResetPicks();
        }

        public static string Describe(Exception e) => ServerAuthService.Describe(e);
    }

}
