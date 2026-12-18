using System.Collections.Generic;
using UnityEngine;

namespace HyperSpace.Ads
{
    public enum AdContentRating { G, PG, T, MA }

    /// <summary>
    /// The project's ad settings, kept at Assets/Resources/HyperSpaceAdsSettings.asset (made for you the first
    /// time the editor loads the package; menu: HyperSpace Studio > Ads > Settings). With no asset the defaults
    /// below apply, which are Google's test ids: they always serve labelled test ads and never pay.
    /// </summary>
    public class AdsSettings : ScriptableObject
    {
        public const string ResourceName = "HyperSpaceAdsSettings";

        [Header("Mode")]
        [Tooltip("On: Google's test ids, whatever is typed below. Turn off only for the store build.")]
        public bool useTestAds = true;
        [Tooltip("Initialize the ad network when the game starts, so the first ad is ready sooner. Off: on the first Ads call.")]
        public bool initializeOnStart = true;

        [Header("Android (AdMob ids)")]
        public string androidAppId = "";
        public string androidBanner = "";
        public string androidInterstitial = "";
        public string androidRewarded = "";

        [Header("iOS (AdMob ids)")]
        public string iosAppId = "";
        public string iosBanner = "";
        public string iosInterstitial = "";
        public string iosRewarded = "";

        [Header("Behaviour")]
        [Tooltip("Pauses all game audio (AudioListener.pause) while a full-screen ad shows.")]
        public bool pauseAudioDuringAds = true;
        [Tooltip("Interstitials asked for sooner than this after the last one are skipped. 0 = no limit.")]
        public float minSecondsBetweenInterstitials;
        [Tooltip("Highest ad content rating served.")]
        public AdContentRating maxContentRating = AdContentRating.T;
        [Tooltip("Asks for GDPR/UK consent with Google's UMP form where the law needs it (the form is set up in AdMob > Privacy & messaging).")]
        public bool requestConsent = true;
        [Tooltip("Placeholder ad length in the editor, in seconds.")]
        public float placeholderSeconds = 2f;

        [Header("Testing")]
        [Tooltip("Hashed device ids (AdMob prints yours in logcat) that get test ads even with live ids.")]
        public List<string> testDeviceIds = new List<string>();

        [Header("Editor")]
        [Tooltip("Adds the Google Mobile Ads package (and the OpenUPM registry it lives on) to Packages/manifest.json when it is missing.")]
        public bool autoInstallAdMob = true;

        // Google's sample ids: https://developers.google.com/admob/android/test-ads and /ios/test-ads
        public const string TestAndroidAppId = "ca-app-pub-3940256099942544~3347511713";
        const string TestAndroidBanner = "ca-app-pub-3940256099942544/9214589741";
        const string TestAndroidInterstitial = "ca-app-pub-3940256099942544/1033173712";
        const string TestAndroidRewarded = "ca-app-pub-3940256099942544/5224354917";
        public const string TestIosAppId = "ca-app-pub-3940256099942544~1458002511";
        const string TestIosBanner = "ca-app-pub-3940256099942544/2435281174";
        const string TestIosInterstitial = "ca-app-pub-3940256099942544/4411468910";
        const string TestIosRewarded = "ca-app-pub-3940256099942544/1712485313";

        public string AndroidAppIdToUse => Pick(androidAppId, TestAndroidAppId);
        public string IosAppIdToUse => Pick(iosAppId, TestIosAppId);

        public string BannerId => Application.platform == RuntimePlatform.IPhonePlayer ? Pick(iosBanner, TestIosBanner) : Pick(androidBanner, TestAndroidBanner);
        public string InterstitialId => Application.platform == RuntimePlatform.IPhonePlayer ? Pick(iosInterstitial, TestIosInterstitial) : Pick(androidInterstitial, TestAndroidInterstitial);
        public string RewardedId => Application.platform == RuntimePlatform.IPhonePlayer ? Pick(iosRewarded, TestIosRewarded) : Pick(androidRewarded, TestAndroidRewarded);

        /// <summary>True when every ad on this platform uses a real (paying) id.</summary>
        public bool IsLive => !useTestAds && (Application.platform == RuntimePlatform.IPhonePlayer
            ? !string.IsNullOrEmpty(iosRewarded + iosInterstitial + iosBanner)
            : !string.IsNullOrEmpty(androidRewarded + androidInterstitial + androidBanner));

        string Pick(string live, string test) => useTestAds || string.IsNullOrWhiteSpace(live) ? test : live.Trim();

        static AdsSettings cached;

        /// <summary>The project's settings, or the defaults when there is no asset.</summary>
        public static AdsSettings Load()
        {
            if (cached != null) return cached;
            cached = Resources.Load<AdsSettings>(ResourceName);
            if (cached == null) cached = CreateInstance<AdsSettings>();
            return cached;
        }
    }
}
