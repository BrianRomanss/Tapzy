using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HyperSpace.Ads.Editor
{
    /// <summary>
    /// Does the setup so you don't have to. When the editor loads, it:
    ///  1. makes Assets/Resources/HyperSpaceAdsSettings.asset if there is none (Google's test ids),
    ///  2. adds the Google Mobile Ads package to Packages/manifest.json if it is missing,
    ///  3. copies the AdMob app ids into Google's own settings asset, which its build step needs.
    /// Step 3 runs again before every build.
    /// </summary>
    [InitializeOnLoad]
    public static class AdsEditorSetup
    {
        public const string SettingsPath = "Assets/Resources/" + AdsSettings.ResourceName + ".asset";
        public const string AdMobPackage = "com.google.ads.mobile";
        public const string AdMobVersion = "11.7.0";
        const string OpenUpm = "https://package.openupm.com";

        static AdsEditorSetup()
        {
            EditorApplication.delayCall += Setup;
        }

        /// <summary>All three steps. Runs on editor load; call it from CI with -executeMethod HyperSpace.Ads.Editor.AdsEditorSetup.Setup.</summary>
        public static void Setup()
        {
            var settings = EnsureSettings();
            if (settings.autoInstallAdMob) InstallAdMob(false);
            SyncAppIds(settings);
        }

        [MenuItem("HyperSpace Studio/Ads/Settings")]
        static void SelectSettings()
        {
            Selection.activeObject = EnsureSettings();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        [MenuItem("HyperSpace Studio/Ads/Install or Repair AdMob")]
        static void InstallMenu() => InstallAdMob(true);

        /// <summary>Loads the settings asset, making it first if needed.</summary>
        public static AdsSettings EnsureSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<AdsSettings>(SettingsPath);
            if (settings != null) return settings;
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            settings = ScriptableObject.CreateInstance<AdsSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            AssetDatabase.SaveAssets();
            Debug.Log("HyperSpace Ads: made " + SettingsPath + " (Google test ads until you add your ids)");
            return settings;
        }

        // ---------- AdMob package ----------

        /// <summary>Adds com.google.ads.mobile and the OpenUPM scoped registry it comes from to the manifest.</summary>
        public static void InstallAdMob(bool verbose)
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), "Packages", "manifest.json");
            if (!File.Exists(path)) return;
            var json = File.ReadAllText(path);
            var before = json;
            try
            {
                json = AddDependency(json, AdMobPackage, AdMobVersion);
                json = AddScopedRegistry(json, "OpenUPM", OpenUpm, AdMobPackage, "com.google.external-dependency-manager");
            }
            catch (Exception e)
            {
                Debug.LogWarning("HyperSpace Ads: could not edit Packages/manifest.json (" + e.Message + "). Add " + AdMobPackage +
                                 " by hand: see the package README.");
                return;
            }
            if (json == before)
            {
                if (verbose) Debug.Log("HyperSpace Ads: Google Mobile Ads is already in the manifest.");
                return;
            }
            File.WriteAllText(path, json);
            Debug.Log("HyperSpace Ads: added Google Mobile Ads " + AdMobVersion + " (from OpenUPM) to Packages/manifest.json");
            UnityEditor.PackageManager.Client.Resolve();
        }

        public static string AddDependency(string json, string name, string version)
        {
            if (json.Contains("\"" + name + "\"")) return json;
            var at = json.IndexOf("\"dependencies\"", StringComparison.Ordinal);
            if (at < 0) throw new FormatException("no dependencies block");
            var brace = json.IndexOf('{', at);
            var close = json.IndexOf('}', brace);
            var empty = json.Substring(brace + 1, close - brace - 1).Trim().Length == 0;
            return json.Insert(brace + 1, "\n    \"" + name + "\": \"" + version + "\"" + (empty ? "\n  " : ","));
        }

        public static string AddScopedRegistry(string json, string name, string url, params string[] scopes)
        {
            var reg = json.IndexOf("\"scopedRegistries\"", StringComparison.Ordinal);
            if (reg < 0)
            {
                var end = json.LastIndexOf('}');
                var body = "\n  \"scopedRegistries\": [\n    {\n      \"name\": \"" + name + "\",\n      \"url\": \"" + url +
                           "\",\n      \"scopes\": [\n        \"" + string.Join("\",\n        \"", scopes) + "\"\n      ]\n    }\n  ]\n";
                var head = json.Substring(0, end).TrimEnd();
                return head + "," + body + "}\n";
            }
            var urlAt = json.IndexOf("\"" + url, reg, StringComparison.Ordinal);
            if (urlAt < 0)
            {
                var bracket = json.IndexOf('[', reg);
                var entry = "\n    {\n      \"name\": \"" + name + "\",\n      \"url\": \"" + url + "\",\n      \"scopes\": [\n        \"" +
                            string.Join("\",\n        \"", scopes) + "\"\n      ]\n    }";
                var rest = json.Substring(bracket + 1).TrimStart();
                return json.Insert(bracket + 1, entry + (rest.StartsWith("]") ? "\n  " : ","));
            }
            // the registry is there: add any scope it lacks
            var scopesAt = json.IndexOf("\"scopes\"", urlAt, StringComparison.Ordinal);
            var open = json.IndexOf('[', scopesAt);
            var shut = json.IndexOf(']', open);
            var list = json.Substring(open, shut - open);
            foreach (var scope in scopes)
            {
                if (list.Contains("\"" + scope + "\"")) continue;
                var emptyList = list.Trim('[', ' ', '\n', '\r', '\t').Length == 0;
                json = json.Insert(open + 1, "\n        \"" + scope + "\"" + (emptyList ? "\n      " : ","));
                shut = json.IndexOf(']', open);
                list = json.Substring(open, shut - open);
            }
            return json;
        }

        // ---------- AdMob app id ----------

        /// <summary>
        /// Copies the app ids into Google's GoogleMobileAdsSettings asset (its Android build refuses to run
        /// without one). An id typed there by hand is kept, unless it is Google's test id.
        /// </summary>
        public static void SyncAppIds(AdsSettings settings)
        {
            // Google's settings class is internal: reach it by name
            var type = Type.GetType("GoogleMobileAds.Editor.GoogleMobileAdsSettings, GoogleMobileAds.Editor");
            var load = type?.GetMethod("LoadInstance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (load == null) return; // AdMob not installed (yet)
            var google = (ScriptableObject)load.Invoke(null, null);
            if (google == null) return;
            var so = new SerializedObject(google);
            var changed = Set(so, "adMobAndroidAppId", settings.AndroidAppIdToUse) | Set(so, "adMobIOSAppId", settings.IosAppIdToUse);
            if (!changed) return;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("HyperSpace Ads: AdMob app ids set (Android " + settings.AndroidAppIdToUse + ", iOS " + settings.IosAppIdToUse + ")");
        }

        static bool Set(SerializedObject so, string field, string value)
        {
            var p = so.FindProperty(field);
            if (p == null || p.stringValue == value) return false;
            var isTestId = p.stringValue.StartsWith("ca-app-pub-3940256099942544", StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(p.stringValue) && !isTestId && value.StartsWith("ca-app-pub-3940256099942544", StringComparison.Ordinal))
                return false; // keep a live id typed by hand rather than overwrite it with a test id
            p.stringValue = value;
            return true;
        }

        class BeforeBuild : IPreprocessBuildWithReport
        {
            public int callbackOrder => -100; // before Google's own checks

            public void OnPreprocessBuild(BuildReport report)
            {
                var settings = EnsureSettings();
                SyncAppIds(settings);
                var target = report.summary.platform;
                if ((target == BuildTarget.Android || target == BuildTarget.iOS) && settings.useTestAds)
                    Debug.LogWarning("HyperSpace Ads: this build shows Google TEST ads. Untick 'Use Test Ads' in " + SettingsPath + " for the store build.");
            }
        }
    }
}
