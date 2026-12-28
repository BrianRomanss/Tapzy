using System;
using System.Collections;
using System.Collections.Generic;
using Tapzy.Contract;
using UnityEngine;

namespace Tapzy.Core
{
    /// <summary>
    /// Online matches on this phone (GDD: Quick Match, Private Room, reconnects). Finds or opens a match
    /// through the backend, then, while the game plays, keeps the game's <see cref="MatchLink"/> in step with
    /// the server's move log: it polls the log and hands every new entry to the game, posts this phone's
    /// moves, and tells the game how long the other phone has been quiet (for the stand-in bot).
    ///
    /// The match is the server's: closing the app loses nothing. On the next visit the hub asks
    /// <see cref="CheckRejoin"/>, and a rejoining phone replays the log from the start.
    /// </summary>
    public class MatchService
    {
        /// <summary>GDD: after 20 seconds without an opponent, offer a bot (never a bot posing as a player).</summary>
        public const float OfferBotAfterSeconds = 20f;
        const float SearchEvery = 2f;
        const float PollEvery = 1.2f;

        public MatchInfo Current { get; private set; }

        Coroutine searching, polling;
        long[] emotesSeen; // when each seat's last shown emote was sent
        int known;                      // log entries received so far, in order
        readonly List<int> away = new List<int>();
        readonly Queue<(int seat, string data, bool dice)> outbox = new Queue<(int, string, bool)>();
        bool sending;

        // ---------- finding a match ----------

        /// <summary>Searches until paired (or <see cref="CancelSearch"/>); reports every answer, so the lobby can count the seconds.</summary>
        public void QuickMatch(string gameId, Action<MatchReply> update)
        {
            CancelSearch(null);
            searching = Services.Runner.StartCoroutine(Search(gameId, update));
        }

        IEnumerator Search(string gameId, Action<MatchReply> update)
        {
            while (true)
            {
                MatchReply reply = null;
                Services.Backend.QuickMatch(gameId, r => reply = r);
                while (reply == null) yield return null;
                update?.Invoke(reply);
                if (reply.Matched || reply.status == "signin" || reply.status == "offline")
                {
                    searching = null;
                    yield break;
                }
                yield return new WaitForSecondsRealtime(SearchEvery);
            }
        }

        public void CancelSearch(string gameId)
        {
            if (searching != null) Services.Runner.StopCoroutine(searching);
            searching = null;
            if (!string.IsNullOrEmpty(gameId)) Services.Backend.CancelMatch(gameId);
        }

        /// <summary>Opens a private room, shows its code, then waits for the friend to join.</summary>
        public void CreateRoom(string gameId, Action<RoomReply> created, Action<MatchInfo> joined)
        {
            CancelSearch(null);
            Services.Backend.CreateRoom(gameId, room =>
            {
                created?.Invoke(room);
                if (room.ok) searching = Services.Runner.StartCoroutine(WaitForGuest(joined));
            });
        }

