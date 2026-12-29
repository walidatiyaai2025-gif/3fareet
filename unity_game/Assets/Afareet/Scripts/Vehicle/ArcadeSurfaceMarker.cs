using System;
using Afareet.Vehicle.Handling;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Authored ground-surface metadata. Legacy coarse kind stays the
    /// serialized default for existing scenes/consumers; an optional
    /// finer <see cref="HandlingSurface"/> override (wet patch, Q1
    /// shoulder, dirt, gravel) drives handling + presentation hooks,
    /// while the coarse kind is kept in sync so already-wired
    /// sound/haptics/VFX paths still fire.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArcadeSurfaceMarker : MonoBehaviour
    {
        [SerializeField] private ArcadeSurfaceKind surfaceKind = ArcadeSurfaceKind.Asphalt;
        [SerializeField] private bool hasHandlingSurfaceOverride;
        [SerializeField] private HandlingSurface handlingSurface = HandlingSurface.Asphalt;

        /// <summary>Bumped on every Configure so a grounded sensor can
        /// reclassify without a per-tick GetComponentInParent.</summary>
        public int Revision { get; private set; }

        public ArcadeSurfaceKind SurfaceKind => surfaceKind;

        public bool HasHandlingSurfaceOverride => hasHandlingSurfaceOverride;

        /// <summary>Effective finer surface: the override when set,
        /// otherwise the coarse kind mapped dry (wet is stage state).</summary>
        public HandlingSurface HandlingSurface => hasHandlingSurfaceOverride
            ? handlingSurface
            : SurfaceGripPolicy.FromArcadeSurface(surfaceKind, wetConditions: false);

        public void Configure(ArcadeSurfaceKind kind)
        {
            if (!IsKnownKind(kind))
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            surfaceKind = kind;
            hasHandlingSurfaceOverride = false;
            Revision++;
        }

        public void ConfigureHandling(HandlingSurface surface)
        {
            if (!SurfaceGripPolicy.IsKnownSurface(surface))
                throw new ArgumentOutOfRangeException(nameof(surface), surface, null);
            handlingSurface = surface;
            hasHandlingSurfaceOverride = true;
            surfaceKind = SurfaceGripPolicy.ToArcadeSurface(surface);
            Revision++;
        }

        internal static bool IsKnownKind(ArcadeSurfaceKind kind)
        {
            switch (kind)
            {
                case ArcadeSurfaceKind.Asphalt:
                case ArcadeSurfaceKind.OffRoad:
                case ArcadeSurfaceKind.Boost:
                case ArcadeSurfaceKind.Slippery:
                    return true;
                default:
                    return false;
            }
        }

        private void OnValidate()
        {
            // Corrupt serialized enum casts degrade to asphalt at
            // authoring time instead of throwing in the physics tick.
            if (!IsKnownKind(surfaceKind))
                surfaceKind = ArcadeSurfaceKind.Asphalt;
            if (hasHandlingSurfaceOverride &&
                !SurfaceGripPolicy.IsKnownSurface(handlingSurface))
            {
                hasHandlingSurfaceOverride = false;
                handlingSurface = HandlingSurface.Asphalt;
            }
        }
    }
}
