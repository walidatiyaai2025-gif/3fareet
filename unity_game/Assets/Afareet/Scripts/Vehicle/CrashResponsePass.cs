using System;
using UnityEngine;

namespace Afareet.Vehicle
{
    public sealed class CrashResponsePass : MonoBehaviour
    {
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<CrashResponsePass>() != null) return;
            var host = new GameObject("AFAREET CRASH RESPONSE PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<CrashResponsePass>();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;

            var cars = FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None);
            foreach (var car in cars)
            {
                if (car.GetComponent<CrashResponseRelay>() == null)
                    car.gameObject.AddComponent<CrashResponseRelay>();
            }
        }
    }

    [RequireComponent(typeof(Rigidbody))]
    public sealed class CrashResponseRelay : MonoBehaviour
    {
        private Rigidbody body;
        private float lastImpactAt = -10f;

        // Velocity captured in FixedUpdate, i.e. BEFORE the physics solver
        // removes the into-wall component. Resolving an impact from the
        // post-solve velocity (the old behaviour) left ~0 m/s on any steep
        // hit, which is why speed kept dropping to 0 in the trial video.
        private Vector3 preStepVelocity;

        public event Action<float, Vector3> Impacted;
        public float LastImpactSpeed { get; private set; }

        private void Awake() => body = GetComponent<Rigidbody>();

        private void FixedUpdate()
        {
            if (body != null)
                preStepVelocity = body.linearVelocity;
        }

        private void OnCollisionEnter(Collision collision)
        {
            var impactSpeed = collision.relativeVelocity.magnitude;
            if (collision.contactCount == 0) return;

            var contact = collision.GetContact(0);
            var resolved = CollisionSlidePolicy.ResolveImpact(
                preStepVelocity.x, preStepVelocity.z,
                contact.normal.x, contact.normal.z,
                transform.forward.x, transform.forward.z);
            if (resolved.Applied)
            {
                body.linearVelocity = new Vector3(
                    resolved.VelocityX, body.linearVelocity.y, resolved.VelocityZ);
                body.angularVelocity *= 0.55f;
            }

            if (impactSpeed < 7f || Time.time - lastImpactAt < .08f) return;
            lastImpactAt = Time.time;
            LastImpactSpeed = impactSpeed;
            Impacted?.Invoke(impactSpeed, contact.point);
        }

        private void OnCollisionStay(Collision collision)
        {
            // Sustained wall/car contact: keep sliding along the surface
            // instead of friction-locking. Only the into-surface component is
            // stripped; tangential speed is preserved.
            if (collision.contactCount == 0) return;
            var contact = collision.GetContact(0);
            var velocity = body.linearVelocity;
            var resolved = CollisionSlidePolicy.ResolveScrape(
                velocity.x, velocity.z, contact.normal.x, contact.normal.z);
            if (resolved.Applied)
                body.linearVelocity = new Vector3(resolved.VelocityX, velocity.y, resolved.VelocityZ);
        }
    }
}
