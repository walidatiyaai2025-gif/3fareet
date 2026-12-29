using UnityEngine;

namespace Afareet.Vehicle
{
    // Runs after ChaseCamera (900) rewrites the baseline FOV, so this offset
    // is applied exactly once per frame and cannot accumulate.
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(940)]
    public sealed class CameraPresentationPulse : MonoBehaviour
    {
        private Camera racingCamera;
        private ChaseCamera chase;
        private Transform boundTarget;
        private ArcadeCarController car;
        private float presentationOffset;

        /// <summary>
        /// Pure offset rule: small nitro/drift kick, zero under reduced
        /// motion, and no nitro kick on an empty tank (matching the feel
        /// pass and post-FX nitro hooks). The baseline speed FOV itself
        /// lives in ChaseCamera/ChaseCameraRigPolicy.
        /// </summary>
        public static float TargetOffset(
            bool nitroActive, float nitroEnergy, bool drifting, bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            return (nitroActive && nitroEnergy > 0f ? 2f : 0f)
                 + (drifting ? 1f : 0f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindFirstObjectByType<CameraPresentationInstaller>() != null) return;
            var hook = new GameObject("AFAREET_CAMERA_PRESENTATION_HOOK");
            DontDestroyOnLoad(hook);
            hook.AddComponent<CameraPresentationInstaller>();
        }

        private void Awake()
        {
            racingCamera = GetComponent<Camera>();
        }

        private void OnDisable()
        {
            // Never resume with a stale kick after the accessibility pass
            // (or a stage change) disabled us mid-nitro.
            presentationOffset = 0f;
        }

        private void LateUpdate()
        {
            // Self-gate on reduced motion instead of relying solely on
            // CameraImpactAccessibilityPass disabling this component: the
            // two installers race on stage load, and accessibility must
            // not depend on install order. Drop the kick immediately,
            // do not decay it (a decaying kick is still motion).
            if (CameraImpactAccessibilityPass.ReducedMotion)
            {
                presentationOffset = 0f;
                return;
            }
            if (!ResolveCar()) return;

            // Speed-responsive FOV now lives in the ChaseCamera baseline
            // (U3D-CAM-002); this pass only adds a small nitro/drift kick,
            // capped with every other pass at the Q3 78° ceiling. The old
            // 55° floor could also *raise* a narrower configured FOV.
            var targetOffset = TargetOffset(
                car.NitroActive, car.NitroEnergy, car.IsDrifting, reducedMotion: false);
            presentationOffset = Mathf.Lerp(
                presentationOffset,
                targetOffset,
                ChaseCameraRigPolicy.DampingFactor(5f, Time.deltaTime));
            racingCamera.fieldOfView = ChaseCameraConfig.ClampComposedFieldOfView(
                racingCamera.fieldOfView + presentationOffset);

            // Do not modify transform position here: ChaseCamera remains the sole owner of camera motion.
        }

        private bool ResolveCar()
        {
            if (chase == null) chase = GetComponent<ChaseCamera>();
            if (chase == null || chase.Target == null) return false;
            if (boundTarget != chase.Target || car == null)
            {
                // Respawn/stage rebuild swapped the hero car: rebind
                // instead of reading a stale (or destroyed) controller.
                boundTarget = chase.Target;
                car = boundTarget.GetComponent<ArcadeCarController>();
                presentationOffset = 0f;
            }
            return car != null;
        }

        private sealed class CameraPresentationInstaller : MonoBehaviour
        {
            private float nextScan;

            private void Update()
            {
                // Persistent + throttled: the racing camera is destroyed
                // and rebuilt on every stage change, so each new camera
                // needs the pulse installed again.
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + 0.5f;
                foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                {
                    if (camera.GetComponent<ChaseCamera>() == null) continue;
                    if (camera.GetComponent<CameraPresentationPulse>() == null)
                        camera.gameObject.AddComponent<CameraPresentationPulse>();
                }
            }
        }
    }
}
