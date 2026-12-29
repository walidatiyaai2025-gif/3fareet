using System;

namespace Afareet.Rendering
{
    /// <summary>
    /// Pure device-capability -> quality-tier classification (AAA perf slice).
    /// No UnityEngine dependency: the controller feeds SystemInfo values in,
    /// EditMode tests feed literals. GPU family/model is the primary signal
    /// (RAM alone misclassifies: plenty of 8 GB phones ship weak GPUs, and
    /// the Adreno-710 target device must land on High, not Ultra). Unknown
    /// GPUs fall back to the memory/shader thresholds in the config, and a
    /// hard memory/shader floor can still cap a nominally strong GPU.
    /// </summary>
    public static class DeviceTierPolicy
    {
        public static MobileRenderTier Classify(
            MobileRenderSelection selection,
            string graphicsDeviceName,
            int systemMemoryMb,
            int graphicsMemoryMb,
            int shaderLevel)
        {
            if (selection == null) throw new ArgumentNullException(nameof(selection));

            // Hard floors: below these, no GPU name rescues the tier.
            if ((systemMemoryMb > 0 && systemMemoryMb < selection.lowBelowSystemMemoryMb) ||
                (graphicsMemoryMb > 0 && graphicsMemoryMb < selection.lowBelowGraphicsMemoryMb) ||
                (shaderLevel > 0 && shaderLevel < selection.lowBelowShaderLevel))
                return MobileRenderTier.Low;

            var byGpu = ClassifyGpu(graphicsDeviceName);
            var tier = byGpu ?? MobileRenderQualityPolicy.Select(
                selection, systemMemoryMb, graphicsMemoryMb, shaderLevel);

            // Caps: Ultra/High need the RAM to hold their texture/traffic
            // budgets; a strong GPU in a low-RAM phone steps down one tier.
            if (tier == MobileRenderTier.Ultra && systemMemoryMb > 0 &&
                systemMemoryMb < selection.ultraAtOrAboveSystemMemoryMb)
                tier = MobileRenderTier.High;
            if (tier >= MobileRenderTier.High && systemMemoryMb > 0 &&
                systemMemoryMb < selection.highAtOrAboveSystemMemoryMb)
                tier = MobileRenderTier.Mid;
            return tier;
        }

        /// <summary>Null when the GPU string is not a family we score.</summary>
        public static MobileRenderTier? ClassifyGpu(string graphicsDeviceName)
        {
            if (string.IsNullOrWhiteSpace(graphicsDeviceName)) return null;
            var name = graphicsDeviceName.ToLowerInvariant();

            if (name.Contains("adreno"))
            {
                var model = FirstNumberAfter(name, "adreno");
                if (model == null) return null;
                // 7xx: 710/720/730 = High (710 is the design target),
                // 735+ flagship silicon = Ultra. 6xx splits Mid/High at 650.
                if (model >= 735) return MobileRenderTier.Ultra;
                if (model >= 650) return MobileRenderTier.High;
                if (model >= 610) return MobileRenderTier.Mid;
                return MobileRenderTier.Low;
            }
            if (name.Contains("mali"))
            {
                // Immortalis/Mali-G7xx-class flagships, G77/G78, then mid G5x/G6x.
                if (name.Contains("immortalis") || ContainsModel(name, 710) ||
                    ContainsModel(name, 715) || ContainsModel(name, 720) ||
                    ContainsModel(name, 925))
                    return MobileRenderTier.Ultra;
                if (ContainsModel(name, 77) || ContainsModel(name, 78) ||
                    ContainsModel(name, 610) || ContainsModel(name, 615))
                    return MobileRenderTier.High;
                if (ContainsModel(name, 57) || ContainsModel(name, 68) ||
                    ContainsModel(name, 52) || ContainsModel(name, 76))
                    return MobileRenderTier.Mid;
                return MobileRenderTier.Low;
            }
            if (name.Contains("xclipse"))
            {
                var model = FirstNumberAfter(name, "xclipse");
                if (model == null) return MobileRenderTier.High;
                if (model >= 940) return MobileRenderTier.Ultra;
                if (model >= 920) return MobileRenderTier.High;
                return MobileRenderTier.Mid;
            }
            // PowerVR/IMG spans weak to modern parts: unknown, so the
            // memory/shader fallback decides instead of a blanket Low.
            if (name.Contains("powervr") || name.Contains("img")) return null;
            return null;
        }

        private static bool ContainsModel(string name, int model)
        {
            var token = model.ToString();
            var index = name.IndexOf(token, StringComparison.Ordinal);
            while (index >= 0)
            {
                var before = index == 0 ? ' ' : name[index - 1];
                var afterIndex = index + token.Length;
                var after = afterIndex >= name.Length ? ' ' : name[afterIndex];
                if (!char.IsDigit(before) && !char.IsDigit(after)) return true;
                index = name.IndexOf(token, index + 1, StringComparison.Ordinal);
            }
            return false;
        }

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
