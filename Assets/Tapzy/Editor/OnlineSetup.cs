using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Tapzy.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Tapzy.Editor
{
    /// <summary>
    /// Tapzy > Online: switches the app between the offline LocalBackend and the Firebase server
    /// (the TAPZY_FIREBASE define compiles Assets/Tapzy/Online), and keeps the server's copy of
    /// the game catalogue in step with the Unity one.
    /// </summary>
    public static class OnlineSetup
    {
        const string Define = "TAPZY_FIREBASE";
        static readonly NamedBuildTarget[] Targets = { NamedBuildTarget.Android, NamedBuildTarget.Standalone };

        [MenuItem("Tapzy/Online/Use Firebase Server")]
        static void Enable()
        {
            if (!FirebaseInstalled())
            {
                EditorUtility.DisplayDialog("Firebase SDK missing",
                    "Install the Firebase Unity SDK first (Firebase App and Firebase Auth), then add google-services.json to Assets. " +
                    "See FIREBASE_SETUP.md in the project folder.", "OK");
                return;
            }
            if (!File.Exists(Path.Combine(Application.dataPath, "google-services.json")) &&
                !EditorUtility.DisplayDialog("google-services.json missing",
                    "Assets/google-services.json was not found. Sign-in will not work without it. Turn the server on anyway?", "Turn on", "Cancel"))
                return;
            SetDefine(true);
            Debug.Log("Tapzy: Firebase server on. The app now uses Assets/Tapzy/Online/FirebaseBackend.cs.");
        }

        [MenuItem("Tapzy/Online/Use Firebase Server", true)]
        static bool EnableValid() => !HasDefine();

        [MenuItem("Tapzy/Online/Use Offline Backend")]
        static void Disable()
        {
            SetDefine(false);
            Debug.Log("Tapzy: offline backend on (LocalBackend).");
        }

        [MenuItem("Tapzy/Online/Use Offline Backend", true)]
        static bool DisableValid() => HasDefine();

        /// <summary>Writes functions/src/catalogue.json, which the server uses to check scores and make missions.</summary>
        [MenuItem("Tapzy/Online/Export Catalogue For Server")]
        public static void ExportCatalogue()
        {
            var catalogue = Resources.Load<GameCatalogue>(GameCatalogue.ResourcePath);
            if (catalogue == null)
            {
                Debug.LogError("Tapzy: catalogue not found. Run Tapzy > Setup Project first.");
                return;
            }
            string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            string S(string v) => "\"" + (v ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            var games = catalogue.games.Where(g => g != null).OrderBy(g => g.order).ToList();
            var sb = new StringBuilder("[\n");
            for (var i = 0; i < games.Count; i++)
            {
                var g = games[i];
                sb.Append("  {\"id\": ").Append(S(g.id))
                    .Append(", \"title\": ").Append(S(g.title))
                    .Append(", \"kind\": ").Append(S(g.kind))
                    .Append(", \"order\": ").Append(g.order)
                    .Append(", \"diamondLimit\": ").Append(g.diamondLimit)
                    .Append(", \"target1\": ").Append(g.target1)
                    .Append(", \"target2\": ").Append(g.target2)
                    .Append(", \"maxScorePerSecond\": ").Append(F(g.maxScorePerSecond))
                    .Append(", \"scoreBase\": ").Append(F(g.scoreBase))
                    .Append(", \"minDuration\": ").Append(F(g.minDuration))
                    .Append(", \"missionScore\": ").Append(g.missionScore)
                    .Append(", \"winMedium\": ").Append(g.winMedium)
                    .Append(", \"winHard\": ").Append(g.winHard)
                    .Append(", \"winOnline\": ").Append(g.winOnline)
                    .Append(", \"botLevels\": ").Append(g.botLevels ? "true" : "false")
                    .Append(", \"passAndPlay\": ").Append(g.passAndPlay ? "true" : "false")
                    .Append(i < games.Count - 1 ? "},\n" : "}\n");
            }
            sb.Append("]\n");
            var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "functions", "src"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "catalogue.json"), sb.ToString());

            // the skins and their prices, so the server sells exactly what the shop shows
            var skins = new StringBuilder("[\n");
            for (var i = 0; i < Skins.All.Count; i++)
            {
                var k = Skins.All[i];
                skins.Append("  {\"id\": ").Append(S(k.id))
                    .Append(", \"gameId\": ").Append(S(k.gameId))
                    .Append(", \"slot\": ").Append(S(k.slot))
                    .Append(", \"name\": ").Append(S(k.name))
                    .Append(", \"tier\": ").Append(S(k.tier.ToString()))
                    .Append(", \"forSale\": ").Append(k.ForSale ? "true" : "false")
                    .Append(", \"coinPrice\": ").Append(k.CoinPrice)
                    .Append(", \"diamondPrice\": ").Append(k.DiamondPrice)
                    .Append(i < Skins.All.Count - 1 ? "},\n" : "}\n");
            }
            skins.Append("]\n");
            File.WriteAllText(Path.Combine(dir, "skins.json"), skins.ToString());
            Debug.Log("Tapzy: wrote " + games.Count + " games and " + Skins.All.Count + " skins to " + dir + ". Deploy the functions to update the server.");
        }

        static bool FirebaseInstalled() =>
            AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetType("Firebase.Auth.FirebaseAuth", false) != null);

        static bool HasDefine() => PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Split(';').Contains(Define);

        static void SetDefine(bool on)
        {
            foreach (var target in Targets)
            {
                var defines = PlayerSettings.GetScriptingDefineSymbols(target).Split(';').Where(d => d.Length > 0 && d != Define).ToList();
                if (on) defines.Add(Define);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
            }
        }
    }
}