        IEnumerator WaitForGuest(Action<MatchInfo> joined)
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(SearchEvery);
                MatchReply reply = null;
                Services.Backend.MatchStatus(r => reply = r);
                while (reply == null) yield return null;
                if (!reply.Matched) continue;
                searching = null;
                joined?.Invoke(reply.match);
                yield break;
            }
        }

        public void JoinRoom(string code, Action<MatchReply> done) => Services.Backend.JoinRoom((code ?? "").Trim(), done);

        /// <summary>A match still running on the server (the app closed, or the phone lost its connection).</summary>
        public void CheckRejoin(Action<MatchInfo> found)
        {
            if (!Services.Backend.Online) return;
            Services.Backend.MatchStatus(r =>
            {
                if (r != null && r.Matched) found?.Invoke(r.match);
            });
        }

        // ---------- playing ----------

        /// <summary>Hooks the match up to <see cref="MatchLink"/> and loads the game. Moves already in the log are replayed first.</summary>
        public void Play(GameDefinition game, MatchInfo match)
        {
            Stop();
            CancelSearch(null);
            Current = match;
            known = 0;
            away.Clear();
            outbox.Clear();
            sending = false;
            MatchLink.Begin(match.matchId, match.seat, match.names.ToArray());
            MatchLink.Sender = (seat, data, dice) =>
            {
                outbox.Enqueue((seat, data, dice));
                if (!sending) Services.Runner.StartCoroutine(SendNext());
            };
            emotesSeen = null;
            MatchLink.EmoteSender = emote => Services.Backend.MatchEmote(match.matchId, emote);
            MatchLink.SecondsAway = seat => seat == match.seat || seat >= away.Count ? 0f : away[seat];
            polling = Services.Runner.StartCoroutine(Poll());
            Services.SceneLoader.StartOnline(game, match);
        }

        /// <summary>The game is over or the player left: stop listening. The server keeps the match for a rejoin.</summary>
        public void Stop()
        {
            if (polling != null) Services.Runner.StopCoroutine(polling);
            polling = null;
            Current = null;
            outbox.Clear();
            MatchLink.End();
        }

        IEnumerator Poll()
        {
            while (Current != null)
            {
                var id = Current.matchId;
                PollReply reply = null;
                var answered = false;
                Services.Backend.MatchPoll(id, known, r =>
                {
                    reply = r;
                    answered = true;
                });
                while (!answered) yield return null;
                if (Current == null || Current.matchId != id) yield break;
                if (reply != null)
                {
                    Take(reply.moves);
                    away.Clear();
                    away.AddRange(reply.away);
                    TakeEmotes(reply.emotes);
                }
                yield return new WaitForSecondsRealtime(PollEvery);
            }
        }

        /// <summary>Hands new log entries to the game in order; repeats are skipped.</summary>
        void Take(List<LogEntry> entries)
        {
            if (entries == null) return;
            entries.Sort((a, b) => a.seq.CompareTo(b.seq));
            foreach (var e in entries)
            {
                if (e.seq != known) continue;
                known++;
                MatchLink.Deliver(new MatchMove { seq = e.seq, seat = e.seat, data = e.data, dice = e.dice });
            }
        }

        /// <summary>Shows emotes the other phone sent since the last look. What was sent before this phone (re)joined is old news.</summary>
        void TakeEmotes(List<EmoteEntry> emotes)
        {
            if (emotes == null || emotes.Count == 0) return;
            var first = emotesSeen == null || emotesSeen.Length != emotes.Count;
            if (first) emotesSeen = new long[emotes.Count];
            for (var seat = 0; seat < emotes.Count; seat++)
            {
                var fresh = emotes[seat].at > emotesSeen[seat];
                emotesSeen[seat] = Math.Max(emotesSeen[seat], emotes[seat].at);
                if (fresh && !first && Current != null && seat != Current.seat) MatchLink.DeliverEmote(seat, emotes[seat].e);
            }
        }

        /// <summary>
        /// Posts this phone's moves one at a time, each as the next log entry. If another move got there first
        /// ("out of turn"), this one is dropped: the log moved on, and the game follows the log.
        /// A lost connection retries the same move.
        /// </summary>
        IEnumerator SendNext()
        {
            sending = true;
            while (outbox.Count > 0 && Current != null)
            {
                var (seat, data, dice) = outbox.Peek();
                var id = Current.matchId;
                MoveReply reply = null;
                Services.Backend.MatchMove(id, known, seat, data, dice, r => reply = r);
                while (reply == null) yield return null;
                if (Current == null || Current.matchId != id) break;
                if (reply.ok)
                {
                    outbox.Dequeue();
                    // shown at once rather than on the next poll
                    Take(new List<LogEntry> { new LogEntry { seq = reply.seq, seat = seat, data = data, dice = reply.dice } });
                }
                else if (reply.seq < 0) yield return new WaitForSecondsRealtime(2f); // no connection: try again
                else
                {
                    Debug.Log("Tapzy match: move not logged (" + reply.message + ")");
                    outbox.Dequeue();
                }
            }
            sending = false;
        }
    }
}
