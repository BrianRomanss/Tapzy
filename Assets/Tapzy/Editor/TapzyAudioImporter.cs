using UnityEditor;
using UnityEngine;

namespace Tapzy.Editor
{
    /// <summary>
    /// Import settings for Tapzy's audio, applied automatically to anything under Resources/Audio:
    /// music streams from storage as compressed Vorbis (a couple of minutes of music would otherwise
    /// sit in memory as raw samples); short effects decompress on load so they play instantly.
    /// </summary>
    public class TapzyAudioImporter : AssetPostprocessor
    {
        const string Root = "Assets/Tapzy/Resources/Audio/";

        /// <summary>Re-imports every Tapzy sound with these settings (after changing them, or for files imported before).</summary>
        [MenuItem("Tapzy/Reimport Audio")]
        public static void ReimportAll()
        {
            AssetDatabase.ImportAsset(Root.TrimEnd('/'), ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            Debug.Log("Tapzy: audio re-imported");
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (AudioImporter)assetImporter;
            var settings = importer.defaultSampleSettings;
            if (assetPath.StartsWith(Root + "Music/"))
            {
                settings.loadType = AudioClipLoadType.Streaming;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.45f; // background music, played quietly: smaller beats pristine
                importer.loadInBackground = true;
            }
            else
            {
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.6f;
                importer.forceToMono = true; // effects are centred anyway; half the memory
            }
            importer.defaultSampleSettings = settings;
        }
    }
}
