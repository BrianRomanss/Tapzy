using System;
using Tapzy.Contract;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Tapzy.Core
{
    /// <summary>Loads a game scene from the hub and comes back to the hub with the server's reply.</summary>
    public class SceneLoader
    {
        /// <summary>The reply for the round that just ended; the hub shows it once and clears it.</summary>
        public RoundReply PendingReply { get; private set; }
        public GameDefinition LastGame { get; private set; }
        public RoundMode LastMode { get; private set; } = RoundMode.Solo;

        int roundsThisSession;
        bool busy;

        public RoundReply TakePendingReply()
        {
            var r = PendingReply;
            PendingReply = null;
            return r;
        }

        /// <summary>Solo games start straight away; board games need a mode from the mode screen.</summary>
        public void StartGame(GameDefinition game) => StartGame(game, game != null && game.IsBoard ? RoundMode.VsBot(BotLevel.Medium) : RoundMode.Solo);

        public void StartGame(GameDefinition game, RoundMode mode)
        {
            if (busy || game == null) return;
            if (!Application.CanStreamedLevelBeLoaded(game.sceneName))
            {
                Debug.LogError("Tapzy: scene '" + game.sceneName + "' is not in the build. Run Tapzy > Setup Project.");
                return;
            }
            busy = true;
            LastGame = game;
            LastMode = mode;
            Services.Backend.StartRound(game.id, seed =>
            {
                busy = false;
                Round.Begin(game.id, seed, mode, OnResult, ReturnToHub, Services.State != null ? Services.State.BestFor(game.id) : 0);
                SceneManager.LoadScene(game.sceneName);
            });
        }

        void OnResult(GameResult result)
        {
            Services.Backend.SubmitResult(result, reply =>
            {
                Services.Apply(reply.state);
                PendingReply = reply;
                // interstitial on the way back: after every third solo round or after a board match,
                // never in the first session, never after an online match the player lost
                bool showAd;
                if (result.mode == GameMode.Solo) showAd = ++roundsThisSession % Economy.InterstitialEveryRounds == 0;
                else showAd = result.mode != GameMode.Online || reply.won;
                showAd &= !Services.IsFirstSession;
                if (showAd) Services.Ads.ShowInterstitial(ReturnToHub);
                else ReturnToHub();
            });
        }

        static void ReturnToHub() => SceneManager.LoadScene(Services.HubScene);
    }
}
