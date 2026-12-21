using System;
using System.Collections.Generic;
using Tapzy.Contract;
using Tapzy.UI;
using UnityEngine;

namespace Tapzy.Core
{
    /// <summary>
    /// The shared services that stay alive across every scene. Created once (by the Boot scene,
    /// or lazily if the Hub scene is played directly) and never destroyed.
    /// </summary>
    public static class Services
    {
        public const string HubScene = "Hub";
        public const string BootScene = "Boot";

        public static IBackend Backend { get; private set; }
        public static GameCatalogue Catalogue { get; private set; }
        public static Auth Auth { get; private set; }
        public static Wallet Wallet { get; private set; }
        public static Missions Missions { get; private set; }
        public static Daily Daily { get; private set; }
        public static Shop Shop { get; private set; }
        /// <summary>Coin packs through Google Play billing (the HyperSpace IAP package).</summary>
        public static CoinStore CoinStore { get; private set; }
        /// <summary>Online matches: Quick Match, Private Room, rejoining.</summary>
        public static MatchService Match { get; private set; }
        public static IAds Ads { get; private set; }
        public static SceneLoader SceneLoader { get; private set; }
        public static MonoBehaviour Runner { get; private set; }

        /// <summary>Latest state the backend reported. Null until signed in.</summary>
        public static PlayerState State { get; private set; }

        /// <summary>Raised whenever the backend reports a new state. Screens redraw from it.</summary>
        public static event Action Changed;

        public static bool Ready => State != null;
        public static bool IsFirstSession => State == null || State.sessions <= 1;

        public static bool SoundOn
        {
            get => Sfx.Enabled;
            set => Sfx.Enabled = value;
        }

        /// <summary>Creates the services if needed, signs in, then calls <paramref name="ready"/>.</summary>
        public static void Ensure(Action ready)
        {
            if (Runner == null)
            {
                var go = new GameObject("TapzyServices");
                UnityEngine.Object.DontDestroyOnLoad(go);
                Runner = go.AddComponent<ServiceRunner>();

                Catalogue = Resources.Load<GameCatalogue>(GameCatalogue.ResourcePath);
                if (Catalogue == null)
                {
                    Debug.LogError("Tapzy: catalogue not found. Run Tapzy > Setup Project in the editor.");
                    Catalogue = ScriptableObject.CreateInstance<GameCatalogue>();
                }
                Backend = CreateBackend();
                Auth = new Auth();
                Wallet = new Wallet();
                Missions = new Missions();
                Daily = new Daily();
                Shop = new Shop();
                CoinStore = new CoinStore();
                Match = new MatchService();
                // the HyperSpace Ads package: AdMob on Android/iOS; Tapzy's own themed placeholder elsewhere
                Ads = new QuietAds(HyperSpace.Ads.Ads.IsRealNetwork ? new PackageAds() : new PlaceholderAds());
                SceneLoader = new SceneLoader();
                Round.ContinueProvider = done => Ads.ShowRewarded(done);
                Reminders.Start(); // local reminders while the player is away (HyperSpace Notifications package)
                PushLink.Start(); // server pushes (HyperSpace Push package, Firebase Cloud Messaging)
            }
            if (Ready)
            {
                ready?.Invoke();
                return;
            }
            Backend.SignIn(state =>
            {
                Apply(state);
                ready?.Invoke();
            });
        }

        /// <summary>
        /// Set by Tapzy.Online (FirebaseBackend) when the TAPZY_FIREBASE define is on. Without it
        /// the app uses the offline <see cref="LocalBackend"/>. Nothing else in the app changes.
        /// </summary>
        public static Func<GameCatalogue, IBackend> BackendFactory;

        static IBackend CreateBackend() => BackendFactory != null ? BackendFactory(Catalogue) : new LocalBackend(Catalogue);

        public static void Apply(PlayerState state)
        {
            if (state == null) return;
            State = state;
            Changed?.Invoke();
        }

        /// <summary>Applies an action's new state, then hands the reply on.</summary>
        public static void Finish(ActionReply reply, Action<ActionReply> done)
        {
            Apply(reply.state);
            done?.Invoke(reply);
        }

        public static void Refresh(Action done = null)
        {
            Backend.GetState(state =>
            {
                // screens rebuild on every change, so only report a state that really differs
                if (State == null || JsonUtility.ToJson(state) != JsonUtility.ToJson(State)) Apply(state);
                done?.Invoke();
            });
        }

        public static List<GameDefinition> Games
        {
            get
            {
                var list = Catalogue.games.FindAll(g => g != null);
                list.Sort((a, b) => a.order.CompareTo(b.order));
                return list;
            }
        }

        class ServiceRunner : MonoBehaviour
        {
            // picks up a new day when the app comes back from the background
            void OnApplicationFocus(bool focus)
            {
                if (focus && Ready) Refresh();
            }
        }
    }

