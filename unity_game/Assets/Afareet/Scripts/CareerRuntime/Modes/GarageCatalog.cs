using System;
using System.Collections.Generic;

namespace Afareet.CareerRuntime.Modes
{
    public enum UpgradeTrack
    {
        Engine,
        Tires,
        Nitro,
        Visual
    }

    /// <summary>
    /// Garage upgrades + paint shop catalog and the effect maths.
    ///
    /// Effects are real, not cosmetic numbers: at race spawn the player's
    /// ArcadeCarConfig is cloned and scaled by <see cref="GarageEffects"/>
    /// (engine = acceleration/top speed, tires = grip/steering/drift
    /// grip, nitro = force/consumption/recharge) and the paint/visual
    /// level is applied to the spawned car's body materials and spirit
    /// underglow. Rivals keep the stock config, so upgrades are a genuine
    /// advantage the player earns — capped at +20% acceleration / +12.5%
    /// top speed fully maxed so races stay about driving.
    /// </summary>
    public static class GarageCatalog
    {
        public const int MaxLevel = 5;

        private static readonly int[] EngineCosts = { 250, 600, 1200, 2200, 3600 };
        private static readonly int[] TireCosts = { 200, 500, 1000, 1800, 3000 };
        private static readonly int[] NitroCosts = { 200, 450, 900, 1600, 2600 };
        private static readonly int[] VisualCosts = { 150, 400, 800, 1400, 2200 };

        public static readonly IReadOnlyList<UpgradeTrack> Tracks = new[]
        {
            UpgradeTrack.Engine, UpgradeTrack.Tires,
            UpgradeTrack.Nitro, UpgradeTrack.Visual
        };

        /// <summary>Cost to go from <paramref name="currentLevel"/> to the
        /// next level, or -1 when already maxed.</summary>
        public static int NextLevelCost(UpgradeTrack track, int currentLevel)
        {
            if (currentLevel < 0 || currentLevel >= MaxLevel)
                return -1;
            return CostsFor(track)[currentLevel];
        }

        public static int TotalCostToMax(UpgradeTrack track)
        {
            var total = 0;
            foreach (var cost in CostsFor(track))
                total += cost;
            return total;
        }

        private static int[] CostsFor(UpgradeTrack track)
        {
            switch (track)
            {
                case UpgradeTrack.Engine: return EngineCosts;
                case UpgradeTrack.Tires: return TireCosts;
                case UpgradeTrack.Nitro: return NitroCosts;
                default: return VisualCosts;
            }
        }

        public static string TrackName(UpgradeTrack track, bool arabic)
        {
            switch (track)
            {
                case UpgradeTrack.Engine: return arabic ? "المحرك" : "ENGINE";
                case UpgradeTrack.Tires: return arabic ? "الكاوتش" : "TIRES";
                case UpgradeTrack.Nitro: return arabic ? "النيترو" : "NITRO";
                default: return arabic ? "الشكل والإضاءة" : "VISUAL / GLOW";
            }
        }

        public static string TrackEffectSummary(UpgradeTrack track, bool arabic)
        {
            switch (track)
            {
                case UpgradeTrack.Engine:
                    return arabic ? "+٤٪ تسارع و+٢٫٥٪ سرعة قصوى لكل مستوى"
                                  : "+4% accel, +2.5% top speed / level";
                case UpgradeTrack.Tires:
                    return arabic ? "+٥٪ تماسك وتحكم أفضل في الدريفت"
                                  : "+5% grip, better drift control / level";
                case UpgradeTrack.Nitro:
                    return arabic ? "+٦٪ قوة نيترو واستهلاك أقل"
                                  : "+6% nitro force, lower consumption / level";
                default:
                    return arabic ? "إضاءة روحية أقوى تحت العربية"
                                  : "Stronger spirit underglow / level";
            }
        }
    }

