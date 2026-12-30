using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// U3D-CAM-002 camera collision/avoidance. Runs last, after ChaseCamera
    /// has placed the rig, and only shortens the distance from the vehicle
    /// focus point when geometry blocks the desired position. Pull-in is immediate
    /// (no near-plane clipping), recovery is slow (no backward pop when the
    /// occluder clears), and the probe reuses a fixed buffer instead of
    /// allocating a hit array every frame.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class CameraObstructionPass : MonoBehaviour
    {
        private Camera targetCamera;
        private ChaseCamera chase;
        private const float ProbeRadius = .28f;
        private const float SurfacePadding = .18f;
        private const float MinimumDistance = .35f;
        private const float RecoverRatePerSecond = 3.5f;
        private const float FocusHeightMeters = 1.2f;
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private float smoothedDistance = -1f;
        private float nextResolveScan;
        private Transform smoothedTarget;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<CameraObstructionPass>() != null) return;
            var host = new GameObject("AFAREET CAMERA OBSTRUCTION PASS");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<CameraObstructionPass>();
        }

        private void LateUpdate()
        {
            if (!ResolveCamera()) return;
            var target = chase.Target;
            if (target == null) return;

            var focus = target.position + Vector3.up * FocusHeightMeters;
            var desired = targetCamera.transform.position;
            var delta = desired - focus;
            var desiredDistance = delta.magnitude;
            if (desiredDistance <= .25f) return;

            if (smoothedTarget != target || smoothedDistance < 0f)
            {
                smoothedTarget = target;
                smoothedDistance = desiredDistance;
            }

            var direction = delta / desiredDistance;
            var hitCount = Physics.SphereCastNonAlloc(
                focus, ProbeRadius, direction, Hits, desiredDistance, ~0, QueryTriggerInteraction.Ignore);
            var nearest = -1f;
            for (var i = 0; i < hitCount; i++)
            {
                var hitTransform = Hits[i].collider == null ? null : Hits[i].collider.transform;
                if (hitTransform == null || hitTransform.IsChildOf(target)) continue;
                if (nearest >= 0f && Hits[i].distance >= nearest) continue;
                nearest = Hits[i].distance;
            }

            smoothedDistance = ChaseCameraRigPolicy.ResolveObstructedDistance(
                smoothedDistance,
                desiredDistance,
                nearest,
                SurfacePadding,
                MinimumDistance,
                RecoverRatePerSecond,
                Time.deltaTime);

            if (smoothedDistance < desiredDistance - 0.001f)
                targetCamera.transform.position = focus + direction * smoothedDistance;
        }

        private bool ResolveCamera()
        {
            if (targetCamera != null && chase != null) return true;
            if (Time.unscaledTime < nextResolveScan) return false;
            nextResolveScan = Time.unscaledTime + 0.25f;
            targetCamera = Camera.main;
            if (targetCamera == null) return false;
            chase = targetCamera.GetComponent<ChaseCamera>();
            return chase != null;
        }
    }
}
