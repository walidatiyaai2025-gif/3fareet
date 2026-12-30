using System;

namespace Afareet.Rendering.GradePerf
{
    /// <summary>Why the auto tier landed where it did; logged so a device
    /// report ("Auto Low" in the 2026-12-30 video) is diagnosable from
    /// one log line instead of guesswork.</summary>
    public enum AutoTierReason
    {
        GpuKnown,
        GpuKnownRamCapped,
        UnknownGpuScored,
        UnknownGpuMidFloor,
        WeakDeviceLow,
        ShaderTooOldLow,
    }

    public readonly struct AutoTierSuggestion
    {
        public AutoTierSuggestion(MobileRenderTier tier, AutoTierReason reason,
            int ramClassMb, MobileRenderTier? gpuTier)
        {
            Tier = tier; Reason = reason;
            RamClassMb = ramClassMb; GpuTier = gpuTier;
        }

        public MobileRenderTier Tier { get; }
        public AutoTierReason Reason { get; }
        /// <summary>Marketing RAM class inferred from reported usable RAM.</summary>
        public int RamClassMb { get; }
        public MobileRenderTier? GpuTier { get; }

        public string ToLogLine(string gpuName, int systemMemoryMb, int shaderLevel) =>
            "AFAREET_AUTO_TIER tier=" + Tier + " reason=" + Reason +
            " gpu=\"" + (gpuName ?? "?") + "\" gpuTier=" +
            (GpuTier.HasValue ? GpuTier.Value.ToString() : "unknown") +
            " sysMemMb=" + systemMemoryMb + " ramClassMb=" + RamClassMb +
            " shaderLevel=" + shaderLevel;
    }

    /// <summary>
    /// Auto-tier suggestion that does not default capable devices to Low.
    /// The base path (DeviceTierPolicy + MobileRenderQualityPolicy.Select
    /// + runtime_builtin_quality_tiers.json) has three Low traps:
    ///  1. Hard floor lowBelowSystemMemoryMb=4096 compares against
    ///     SystemInfo.systemMemorySize, which reports USABLE RAM: a 4 GB
    ///     phone reports ~3.4-3.8 GB and a 6 GB phone ~5.6-5.9 GB, so
    ///     4 GB devices hard-floor to Low and 6 GB devices can never
    ///     reach High through the fallback.
    ///  2. Any Mali model not in the short list (e.g. Mali-G620/G625,
    ///     newer G7xx) returns Low outright, no fallback.
    ///  3. Apple GPUs are unknown -> fallback requires shaderLevel &gt;= 45
    ///     and graphicsMemory &gt;= 2048 for High; unified-memory devices
    ///     report small/odd graphics memory, so they land Mid at best.
    /// This policy fixes all three: RAM is classified into marketing
    /// classes first, GPU families are parsed by model range (unknown
    /// model in a known family = Mid floor, never Low), Apple A/M chips
    /// are scored, and Low requires genuinely weak evidence (3 GB-class
    /// RAM, pre-GLES3 shader level, or a known-weak GPU). The FPS
    /// guardrail (DynamicResolutionPolicy + FpsGuardrailPolicy) still
    /// steps down at runtime if the suggestion was optimistic, and the
    /// manual override always wins — this only replaces the Auto guess.
    /// Pure: feed SystemInfo values in, EditMode tests feed literals.
    /// </summary>
    public static class AutoTierSuggestionPolicy
    {
        /// <summary>
        /// Reported usable RAM -> marketing class. Thresholds sit below
        /// each class's typical reported value (4 GB -> ~3500,
        /// 6 GB -> ~5700, 8 GB -> ~7600, 12 GB -> ~11500).
        /// </summary>
        public static int RamClassMb(int systemMemoryMb)
        {
            if (systemMemoryMb <= 0) return 0; // unknown
            if (systemMemoryMb >= 10500) return 12288;
            if (systemMemoryMb >= 7000) return 8192;
            if (systemMemoryMb >= 5200) return 6144;
            if (systemMemoryMb >= 4300) return 5120;
            if (systemMemoryMb >= 3200) return 4096;
            if (systemMemoryMb >= 2400) return 3072;
            return 2048;
        }

