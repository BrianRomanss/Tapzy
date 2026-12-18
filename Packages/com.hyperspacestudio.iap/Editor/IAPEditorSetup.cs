using UnityEditor;
using UnityEngine;

namespace HyperSpace.IAP.Editor
{
    /// <summary>Makes Assets/Resources/HyperSpaceIAPSettings.asset the first time the editor loads the package.</summary>
    [InitializeOnLoad]
    public static class IAPEditorSetup
    {
        public const string SettingsPath = "Assets/Resources/" + IAPSettings.ResourceName + ".asset";

        static IAPEditorSetup()
        {
            EditorApplication.delayCall += Setup;
        }

        /// <summary>Runs on editor load; call it from CI with -executeMethod HyperSpace.IAP.Editor.IAPEditorSetup.Setup.</summary>
        public static void Setup() => EnsureSettings();

        [MenuItem("HyperSpace Studio/IAP/Settings")]
        static void SelectSettings()
        {
            Selection.activeObject = EnsureSettings();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        public static IAPSettings EnsureSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<IAPSettings>(SettingsPath);
            if (settings != null) return settings;
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            settings = ScriptableObject.CreateInstance<IAPSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            AssetDatabase.SaveAssets();
            Debug.Log("HyperSpace IAP: made " + SettingsPath + ": list your products there (or pass them to Store.Initialize)");
            return settings;
        }
    }
}
