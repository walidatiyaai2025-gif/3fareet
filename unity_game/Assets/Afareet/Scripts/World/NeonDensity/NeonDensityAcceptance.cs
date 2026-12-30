using System.Collections.Generic;

namespace Afareet.World.NeonDensity
{
    /// <summary>
    /// Per-stage acceptance checklist for the density slice against the
    /// concept-image quality bar (Walid: whole game, ALL tracks, 100% of
    /// concept; not done until reached). This is a GATE, not a claim:
    /// every row is verified only by a device screenshot of that stage
    /// compared side-by-side with the concept. Code presence below means
    /// "the density layer supplies its part", never "100% reached".
    /// HUD cleanliness and grade are other slices (marked n/a here);
    /// fog/volumetrics and true planar reflections are rendering-slice
    /// owned — this layer supplies halos/streaks that support them.
    /// </summary>
    public static class NeonDensityAcceptance
    {
        public static readonly string[] StageIds =
            { "cairo_night", "nile_corniche", "downtown", "giza", "ring_road" };

        /// <summary>Criteria judged per stage from a device screenshot.</summary>
        public static readonly string[] Criteria =
        {
            "Neon density: Arabic neon signs visible on both sides in every view, no bare facade stretch > 30m",
            "Storefront density: lit shopfronts/awnings/blade signs line the street; empty sidewalk = fail",
            "Billboard density: fictional-brand billboard or gantry in view at least every ~150m",
            "Wet reflections support: sign/lamp streaks on asphalt + wet sheen hook active for stage weather",
            "Fog/volumetrics support: lamp/sign halos present (true volumetrics = rendering slice)",
            "Grade support: neon palette saturated teal/magenta/orange, survives teal-orange grade (grade = rendering slice)",
            "HUD cleanliness: n/a for density slice (HUD slice owns it)",
            "FPS budget: density draw calls <= chunks x material cap, culled beyond tier distance, rain within particle budget"
        };

        /// <summary>What this slice supplies per stage, and the honest
        /// remaining gap that only integration + device screenshots close.</summary>
        public static readonly IReadOnlyDictionary<string, string> StageNotes =
            new Dictionary<string, string>
            {
                ["cairo_night"] =
                    "Wet default; shops/billboards/props/parked/gantries supplied. Gap: stage builder must call BuildAlongRoute with centreline; screenshot gate pending.",
                ["nile_corniche"] =
                    "Wet default, concept stage: blade signs + streaks + gantry/arch supplied. Gap: corniche railing/palms/bridge/tower are stage+rendering slices; one-sided (river) placement needs builder feature flags; screenshot gate pending.",
                ["downtown"] =
                    "Wet default; densest storefront spacing applies. Gap: builder hookup + screenshot gate pending.",
                ["giza"] =
                    "Damp dusk default (sheen without rain). Gap: concept is night-neon; Giza identity is golden dusk, so '100% concept' here means equal density/polish, not identical palette — Walid to confirm; screenshot gate pending.",
                ["ring_road"] =
                    "Rain default: streak particles + splash rings + full wet streaks. Gap: elevated deck ground height for splashes needs SetGroundHeight from integrator; screenshot gate pending."
            };

        public static bool CoversAllStages()
        {
            foreach (var id in StageIds)
                if (!StageNotes.ContainsKey(id)) return false;
            return Criteria.Length >= 8;
        }
    }
}
