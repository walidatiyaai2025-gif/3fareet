using System;
using Afareet.Vehicle.Handling;
using UnityEngine;

namespace Afareet.Vehicle
{
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public sealed class ArcadeGroundSurfaceSensor : MonoBehaviour
    {
        private const int ProbeCapacity = 8;
        private readonly RaycastHit[] probeHits = new RaycastHit[ProbeCapacity];

        [SerializeField, Min(0f)] private float rayOriginOffset = 0.35f;
        [SerializeField, Min(0.05f)] private float rayDistance = 1.4f;
        [SerializeField] private LayerMask surfaceMask = ~0;

        private ArcadeSurfaceMarker classifiedMarker;
        private int classifiedMarkerRevision = -1;

        public bool IsGrounded { get; private set; }
        public ArcadeSurfaceKind CurrentSurface { get; private set; } = ArcadeSurfaceKind.Asphalt;

        /// <summary>
        /// Finer handling surface under the car (wet/shoulder/dirt/...).
        /// Retained while airborne like <see cref="CurrentSurface"/>;
        /// consumers must gate on <see cref="IsGrounded"/>.
        /// </summary>
        public HandlingSurface CurrentHandlingSurface { get; private set; } =
            HandlingSurface.Asphalt;

        public Collider GroundCollider { get; private set; }
        public float GroundDistance { get; private set; } = float.PositiveInfinity;

        private void FixedUpdate()
        {
            ProbeNow();
        }

        public void ConfigureProbe(float originOffset, float distance, LayerMask mask)
        {
            // NaN comparisons are all false, so finiteness is checked
            // explicitly: a NaN probe would silently never ground.
            if (!IsFinite(originOffset) || originOffset < 0f)
                throw new ArgumentOutOfRangeException(nameof(originOffset));
            if (!IsFinite(distance) || distance <= 0f)
                throw new ArgumentOutOfRangeException(nameof(distance));

            rayOriginOffset = originOffset;
            rayDistance = distance;
            surfaceMask = mask;
        }

        public void ProbeNow()
        {
            var origin = transform.position + Vector3.up * rayOriginOffset;
            var count = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                probeHits,
                rayDistance,
                surfaceMask,
                QueryTriggerInteraction.Ignore);

            RaycastHit best = default;
            var found = false;
            var bestDistance = float.PositiveInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = probeHits[i];
                if (hit.collider == null || IsOwnCollider(hit.collider))
                    continue;
                if (hit.distance >= bestDistance)
                    continue;

                best = hit;
                bestDistance = hit.distance;
                found = true;
            }

            var previousGroundCollider = GroundCollider;
            IsGrounded = found;
            GroundCollider = found ? best.collider : null;
            GroundDistance = found ? bestDistance : float.PositiveInfinity;

            // Hot path stays allocation-free: marker/name classification
            // only reruns when the contacted collider changes, or when
            // the cached marker was reconfigured under the car (revision
            // check is two field reads, no GetComponentInParent per tick).
            // Leaving ground sets GroundCollider to null, so landing back
            // on the same collider correctly triggers classification again.
            if (!found)
            {
                classifiedMarker = null;
                classifiedMarkerRevision = -1;
            }
            else if (previousGroundCollider != GroundCollider ||
                     (classifiedMarker != null &&
                      classifiedMarker.Revision != classifiedMarkerRevision))
            {
                ClassifyInto(GroundCollider);
            }
        }

        private void ClassifyInto(Collider collider)
        {
            var marker = collider.GetComponentInParent<ArcadeSurfaceMarker>();
            classifiedMarker = marker;
            if (marker != null)
            {
                classifiedMarkerRevision = marker.Revision;
                CurrentSurface = marker.SurfaceKind;
                CurrentHandlingSurface = marker.HandlingSurface;
                return;
            }

            classifiedMarkerRevision = -1;
            CurrentHandlingSurface = ClassifyHandlingSurfaceName(
                collider.gameObject.name, wetConditions: false);
            CurrentSurface = SurfaceGripPolicy.ToArcadeSurface(CurrentHandlingSurface);
        }

        public static ArcadeSurfaceKind Classify(Collider collider)
        {
            if (collider == null)
                throw new ArgumentNullException(nameof(collider));

            var marker = collider.GetComponentInParent<ArcadeSurfaceMarker>();
            if (marker != null)
                return marker.SurfaceKind;

            return SurfaceGripPolicy.ToArcadeSurface(
                ClassifyHandlingSurfaceName(collider.gameObject.name, wetConditions: false));
        }

        public static HandlingSurface ClassifyHandling(Collider collider, bool wetConditions)
        {
            if (collider == null)
                throw new ArgumentNullException(nameof(collider));

            var marker = collider.GetComponentInParent<ArcadeSurfaceMarker>();
            if (marker != null && marker.HasHandlingSurfaceOverride)
                return marker.HandlingSurface;
            if (marker != null)
                return SurfaceGripPolicy.FromArcadeSurface(marker.SurfaceKind, wetConditions);

            return ClassifyHandlingSurfaceName(collider.gameObject.name, wetConditions);
        }

        /// <summary>
        /// Name-based fallback classification. Order matters: specific
        /// surfaces win over substrings they contain ("offroad" and
        /// "roadshoulder" must not read as asphalt via "road", "wetroad"
        /// is a wet patch, not dry asphalt).
        /// </summary>
        public static HandlingSurface ClassifyHandlingSurfaceName(
            string objectName, bool wetConditions)
        {
            if (Contains(objectName, "boost"))
                return HandlingSurface.BoostPad;
            if (Contains(objectName, "slippery") || Contains(objectName, "oil") ||
                Contains(objectName, "ice"))
                return HandlingSurface.Slippery;
            if (Contains(objectName, "wet") || Contains(objectName, "puddle") ||
                Contains(objectName, "rain"))
                return HandlingSurface.WetAsphalt;
            // Q1 shoulder (2.5 m usable strip) and paved margins: rumble
            // penalty, never sand bog.
            if (Contains(objectName, "shoulder") || Contains(objectName, "rumble") ||
                Contains(objectName, "kerb") || Contains(objectName, "curb") ||
                Contains(objectName, "sidewalk") || Contains(objectName, "promenade"))
                return HandlingSurface.Shoulder;
            if (Contains(objectName, "dirt") || Contains(objectName, "mud"))
                return HandlingSurface.Dirt;
            if (Contains(objectName, "gravel"))
                return HandlingSurface.Gravel;
            if (Contains(objectName, "desert") || Contains(objectName, "sand") ||
                Contains(objectName, "dune"))
                return HandlingSurface.Sand;
            if (Contains(objectName, "offroad") || Contains(objectName, "off-road") ||
                Contains(objectName, "off_road"))
                return HandlingSurface.Dirt;
            if (Contains(objectName, "asphalt") || Contains(objectName, "tarmac") ||
                Contains(objectName, "road") || Contains(objectName, "street") ||
                Contains(objectName, "rune"))
                return wetConditions ? HandlingSurface.WetAsphalt : HandlingSurface.Asphalt;
            if (Contains(objectName, "ground"))
                return HandlingSurface.Dirt;

            // Unknown physical ground is conservative: dirt-like off-road
            // (drag/slide penalty) until explicitly marked, but not the
            // full sand bog an unmarked shoulder margin used to cause.
            return HandlingSurface.Dirt;
        }

        private bool IsOwnCollider(Collider collider)
        {
            var hitTransform = collider.transform;
            return hitTransform == transform || hitTransform.IsChildOf(transform);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool Contains(string value, string fragment)
        {
            return value != null && value.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
