namespace Tapzy.Ads
{
    /// <summary>
    /// AdMob ids. Until the real ad units exist these are Google's official test ids, which always
    /// serve labelled test ads and never pay or risk the account. To go live: create the app and
    /// three ad units in AdMob, paste the ids below, set <see cref="UseTestAds"/> to false, and put
    /// the app id in Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings (Tapzy > Setup Project
    /// writes <see cref="AppId"/> there when it is empty).
    /// Never click your own live ads: test on a registered test device instead.
    /// </summary>
    public static class AdIds
    {
        public const bool UseTestAds = true;

        // Google's sample ids for Android: https://developers.google.com/admob/android/test-ads
        const string TestAppId = "ca-app-pub-3940256099942544~3347511713";
        const string TestBanner = "ca-app-pub-3940256099942544/9214589741";      // adaptive banner
        const string TestInterstitial = "ca-app-pub-3940256099942544/1033173712";
        const string TestRewarded = "ca-app-pub-3940256099942544/5224354917";

        // Tapzy's own ids: fill these in from the AdMob console
        const string LiveAppId = "";
        const string LiveBanner = "";
        const string LiveInterstitial = "";
        const string LiveRewarded = "";

        public static string AppId => UseTestAds || LiveAppId.Length == 0 ? TestAppId : LiveAppId;
        public static string Banner => UseTestAds || LiveBanner.Length == 0 ? TestBanner : LiveBanner;
        public static string Interstitial => UseTestAds || LiveInterstitial.Length == 0 ? TestInterstitial : LiveInterstitial;
        public static string Rewarded => UseTestAds || LiveRewarded.Length == 0 ? TestRewarded : LiveRewarded;
    }
}
