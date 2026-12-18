using System;

namespace HyperSpace.Ads
{
    /// <summary>
    /// One ad network. The package brings two: AdMob (Android and iOS, when the Google Mobile Ads
    /// package is installed) and a placeholder (everywhere else). To plug in another network, implement
    /// this and set <see cref="Ads.NetworkFactory"/> before the first Ads call.
    /// Callbacks must come on Unity's main thread.
    /// </summary>
    public interface IAdNetwork
    {
        string Name { get; }

        /// <summary>Starts the SDK and loads the first ads. Called once.</summary>
        void Initialize(AdsSettings settings);

        bool RewardedReady { get; }
        bool InterstitialReady { get; }

        /// <summary>Calls back true only if the ad was watched to the end; false at once if none is ready.</summary>
        void ShowRewarded(Action<bool> done);

        /// <summary>Calls back when the ad closes, or at once if none is ready.</summary>
        void ShowInterstitial(Action done);

        /// <summary>Shows or hides the banner; its lower edge sits <paramref name="bottomPx"/> screen pixels above the bottom.</summary>
        void SetBanner(bool show, float bottomPx);

        /// <summary>The banner's height in screen pixels while it shows, else 0.</summary>
        float BannerHeightPx { get; }

        /// <summary>True when the player must be offered a privacy options button (GDPR).</summary>
        bool PrivacyOptionsRequired { get; }

        void ShowPrivacyOptions(Action done);
    }
}
