using System;
using UnityEngine;

namespace HyperSpace.Ads
{
    /// <summary>
    /// Stands in for real ads in the editor and on platforms without AdMob: a full-screen card with a
    /// countdown, after which a rewarded ad counts as watched. No banner, so the editor keeps the full
    /// screen. In batch mode (tests) ads finish at once.
    /// </summary>
    public sealed class PlaceholderNetwork : IAdNetwork
    {
        float seconds = 2f;
        string title;
        float endsAt;
        GUIStyle big, small;

        public string Name => "Placeholder";
        public bool RewardedReady => true;
        public bool InterstitialReady => true;
        public float BannerHeightPx => 0f;
        public bool PrivacyOptionsRequired => false;

        public void Initialize(AdsSettings settings) => seconds = Mathf.Max(0f, settings.placeholderSeconds);

        public void ShowRewarded(Action<bool> done) => Play("Rewarded ad", () => done?.Invoke(true));
        public void ShowInterstitial(Action done) => Play("Ad break", done);
        public void SetBanner(bool show, float bottomPx) { }
        public void ShowPrivacyOptions(Action done) => done?.Invoke();

        void Play(string what, Action done)
        {
            if (Application.isBatchMode || seconds <= 0f)
            {
                done?.Invoke();
                return;
            }
            title = what;
            endsAt = Time.realtimeSinceStartup + seconds;
            var runner = AdsRunner.Instance;
            runner.onGui = Draw;
            AdsRunner.After(seconds, () =>
            {
                runner.onGui = null;
                done?.Invoke();
            });
        }

        void Draw()
        {
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            }
            var h = Screen.height;
            big.fontSize = Mathf.RoundToInt(h * 0.05f);
            small.fontSize = Mathf.RoundToInt(h * 0.025f);
            GUI.depth = -10000;
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.92f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(0, h * 0.35f, Screen.width, h * 0.1f), title, big);
            GUI.Label(new Rect(0, h * 0.45f, Screen.width, h * 0.05f), "Placeholder: real ads show on Android and iOS.", small);
            var left = Mathf.CeilToInt(Mathf.Max(0f, endsAt - Time.realtimeSinceStartup));
            GUI.Label(new Rect(0, h * 0.55f, Screen.width, h * 0.1f), left.ToString(), big);
            GUI.color = old;
        }
    }
}