    /// <summary>Sign-in state and the player's id, and the Google and phone sign-in steps.</summary>
    public class Auth
    {
        public string PlayerId => Services.State?.playerId;
        public string DisplayName => Services.State?.displayName ?? "";
        public bool IsGuest => Services.State == null || Services.State.isGuest;
        public bool CanSignIn => Services.Backend.Online;

        public void SignInWithGoogle(Action<SignInReply> done) => Services.Backend.SignInWithGoogle(r => Finish(r, done));

        /// <summary>May call back twice: "code sent", then the result if Android reads the SMS itself.</summary>
        public void SendPhoneCode(string phoneNumber, Action<SignInReply> done) => Services.Backend.SendPhoneCode(phoneNumber, r => Finish(r, done));

        public void VerifyPhoneCode(string code, Action<SignInReply> done) => Services.Backend.VerifyPhoneCode(code, r => Finish(r, done));

        /// <summary>
        /// Turns a 10-digit Indian mobile number (spaces, dashes, a leading 0 or +91 allowed) into
        /// +91XXXXXXXXXX. Returns null if it is not a valid mobile number.
        /// </summary>
        public static string NormaliseIndianMobile(string input)
        {
            var digits = new System.Text.StringBuilder();
            foreach (var ch in input ?? "")
                if (ch >= '0' && ch <= '9') digits.Append(ch);
            var d = digits.ToString();
            if (d.Length == 12 && d.StartsWith("91")) d = d.Substring(2);
            else if (d.Length == 11 && d.StartsWith("0")) d = d.Substring(1);
            if (d.Length != 10 || d[0] < '6') return null;
            return "+91" + d;
        }

        static void Finish(SignInReply reply, Action<SignInReply> done)
        {
            if (reply.state != null) Services.Apply(reply.state);
            done?.Invoke(reply);
        }
    }

    /// <summary>Shows the three balances. It never edits them: every change is the backend's.</summary>
    public class Wallet
    {
        public int Coins => Services.State?.coins ?? 0;
        public int Diamonds => Services.State?.diamonds ?? 0;
        public int Embers => Services.State?.embers ?? 0;
        public int DiamondsToday => Services.State?.diamondsToday ?? 0;
        public int DiamondsDailyMax => Services.State?.diamondsDailyMax ?? Economy.DiamondsDailyMax;

        /// <summary>Rewarded ad, then the backend pays the last round's coins once more. Never diamonds.</summary>
        public void DoubleLastRound(Action<ActionReply> done)
        {
            Services.Ads.ShowRewarded(watched =>
            {
                if (!watched)
                {
                    done?.Invoke(new ActionReply { ok = false, message = "Ad not finished." });
                    return;
                }
                Services.Backend.DoubleRound(reply => Services.Finish(reply, done));
            });
        }
    }

    /// <summary>Daily and weekly missions.</summary>
    public class Missions
    {
        static readonly List<MissionState> None = new List<MissionState>();

        public List<MissionState> Today => Services.State?.missions ?? None;
        public List<MissionState> Weekly => Services.State?.weekly ?? None;

        public void Claim(string missionId, Action<ActionReply> done) =>
            Services.Backend.ClaimMission(missionId, reply => Services.Finish(reply, done));

        public void ClaimDailyBonus(Action<ActionReply> done) => Claim(LocalBackend.DailyBonusId, done);
    }

    /// <summary>The daily hooks: monthly calendar, Embers restores, milestone chests and the spin.</summary>
    public class Daily
    {
        public CalendarState Calendar => Services.State?.calendar;
        public SpinState Spin => Services.State?.spin;

        public void CheckIn(Action<ActionReply> done) => Services.Backend.CheckIn(reply => Services.Finish(reply, done));
        public void Restore(int day, Action<ActionReply> done) => Services.Backend.RestoreDay(day, reply => Services.Finish(reply, done));
        public void OpenChest(int index, Action<ActionReply> done) => Services.Backend.OpenChest(index, reply => Services.Finish(reply, done));

        /// <summary>
        /// Spins: the server picks the wedge first. The new state is NOT applied here, so the wheel
        /// can finish turning before balances change; the caller applies reply.state when it lands.
        /// </summary>
        public void SpinWheel(bool afterAd, Action<SpinReply> done)
        {
            if (!afterAd)
            {
                Services.Backend.Spin(false, done);
                return;
            }
            Services.Ads.ShowRewarded(watched =>
            {
                if (!watched) done?.Invoke(new SpinReply { message = "Ad not finished." });
                else Services.Backend.Spin(true, done);
            });
        }
    }

    /// <summary>Cosmetic skins: buy with coins or with diamonds, then equip.</summary>
    public class Shop
    {
        public void Buy(string skinId, bool withDiamonds, Action<ActionReply> done) =>
            Services.Backend.BuySkin(skinId, withDiamonds, reply => Services.Finish(reply, done));

        public void Equip(string skinId, Action<ActionReply> done) =>
            Services.Backend.EquipSkin(skinId, reply => Services.Finish(reply, done));
    }
}
