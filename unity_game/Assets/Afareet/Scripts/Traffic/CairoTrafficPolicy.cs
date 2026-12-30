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
        // Road is 14 m wide (half width 7 m) with the authored rail line at
        // +/-7.84 m. Ambient cars use the two outer lanes; parked cars sit
        // beyond the rail on the sidewalk slab (see U3D-ROAD-002 pass).
        public const float RoadHalfWidth = 7f;
        public const float RailLateral = 7.84f;
        public const float LaneLateral = 4.7f;
        // Parked centre must keep the widest variant (van, half-width 1.0)
        // fully on the U3D-ROAD-002 sidewalk slab (7.80..10.35): 9.32 puts
        // the van span at 8.32..10.32. The previous 9.9 left the outer
        // wheels floating past the slab edge over the drop/skirt.
        public const float ParkedLateral = 9.32f;
        public const float SidewalkInnerOffset = 7.8f;
        public const float SidewalkOuterOffset = 10.35f;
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
        // G95 mesh LOD by distance: sculpted High near the player,
        // Medium mid-field, Low far (still light bars + rim disc).
        public const float HighLodDistance = 48f;
        public const float MediumLodDistance = 95f;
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

        /// <summary>Mesh LOD index (0 High / 1 Medium / 2 Low) for a
        /// player distance; pass swaps sharedMesh only on change.</summary>
        public static int LodIndexForDistance(float distance)
        {
            if (distance <= HighLodDistance) return 0;
            return distance <= MediumLodDistance ? 1 : 2;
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
            if (ParkedLateral <= RailLateral) { reason = "parked car inside rail line"; return false; }
            if (ParkedLateral - MaxParkedHalfWidth < SidewalkInnerOffset ||
                ParkedLateral + MaxParkedHalfWidth > SidewalkOuterOffset)
            { reason = "parked car overhangs sidewalk slab"; return false; }
            if (MinCruiseSpeed <= 0f || MaxCruiseSpeed <= MinCruiseSpeed) { reason = "cruise speed band invalid"; return false; }
            if (TrafficPoolSize <= 0 || ParkedCarCount <= 0) { reason = "pool empty"; return false; }
            if (FullTierDistance <= 0f || HiddenTierDistance <= FullTierDistance) { reason = "tier distances invalid"; return false; }
            if (HighLodDistance <= 0f || MediumLodDistance <= HighLodDistance ||
                MediumLodDistance >= HiddenTierDistance) { reason = "lod distances invalid"; return false; }
            if (RespawnLeadDistance <= FullTierDistance) { reason = "respawn would pop in at full tier"; return false; }
            if (MinFollowingGap <= 0f) { reason = "following gap invalid"; return false; }
            reason = null;
            return true;
        }
    }
}
