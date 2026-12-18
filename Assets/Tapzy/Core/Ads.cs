using System;
using System.Collections;
using Tapzy.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Tapzy.Core
{
    /// <summary>
    /// The four placements from the GDD: rewarded (continue, double coins, second spin), interstitial
    /// (on the way back to the hub), and a banner on Home, Games, leaderboard and Shop. On Android the
    /// real network sits behind this (the HyperSpace Ads package, Packages/com.hyperspacestudio.ads: Google AdMob);
    /// elsewhere <see cref="PlaceholderAds"/>.
    /// Ads never pay diamonds or Embers.
    /// </summary>
    public interface IAds
    {
        /// <summary>Player-chosen ad. Calls back true only if it was watched to the end.</summary>
        void ShowRewarded(Action<bool> done);

        /// <summary>Shows an interstitial if one is ready; calls back when it closes (at once if none is ready).</summary>
        void ShowInterstitial(Action done);

        /// <summary>Shows or hides the banner. <paramref name="bottomPx"/>: screen pixels from the bottom edge its lower edge sits at.</summary>
        void SetBanner(bool show, float bottomPx);

        /// <summary>Height of the banner on screen in pixels while it shows, else 0. Screens leave room for it.</summary>
        float BannerHeightPx { get; }
    }

    /// <summary>Wraps the ad network so the music stops while a full-screen ad plays, and comes back after.</summary>
    public sealed class QuietAds : IAds
    {
        readonly IAds inner;

        public QuietAds(IAds inner) => this.inner = inner;

        public void ShowRewarded(Action<bool> done)
        {
            Music.Mute(true);
            inner.ShowRewarded(watched =>
            {
                Music.Mute(false);
                done?.Invoke(watched);
            });
        }

        public void ShowInterstitial(Action done)
        {
            Music.Mute(true);
            inner.ShowInterstitial(() =>
            {
                Music.Mute(false);
                done?.Invoke();
            });
        }

        public void SetBanner(bool show, float bottomPx) => inner.SetBanner(show, bottomPx);
        public float BannerHeightPx => inner.BannerHeightPx;
    }

    /// <summary>The HyperSpace Ads package (Packages/com.hyperspacestudio.ads) behind Tapzy's <see cref="IAds"/>.</summary>
    public sealed class PackageAds : IAds
    {
        public void ShowRewarded(Action<bool> done) => HyperSpace.Ads.Ads.ShowRewarded(done);
        public void ShowInterstitial(Action done) => HyperSpace.Ads.Ads.ShowInterstitial(done);
        public void SetBanner(bool show, float bottomPx) => HyperSpace.Ads.Ads.SetBanner(show, bottomPx);
        public float BannerHeightPx => HyperSpace.Ads.Ads.BannerHeightPx;
    }

    /// <summary>A labelled stand-in so the ad flows can be built and tested before any ad SDK exists.</summary>
    public class PlaceholderAds : IAds
    {
        const float Seconds = 2f;

        public void ShowRewarded(Action<bool> done) => Services.Runner.StartCoroutine(Play("Rewarded ad", () => done?.Invoke(true)));
        public void ShowInterstitial(Action done) => Services.Runner.StartCoroutine(Play("Ad break", done));

        // no placeholder banner: the editor and tests keep the full screen
        public void SetBanner(bool show, float bottomPx) { }
        public float BannerHeightPx => 0f;

        static IEnumerator Play(string title, Action done)
        {
            var canvas = Ui.Canvas("AdPlaceholder", 5000);
            Ui.Dim(canvas.transform, 1f);
            Ui.Label(canvas.transform, title, 90, Theme.Text, new Vector2(0f, 120f), new Vector2(900f, 130f), bold: true);
            Ui.Label(canvas.transform, "Placeholder: real ads show on Android.", 44, Theme.TextDim, Vector2.zero, new Vector2(900f, 70f));
            var count = Ui.Label(canvas.transform, "", 70, Theme.Coin, new Vector2(0f, -140f), new Vector2(400f, 100f), bold: true);
            var left = Seconds;
            while (left > 0f)
            {
                count.text = Mathf.CeilToInt(left).ToString();
                left -= Time.unscaledDeltaTime;
                yield return null;
            }
            UnityEngine.Object.Destroy(canvas.gameObject);
            done?.Invoke();
        }
    }
}
