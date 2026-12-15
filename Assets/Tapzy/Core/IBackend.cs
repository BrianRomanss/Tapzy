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

        // ---------- the rest ----------

        void GetLeaderboard(string gameId, Action<Leaderboard> done);

        void GetGiftCards(Action<List<GiftCard>> done);
        void RequestRedemption(string cardId, Action<ActionReply> done);

        void SetDisplayName(string name, Action<ActionReply> done);
        void DeleteMyData(Action<ActionReply> done);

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
