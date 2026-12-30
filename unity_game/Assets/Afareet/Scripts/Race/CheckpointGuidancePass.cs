using Afareet.Vehicle;
using UnityEngine;

namespace Afareet.Race
{
    /// <summary>
    /// Pure heading math for the checkpoint guidance arrow.
    /// </summary>
    public static class GuidanceArrowPolicy
    {
        /// <summary>World yaw (degrees) pointing from the car toward the target gate.</summary>
        public static float TargetYawDegrees(Vector3 from, Vector3 target)
        {
            var delta = target - from;
            delta.y = 0f;
            if (delta.sqrMagnitude <= 0.0001f)
                return 0f;
            return Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Arrow scale by distance: prominent when the gate is far, shrinking
        /// as the player arrives so it never hides the gate itself.
        /// </summary>
        public static float ScaleForDistance(float distanceMeters)
        {
            if (distanceMeters <= 8f) return 0.55f;
            if (distanceMeters >= 60f) return 1.25f;
            return Mathf.Lerp(0.55f, 1.25f, (distanceMeters - 8f) / 52f);
        }
    }

    /// <summary>
    /// Floating gold chevron above the player car, always yawed toward the
    /// next checkpoint gate. There was previously no guidance at all, so a
    /// spun-out or wall-stuck player had no indication of which way the race
    /// went. Self-booting like the other runtime passes; touches no HUD.
    /// </summary>
    public sealed class CheckpointGuidancePass : MonoBehaviour
    {
        private RaceDirector director;
        private ArcadeCarController player;
        private Transform arrow;
        private float nextScan;
        private float displayedYaw;
        private bool hasYaw;
        private bool arrowUnavailable;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<CheckpointGuidancePass>() != null) return;
            var host = new GameObject("AFAREET CHECKPOINT GUIDANCE PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<CheckpointGuidancePass>();
        }

        private void Update()
        {
            if (director == null || player == null)
            {
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + .5f;
                director = FindFirstObjectByType<RaceDirector>();
                var tagged = GameObject.FindGameObjectWithTag("Player");
                player = tagged != null ? tagged.GetComponent<ArcadeCarController>() : null;
                if (director == null || player == null)
                {
                    SetArrowVisible(false);
                    return;
                }
            }

            if (!director.TryGetPlayerGuidanceTarget(out var target) ||
                director.Phase != RaceRoundPhase.Racing)
            {
                SetArrowVisible(false);
                hasYaw = false;
                return;
            }

            EnsureArrow();
            var origin = player.transform.position;
            var targetYaw = GuidanceArrowPolicy.TargetYawDegrees(origin, target);
            // Smooth the swing so checkpoint changes read as a sweep, not a snap.
            displayedYaw = hasYaw
                ? Mathf.LerpAngle(displayedYaw, targetYaw, 1f - Mathf.Exp(-6f * Time.deltaTime))
                : targetYaw;
            hasYaw = true;

            var distance = Vector3.Distance(
                new Vector3(origin.x, 0f, origin.z),
                new Vector3(target.x, 0f, target.z));
            var bob = Mathf.Sin(Time.time * 3.2f) * .12f;
            arrow.position = origin + Vector3.up * (3.1f + bob);
            arrow.rotation = Quaternion.Euler(0f, displayedYaw, 0f);
            var scale = GuidanceArrowPolicy.ScaleForDistance(distance);
            arrow.localScale = new Vector3(scale, scale, scale);
            SetArrowVisible(true);
        }

        private void EnsureArrow()
        {
            if (arrow != null || arrowUnavailable) return;

            var root = new GameObject("Checkpoint Guidance Arrow");
            root.transform.SetParent(transform, false);

            // Sprites/Default is a built-in shader: if it is ever stripped
            // from the player build Shader.Find returns null and
            // new Material(null) throws. Fall back to the Resources
            // soft-particle shader (always included, same _Color/_MainTex
            // contract), and skip the arrow entirely if both are missing.
            var shader = Shader.Find("Sprites/Default")
                ?? Resources.Load<Shader>("AfareetSoftParticle");
            if (shader == null)
            {
                arrowUnavailable = true;
                Destroy(root);
                return;
            }
            var material = new Material(shader) { color = new Color(1f, .72f, .08f, .95f) };

            // Two angled bars forming a forward chevron (>) in plan view.
            CreateBar(root.transform, material, new Vector3(-.42f, 0f, .18f), 42f);
            CreateBar(root.transform, material, new Vector3(.42f, 0f, .18f), -42f);

            arrow = root.transform;
        }

        private static void CreateBar(Transform parent, Material material, Vector3 localPosition, float yawDegrees)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = "Guidance Chevron Bar";
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = localPosition;
            bar.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            bar.transform.localScale = new Vector3(.28f, .14f, 1.15f);
            var collider = bar.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            bar.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private void SetArrowVisible(bool visible)
        {
            if (arrow != null && arrow.gameObject.activeSelf != visible)
                arrow.gameObject.SetActive(visible);
        }
    }
}
