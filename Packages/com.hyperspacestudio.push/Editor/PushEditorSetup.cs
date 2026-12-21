using System;
using System.IO;
using System.Linq;
using System.Xml;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEngine;

namespace HyperSpace.Push.Editor
{
    /// <summary>
    /// Does the setup so you don't have to. When the editor loads it makes Assets/Resources/HyperSpacePushSettings.asset
    /// and switches the Firebase part on (scripting define HYPERSPACE_FIREBASE_MESSAGING for Android and iOS) when
    /// Firebase.Messaging.dll is in the project, or off when it is not. Android builds get the manifest entries for
    /// Installation IDs and the settings' default channel and icon.
    /// </summary>
    [InitializeOnLoad]
    public static class PushEditorSetup
    {
        public const string SettingsPath = "Assets/Resources/" + PushSettings.ResourceName + ".asset";
        public const string Define = "HYPERSPACE_FIREBASE_MESSAGING";
        static readonly string[] NeededDlls = { "Firebase.App.dll", "Firebase.Platform.dll", "Firebase.Messaging.dll" };

        static PushEditorSetup()
        {
            EditorApplication.delayCall += Setup;
        }

        /// <summary>Runs on editor load; call it from CI with -executeMethod HyperSpace.Push.Editor.PushEditorSetup.Setup.</summary>
        public static void Setup()
        {
            EnsureSettings();
            SyncDefine();
        }

        [MenuItem("HyperSpace Studio/Push/Settings")]
        static void SelectSettings()
        {
            Selection.activeObject = EnsureSettings();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        [MenuItem("HyperSpace Studio/Push/Simulate a Tapped Message")]
        static void SimulateMenu()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("HyperSpace Push: enter Play mode first.");
                return;
            }
            var m = new PushMessage { Title = "Test message", Body = "Sent from the editor menu", Opened = true };
            m.Data["open"] = "home";
            Push.Simulate(m);
        }

        public static PushSettings EnsureSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PushSettings>(SettingsPath);
            if (settings != null) return settings;
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            settings = ScriptableObject.CreateInstance<PushSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            AssetDatabase.SaveAssets();
            Debug.Log("HyperSpace Push: made " + SettingsPath);
            return settings;
        }

        /// <summary>True when the Firebase Messaging SDK (and the Firebase App it needs) is in the project.</summary>
        public static bool FirebasePresent()
        {
            var names = CompilationPipeline.GetPrecompiledAssemblyNames();
            return NeededDlls.All(n => names.Contains(n, StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>Adds or removes the define so the Firebase part compiles exactly when the SDK is there.</summary>
        public static void SyncDefine()
        {
            var want = FirebasePresent();
            foreach (var target in new[] { NamedBuildTarget.Android, NamedBuildTarget.iOS })
            {
                var defines = PlayerSettings.GetScriptingDefineSymbols(target).Split(';').Where(d => d.Length > 0).ToList();
                if (defines.Contains(Define) == want) continue;
                if (want) defines.Add(Define);
                else defines.Remove(Define);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
                Debug.Log("HyperSpace Push: Firebase Messaging " + (want ? "found, push is on" : "not found, using the stand-in") + " (" + target.TargetName + ")");
            }
        }

        class BeforeBuild : IPreprocessBuildWithReport
        {
            public int callbackOrder => -100;

            public void OnPreprocessBuild(BuildReport report) => SyncDefine();
        }

        /// <summary>Adds Firebase's manifest entries to the generated Android project.</summary>
        class AndroidManifestEntries : IPostGenerateGradleAndroidProject
        {
            public int callbackOrder => 10;

            public void OnPostGenerateGradleAndroidProject(string path)
            {
                if (!FirebasePresent()) return;
                var file = Path.Combine(path, "src", "main", "AndroidManifest.xml");
                if (!File.Exists(file)) return;
                var s = PushSettings.Load();
                var xml = new XmlDocument();
                xml.Load(file);
                const string android = "http://schemas.android.com/apk/res/android";
                var app = xml.SelectSingleNode("/manifest/application") as XmlElement;
                if (app == null) return;
                void Meta(string name, string attr, string value)
                {
                    if (string.IsNullOrEmpty(value)) return;
                    foreach (var e in app.GetElementsByTagName("meta-data").Cast<XmlElement>().ToList())
                        if (e.GetAttribute("name", android) == name) app.RemoveChild(e);
                    var m = xml.CreateElement("meta-data");
                    m.SetAttribute("name", android, name);
                    m.SetAttribute(attr, android, value);
                    app.AppendChild(m);
                }
                // FCM Installation IDs instead of the deprecated registration tokens
                Meta("firebase_messaging_installation_id_enabled", "value", "true");
                Meta("com.google.firebase.messaging.default_notification_channel_id", "value", s.androidDefaultChannel);
                if (!string.IsNullOrEmpty(s.androidDefaultIcon))
                    Meta("com.google.firebase.messaging.default_notification_icon", "resource", "@drawable/" + s.androidDefaultIcon);
                xml.Save(file);
            }
        }
    }
}
