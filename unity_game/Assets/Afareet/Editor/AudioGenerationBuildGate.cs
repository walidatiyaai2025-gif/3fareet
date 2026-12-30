using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Afareet.Editor
{
    /// <summary>
    /// Pre-build gate for the deterministic 67-sound library.
    ///
    /// The WAVs are generated, never hand-edited:
    ///   python3 tools/release/ensure_audio.py --write
    /// (wraps tools/audio/generate_sounds.py; byte-identical on re-run).
    /// CI runs the same script with --check before the Unity build, so a
    /// missing/drifted sound fails there first. This gate is the local
    /// backstop: a player build with an incomplete Audio folder fails
    /// loudly here instead of shipping a silent game. It deliberately
    /// does not shell out to Python from inside Unity (interpreter paths
    /// differ per machine); generation stays a script/CI step.
    /// </summary>
    public sealed class AudioGenerationBuildGate : IPreprocessBuildWithReport
    {
        public const int ExpectedSoundCount = 67;
        public const string AudioFolder =
            "Assets/Afareet/Resources/Audio";

        // Run before the production-art gates so the cheapest, most
        // actionable failure surfaces first.
        public int callbackOrder => -2000;

        public void OnPreprocessBuild(BuildReport report)
        {
            var folder = Path.Combine(Application.dataPath,
                "Afareet/Resources/Audio");
            var wavs = Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*.wav",
                    SearchOption.AllDirectories)
                : new string[0];

            var missingMeta = 0;
            foreach (var wav in wavs)
            {
                if (!File.Exists(wav + ".meta"))
                    missingMeta++;
            }

            if (wavs.Length != ExpectedSoundCount || missingMeta > 0)
            {
                throw new BuildFailedException(
                    $"3Fareet audio gate: expected {ExpectedSoundCount} " +
                    $"generated WAVs with .meta files under {AudioFolder}, " +
                    $"found {wavs.Length} WAVs ({missingMeta} without " +
                    ".meta). Regenerate deterministically with: " +
                    "python3 tools/release/ensure_audio.py --write");
            }

            Debug.Log(
                $"AFAREET_AUDIO_GATE sounds={wavs.Length} " +
                $"expected={ExpectedSoundCount} verified=true");
        }
    }
}
