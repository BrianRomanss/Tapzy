using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Tapzy.Editor
{
    /// <summary>One-click builds. Also callable from the command line with -executeMethod.</summary>
    public static class TapzyBuild
    {
        const string WindowsPath = "Builds/Windows/Tapzy.exe";
        const string AndroidPath = "Builds/Android/Tapzy.apk";
        const string AndroidId = "com.hyperspacestudio.tapzy";

        /// <summary>
        /// The setup every build starts with. It loads all the models, so they are let go again before the build needs the memory.
        /// On a PC short of memory, run TapzySetup.Run from the command line first and then the build with -tapzySkipSetup, so
        /// the build starts in a fresh, small editor.
        /// </summary>
        static void Prepare()
        {
            if (Environment.GetCommandLineArgs().Contains("-tapzySkipSetup")) return;
            TapzySetup.Run();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            EditorUtility.UnloadUnusedAssetsImmediate(true);
            GC.Collect();
        }

        /// <summary>
        /// An APK to sideload on a phone for testing. Signed with Unity's debug key (no keystore
        /// needed), so it is not for the Play Store: store builds need a real keystore and an AAB.
        /// </summary>
        [MenuItem("Tapzy/Build Android APK (test)")]
        public static void BuildAndroid()
        {
            Prepare();

            if (PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android).StartsWith("com.UnityTechnologies"))
                PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, AndroidId);
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24; // play-services-ads 25.x needs Android 7.0+
            PlayerSettings.Android.useCustomKeystore = false;
            EditorUserBuildSettings.buildAppBundle = false;

            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = AndroidPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            var summary = BuildPipeline.BuildPlayer(options).summary;
            if (summary.result == BuildResult.Succeeded)
                Debug.Log("Tapzy: Android build ready at " + summary.outputPath + " (" + summary.totalSize / (1024 * 1024) + " MB)");
            else
            {
                Debug.LogError("Tapzy: Android build failed with " + summary.totalErrors + " errors.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        const string AndroidArm64Path = "Builds/Android/Tapzy-il2cpp-arm64.apk";

        /// <summary>
        /// A release-like test APK: IL2CPP (as the store build), 64-bit ARM only, so it builds in about half the
        /// time and memory of the full ARM64 + ARMv7 build and runs on every modern phone. Debug-signed, for
        /// sideloading. The store build's architectures (ARM64 + ARMv7) are put back afterwards.
        /// </summary>
        [MenuItem("Tapzy/Build Android APK (IL2CPP ARM64 test)")]
        public static void BuildAndroidArm64()
        {
            Prepare();

            var android = UnityEditor.Build.NamedBuildTarget.Android;
            if (PlayerSettings.GetApplicationIdentifier(android).StartsWith("com.UnityTechnologies"))
                PlayerSettings.SetApplicationIdentifier(android, AndroidId);
            var architectures = PlayerSettings.Android.targetArchitectures;
            var succeeded = false;
            try
            {
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
                PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24; // play-services-ads 25.x needs Android 7.0+
                PlayerSettings.Android.useCustomKeystore = false;
                EditorUserBuildSettings.buildAppBundle = false;

                var summary = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(sc => sc.enabled).Select(sc => sc.path).ToArray(),
                    locationPathName = AndroidArm64Path,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                }).summary;
                succeeded = summary.result == BuildResult.Succeeded;
                if (succeeded)
                    Debug.Log("Tapzy: Android IL2CPP ARM64 build ready at " + summary.outputPath + " (" + summary.totalSize / (1024 * 1024) + " MB)");
                else
                    Debug.LogError("Tapzy: Android IL2CPP ARM64 build failed with " + summary.totalErrors + " errors.");
            }
            finally
            {
                PlayerSettings.Android.targetArchitectures = architectures;
                AssetDatabase.SaveAssets();
            }
            if (!succeeded && Application.isBatchMode) EditorApplication.Exit(1);
        }

        const string AndroidMonoPath = "Builds/Android/Tapzy-mono-test.apk";

        /// <summary>
        /// A quick test APK: Mono instead of IL2CPP, 32-bit ARM only, so it builds in minutes and needs far less
        /// memory. Good for checking ads, billing and online play on a phone; not for the store (Google Play
        /// wants 64-bit). The store build's settings (IL2CPP, ARM64 + ARMv7) are put back afterwards.
        /// </summary>
        [MenuItem("Tapzy/Build Android APK (quick Mono test)")]
        public static void BuildAndroidMonoTest()
        {
            Prepare();

            var android = UnityEditor.Build.NamedBuildTarget.Android;
            if (PlayerSettings.GetApplicationIdentifier(android).StartsWith("com.UnityTechnologies"))
                PlayerSettings.SetApplicationIdentifier(android, AndroidId);
            var backend = PlayerSettings.GetScriptingBackend(android);
            var architectures = PlayerSettings.Android.targetArchitectures;
            var succeeded = false;
            try
            {
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
                PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.Mono2x);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7; // the only one Mono builds
                PlayerSettings.Android.useCustomKeystore = false;
                EditorUserBuildSettings.buildAppBundle = false;

                var summary = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(sc => sc.enabled).Select(sc => sc.path).ToArray(),
                    locationPathName = AndroidMonoPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                }).summary;
                succeeded = summary.result == BuildResult.Succeeded;
                if (succeeded)
                    Debug.Log("Tapzy: Android Mono test build ready at " + summary.outputPath + " (" + summary.totalSize / (1024 * 1024) + " MB)");
                else
                    Debug.LogError("Tapzy: Android Mono test build failed with " + summary.totalErrors + " errors.");
            }
            finally
            {
                // the store build stays IL2CPP for 64-bit phones
                PlayerSettings.SetScriptingBackend(android, backend);
                PlayerSettings.Android.targetArchitectures = architectures;
                AssetDatabase.SaveAssets();
            }
            if (!succeeded && Application.isBatchMode) EditorApplication.Exit(1);
        }

        /// <summary>
        /// Compiles the Android player scripts only (no APK), in a minute or two: catches errors in code that
        /// only builds for phones, such as the notifications and AdMob parts of the HyperSpace packages.
        /// </summary>
        [MenuItem("Tapzy/Check Android Scripts Compile")]
        public static void CheckAndroidScripts()
        {
            var dir = "Temp/AndroidScriptCheck";
            var settings = new UnityEditor.Build.Player.ScriptCompilationSettings
            {
                target = BuildTarget.Android,
                group = BuildTargetGroup.Android,
            };
            var result = UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(settings, dir);
            var ok = result.assemblies != null && result.assemblies.Count > 0 &&
                     result.assemblies.Contains("HyperSpace.Notifications.Mobile.dll");
            if (ok) Debug.Log("Tapzy: Android scripts compile (" + result.assemblies.Count + " assemblies).");
            else Debug.LogError("Tapzy: Android script compile failed or skipped an assembly. Assemblies: " +
                                (result.assemblies == null ? "none" : string.Join(", ", result.assemblies)));
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("Tapzy/Build Windows (test)")]
        public static void BuildWindows()
        {
            Prepare();

            // a phone-shaped, resizable window so the portrait layout can be tested on a PC
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 540;
            PlayerSettings.defaultScreenHeight = 960;
            PlayerSettings.resizableWindow = true;

            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = WindowsPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var summary = BuildPipeline.BuildPlayer(options).summary;
            if (summary.result == BuildResult.Succeeded)
                Debug.Log("Tapzy: Windows build ready at " + summary.outputPath + " (" + summary.totalSize / (1024 * 1024) + " MB)");
            else
            {
                Debug.LogError("Tapzy: Windows build failed with " + summary.totalErrors + " errors.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }
    }
}
