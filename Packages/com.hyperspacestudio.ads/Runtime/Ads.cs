using System;
using UnityEngine;

namespace HyperSpace.Ads
{
    /// <summary>
    /// The whole ads API. Nothing to set up: the first call (or game start, see
    /// <see cref="AdsSettings.initializeOnStart"/>) picks the network, AdMob on Android/iOS and a
    /// placeholder in the editor, and starts it with the ids from <see cref="AdsSettings"/>.
    /// <code>
    /// Ads.ShowRewarded(watched => { if (watched) GiveReward(); });
    /// Ads.ShowInterstitial(() => LoadNextLevel());
    /// Ads.ShowBanner();
    /// </code>
    /// </summary>
    public static class Ads
    {
        const string RemovedKey = "hyperspace.ads.removed";

        static IAdNetwork network;
        static float lastInterstitial = -99999f;
        static bool showing;

        /// <summary>Set before the first Ads call to use another network. Return null to fall through to the next choice.</summary>
        public static Func<IAdNetwork> NetworkFactory;

        /// <summary>Set by the AdMob part of this package on Android and iOS.</summary>
        internal static Func<IAdNetwork> AdMobFactory;

        /// <summary>Raised when a full-screen ad opens and when it closes (pause the game, mute music...).</summary>
        public static event Action FullScreenOpened, FullScreenClosed;

        public static AdsSettings Settings => AdsSettings.Load();

        /// <summary>The network in use, started on first access.</summary>
        public static IAdNetwork Network
        {
            get
            {
                Initialize();
                return network;
            }
        }

        /// <summary>"AdMob", "Placeholder", or your own network's name.</summary>
        public static string NetworkName => Network.Name;

        /// <summary>True when a real ad network is in use (not the editor placeholder).</summary>
        public static bool IsRealNetwork => !(Network is PlaceholderNetwork);

        public static bool RewardedReady => Network.RewardedReady;
        public static bool InterstitialReady => !AdsRemoved && Network.InterstitialReady;

        /// <summary>
        /// Saved on the device. When true, interstitials and the banner are skipped (rewarded ads still
        /// work: the player chooses them). Set it from a "Remove ads" purchase.
        /// </summary>
        public static bool AdsRemoved
        {
            get => PlayerPrefs.GetInt(RemovedKey, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(RemovedKey, value ? 1 : 0);
                PlayerPrefs.Save();
                if (value) network?.SetBanner(false, 0f);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            network = null;
            showing = false;
            lastInterstitial = -99999f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (Settings.initializeOnStart && !Application.isBatchMode) Initialize();
        }

        /// <summary>Starts the ad network. Safe to call many times; every other call does it for you.</summary>
        public static void Initialize()
        {
            if (network != null) return;
            network = NetworkFactory?.Invoke() ?? AdMobFactory?.Invoke() ?? new PlaceholderNetwork();
            network.Initialize(Settings);
        }

        /// <summary>A player-chosen ad. Calls back true only if it was watched to the end.</summary>
        public static void ShowRewarded(Action<bool> done)
        {
            if (showing)
            {
                done?.Invoke(false);
                return;
            }
            Open();
            Network.ShowRewarded(watched =>
            {
                Close();
                done?.Invoke(watched);
            });
        }

        /// <summary>Shows an interstitial if one is ready (and ads aren't removed); calls back when it closes, or at once.</summary>
        public static void ShowInterstitial(Action done = null)
        {
            var gap = Settings.minSecondsBetweenInterstitials;
            if (showing || AdsRemoved || (gap > 0f && Time.realtimeSinceStartup - lastInterstitial < gap) || !Network.InterstitialReady)
            {
                done?.Invoke();
                return;
            }
            lastInterstitial = Time.realtimeSinceStartup;
            Open();
            Network.ShowInterstitial(() =>
            {
                Close();
                done?.Invoke();
            });
        }

        /// <summary>Shows the banner with its lower edge <paramref name="bottomPx"/> screen pixels above the bottom (0 = at the bottom).</summary>
        public static void ShowBanner(float bottomPx = 0f) => SetBanner(true, bottomPx);

        public static void HideBanner() => SetBanner(false, 0f);

        public static void SetBanner(bool show, float bottomPx)
        {
            if (show && AdsRemoved) show = false;
            if (!show && network == null) return; // nothing to hide yet
            Network.SetBanner(show, bottomPx);
        }

        /// <summary>The banner's height in screen pixels while it shows, else 0. Leave room for it in your UI.</summary>
        public static float BannerHeightPx => network == null || AdsRemoved ? 0f : network.BannerHeightPx;

        /// <summary>True when Google requires a "Privacy settings" button in your menu (GDPR regions).</summary>
        public static bool PrivacyOptionsRequired => Network.PrivacyOptionsRequired;

        /// <summary>Opens Google's privacy options form. Put it behind a "Privacy settings" button.</summary>
        public static void ShowPrivacyOptions(Action done = null) => Network.ShowPrivacyOptions(() => done?.Invoke());

        static bool pausedAudio;

        static void Open()
        {
            showing = true;
            if (Settings.pauseAudioDuringAds && !AudioListener.pause)
            {
                AudioListener.pause = true;
                pausedAudio = true;
            }
            FullScreenOpened?.Invoke();
        }

        static void Close()
        {
            showing = false;
            if (pausedAudio)
            {
                AudioListener.pause = false;
                pausedAudio = false;
            }
            FullScreenClosed?.Invoke();
        }
    }
}
