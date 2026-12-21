using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
#if HYPERSPACE_MOBILE_NOTIFICATIONS
using Unity.Notifications;
#endif

namespace HyperSpace.Notifications.Editor
{
    /// <summary>
    /// Does the setup so you don't have to. When the editor loads it makes
    /// Assets/Resources/HyperSpaceNotificationsSettings.asset if there is none. Before each Android/iOS build it
    /// hands the settings' icons to Unity Mobile Notifications and turns off its iOS ask-on-launch, so the game
    /// chooses when to ask. Unity Mobile Notifications itself comes in as this package's dependency.
    /// </summary>
    [InitializeOnLoad]
    public static class NotificationsEditorSetup
    {
        public const string SettingsPath = "Assets/Resources/" + NotificationsSettings.ResourceName + ".asset";
        const string SmallIconId = "hs_notify_small", LargeIconId = "hs_notify_large";
        const string MobileSettingsFile = "ProjectSettings/NotificationsSettings.asset";

        static NotificationsEditorSetup()
        {
            EditorApplication.delayCall += Setup;
        }

        /// <summary>Runs on editor load; call it from CI with -executeMethod HyperSpace.Notifications.Editor.NotificationsEditorSetup.Setup.</summary>
        public static void Setup() => EnsureSettings();

        [MenuItem("HyperSpace Studio/Notifications/Settings")]
        static void SelectSettings()
        {
            Selection.activeObject = EnsureSettings();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        [MenuItem("HyperSpace Studio/Notifications/Plan Now (log)")]
        static void PlanNowMenu()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("HyperSpace Notifications: enter Play mode first, so the game's Planning handlers are attached.");
                return;
            }
            var items = Notifications.PlanNow();
            Debug.Log("HyperSpace Notifications: " + items.Count + " planned on " + Notifications.BackendName);
        }

        /// <summary>Loads the settings asset, making it first if needed.</summary>
        public static NotificationsSettings EnsureSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<NotificationsSettings>(SettingsPath);
            if (settings != null) return settings;
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            settings = ScriptableObject.CreateInstance<NotificationsSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            AssetDatabase.SaveAssets();
            Debug.Log("HyperSpace Notifications: made " + SettingsPath);
            return settings;
        }

        /// <summary>Copies the icons into Unity Mobile Notifications' project settings (only when they changed).</summary>
        public static void SyncMobileSettings(NotificationsSettings settings)
        {
#if HYPERSPACE_MOBILE_NOTIFICATIONS
            var text = File.Exists(MobileSettingsFile) ? File.ReadAllText(MobileSettingsFile) : "";
            SyncIcon(text, SmallIconId, settings.androidSmallIcon, NotificationIconType.Small);
            SyncIcon(text, LargeIconId, settings.androidLargeIcon, NotificationIconType.Large);
            if (NotificationSettings.iOSSettings.RequestAuthorizationOnAppLaunch)
                NotificationSettings.iOSSettings.RequestAuthorizationOnAppLaunch = settings.askPermissionOnStart;
#endif
        }

#if HYPERSPACE_MOBILE_NOTIFICATIONS
        static void SyncIcon(string fileText, string id, Texture2D texture, NotificationIconType type)
        {
            var present = fileText.Contains("\"" + id + "\"");
            var guid = texture != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(texture)) : null;
            if (present && guid != null && fileText.Contains(guid)) return; // already this texture
            if (present) NotificationSettings.AndroidSettings.RemoveDrawableResource(id);
            if (texture != null) NotificationSettings.AndroidSettings.AddDrawableResource(id, texture, type);
        }
#endif

        class BeforeBuild : IPreprocessBuildWithReport
        {
            public int callbackOrder => -100; // before Mobile Notifications' own build step

            public void OnPreprocessBuild(BuildReport report)
            {
                var target = report.summary.platform;
                if (target != BuildTarget.Android && target != BuildTarget.iOS) return;
                var settings = EnsureSettings();
                SyncMobileSettings(settings);
                if (target == BuildTarget.Android && settings.androidSmallIcon == null)
                    Debug.LogWarning("HyperSpace Notifications: no Android small icon set in " + SettingsPath +
                                     ". Android will draw the app icon as a white shape, often a plain square.");
            }
        }
    }
}
