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
        private ArcadeCarController car;
        private float presentationOffset;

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

        private void LateUpdate()
        {
            if (car == null)
            {
                var chase = GetComponent<ChaseCamera>();
                if (chase != null && chase.Target != null)
                    car = chase.Target.GetComponent<ArcadeCarController>();
                if (car == null) return;
            }

            // Speed-responsive FOV now lives in the ChaseCamera baseline
            // (U3D-CAM-002); this pass only adds a small nitro/drift kick.
            var targetOffset = (car.NitroActive ? 2f : 0f) + (car.IsDrifting ? 1f : 0f);
            presentationOffset = Mathf.Lerp(
                presentationOffset,
                targetOffset,
                ChaseCameraRigPolicy.DampingFactor(5f, Time.deltaTime));
            racingCamera.fieldOfView = Mathf.Clamp(racingCamera.fieldOfView + presentationOffset, 55f, 82f);

            // Do not modify transform position here: ChaseCamera remains the sole owner of camera motion.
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
