using System;

namespace Afareet.Rendering
{
    /// <summary>
    /// Everything auto-detect is allowed to look at. The controller fills
    /// this from SystemInfo/Screen; EditMode tests feed literals. Zero /
    /// empty means "unknown" and must never, by itself, force Low.
    /// </summary>
    public readonly struct DeviceCapabilitySnapshot
    {
        public DeviceCapabilitySnapshot(
            string graphicsDeviceName, int systemMemoryMb,
            int graphicsMemoryMb, int shaderLevel,
            int screenWidthPixels, int screenHeightPixels,
            int refreshRateHz)
        {
            GraphicsDeviceName = graphicsDeviceName ?? string.Empty;
            SystemMemoryMb = systemMemoryMb;
            GraphicsMemoryMb = graphicsMemoryMb;
            ShaderLevel = shaderLevel;
            ScreenWidthPixels = screenWidthPixels;
            ScreenHeightPixels = screenHeightPixels;
            RefreshRateHz = refreshRateHz;
        }

        public string GraphicsDeviceName { get; }
        /// <summary>Usable RAM as reported by the OS, always below the
        /// marketed size (a "4 GB" phone reports roughly 3400-3900 MB,
        /// "6 GB" roughly 5300-5800, "8 GB" roughly 7300-7900). Config
        /// thresholds are written against reported values.</summary>
        public int SystemMemoryMb { get; }
        /// <summary>Shared-memory GPUs report this unreliably (often a
        /// small carve-out), so it is a supporting signal only.</summary>
        public int GraphicsMemoryMb { get; }
        public int ShaderLevel { get; }
        public int ScreenWidthPixels { get; }
        public int ScreenHeightPixels { get; }
        public int RefreshRateHz { get; }

        public long ScreenPixels =>
            ScreenWidthPixels > 0 && ScreenHeightPixels > 0
                ? (long)ScreenWidthPixels * ScreenHeightPixels
                : 0L;
    }

    /// <summary>Why auto-detect picked its tier, for settings/logs.</summary>
    public enum DeviceTierReason
    {
        GpuClass,
        GpuClassCappedByRam,
        UnknownGpuHeuristic,
        HardFloorRam,
        HardFloorShader,
        UnknownDeviceDefault
    }

    public readonly struct DeviceTierDecision
    {
        public DeviceTierDecision(
            MobileRenderTier tier, DeviceTierReason reason,
            MobileRenderTier? gpuTier)
        {
            Tier = tier;
            Reason = reason;
            GpuTier = gpuTier;
        }

        public MobileRenderTier Tier { get; }
        public DeviceTierReason Reason { get; }
        /// <summary>Tier the GPU name alone scored, when recognised.</summary>
        public MobileRenderTier? GpuTier { get; }
    }

    /// <summary>
    /// Pure device-capability -> quality-tier classification. No
    /// UnityEngine dependency: the controller feeds SystemInfo values
    /// in, EditMode tests feed literals.
    ///
    /// Playtest fix (Auto showed Low on a capable phone). The old
    /// policy had three cliffs that all landed on Low:
    ///  1. The RAM hard floor sat at 4096 MB, but a marketed-4 GB
    ///     phone reports less than that usable, so every 4 GB device
    ///     was Low whatever its GPU; the 6144/8192 caps likewise
    ///     meant 6 GB phones could never hold High and 8 GB phones
    ///     never Ultra. Config thresholds now use reported-RAM bands.
    ///  2. Any Mali model not on a short allowlist (G510/G520, the
    ///     most common mid-range Mali, G620, G71/G72, ...) classified
    ///     Low. Mali/Adreno/Xclipse/Apple models are now parsed
    ///     numerically into bands, and an unparseable name falls
    ///     through to the heuristic instead of Low.
    ///  3. Unknown GPUs fell back to a table where a small shared
    ///     graphics-memory report alone forced Low.
    /// The heuristic is conservative-but-not-Low: Medium is the
    /// default for anything plausible, High needs several agreeing
    /// signals, Low needs positive evidence of weakness (tiny
    /// reported RAM, old shader level, or a known-weak GPU). Dynamic
    /// resolution + the sustained-FPS guardrail are the safety net
    /// if Medium proves too much on a specific device.
    /// </summary>
    public static class DeviceTierPolicy
    {
        /// <summary>Legacy entry point (no screen signals).</summary>
        public static MobileRenderTier Classify(
            MobileRenderSelection selection,
            string graphicsDeviceName,
            int systemMemoryMb,
            int graphicsMemoryMb,
            int shaderLevel) =>
            Classify(selection, new DeviceCapabilitySnapshot(
                graphicsDeviceName, systemMemoryMb, graphicsMemoryMb,
                shaderLevel, 0, 0, 0)).Tier;

