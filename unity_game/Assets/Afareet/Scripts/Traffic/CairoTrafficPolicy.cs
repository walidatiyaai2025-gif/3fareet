using System;
using UnityEngine;

namespace Afareet.Traffic
{
    public enum TrafficDistanceTier
    {
        Full = 0,
        Reduced = 1,
        Hidden = 2
    }

    /// <summary>
    /// Pure, deterministic policy for ambient traffic and parked scale-cue vehicles
    /// (U3D-TRF-001/002). No scene access: the runtime pass owns GameObjects, this
    /// type owns every number that decides where cars are and how fast they move,
    /// so lane/spacing/pooling behaviour is EditMode-testable without Unity play.
    /// Ambient traffic is deliberately separate from race rivals: it
    /// never enters ranking, checkpoints, or race lifecycle.
    /// </summary>
    public static class CairoTrafficPolicy
    {
        // Q1-TRACK-001: road is 14 m wide (half width 7 m), 2.5 m shoulder,
        // guardrail inner face at +/-9.5 m. Ambient cars use the two outer
        // lanes; parked cars sit fully behind the guardrail on the sidewalk
        // slab (10.55..13.10). Centre 11.9 keeps the widest variant (van,
        // half-width 1.0) spanning 10.9..12.9, clear of the rail face.
        public const float RoadHalfWidth = 7f;
        public const float RailLateral = 9.5f;
        public const float LaneLateral = 4.7f;
        public const float ParkedLateral = 11.9f;
        public const float SidewalkInnerOffset = 10.55f;
        public const float SidewalkOuterOffset = 13.1f;
        public const float MaxParkedHalfWidth = 1f;

        // Waypoints ride 0.3 m above the route centreline; the crowned road
        // surface is ~0.15 m up and the sidewalk slab top is 0.34 m up.
        public const float TrafficGroundOffsetFromWaypoint = -0.15f;
        public const float ParkedGroundOffsetFromWaypoint = 0.04f;

        /// <summary>Baseline ambient cars at density 1.0 (stage 1).</summary>
        public const int TrafficPoolSize = 8;
        /// <summary>
        /// Pool actually built; stage TrafficDensity activates a subset
        /// (quiet Giza) or up to this many (dense Ring Road).
        /// </summary>
        public const int MaxTrafficPoolSize = 12;
        public const int ParkedCarCount = 12;
        public const int VariantCount = 4;
        public const float MinCruiseSpeed = 7.5f;
        public const float MaxCruiseSpeed = 12.5f;
        public const float MinFollowingGap = 14f;
        public const float FullTierDistance = 75f;
        public const float HiddenTierDistance = 130f;
        public const float RespawnBehindDistance = 90f;
        public const float RespawnAheadDistance = 170f;
        public const float RespawnLeadDistance = 115f;
        public const float RespawnSlotSpacing = 19f;

