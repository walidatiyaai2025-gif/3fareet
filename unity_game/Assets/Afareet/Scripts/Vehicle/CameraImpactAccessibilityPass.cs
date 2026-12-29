using UnityEngine;

namespace Afareet.Vehicle
{
    // Runs after ChaseCamera (900) and the presentation pulse (940) so the
    // impact kick is added once to the composed FOV instead of accumulating.
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(950)]
    public sealed class CameraImpactAccessibilityPass : MonoBehaviour
    {
        private const string ReducedMotionKey = "afareet.camera.reduced_motion";
        private Camera racingCamera;
        private CameraPresentationPulse presentation;
        private CrashResponseRelay crash;
        private ChaseCamera chase;
        private Transform boundTarget;
        private float impactKick;
        private float nextBindScan;

        /// <summary>Pure impact-kick rule: bounded, zero under reduced motion.</summary>
        public static float ImpactKick(float impactSpeed, bool reducedMotion) =>
            reducedMotion
                ? 0f
                : Mathf.Lerp(.6f, 3.2f, Mathf.InverseLerp(7f, 32f, impactSpeed));

        public static bool ReducedMotion => PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;

        public static void SetReducedMotion(bool enabled)
        {
            PlayerPrefs.SetInt(ReducedMotionKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<Installer>() != null) return;
            var host = new GameObject("AFAREET CAMERA IMPACT INSTALLER");
            DontDestroyOnLoad(host);
            host.AddComponent<Installer>();
        }

        private void Awake()
        {
            racingCamera = GetComponent<Camera>();
            presentation = GetComponent<CameraPresentationPulse>();
        }

        private void Update()
        {
            BindCrashRelay();
            if (presentation == null)
                presentation = GetComponent<CameraPresentationPulse>();
            // Belt-and-braces: the pulse now self-gates on reduced
            // motion, but keep it disabled so it cannot run at all.
            if (presentation != null) presentation.enabled = !ReducedMotion;
        }

        private void LateUpdate()
        {
            if (ReducedMotion)
            {
                impactKick = 0f;
                return;
            }

            if (impactKick <= 0f) return;
            racingCamera.fieldOfView = ChaseCameraConfig.ClampComposedFieldOfView(
                racingCamera.fieldOfView + impactKick);
            impactKick = Mathf.MoveTowards(impactKick, 0f, Time.deltaTime * 18f);
        }

        private void BindCrashRelay()
        {
            if (Time.unscaledTime < nextBindScan) return;
            nextBindScan = Time.unscaledTime + 0.25f;
            if (chase == null) chase = GetComponent<ChaseCamera>();
            if (chase == null || chase.Target == null) return;
            if (crash != null && boundTarget == chase.Target) return;
            // Hero car swapped (respawn/stage rebuild): move the
            // subscription instead of listening to the old car forever.
            if (crash != null) crash.Impacted -= OnImpact;
            boundTarget = chase.Target;
            crash = boundTarget.GetComponent<CrashResponseRelay>();
            if (crash != null) crash.Impacted += OnImpact;
        }

        private void OnImpact(float speed, Vector3 point)
        {
            // Gate at the source too, not only in LateUpdate, so a kick
            // queued under reduced motion cannot surface if the setting
            // is toggled off a frame later.
            impactKick = ImpactKick(speed, ReducedMotion);
        }

        private void OnDestroy()
        {
            if (crash != null) crash.Impacted -= OnImpact;
        }

        private sealed class Installer : MonoBehaviour
        {
            private float nextScan;

            private void Update()
            {
                // Persistent + throttled: the racing camera is destroyed
                // and rebuilt on every stage change.
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + 0.5f;
                foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                {
                    if (camera.GetComponent<ChaseCamera>() == null) continue;
                    if (camera.GetComponent<CameraImpactAccessibilityPass>() == null)
                        camera.gameObject.AddComponent<CameraImpactAccessibilityPass>();
                }
            }
        }
    }
}