        public static DeviceTierDecision Classify(
            MobileRenderSelection selection, DeviceCapabilitySnapshot device)
        {
            if (selection == null) throw new ArgumentNullException(nameof(selection));

            // Hard floors: below these, no GPU name rescues the tier.
            // Config values are reported-RAM bands, so these only
            // catch genuinely small/old devices.
            if (device.SystemMemoryMb > 0 &&
                device.SystemMemoryMb < selection.lowBelowSystemMemoryMb)
                return new DeviceTierDecision(
                    MobileRenderTier.Low, DeviceTierReason.HardFloorRam, null);
            if (device.ShaderLevel > 0 &&
                device.ShaderLevel < selection.lowBelowShaderLevel)
                return new DeviceTierDecision(
                    MobileRenderTier.Low, DeviceTierReason.HardFloorShader, null);

            var byGpu = ClassifyGpu(device.GraphicsDeviceName);
            var tier = byGpu ?? ClassifyUnknownGpu(selection, device);
            var reason = byGpu.HasValue
                ? DeviceTierReason.GpuClass
                : device.SystemMemoryMb <= 0 && device.ShaderLevel <= 0
                    ? DeviceTierReason.UnknownDeviceDefault
                    : DeviceTierReason.UnknownGpuHeuristic;

            // Caps: Ultra/High need the RAM for their texture/traffic
            // budgets; a strong GPU in a low-RAM phone steps down,
            // but never below Medium on RAM alone.
            var capped = tier;
            if (capped == MobileRenderTier.Ultra && device.SystemMemoryMb > 0 &&
                selection.ultraAtOrAboveSystemMemoryMb > 0 &&
                device.SystemMemoryMb < selection.ultraAtOrAboveSystemMemoryMb)
                capped = MobileRenderTier.High;
            if (capped >= MobileRenderTier.High && device.SystemMemoryMb > 0 &&
                device.SystemMemoryMb < selection.highAtOrAboveSystemMemoryMb)
                capped = MobileRenderTier.Mid;
            if (capped != tier)
                reason = DeviceTierReason.GpuClassCappedByRam;
            return new DeviceTierDecision(capped, reason, byGpu);
        }

        /// <summary>
        /// Unknown/unparseable GPU: score the supporting signals.
        /// Medium by default; High only when RAM, shader level and
        /// at least one of graphics memory / high-refresh panel
        /// agree; Low only when several signals are weak at once.
        /// A >1440p panel is a load signal, so it blocks the High
        /// promotion (render scale still protects Medium).
        /// </summary>
        private static MobileRenderTier ClassifyUnknownGpu(
            MobileRenderSelection selection, DeviceCapabilitySnapshot device)
        {
            var ram = device.SystemMemoryMb;
            var shader = device.ShaderLevel;
            var graphics = device.GraphicsMemoryMb;

            var weakSignals = 0;
            if (ram > 0 && ram < 3584) weakSignals++;
            if (graphics > 0 && graphics < selection.lowBelowGraphicsMemoryMb)
                weakSignals++;
            if (shader > 0 && shader < selection.highAtOrAboveShaderLevel)
                weakSignals++;
            if (weakSignals >= 2 && ram > 0 && ram < 4096)
                return MobileRenderTier.Low;

            var strongRam = ram >= selection.highAtOrAboveSystemMemoryMb;
            var strongShader = shader >= selection.highAtOrAboveShaderLevel;
            var strongGraphics =
                graphics >= selection.highAtOrAboveGraphicsMemoryMb;
            var highRefresh = device.RefreshRateHz >= 90;
            var veryHighResolution = device.ScreenPixels > 3200000L;
            if (strongRam && strongShader && (strongGraphics || highRefresh) &&
                !veryHighResolution)
                return MobileRenderTier.High;
            return MobileRenderTier.Mid;
        }

