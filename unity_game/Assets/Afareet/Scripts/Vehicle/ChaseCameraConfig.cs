using UnityEngine;

namespace Afareet.Vehicle
{
    [CreateAssetMenu(menuName = "Afareet/Camera/Chase Camera Config", fileName = "ChaseCameraConfig")]
    public sealed class ChaseCameraConfig : ScriptableObject
    {
        /// <summary>
        /// Q3 hard ceiling for the *composed* FOV (baseline + presentation
        /// + impact + nitro punch). NFS brief §4 caps the rig at 78° at top
        /// speed/nitro; before this, the three offset passes clamped at
        /// 82/84/86° independently and stacked to ~84°, which reads as
        /// distortion/motion sickness rather than speed. Every pass now
        /// clamps through <see cref="ClampComposedFieldOfView"/>.
        /// </summary>
        public const float MaxComposedFieldOfView = 78f;

        /// <summary>Fallback when a pass is handed a non-finite FOV.</summary>
        public const float FallbackFieldOfView = 62f;

        /// <summary>
        /// Lowest overhead gantry soffit over the racing surface
        /// (RingRoad sign-panel bottom 5.0 m; Downtown checkpoint banner
        /// 5.45 m, start banner 5.775 m). The chase rig must stay under it
        /// with room for the obstruction probe radius (0.28 m), shake
        /// (±0.08 m) and margin, hence the rig-height cap below. The
        /// obstruction pass only ever pulls the camera down toward its
        /// focus, so the desired rig height is the clearance worst case.
        /// </summary>
        public const float LowestGantrySoffitMeters = 5f;
        public const float MaxRigHeightMeters = 4.2f;

        /// <summary>Cap a composed FOV at the Q3 ceiling; never raises it.</summary>
        public static float ClampComposedFieldOfView(float fieldOfView)
        {
            if (float.IsNaN(fieldOfView) || float.IsInfinity(fieldOfView))
                return FallbackFieldOfView;
            return Mathf.Min(fieldOfView, MaxComposedFieldOfView);
        }

        // U3D-CAM-002 defaults follow the closure-plan targets: distance
        // 5.5-7.0 m, height 2.6-3.2 m, normal FOV 58-64, high-speed 68-74.
        // The previous defaults (4.4 m high, 8.5 m back, FOV 65/78) sat above
        // and behind the car, which flattened the sense of speed and depth.
        public Vector3 offset = new(0f, 2.9f, -6.2f);
        [Min(0.1f)] public float positionDamping = 7f;
        [Min(0.1f)] public float rotationDamping = 9f;
        [Min(0f)] public float lookAheadMeters = 6f;
        [Min(0f)] public float lookHeightMeters = 1f;
        [Range(30f, 110f)] public float normalFieldOfView = 62f;
        [Range(30f, 110f)] public float highSpeedFieldOfView = 76f;
        [Range(30f, 110f)] public float nitroFieldOfView = 78f;
        [Min(0f)] public float driftFieldOfViewBoost = 1.5f;
        [Min(1f)] public float speedReferenceKph = 173f;
        [Min(0f)] public float highSpeedExtraDistance = 0.8f;
        [Min(0f)] public float highSpeedExtraHeight = 0.3f;
        [Min(0.1f)] public float fieldOfViewDamping = 5f;

        public bool IsValid(out string error)
        {
            // NaN/Infinity slip through every ordering check below, so
            // reject non-finite tuning before comparing anything.
            if (!IsFinite(offset.x) || !IsFinite(offset.y) || !IsFinite(offset.z)
                || !IsFinite(positionDamping) || !IsFinite(rotationDamping)
                || !IsFinite(lookAheadMeters) || !IsFinite(lookHeightMeters)
                || !IsFinite(normalFieldOfView) || !IsFinite(highSpeedFieldOfView)
                || !IsFinite(nitroFieldOfView) || !IsFinite(driftFieldOfViewBoost)
                || !IsFinite(speedReferenceKph) || !IsFinite(highSpeedExtraDistance)
                || !IsFinite(highSpeedExtraHeight) || !IsFinite(fieldOfViewDamping))
            {
                error = "Camera tuning values must be finite.";
                return false;
            }
            if (offset.z >= 0f)
            {
                error = "Chase camera offset must remain behind the vehicle.";
                return false;
            }
            if (offset.y <= 0f)
            {
                error = "Chase camera offset must remain above the vehicle.";
                return false;
            }
            if (positionDamping <= 0f || rotationDamping <= 0f || fieldOfViewDamping <= 0f)
            {
                error = "Camera damping values must be positive.";
                return false;
            }
            if (highSpeedFieldOfView < normalFieldOfView || nitroFieldOfView < highSpeedFieldOfView)
            {
                error = "Camera FOV must widen from normal to high speed to nitro.";
                return false;
            }
            if (speedReferenceKph <= 0f || driftFieldOfViewBoost < 0f
                || highSpeedExtraDistance < 0f || highSpeedExtraHeight < 0f)
            {
                error = "Camera speed response values must not be negative.";
                return false;
            }
            if (nitroFieldOfView > MaxComposedFieldOfView)
            {
                error = "Camera nitro FOV must not exceed the 78 degree Q3 ceiling.";
                return false;
            }
            if (offset.y + highSpeedExtraHeight > MaxRigHeightMeters)
            {
                error = "Camera rig height must clear the lowest gantry soffit.";
                return false;
            }
            if (lookAheadMeters < 0f || lookHeightMeters < 0f
                || lookHeightMeters > MaxRigHeightMeters)
            {
                error = "Camera look target must stay ahead and under the gantry soffit.";
                return false;
            }
            error = string.Empty;
            return true;
        }

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
