using System;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

namespace HyperSpace.Ads
{
    /// <summary>
    /// Google AdMob, used on Android and iOS. This file only compiles when the Google Mobile Ads package
    /// (com.google.ads.mobile) is installed; the package's editor script installs it for you.
    /// Asks for consent first (Google UMP, only shown where the law needs it), then keeps one rewarded
    /// and one interstitial ad loaded so a placement shows at once; after each show the next one loads,
    /// and a failed load retries after 5, 10, 20... up to 120 seconds. The banner is an anchored
    /// adaptive banner that can sit at any height above the bottom edge.
    /// </summary>
    public sealed class AdMobNetwork : IAdNetwork
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            if (Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer)
                Ads.AdMobFactory = () => new AdMobNetwork();
        }

        AdsSettings settings;
        RewardedAd rewarded;
        InterstitialAd interstitial;
        BannerView banner;
        bool bannerLoaded, bannerWanted, initialized;
        float bannerBottomPx;
        int rewardedFails, interstitialFails;

        public string Name => "AdMob";
        public bool RewardedReady => rewarded != null && rewarded.CanShowAd();
        public bool InterstitialReady => interstitial != null && interstitial.CanShowAd();

        public void Initialize(AdsSettings s)
        {
            settings = s;
            _ = AdsRunner.Instance; // made on the main thread, before any callback needs it
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            MobileAds.SetRequestConfiguration(new RequestConfiguration
            {
                MaxAdContentRating = Rating(s.maxContentRating),
                TestDeviceIds = s.testDeviceIds,
            });
            if (s.requestConsent) AskConsent();
            else StartSdk();
        }

        static MaxAdContentRating Rating(AdContentRating r) =>
            r == AdContentRating.G ? MaxAdContentRating.G
            : r == AdContentRating.PG ? MaxAdContentRating.PG
            : r == AdContentRating.MA ? MaxAdContentRating.MA
            : MaxAdContentRating.T;

        // ---------- consent (GDPR / UK) ----------

        void AskConsent()
        {
            var request = new ConsentRequestParameters();
            if (settings.testDeviceIds.Count > 0)
                request.ConsentDebugSettings = new ConsentDebugSettings { TestDeviceHashedIds = settings.testDeviceIds };
            ConsentInformation.Update(request, updateError => AdsRunner.OnMain(() =>
            {
                if (updateError != null)
                {
                    // usually "no privacy message set up in AdMob": ads still work outside GDPR regions
                    Debug.LogWarning("HyperSpace Ads: consent check failed (" + updateError.Message + "), starting ads anyway");
                    StartSdk();
                    return;
                }
                ConsentForm.LoadAndShowConsentFormIfRequired(formError => AdsRunner.OnMain(() =>
                {
                    if (formError != null) Debug.LogWarning("HyperSpace Ads: consent form: " + formError.Message);
                    if (ConsentInformation.CanRequestAds()) StartSdk();
                    else Debug.Log("HyperSpace Ads: no consent, ads stay off");
                }));
            }));
        }

        public bool PrivacyOptionsRequired =>
            ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;

        public void ShowPrivacyOptions(Action done) =>
            ConsentForm.ShowPrivacyOptionsForm(error => AdsRunner.OnMain(() =>
            {
                if (error != null) Debug.LogWarning("HyperSpace Ads: privacy options: " + error.Message);
                if (!initialized && ConsentInformation.CanRequestAds()) StartSdk();
                done?.Invoke();
            }));

        void StartSdk()
        {
            if (initialized) return;
            MobileAds.Initialize(_ => AdsRunner.OnMain(() =>
            {
                if (initialized) return;
                initialized = true;
                LoadRewarded();
                LoadInterstitial();
                if (bannerWanted) SetBanner(true, bannerBottomPx);
            }));
        }

        // ---------- rewarded ----------

        void LoadRewarded()
        {
            RewardedAd.Load(settings.RewardedId, new AdRequest(), (ad, error) =>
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
                if (ad == null && initialized && rewardedFails == 0) LoadRewarded();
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
            InterstitialAd.Load(settings.InterstitialId, new AdRequest(), (ad, error) =>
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
            if (!initialized) return; // shown once the SDK is up
            EnsureBanner();
            Place();
            banner.Show();
        }

        void EnsureBanner()
        {
            if (banner != null) return;
            var size = AdSize.GetCurrentOrientationAnchoredAdaptiveBannerAdSizeWithWidth(AdSize.FullWidth);
            banner = new BannerView(settings.BannerId, size, AdPosition.Bottom);
            banner.OnBannerAdLoaded += () =>
            {
                bannerLoaded = true;
                Place();
                if (!bannerWanted) banner.Hide();
            };
            banner.OnBannerAdLoadFailed += e => Debug.LogWarning("HyperSpace Ads: banner failed: " + e);
            banner.LoadAd(new AdRequest());
        }

        /// <summary>Puts the banner's lower edge bannerBottomPx above the screen bottom (AdMob positions are dp from the top-left).</summary>
        void Place()
        {
            if (banner == null || !bannerLoaded) return;
            if (bannerBottomPx <= 0f)
            {
                banner.SetPosition(AdPosition.Bottom);
                return;
            }
            var density = Screen.dpi > 0f ? Screen.dpi / 160f : 1f;
            var topPx = Screen.height - bannerBottomPx - banner.GetHeightInPixels();
            banner.SetPosition(0, Mathf.Max(0, Mathf.RoundToInt(topPx / density)));
        }

        // ---------- loading ----------

        static void Retry(ref int fails, Action load, string what, LoadAdError error)
        {
            fails++;
            var wait = Mathf.Min(120f, 5f * Mathf.Pow(2f, fails - 1)); // 5, 10, 20, 40, 80, 120 s
            Debug.LogWarning("HyperSpace Ads: " + what + " failed to load (" + error + "), retrying in " + wait + " s");
            AdsRunner.After(wait, load);
        }
    }
}