    /// <summary>Multipliers derived from owned upgrade levels.</summary>
    public readonly struct GarageEffects
    {
        public float AccelerationScale { get; }
        public float MaxSpeedScale { get; }
        public float GripScale { get; }
        public float DriftGripScale { get; }
        public float SteerScale { get; }
        public float NitroForceScale { get; }
        public float NitroConsumptionScale { get; }
        public float NitroRechargeScale { get; }
        public int VisualLevel { get; }

        private GarageEffects(
            float acceleration, float maxSpeed, float grip, float driftGrip,
            float steer, float nitroForce, float nitroConsumption,
            float nitroRecharge, int visualLevel)
        {
            AccelerationScale = acceleration;
            MaxSpeedScale = maxSpeed;
            GripScale = grip;
            DriftGripScale = driftGrip;
            SteerScale = steer;
            NitroForceScale = nitroForce;
            NitroConsumptionScale = nitroConsumption;
            NitroRechargeScale = nitroRecharge;
            VisualLevel = visualLevel;
        }

        public static GarageEffects FromLevels(
            int engine, int tires, int nitro, int visual)
        {
            engine = ClampLevel(engine);
            tires = ClampLevel(tires);
            nitro = ClampLevel(nitro);
            visual = ClampLevel(visual);
            return new GarageEffects(
                acceleration: 1f + 0.04f * engine,
                maxSpeed: 1f + 0.025f * engine,
                grip: 1f + 0.05f * tires,
                driftGrip: 1f + 0.04f * tires,
                steer: 1f + 0.02f * tires,
                nitroForce: 1f + 0.06f * nitro,
                nitroConsumption: Math.Max(0.6f, 1f - 0.05f * nitro),
                nitroRecharge: 1f + 0.08f * nitro,
                visualLevel: visual);
        }

        public static int ClampLevel(int level) =>
            Math.Max(0, Math.Min(GarageCatalog.MaxLevel, level));
    }

    /// <summary>One paint-shop colour (body + accent/glow colour).</summary>
    public sealed class PaintDefinition
    {
        public string Id { get; }
        public string ArabicName { get; }
        public string EnglishName { get; }
        public int PriceCoins { get; }
        public float BodyR { get; }
        public float BodyG { get; }
        public float BodyB { get; }
        public float AccentR { get; }
        public float AccentG { get; }
        public float AccentB { get; }

        public PaintDefinition(
            string id, string arabicName, string englishName, int priceCoins,
            float bodyR, float bodyG, float bodyB,
            float accentR, float accentG, float accentB)
        {
            Id = id;
            ArabicName = arabicName;
            EnglishName = englishName;
            PriceCoins = priceCoins;
            BodyR = bodyR; BodyG = bodyG; BodyB = bodyB;
            AccentR = accentR; AccentG = accentG; AccentB = accentB;
        }

        public string DisplayName(bool arabic) => arabic ? ArabicName : EnglishName;
    }

    public static class PaintCatalog
    {
        public const string DefaultPaintId = "midnight_violet";

        public static readonly IReadOnlyList<PaintDefinition> All = new[]
        {
            new PaintDefinition(DefaultPaintId, "بنفسجي نص الليل", "MIDNIGHT VIOLET", 0,
                .15f, .015f, .36f, 1f, .48f, .035f),
            new PaintDefinition("nile_cyan", "سماوي النيل", "NILE CYAN", 300,
                .015f, .28f, .36f, .02f, .82f, 1f),
            new PaintDefinition("sunset_copper", "نحاسي الغروب", "SUNSET COPPER", 300,
                .45f, .16f, .03f, 1f, .72f, .2f),
            new PaintDefinition("palm_green", "أخضر النخل", "PALM GREEN", 500,
                .02f, .30f, .12f, .45f, 1f, .35f),
            new PaintDefinition("desert_gold", "دهبي الصحرا", "DESERT GOLD", 500,
                .55f, .38f, .05f, 1f, .85f, .3f),
            new PaintDefinition("rose_neon", "وردي نيون", "ROSE NEON", 800,
                .42f, .03f, .22f, 1f, .2f, .55f),
            new PaintDefinition("ice_silver", "فضي تلجي", "ICE SILVER", 1200,
                .55f, .62f, .72f, .6f, .9f, 1f),
            new PaintDefinition("royal_crimson", "أحمر ملكي", "ROYAL CRIMSON", 1800,
                .38f, .015f, .05f, 1f, .25f, .15f),
        };

        public static PaintDefinition Default => All[0];

        public static PaintDefinition Find(string paintId)
        {
            if (string.IsNullOrWhiteSpace(paintId))
                return null;
            for (var i = 0; i < All.Count; i++)
                if (StringComparer.Ordinal.Equals(All[i].Id, paintId))
                    return All[i];
            return null;
        }

        public static PaintDefinition FindOrDefault(string paintId) =>
            Find(paintId) ?? Default;
    }
}
