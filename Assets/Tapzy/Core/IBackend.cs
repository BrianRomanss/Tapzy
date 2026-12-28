using System;
using System.Collections.Generic;
using Tapzy.Contract;

namespace Tapzy.Core
{
    /// <summary>
    /// The single place that talks to the server. Every coin, diamond and Ember change goes through
    /// here and the app only displays what comes back. <see cref="LocalBackend"/> is the offline
    /// stand-in; Tapzy.Online's FirebaseBackend is the real server (see Services.BackendFactory).
    /// Callbacks may arrive on a later frame.
    ///
    /// Nothing here sells diamonds or Embers, takes an entry fee, or turns coins into diamonds:
    /// those are ground rules 1 to 3 of the GDD, so such a method must never be added.
    /// </summary>
    public interface IBackend
    {
        /// <summary>True for the real server: real leaderboards, sign-in and redemption.</summary>
        bool Online { get; }

        /// <summary>Starts as a guest (or the account already signed in on this phone).</summary>
        void SignIn(Action<PlayerState> done);
        void GetState(Action<PlayerState> done);

        // ---------- daily systems: calendar, spin, missions ----------

        /// <summary>Checks in for today: coins by streak. Chests are opened separately.</summary>
        void CheckIn(Action<ActionReply> done);

        /// <summary>Restores a missed day earlier this month with Embers (5, 10, then 20; at most 3 a month).</summary>
        void RestoreDay(int dayOfMonth, Action<ActionReply> done);

        /// <summary>Opens milestone chest 0..3 (7, 14, 21, 28 check-ins this month) for its diamonds.</summary>
        void OpenChest(int index, Action<ActionReply> done);

        /// <summary>Spins the wheel: the free spin, or the extra one after a rewarded ad. Coins only.</summary>
        void Spin(bool afterAd, Action<SpinReply> done);

        /// <summary>Claims a completed daily or weekly mission, or "daily_bonus" once all three daily missions are done.</summary>
        void ClaimMission(string missionId, Action<ActionReply> done);

        // ---------- rounds ----------

        void StartRound(string gameId, Action<long> seed);
        void SubmitResult(GameResult result, Action<RoundReply> done);

        /// <summary>Called after a rewarded ad: pays the coins of the round just submitted once more. Never diamonds.</summary>
        void DoubleRound(Action<ActionReply> done);

        // ---------- skins ----------

        /// <summary>Buys a skin with coins or with diamonds, never a mix.</summary>
        void BuySkin(string skinId, bool withDiamonds, Action<ActionReply> done);
        void EquipSkin(string skinId, Action<ActionReply> done);

        // ---------- coin packs ----------

        /// <summary>
        /// Checks a coin-pack purchase and credits its coins, exactly once per order (a repeat answers ok
        /// with 0 coins, so the store can be told the purchase is done). Coins only: a purchase never pays
        /// diamonds or Embers. The server checks the token with Google Play and logs every order, so a
        /// refunded pack takes its coins back.
        /// </summary>
        void CreditPurchase(PurchaseReceipt receipt, Action<ActionReply> done);

        // ---------- online matches (GDD: Quick Match, Private Room, reconnects) ----------

        /// <summary>Pairs with the player waiting in this game's queue, or waits there. Call again every few seconds while searching.</summary>
        void QuickMatch(string gameId, Action<MatchReply> done);
        void CancelMatch(string gameId);
        /// <summary>Opens a private room: a 6-digit code for a friend. Then <see cref="MatchStatus"/> shows when they join.</summary>
        void CreateRoom(string gameId, Action<RoomReply> done);
        void JoinRoom(string code, Action<MatchReply> done);
        /// <summary>The live match this player is in, if any (a room that filled, or a match to rejoin).</summary>
        void MatchStatus(Action<MatchReply> done);
        /// <summary>The match log from entry <paramref name="since"/>, and how long each seat has been away. Also says this phone is here.</summary>
        void MatchPoll(string matchId, int since, Action<PollReply> done);

        /// <summary>Shows one of the six emotes (0 to 5) to the other player. Nothing waits for it: if it is lost, it is lost.</summary>
        void MatchEmote(string matchId, int emote);
        /// <summary>Appends a move as log entry <paramref name="seq"/>; the server rolls a die if asked.</summary>
        void MatchMove(string matchId, int seq, int seat, string data, bool rollDice, Action<MoveReply> done);

        // ---------- the rest ----------

        void GetLeaderboard(string gameId, Action<Leaderboard> done);

        void GetGiftCards(Action<List<GiftCard>> done);
        /// <summary>
        /// Requests a gift card, paid in diamonds now (returned if the request is not approved).
        /// <paramref name="confirmedAdult"/>: the player ticked "I am 18 or older"; the server refuses without it.
        /// </summary>
        void RequestRedemption(string cardId, bool confirmedAdult, Action<ActionReply> done);

        void SetDisplayName(string name, Action<ActionReply> done);
        void DeleteMyData(Action<ActionReply> done);

        /// <summary>
        /// Saves (on) or forgets (off) this phone's push id, a Firebase Installation ID from the HyperSpace Push
        /// package, so the server can send this player pushes. Calls back true when the server took it.
        /// </summary>
        void SetPushId(string id, bool on, Action<bool> done);

        // ---------- account: turns the guest into a Google or phone account, keeping progress ----------

        void SignInWithGoogle(Action<SignInReply> done);

        /// <summary>
        /// Texts a code to <paramref name="phoneNumber"/> (international format, +91...). Calls back
        /// with needsCode once the SMS is sent. On many Android phones the code is read
        /// automatically: then <paramref name="done"/> is called a second time with the final result.
        /// </summary>
        void SendPhoneCode(string phoneNumber, Action<SignInReply> done);

        void VerifyPhoneCode(string code, Action<SignInReply> done);
    }
}
