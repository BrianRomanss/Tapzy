using System;
using System.Collections;
using GoogleMobileAds.Api;
using Tapzy.Core;
using UnityEngine;

namespace Tapzy.Ads
{
    /// <summary>
    /// Google AdMob behind <see cref="IAds"/>, on Android only (the editor, Windows builds and tests keep
    /// <see cref="PlaceholderAds"/>). One rewarded and one interstitial ad are kept loaded, so a placement
    /// shows at once; after each show the next one loads, and a failed load retries with a growing wait.
    /// The banner is an anchored adaptive banner placed just above the hub's tab bar.
    /// </summary>
    public class AdMobAds : IAds
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            if (Application.platform != RuntimePlatform.Android) return;
            Services.AdsFactory = () => new AdMobAds();
        }

        RewardedAd rewarded;
        InterstitialAd interstitial;
        BannerView banner;
        bool bannerLoaded, bannerWanted, initialized;
        float bannerBottomPx;
        int rewardedFails, interstitialFails;

        public AdMobAds()
        {
            // callbacks on Unity's main thread, so they may touch the UI
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            // a general-audience game with gift cards for older players: teen-rated ads at most
            MobileAds.SetRequestConfiguration(new RequestConfiguration { MaxAdContentRating = MaxAdContentRating.T });
            MobileAds.Initialize(_ =>
            {
                initialized = true;
                LoadRewarded();
                LoadInterstitial();
                if (bannerWanted) EnsureBanner();
            });
        }

        // ---------- rewarded ----------

        void LoadRewarded()
        {
            RewardedAd.Load(AdIds.Rewarded, new AdRequest(), (ad, error) =>
            {
                if (error != null || ad == null)
                {
                    Retry(ref rewardedFails, LoadRewarded, "rewarded", error);
                    return;
                }
                rewardedFails = 0;
                rewarded = ad;
            });
        }

        public void ShowRewarded(Action<bool> done)
        {
            var ad = rewarded;
            if (ad == null || !ad.CanShowAd())
            {
                if (ad == null && initialized) LoadRewarded();
                done?.Invoke(false);
                return;
            }
            rewarded = null;
            var earned = false;
            var finished = false;
            void Finish()
            {
                if (finished) return;
                finished = true;
                ad.Destroy();
                LoadRewarded();
                done?.Invoke(earned);
            }
            ad.OnAdFullScreenContentClosed += Finish;
            ad.OnAdFullScreenContentFailed += _ => Finish();
            ad.Show(_ => earned = true);
        }

        // ---------- interstitial ----------

        void LoadInterstitial()
        {
            InterstitialAd.Load(AdIds.Interstitial, new AdRequest(), (ad, error) =>
            {
                if (error != null || ad == null)
                {
                    Retry(ref interstitialFails, LoadInterstitial, "interstitial", error);
                    return;
                }
                interstitialFails = 0;
                interstitial = ad;
            });
        }

        public void ShowInterstitial(Action done)
        {
            var ad = interstitial;
            if (ad == null || !ad.CanShowAd())
            {
                done?.Invoke();
                return;
            }
            interstitial = null;
            var finished = false;
            void Finish()
            {
                if (finished) return;
                finished = true;
                ad.Destroy();
                LoadInterstitial();
                done?.Invoke();
            }
            ad.OnAdFullScreenContentClosed += Finish;
            ad.OnAdFullScreenContentFailed += _ => Finish();
            ad.Show();
        }

        // ---------- banner ----------

        public float BannerHeightPx => bannerWanted && bannerLoaded && banner != null ? banner.GetHeightInPixels() : 0f;

        public void SetBanner(bool show, float bottomPx)
        {
            bannerWanted = show;
            bannerBottomPx = bottomPx;
            if (!show)
            {
                banner?.Hide();
                return;
            }
            if (!initialized) return;
            EnsureBanner();
            Place();
            banner.Show();
        }

        void EnsureBanner()
        {
            if (banner != null) return;
            var size = AdSize.GetCurrentOrientationAnchoredAdaptiveBannerAdSizeWithWidth(AdSize.FullWidth);
            banner = new BannerView(AdIds.Banner, size, AdPosition.Bottom);
            banner.OnBannerAdLoaded += () =>
            {
                bannerLoaded = true;
                Place();
                if (!bannerWanted) banner.Hide();
            };
            banner.OnBannerAdLoadFailed += e => Debug.LogWarning("Tapzy ads: banner failed: " + e);
            banner.LoadAd(new AdRequest());
        }

        /// <summary>Puts the banner's lower edge <see cref="bannerBottomPx"/> above the bottom of the screen (positions are in dp from the top-left).</summary>
        void Place()
        {
            if (banner == null || !bannerLoaded) return;
            var density = Screen.dpi > 0f ? Screen.dpi / 160f : 1f;
            var topPx = Screen.height - bannerBottomPx - banner.GetHeightInPixels();
            banner.SetPosition(0, Mathf.Max(0, Mathf.RoundToInt(topPx / density)));
        }

        // ---------- loading ----------

        static void Retry(ref int fails, Action load, string what, LoadAdError error)
        {
            fails++;
            var wait = Mathf.Min(120f, 5f * Mathf.Pow(2f, fails - 1)); // 5, 10, 20, 40, 80, 120 s
            Debug.LogWarning("Tapzy ads: " + what + " failed to load (" + error + "), retrying in " + wait + " s");
            Services.Runner.StartCoroutine(After(wait, load));
        }

        static IEnumerator After(float seconds, Action action)
        {
            yield return new WaitForSecondsRealtime(seconds);
            action();
        }
    }
}
