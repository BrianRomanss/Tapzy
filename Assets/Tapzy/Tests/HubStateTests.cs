using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using Tapzy.Contract;
using Tapzy.Core;
using Tapzy.Hub;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Tapzy.Tests
{
    /// <summary>
    /// The hub in states a normal test account never reaches: a brand-new player with nothing, a very
    /// rich one with a long name and a year-long streak, one who has used up every daily limit, and odd
    /// round replies. Every tab, page and popup is drawn in each; any error fails the test. Text that no
    /// longer fits its box is listed in Logs/claude/hub_overflow.txt (a report, not a failure).
    /// Only the screen's copy of the state changes: the save file is untouched.
    /// </summary>
    public class HubStateTests
    {
        readonly StringBuilder overflow = new StringBuilder();
        readonly HashSet<string> seen = new HashSet<string>();

        [UnityTest, Timeout(180000)]
        public IEnumerator HubDrawsOddStates()
        {
            SceneManager.LoadScene(Services.BootScene);
            var t = 0f;
            while (SceneManager.GetActiveScene().name != Services.HubScene)
            {
                t += Time.unscaledDeltaTime;
                Assert.Less(t, 20f, "hub loads");
                yield return null;
            }
            yield return null;
            yield return null;
            Assert.IsTrue(Services.Ready);
            var hub = UnityEngine.Object.FindFirstObjectByType<HubController>();
            Assert.IsNotNull(hub);
            var original = Clone(Services.State);

            try
            {
                foreach (var (name, state) in States(original))
                {
                    Services.Apply(state);
                    yield return Visit(hub, name);
                }
            }
            finally
            {
                Services.Apply(original);
                hub.ClosePopups();
                hub.Show(HubController.Tab.Home);
                var path = Path.Combine(Application.dataPath, "..", "Logs", "claude", "hub_overflow.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, overflow.Length > 0 ? overflow.ToString() : "Everything fits.\n");
                Debug.Log("Hub overflow report: " + path + "\n" + overflow);
            }
        }

        static PlayerState Clone(PlayerState s) => JsonUtility.FromJson<PlayerState>(JsonUtility.ToJson(s));

        static IEnumerable<(string, PlayerState)> States(PlayerState baseState)
        {
            // a brand-new player: nothing earned, nothing owned, empty lists everywhere
            var empty = Clone(baseState);
            empty.displayName = "";
            empty.coins = empty.diamonds = empty.embers = 0;
            empty.diamondsToday = 0;
            empty.missions.Clear();
            empty.weekly.Clear();
            empty.bests.Clear();
            empty.ownedSkins.Clear();
            empty.equipped.Clear();
            empty.redemptions.Clear();
            empty.notices.Clear();
            empty.games.Clear();
            empty.calendar = new CalendarState();
            empty.spin = new SpinState();
            empty.lastGameId = null;
            yield return ("empty", empty);

            // rich: the biggest balances a player could plausibly reach, the longest allowed name, a long streak
            var rich = Clone(baseState);
            rich.displayName = "WWWWWWWWWWWWWWWW"; // 16 wide letters: the name limit
            rich.coins = 9_999_999;
            rich.diamonds = 999_999;
            rich.embers = 30;
            rich.isGuest = false;
            rich.calendar.streak = 365;
            foreach (var b in rich.bests) b.best = b.weekBest = 99_999_999;
            if (rich.bests.Count == 0)
                foreach (var g in Services.Games)
                    rich.bests.Add(new BestScore { gameId = g.id, best = 99_999_999, weekBest = 99_999_999, week = "" });
            for (var i = 0; i < 6; i++)
                rich.redemptions.Add(new RedemptionInfo { id = "r" + i, brand = "Brand with a long name " + i, rupees = 1000, price = 300_000 });
            yield return ("rich", rich);

            // every daily limit used: all diamonds earned, every mission done and claimed, spins and bonus used
            var maxed = Clone(baseState);
            maxed.diamondsToday = maxed.diamondsDailyMax > 0 ? maxed.diamondsDailyMax : 50;
            foreach (var g in maxed.games) g.diamondsToday = g.limit;
            foreach (var m in maxed.missions) { m.progress = m.target; m.completed = m.claimed = true; }
            foreach (var m in maxed.weekly) { m.progress = m.target; m.completed = m.claimed = true; }
            maxed.dailyBonusClaimed = true;
            if (maxed.spin != null) maxed.spin.freeReady = maxed.spin.adReady = false;
            if (maxed.calendar != null) maxed.calendar.checkedInToday = true;
            maxed.embers = 30;
            yield return ("maxed", maxed);

            // every mission finished but not claimed: the claim buttons and badges all at once
            var claimable = Clone(baseState);
            foreach (var m in claimable.missions) { m.progress = m.target; m.completed = true; m.claimed = false; }
            foreach (var m in claimable.weekly) { m.progress = m.target; m.completed = true; m.claimed = false; }
            claimable.dailyBonusClaimed = false;
            yield return ("claimable", claimable);
        }

        IEnumerator Visit(HubController hub, string state)
        {
            foreach (HubController.Tab tab in Enum.GetValues(typeof(HubController.Tab)))
            {
                hub.ClosePopups();
                hub.Show(tab);
                yield return Check(hub, state + "/tab " + tab);
            }

            var board = Services.Games.FindAll(g => g.IsBoard);
            var solo = Services.Games.Find(g => !g.IsBoard);
            foreach (var page in new[] { HubController.Page.Calendar, HubController.Page.Spin, HubController.Page.Profile })
            {
                hub.Show(HubController.Tab.Home);
                hub.Open(page);
                yield return Check(hub, state + "/page " + page);
            }
            foreach (var g in board)
            {
                hub.Show(HubController.Tab.Home);
                hub.Open(HubController.Page.Mode, g);
                yield return Check(hub, state + "/mode " + g.id);
            }
            hub.Show(HubController.Tab.Home);
            hub.Open(HubController.Page.Leaderboard, board[0]);
            yield return Check(hub, state + "/leaderboard");

            foreach (var (name, game, reply) in Replies(solo, board[0]))
            {
                hub.Show(HubController.Tab.Home);
                hub.Open(HubController.Page.Result, game, reply);
                yield return Check(hub, state + "/result " + name);
            }

            hub.Show(HubController.Tab.Home);
            HubPopups.Rejoin(hub, new MatchInfo
            {
                matchId = "test-" + state, gameId = board[0].id, seat = 0, seed = 1,
                names = new List<string> { "WWWWWWWWWWWWWWWW", "MMMMMMMMMMMMMMMM" }
            });
            yield return Check(hub, state + "/popup rejoin");
            hub.ClosePopups();
            HubPopups.Message(hub, "A title that is longer than most titles", "A long message body that goes on and on to see whether it wraps inside the popup or runs out of it. " +
                "It keeps going for a second sentence, and a third, because server messages can be long.");
            yield return Check(hub, state + "/popup message");
            hub.ClosePopups();
        }

        static IEnumerable<(string, GameDefinition, RoundReply)> Replies(GameDefinition solo, GameDefinition board)
        {
            yield return ("rejected", solo, new RoundReply
            {
                accepted = false, gameId = solo.id, score = 120, rejectReason = "Couldn't reach the server. This round didn't count.", personalBest = 0
            });
            yield return ("zero", solo, new RoundReply { accepted = true, gameId = solo.id, score = 0, coinsEarned = 0 });
            yield return ("huge", solo, new RoundReply
            {
                accepted = true, gameId = solo.id, score = 99_999_999, previousBest = 99_999_998, personalBest = 99_999_999, newBest = true, won = true,
                coinsEarned = 9_999, diamondsEarned = 2, diamondNote = "Private rooms pay diamonds for 2 wins a day per friend (1 left today)",
                gameDiamondsToday = 5, gameDiamondLimit = 5, diamondsToday = 50, diamondsDailyMax = 50, doubleCoins = 9_999,
                missionsDone = { "Score 2,000 in " + solo.title, "Play 3 different games", "Win 3 matches against a Hard bot", "Finish 5 rounds of " + solo.title },
                lines = { new CoinLine { label = "Round finished", coins = 40 }, new CoinLine { label = "A bonus line with a long label", coins = 9_959 } }
            });
            yield return ("board win pending", board, new RoundReply
            {
                accepted = true, gameId = board.id, score = 300, won = false, coinsEarned = 20,
                diamondNote = "Your diamonds arrive when your opponent's result matches"
            });
        }

        IEnumerator Check(HubController hub, string where)
        {
            yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();
            foreach (var text in UnityEngine.Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
            {
                if (!text.isActiveAndEnabled || string.IsNullOrEmpty(text.text)) continue;
                var rect = text.rectTransform.rect;
                if (rect.width <= 1f || rect.height <= 1f) continue;
                // a label that may shrink (Ui.Fit) only overflows if it does not fit even at its smallest size
                var size = text.resizeTextForBestFit ? text.resizeTextMinSize : text.fontSize;
                var needH = Preferred(text, size, rect.width, false);
                var needW = Preferred(text, size, 0f, true);
                var tooTall = needH > rect.height * 1.08f + 2f;
                var tooWide = text.horizontalOverflow == HorizontalWrapMode.Overflow && needW > rect.width * 1.04f + 2f;
                if (!tooTall && !tooWide) continue;
                var line = "\"" + text.text.Replace("\n", "\\n") + "\" (" + NodePath(text.transform) + ") box " + rect.width.ToString("0") + "x" + rect.height.ToString("0") +
                           ", needs " + needW.ToString("0") + "x" + needH.ToString("0") + (text.resizeTextForBestFit ? " at its smallest size " + size : "");
                if (seen.Add(line)) overflow.AppendLine(where + ": " + line);
            }
        }

        static float Preferred(Text t, int size, float width, bool wide)
        {
            var s = t.GetGenerationSettings(new Vector2(width, 0f));
            s.fontSize = size;
            s.resizeTextForBestFit = false;
            var gen = t.cachedTextGeneratorForLayout;
            return (wide ? gen.GetPreferredWidth(t.text, s) : gen.GetPreferredHeight(t.text, s)) / t.pixelsPerUnit;
        }

        static string NodePath(Transform t)
        {
            var parts = new List<string>();
            for (var i = 0; i < 3 && t != null; i++, t = t.parent) parts.Insert(0, t.name);
            return string.Join("/", parts);
        }
    }
}
