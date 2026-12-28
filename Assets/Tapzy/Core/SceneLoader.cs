using System;
using Tapzy.Contract;
using Tapzy.UI;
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
                Round.PlayerName = Services.State?.displayName;
                Round.Begin(game.id, seed, mode, OnResult, ReturnToHub, Services.State != null ? Services.State.BestFor(game.id) : 0,
                    EquippedFor(game.id), game.target1, game.target2, DiamondsLeft(game));
                Music.Play(game.IsBoard ? Music.Track.Board : Music.Track.Arcade);
                SceneManager.LoadScene(game.sceneName);
            });
        }

        /// <summary>
        /// An online match: the seed is the match's own (the same opening on every phone), so no round seed is
        /// asked for. The match service is already feeding the move log through MatchLink.
        /// </summary>
        public void StartOnline(GameDefinition game, MatchInfo match)
        {
            if (busy || game == null || match == null) return;
            LastGame = game;
            LastMode = RoundMode.OnlineMatch(match.matchId, match.seat, Math.Max(2, match.names.Count), match.privateRoom);
            Round.PlayerName = Services.State?.displayName;
            Round.Begin(game.id, match.seed, LastMode, OnResult, ReturnToHub, Services.State != null ? Services.State.BestFor(game.id) : 0,
                EquippedFor(game.id));
            Music.Play(game.IsBoard ? Music.Track.Board : Music.Track.Arcade);
            SceneManager.LoadScene(game.sceneName);
        }

        /// <summary>Diamonds this game can still pay today: its own limit and the all-games daily cap.</summary>
        static int DiamondsLeft(GameDefinition game)
        {
            var s = Services.State;
            if (s == null) return 0;
            var daily = s.diamondsDailyMax > 0 ? Math.Max(0, s.diamondsDailyMax - s.diamondsToday) : int.MaxValue;
            return Math.Min(s.DiamondsLeft(game.id), daily);
        }

        /// <summary>The player's equipped skins for a game, by slot, as the game sees them.</summary>
        static System.Collections.Generic.Dictionary<string, SkinChoice> EquippedFor(string gameId)
        {
            var picks = new System.Collections.Generic.Dictionary<string, SkinChoice>();
            if (Services.State?.equipped == null) return picks;
            foreach (var e in Services.State.equipped)
            {
                var skin = Skins.Find(e.skinId);
                if (skin == null || skin.gameId != gameId) continue;
                picks[skin.slot] = new SkinChoice { id = skin.Look, colour = skin.colour };
            }
            return picks;
        }

        void OnResult(GameResult result)
        {
            if (result.mode == GameMode.Online) Services.Match.Stop();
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

        static void ReturnToHub()
        {
            Services.Match?.Stop(); // leaving mid-match: a bot covers the seat after 30 s, and the hub offers a rejoin
            SceneManager.LoadScene(Services.HubScene);
        }
    }
}