        /// <summary>Null when the GPU string is not a family/model we
        /// score; callers must treat null as "unknown", never Low.</summary>
        public static MobileRenderTier? ClassifyGpu(string graphicsDeviceName)
        {
            if (string.IsNullOrWhiteSpace(graphicsDeviceName)) return null;
            var name = graphicsDeviceName.ToLowerInvariant();

            if (name.Contains("adreno"))
            {
                var model = FirstNumberAfter(name, "adreno");
                if (model == null) return null;
                // 735+ flagship (740/750/830/840) = Ultra; 650-734 =
                // High (710 is the design target); the huge 610-649
                // mid-range = Medium; 5xx and below = Low.
                if (model >= 735) return MobileRenderTier.Ultra;
                if (model >= 650) return MobileRenderTier.High;
                if (model >= 610) return MobileRenderTier.Mid;
                return MobileRenderTier.Low;
            }
            if (name.Contains("immortalis") || name.Contains("mali"))
            {
                var model = FirstNumberAfter(
                    name, name.Contains("immortalis") ? "immortalis" : "mali");
                if (model == null) return null;
                if (name.Contains("immortalis"))
                    return model >= 715
                        ? MobileRenderTier.Ultra
                        : MobileRenderTier.High;
                // 3-digit: G710/G715/G720/G925 flagship = Ultra,
                // G610/G615/G620/G625 upper-mid = High, G510/G520
                // common mid-range = Medium, G310-class = Low.
                if (model >= 700) return MobileRenderTier.Ultra;
                if (model >= 600) return MobileRenderTier.High;
                if (model >= 500) return MobileRenderTier.Mid;
                if (model >= 300) return MobileRenderTier.Low;
                // 2-digit: G77/G78 = High; G52..G76 = Medium;
                // G31/G51 = Low.
                if (model >= 77) return MobileRenderTier.High;
                if (model >= 52) return MobileRenderTier.Mid;
                return MobileRenderTier.Low;
            }
            if (name.Contains("xclipse"))
            {
                var model = FirstNumberAfter(name, "xclipse");
                if (model == null) return MobileRenderTier.High;
                if (model >= 900) return MobileRenderTier.Ultra;
                if (model >= 500) return MobileRenderTier.High;
                return MobileRenderTier.Mid;
            }
            if (name.Contains("apple"))
            {
                // "Apple A17 Pro GPU" / "Apple M2 GPU"; plain
                // "Apple GPU" is unknown generation -> heuristic.
                var chip = AppleChipNumber(name);
                if (chip == null) return null;
                if (chip.Value.Item1 == 'm') return MobileRenderTier.Ultra;
                if (chip.Value.Item2 >= 17) return MobileRenderTier.Ultra;
                if (chip.Value.Item2 >= 13) return MobileRenderTier.High;
                if (chip.Value.Item2 >= 11) return MobileRenderTier.Mid;
                return MobileRenderTier.Low;
            }
            if (name.Contains("powervr") || name.Contains("img"))
            {
                // Modern IMG BXM/BXT cores are mid-range; PowerVR
                // Rogue GE8xxx in budget SoCs is genuinely Low.
                if (name.Contains("bxm") || name.Contains("bxt"))
                    return MobileRenderTier.Mid;
                return MobileRenderTier.Low;
            }
            return null;
        }

        private static Tuple<char, int> AppleChipNumber(string name)
        {
            for (var i = 0; i + 1 < name.Length; i++)
            {
                if ((name[i] == 'a' || name[i] == 'm') &&
                    char.IsDigit(name[i + 1]) &&
                    (i == 0 || !char.IsLetter(name[i - 1])))
                {
                    var value = 0;
                    var j = i + 1;
                    while (j < name.Length && char.IsDigit(name[j]))
                    {
                        value = value * 10 + (name[j] - '0');
                        j++;
                    }
                    return Tuple.Create(name[i], value);
                }
            }
            return null;
        }

        private static int? FirstNumberAfter(string name, string marker)
        {
            var start = name.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0) return null;
            var i = start + marker.Length;
            while (i < name.Length && !char.IsDigit(name[i]))
            {
                if (name[i] == ',' || name[i] == ';') return null;
                i++;
            }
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
