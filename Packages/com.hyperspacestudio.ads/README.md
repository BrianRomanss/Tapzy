# HyperSpace Ads

Rewarded, interstitial and banner ads with one static class, `HyperSpace.Ads.Ads`.

- **Android and iOS:** Google AdMob.
- **Editor, Windows, tests:** a placeholder: a full-screen card with a countdown. A rewarded ad always counts as watched. There's no banner.
- **Before you add any ids** it uses Google's official test ids. These always show labelled test ads, and they can't earn money or get your account banned.

## 1. Add it to a project

Pick one:

- **Copy:** copy the `com.hyperspacestudio.ads` folder into the new project's `Packages/` folder.
- **Shared folder:** in the new project's `Packages/manifest.json`, add
  `"com.hyperspacestudio.ads": "file:C:/path/to/com.hyperspacestudio.ads"` under `"dependencies"`.
- **Git:** push the folder to a repo and add
  `"com.hyperspacestudio.ads": "https://github.com/<you>/<repo>.git?path=/Packages/com.hyperspacestudio.ads"`.

When you open the project, the package sets itself up:

1. It makes `Assets/Resources/HyperSpaceAdsSettings.asset`.
2. It adds **Google Mobile Ads 11.7.0** to `Packages/manifest.json`, plus the OpenUPM registry it comes from. Unity then downloads it.
3. It copies the AdMob app id into Google's own settings asset. It does this again before every build.

When Unity finishes importing, the project is ready. Ads work in the editor right away (as placeholders). On a phone build they are real AdMob test ads.

## 2. Use it

```csharp
using HyperSpace.Ads;

// Rewarded: the player chooses to watch. Give the reward only when watched is true.
Ads.ShowRewarded(watched =>
{
    if (watched) coins += 100;
});

// Interstitial, e.g. between levels. done runs when it closes (or at once if no ad is ready).
Ads.ShowInterstitial(() => LoadNextLevel());

// Banner at the bottom of the screen...
Ads.ShowBanner();
// ...or with its lower edge 200 screen pixels above the bottom (e.g. above a tab bar)
Ads.ShowBanner(200f);
Ads.HideBanner();

// Leave room for the banner in your layout (screen pixels, 0 when hidden)
float h = Ads.BannerHeightPx;

// "Remove ads" purchase: hides banner + interstitials for good (saved on the device). Rewarded ads still work.
Ads.AdsRemoved = true;

// GDPR: show a "Privacy settings" button when Google requires one
privacyButton.SetActive(Ads.PrivacyOptionsRequired);
privacyButton.onClick.AddListener(() => Ads.ShowPrivacyOptions());

// Pause your game while a full-screen ad is up (game audio is paused for you)
Ads.FullScreenOpened += () => Time.timeScale = 0f;
Ads.FullScreenClosed += () => Time.timeScale = 1f;
```

You never need to call `Ads.Initialize()` yourself. The SDK starts when the game starts, or on the first call if you turned **Initialize On Start** off.

## 3. Go live

1. In the [AdMob console](https://apps.admob.com), create the app and three ad units: Banner, Interstitial and Rewarded.
2. Open **HyperSpace Studio > Ads > Settings** and paste the app id and the three unit ids for Android (and for iOS if you ship there).
3. Untick **Use Test Ads**. While it's ticked, every build logs a warning that it shows test ads.
4. Never tap your own live ads. To test with live ids, add your phone's hashed id under **Test Device Ids**. AdMob prints this id in logcat the first time an ad loads.
5. For GDPR/UK players, set up a consent message in AdMob > **Privacy & messaging**. The package shows it only where the law requires it.

## Settings (HyperSpace Studio > Ads > Settings)

| Setting | Default | What it does |
|---|---|---|
| Use Test Ads | on | Uses Google's test ids, whatever ids are filled in |
| Initialize On Start | on | Starts the SDK when the game starts, so the first ad is ready sooner |
| Android / iOS ids | empty | Your AdMob app and ad unit ids. An empty id falls back to the test id |
| Pause Audio During Ads | on | Sets `AudioListener.pause` while a full-screen ad shows |
| Min Seconds Between Interstitials | 0 | Skips an interstitial asked for too soon after the last one (0 = no limit) |
| Max Content Rating | T | The highest ad rating served (G, PG, T, MA) |
| Request Consent | on | Shows Google's UMP consent form where it's required |
| Placeholder Seconds | 2 | How long editor placeholder ads last |
| Test Device Ids | empty | Phones that get test ads even with live ids |
| Auto Install AdMob | on | Adds Google Mobile Ads to the manifest when it's missing |

## How it behaves

- One rewarded ad and one interstitial ad are kept loaded, so they show at once. After each one shows, the next one loads. A failed load retries after 5, 10, 20... up to 120 seconds.
- `ShowRewarded` calls back `false` at once if no ad is ready. Tell the player "No ad available, try again soon".
- Callbacks always run on Unity's main thread, so they can touch the UI.
- Only one full-screen ad can show at a time. A second call while one is up finishes at once.

## Another ad network

Implement `IAdNetwork` and set the factory before the first `Ads` call:

```csharp
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
static void UseMyNetwork() => Ads.NetworkFactory = () => new MyNetwork();
```

## Files

```
Runtime/Ads.cs                 the static API
Runtime/AdsSettings.cs         the settings asset and Google's test ids
Runtime/IAdNetwork.cs          the interface for a network
Runtime/PlaceholderNetwork.cs  the editor stand-in
Runtime/AdMob/AdMobNetwork.cs  AdMob (only compiles when com.google.ads.mobile is installed)
Editor/AdsEditorSetup.cs       installs AdMob, makes the settings, syncs the app id
```

CI: run `-executeMethod HyperSpace.Ads.Editor.AdsEditorSetup.Setup` once before building (batch mode doesn't run the on-load setup).

Troubleshooting:

- **Placeholder on a phone build?** Check the log for `HyperSpace Ads`. The AdMob part compiles only when `com.google.ads.mobile` is installed. Run **HyperSpace Studio > Ads > Install or Repair AdMob**.
- **Android build fails with "AdMob app id missing"?** Open the project in the editor once, or run the CI method above.