        /// <summary>Deterministic 0..1 hash so every run fields the same traffic.</summary>
        public static float Hash01(int seed, int salt)
        {
            unchecked
            {
                var h = (uint)(seed * 374761393 + salt * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
            }
        }

        public static int VariantForSlot(int slot) =>
            Mathf.Clamp(Mathf.FloorToInt(Hash01(slot, 11) * VariantCount), 0, VariantCount - 1);

        public static float CruiseSpeedForSlot(int slot) =>
            Mathf.Lerp(MinCruiseSpeed, MaxCruiseSpeed, Hash01(slot, 23));

        /// <summary>Even pool slots take the right outer lane, odd slots the left.</summary>
        public static float LaneLateralForSlot(int slot) => slot % 2 == 0 ? LaneLateral : -LaneLateral;

        /// <summary>Initial arc position: evenly spread, jittered deterministically.</summary>
        public static float InitialArcForSlot(int slot, float routeLength)
        {
            if (routeLength <= 0f) return 0f;
            var slotLength = routeLength / TrafficPoolSize;
            return WrapArc(slot * slotLength + Hash01(slot, 37) * slotLength * .5f, routeLength);
        }

        public static float WrapArc(float arc, float routeLength)
        {
            if (routeLength <= 0f) return 0f;
            var wrapped = arc % routeLength;
            return wrapped < 0f ? wrapped + routeLength : wrapped;
        }

        /// <summary>Signed shortest arc delta from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public static float SignedArcDelta(float from, float to, float routeLength)
        {
            if (routeLength <= 0f) return 0f;
            var delta = WrapArc(to - from, routeLength);
            return delta > routeLength * .5f ? delta - routeLength : delta;
        }

        /// <summary>
        /// Gap-keeping: full cruise at or beyond <see cref="MinFollowingGap"/>,
        /// easing to the leader's speed as the gap closes, never reversing.
        /// </summary>
        public static float FollowSpeed(float cruiseSpeed, float leaderSpeed, float gap)
        {
            if (gap >= MinFollowingGap) return cruiseSpeed;
            if (gap <= 0f) return Mathf.Min(cruiseSpeed, Mathf.Max(0f, leaderSpeed) * .5f);
            var t = gap / MinFollowingGap;
            return Mathf.Min(cruiseSpeed, Mathf.Lerp(Mathf.Max(0f, leaderSpeed) * .6f, cruiseSpeed, t));
        }

        public static TrafficDistanceTier TierForDistance(float distance)
        {
            if (distance <= FullTierDistance) return TrafficDistanceTier.Full;
            return distance <= HiddenTierDistance ? TrafficDistanceTier.Reduced : TrafficDistanceTier.Hidden;
        }

        /// <summary>Frame cadence divisor per tier: full rate, 1-in-3, 1-in-6.</summary>
        public static int UpdateCadence(TrafficDistanceTier tier) =>
            tier == TrafficDistanceTier.Full ? 1 : tier == TrafficDistanceTier.Reduced ? 3 : 6;

        /// <summary>
        /// Pool recycling relative to the player: a car far behind or far ahead
        /// is moved to a deterministic slot ahead of the player so density stays
        /// where it is seen instead of bunching on the far side of the circuit.
        /// </summary>
        public static bool TryRespawnArc(
            float carArc, float playerArc, int slot, float routeLength, out float respawnArc)
        {
            respawnArc = carArc;
            if (routeLength <= 0f) return false;
            var delta = SignedArcDelta(playerArc, carArc, routeLength);
            if (delta >= -RespawnBehindDistance && delta <= RespawnAheadDistance) return false;
            respawnArc = WrapArc(
                playerArc + RespawnLeadDistance + (slot % 4) * RespawnSlotSpacing, routeLength);
            return true;
        }

        /// <summary>
        /// Parked cars alternate sides on a fixed cadence around the route.
        /// The .75 phase (not .5) keeps parked arcs 1.5 route segments away
        /// from the U3D-ROAD-002 planter/bollard cadence (multiples of 3
        /// segments), which the .5 phase coincided with exactly, putting
        /// parked cars inside planter boxes.
        /// </summary>
        public static float ParkedArcForIndex(int index, float routeLength)
        {
            if (routeLength <= 0f || ParkedCarCount <= 0) return 0f;
            return WrapArc((index + .75f) * routeLength / ParkedCarCount, routeLength);
        }

        public static float ParkedLateralForIndex(int index) =>
            index % 2 == 0 ? ParkedLateral : -ParkedLateral;

        /// <summary>Q1: parked cars only exist where a sidewalk slab sits
        /// behind the guardrail (14 m stages). Elevated/wider stages
        /// (Ring Road, half width 9 m) have no parking lane: return false
        /// instead of straddling the rail or floating beside the deck.</summary>
        public static bool ParkedCarsEnabledForRoadHalfWidth(float roadHalfWidth) =>
            roadHalfWidth <= RoadHalfWidth + .01f;

        public static int ParkedVariantForIndex(int index) =>
            Mathf.Clamp(Mathf.FloorToInt(Hash01(index, 53) * VariantCount), 0, VariantCount - 1);

        /// <summary>
        /// Ambient cars active for a stage's TrafficDensity: baseline pool
        /// scaled by density, clamped so a stage never feels empty and
        /// never exceeds the built pool. Invalid density = baseline.
        /// </summary>
        public static int ActiveTrafficCount(float density)
        {
            if (float.IsNaN(density) || float.IsInfinity(density))
                density = 1f;
            var count = Mathf.RoundToInt(TrafficPoolSize * density);
            return Mathf.Clamp(count, 3, MaxTrafficPoolSize);
        }

        public static bool ValidateContract(out string reason)
        {
            if (LaneLateral >= RoadHalfWidth) { reason = "traffic lane outside road"; return false; }
            if (ParkedLateral - MaxParkedHalfWidth <= RailLateral) { reason = "parked car not fully behind guardrail"; return false; }
            if (ParkedLateral - MaxParkedHalfWidth < SidewalkInnerOffset ||
                ParkedLateral + MaxParkedHalfWidth > SidewalkOuterOffset)
            { reason = "parked car overhangs sidewalk slab"; return false; }
            if (MinCruiseSpeed <= 0f || MaxCruiseSpeed <= MinCruiseSpeed) { reason = "cruise speed band invalid"; return false; }
            if (TrafficPoolSize <= 0 || ParkedCarCount <= 0) { reason = "pool empty"; return false; }
            if (FullTierDistance <= 0f || HiddenTierDistance <= FullTierDistance) { reason = "tier distances invalid"; return false; }
            if (RespawnLeadDistance <= FullTierDistance) { reason = "respawn would pop in at full tier"; return false; }
            if (MinFollowingGap <= 0f) { reason = "following gap invalid"; return false; }
            reason = null;
            return true;
        }
    }
}
