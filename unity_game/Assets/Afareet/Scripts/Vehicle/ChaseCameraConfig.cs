using UnityEngine;

namespace Afareet.Vehicle
{
    [CreateAssetMenu(menuName = "Afareet/Camera/Chase Camera Config", fileName = "ChaseCameraConfig")]
    public sealed class ChaseCameraConfig : ScriptableObject
    {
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
        [Range(30f, 110f)] public float highSpeedFieldOfView = 70f;
        [Range(30f, 110f)] public float nitroFieldOfView = 74f;
        [Min(0f)] public float driftFieldOfViewBoost = 1.5f;
        [Min(1f)] public float speedReferenceKph = 150f;
        [Min(0f)] public float highSpeedExtraDistance = 0.8f;
        [Min(0f)] public float highSpeedExtraHeight = 0.3f;
        [Min(0.1f)] public float fieldOfViewDamping = 5f;

        public bool IsValid(out string error)
        {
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
            error = string.Empty;
            return true;
        }
    }
}
