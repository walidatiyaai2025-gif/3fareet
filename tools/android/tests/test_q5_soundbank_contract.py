"""Q5 SoundBank/synth contract (NFS instructions s11).

Static audit only: bank completeness vs Resources/Audio clips on
disk, no placeholder beeps in the synth fallback, pooled one-shots
with a voice budget, loop pause/intent semantics, and clamped
pitch/gain layering. Never proves audibility or passes Gate Q5;
that needs owner-judged real-device video.
"""

import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
VEHICLE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle"
AUDIO = REPO_ROOT / "unity_game/Assets/Afareet/Resources/Audio"
BANK = VEHICLE / "SoundBank.cs"
SYNTH = VEHICLE / "ProceduralAudioSynth.cs"
EDITMODE = (
    REPO_ROOT
    / "unity_game/Assets/Afareet/Tests/EditMode/Q5SoundBankContractTests.cs"
)


def read(path):
    if not path.is_file():
        raise AssertionError(f"Q5 audit: expected file missing: {path}")
    return path.read_text(encoding="utf-8")


class Q5SoundBankContractTests(unittest.TestCase):
    def test_bank_all_matches_clips_on_disk_exactly(self):
        bank = read(BANK)
        block = re.search(
            r"public static readonly string\[\] All =\s*\{(.*?)\};",
            bank, re.S).group(1)
        ids = re.findall(r'"([^"]+)"', block)
        clips = sorted(
            str(p.relative_to(AUDIO))[:-len(".wav")]
            for p in AUDIO.rglob("*.wav"))
        self.assertEqual(len(ids), 67)
        self.assertEqual(sorted(ids), clips)

    def test_every_clip_has_a_named_id_constant(self):
        bank = read(BANK)
        consts = [c for c in re.findall(
            r'public const string \w+ = "([^"]+)"', bank)
            if c != "Audio/"]  # ResourceRoot, not a clip id
        clips = sorted(
            str(p.relative_to(AUDIO))[:-len(".wav")]
            for p in AUDIO.rglob("*.wav"))
        self.assertEqual(sorted(consts), clips)

    def test_no_unlicensed_or_external_audio(self):
        for path in (BANK, SYNTH):
            src = read(path)
            for banned in ("http://", "https://", ".mp3", ".ogg",
                           "UnityWebRequest", "WWW("):
                self.assertNotIn(banned, src, f"{banned} in {path.name}")

    def test_synth_fallback_is_layered_not_placeholder_beeps(self):
        synth = read(SYNTH)
        # Countdown/GO/UI fallbacks layer partials + sub + noise tick.
        for marker in ("3Fareet Countdown Cue", "Tone(660f",
                       "Exp(-t * 90f)", "Exp(-t * 7f)",
                       "Exp(-t * 160f)"):
            self.assertIn(marker, synth)
        # Deterministic seeded synthesis, cached clips, seamless loops.
        for marker in ("NextWhite(ref", "CrossfadeLoop", "SoftClip",
                       "engineIdle ??=", "MusicLayers[index]"):
            self.assertIn(marker, synth)

    def test_pooling_voice_budget_and_rebuild(self):
        bank = read(BANK)
        self.assertIn("new AudioSource[12]", bank)
        self.assertIn("steal.Stop()", bank)  # voice budget / no retune
        self.assertIn("pool[slot] = NewSource()", bank)  # rebuild dead slots
        # Cache misses too: no repeated Resources scans in hot paths.
        self.assertIn("Cache[id] = clip", bank)

    def test_loop_pause_intent_semantics(self):
        bank = read(BANK)
        self.assertIn("LoopIntent.Add(id)", bank)
        self.assertIn("LoopIntent.Remove(id)", bank)
        self.assertIn("LoopIntent.Clear()", bank)
        self.assertIn("LoopIntent.Contains(pair.Key)", bank)
        # PlayLoop must not sound behind an asserted pause.
        self.assertIn("if (!loopsPaused && !src.isPlaying) src.Play();", bank)

    def test_pitch_gain_layering_clamped_and_nan_safe(self):
        bank = read(BANK)
        for marker in ("ClampPitch", "ClampGain", "float.IsNaN",
                       "StringComparison.Ordinal"):
            self.assertIn(marker, bank)
        # No raw unclamped pitch assignment remains.
        self.assertNotIn("src.pitch = Mathf.Clamp(pitch", bank)

    def test_synth_indices_clamped(self):
        synth = read(SYNTH)
        self.assertIn("Mathf.Clamp((int)kind, 0, AmbienceBeds.Length - 1)",
                      synth)
        self.assertIn("Mathf.Clamp(layer, 0, 2)", synth)
        self.assertIn("if (fade <= 0) return data;", synth)

    def test_editmode_contract_tests_present(self):
        tests = read(EDITMODE)
        for marker in ("EveryBankIdLoadsARealClip",
                       "PitchAndGainLayeringIsClampedAndNanSafe",
                       "SynthFallbackClipsAreCachedAndNonEmpty",
                       "SynthLayerIndicesAreClamped"):
            self.assertIn(marker, tests)
        self.assertTrue(Path(str(EDITMODE) + ".meta").is_file())


if __name__ == "__main__":
    unittest.main()