        public static AutoTierSuggestion Suggest(
            string graphicsDeviceName,
            int systemMemoryMb,
            int graphicsMemoryMb,
            int shaderLevel,
            int processorCount)
        {
            var ramClass = RamClassMb(systemMemoryMb);

            // Pre-GLES3 / SM3-only hardware cannot run the night stack.
            if (shaderLevel > 0 && shaderLevel < 35)
                return new AutoTierSuggestion(
                    MobileRenderTier.Low, AutoTierReason.ShaderTooOldLow,
                    ramClass, null);

            var gpuTier = ClassifyGpu(graphicsDeviceName);
            if (gpuTier.HasValue)
            {
                var tier = gpuTier.Value;
                var capped = false;
                // RAM caps (marketing class, not raw reported MB):
                // Ultra needs 8 GB class, High needs 6 GB class. Unknown
                // RAM (0) never caps — absence of evidence is not weakness.
                if (tier == MobileRenderTier.Ultra && ramClass > 0 && ramClass < 8192)
                { tier = MobileRenderTier.High; capped = true; }
                if (tier >= MobileRenderTier.High && ramClass > 0 && ramClass < 6144)
                { tier = MobileRenderTier.Mid; capped = true; }
                if (tier >= MobileRenderTier.Mid && ramClass > 0 && ramClass <= 3072)
                { tier = MobileRenderTier.Low; capped = true; }
                return new AutoTierSuggestion(tier,
                    capped ? AutoTierReason.GpuKnownRamCapped
                           : AutoTierReason.GpuKnown,
                    ramClass, gpuTier);
            }

            // Unknown GPU: score the evidence. Low only on genuinely
            // weak evidence; a GLES3-capable 4 GB-class device floors
            // at Mid and lets the FPS guardrail prove otherwise.
            if (ramClass > 0 && ramClass <= 3072)
                return new AutoTierSuggestion(
                    MobileRenderTier.Low, AutoTierReason.WeakDeviceLow,
                    ramClass, null);

            var score = 0;
            if (ramClass >= 8192) score += 2;
            else if (ramClass >= 6144) score += 1;
            if (shaderLevel >= 45) score += 1;
            if (graphicsMemoryMb >= 2048) score += 1;
            if (processorCount >= 8) score += 1;

            if (score >= 4 && ramClass >= 6144)
                return new AutoTierSuggestion(
                    MobileRenderTier.High, AutoTierReason.UnknownGpuScored,
                    ramClass, null);
            if (score >= 2)
                return new AutoTierSuggestion(
                    MobileRenderTier.Mid, AutoTierReason.UnknownGpuScored,
                    ramClass, null);
            return new AutoTierSuggestion(
                MobileRenderTier.Mid, AutoTierReason.UnknownGpuMidFloor,
                ramClass, null);
        }

        /// <summary>Null only when the GPU string is not a family we score
        /// at all. A known family with an unlisted model returns a floor
        /// tier, never Low-by-omission.</summary>
        public static MobileRenderTier? ClassifyGpu(string graphicsDeviceName)
        {
            if (string.IsNullOrWhiteSpace(graphicsDeviceName)) return null;
            var name = graphicsDeviceName.ToLowerInvariant();

            if (name.Contains("adreno"))
            {
                var model = FirstNumberAfter(name, "adreno");
                if (model == null) return MobileRenderTier.Mid;
                if (model >= 735) return MobileRenderTier.Ultra; // 740/750/8xx flagships
                if (model >= 650) return MobileRenderTier.High;  // 650/660/680/710/720/725/730
                if (model >= 610) return MobileRenderTier.Mid;   // 610/612/616/618/619/640
                if (model >= 600) return MobileRenderTier.Low;   // 605/608 weak
                return MobileRenderTier.Low;                     // 5xx and older
            }

            if (name.Contains("immortalis")) return MobileRenderTier.Ultra;
            if (name.Contains("mali"))
            {
                var model = FirstNumberAfter(name, "mali-g") ??
                            FirstNumberAfter(name, "mali");
                if (model == null) return MobileRenderTier.Mid;
                if (model >= 700) return MobileRenderTier.Ultra; // G710/G715/G720/G925 class
                if (model >= 600) return MobileRenderTier.High;  // G610/G615/G620/G625
                if (model >= 77) return MobileRenderTier.High;   // G77/G78
                if (model >= 50) return MobileRenderTier.Mid;    // G52/G57/G68/G71/G72/G76
                return MobileRenderTier.Low;                     // G31/G51 and older
            }

            if (name.Contains("xclipse"))
            {
                var model = FirstNumberAfter(name, "xclipse");
                if (model != null && model >= 930) return MobileRenderTier.Ultra;
                return MobileRenderTier.High;
            }

            if (name.Contains("apple"))
            {
                // "Apple A17 Pro GPU", "Apple M2", "Apple GPU" (older).
                var a = FirstNumberAfter(name, "apple a");
                if (a != null)
                {
                    if (a >= 17) return MobileRenderTier.Ultra;
                    if (a >= 14) return MobileRenderTier.High;
                    if (a >= 12) return MobileRenderTier.Mid;
                    return MobileRenderTier.Low;
                }
                if (FirstNumberAfter(name, "apple m") != null)
                    return MobileRenderTier.Ultra;
                return MobileRenderTier.Mid; // unversioned Apple GPU string
            }

            if (name.Contains("powervr") || name.Contains("img"))
                return MobileRenderTier.Mid; // modern IMG parts are capable;
                                              // RAM cap/guardrail decide
            if (name.Contains("geforce") || name.Contains("radeon") ||
                name.Contains("intel"))
                return MobileRenderTier.High; // desktop/editor sanity

            return null;
        }

        /// <summary>Default FPS target for a suggested tier. High-refresh
        /// panels still cap at 60: the night stack is fill-bound and
        /// 90/120 would force the guardrail to shed the grade's bloom.</summary>
        public static int SuggestFpsTarget(MobileRenderTier tier) =>
            PerfBudgetPolicy.ForTier(tier).DefaultTargetFps;

        private static int? FirstNumberAfter(string name, string marker)
        {
            var start = name.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0) return null;
            var i = start + marker.Length;
            while (i < name.Length && !char.IsDigit(name[i])) i++;
            if (i >= name.Length) return null;
            var value = 0;
            while (i < name.Length && char.IsDigit(name[i]))
            {
                value = value * 10 + (name[i] - '0');
                i++;
            }
            return value;
        }
    }
}
