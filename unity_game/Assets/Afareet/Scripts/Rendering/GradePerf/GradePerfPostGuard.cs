using UnityEngine;

namespace Afareet.Rendering.GradePerf
{
    /// <summary>
    /// Runtime enforcer for PostOwnershipPolicy: exactly one post owner
    /// (AfareetPostFxPass) may grade a camera; the superseded
    /// AdvancedPostFxPass and duplicate owners are disabled so bloom/
    /// grading can never double-stack. Detection is by type name —
    /// Afareet.Rendering cannot reference the Vehicle assembly that
    /// hosts the owner. The guard never installs an owner and never
    /// touches grade values; it only disables stackers and logs once
    /// per camera when it had to act (clean cameras stay silent).
    /// Scans MainCamera-tagged cameras twice a second, matching the
    /// owner's own installer cadence; cost is negligible.
    /// </summary>
    public sealed class GradePerfPostGuard : MonoBehaviour
    {
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindFirstObjectByType<GradePerfPostGuard>() != null) return;
            var host = new GameObject("AFAREET POST OWNER GUARD");
            DontDestroyOnLoad(host);
            host.AddComponent<GradePerfPostGuard>();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                if (!camera.CompareTag("MainCamera")) continue;
                Enforce(camera);
            }
        }

        private static void Enforce(Camera camera)
        {
            var behaviours = camera.GetComponents<MonoBehaviour>();
            var owners = 0;
            var legacy = 0;
            foreach (var behaviour in behaviours)
            {
                if (behaviour == null) continue;
                var typeName = behaviour.GetType().Name;
                if (typeName == PostOwnershipPolicy.OwnerTypeName) owners++;
                else if (typeName == PostOwnershipPolicy.LegacyTypeName) legacy++;
            }

            var decision = PostOwnershipPolicy.Decide(owners, legacy);
            if (decision.IsClean || decision.OwnerMissing && legacy == 0)
                return; // nothing to disable; owner installer handles install

            var keptOwner = false;
            var disabled = 0;
            foreach (var behaviour in behaviours)
            {
                if (behaviour == null || !behaviour.enabled) continue;
                var typeName = behaviour.GetType().Name;
                if (typeName == PostOwnershipPolicy.LegacyTypeName)
                {
                    behaviour.enabled = false;
                    disabled++;
                }
                else if (typeName == PostOwnershipPolicy.OwnerTypeName)
                {
                    if (keptOwner)
                    {
                        behaviour.enabled = false;
                        disabled++;
                    }
                    else keptOwner = true;
                }
            }

            if (disabled > 0)
                Debug.Log(
                    "AFAREET_POST_OWNER_GUARD camera=" + camera.name +
                    " owners=" + owners + " legacy=" + legacy +
                    " disabled=" + disabled +
                    " owner=" + PostOwnershipPolicy.OwnerTypeName +
                    " verified=false");
        }
    }
}
