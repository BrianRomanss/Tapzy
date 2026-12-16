using System;
using System.Reflection;
using Tapzy.Ads;
using UnityEditor;
using UnityEngine;

namespace Tapzy.Editor
{
    /// <summary>
    /// Fills in the AdMob Android app id (Google's test id until <see cref="AdIds"/> has the real one).
    /// The Google Mobile Ads plugin refuses to build for Android without it. Run by Tapzy > Setup Project.
    /// </summary>
    public static class AdsSetup
    {
        public static void Run()
        {
            // the plugin's settings class is internal: reach it by name
            var type = Type.GetType("GoogleMobileAds.Editor.GoogleMobileAdsSettings, GoogleMobileAds.Editor");
            var load = type?.GetMethod("LoadInstance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (load == null)
            {
                Debug.LogWarning("Tapzy: Google Mobile Ads plugin not found; ads stay placeholders.");
                return;
            }
            var settings = (ScriptableObject)load.Invoke(null, null);
            var so = new SerializedObject(settings);
            var appId = so.FindProperty("adMobAndroidAppId");
            if (appId == null || appId.stringValue == AdIds.AppId) return;
            // keep an id someone typed in by hand, unless it is Google's test id and a live one now exists
            if (!string.IsNullOrEmpty(appId.stringValue) && !appId.stringValue.StartsWith("ca-app-pub-3940256099942544")) return;
            appId.stringValue = AdIds.AppId;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("Tapzy: AdMob Android app id set to " + AdIds.AppId);
        }
    }
}
