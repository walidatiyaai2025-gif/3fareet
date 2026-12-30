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
        private const int MaxContacts = 8;

        private Rigidbody body;
        private ArcadeCarController controller;
        private float lastImpactAt = -10f;

        // Velocity captured in FixedUpdate, i.e. BEFORE the physics solver
        // removes the into-wall component. Resolving an impact from the
        // post-solve velocity (the old behaviour) left ~0 m/s on any steep
        // hit, which is why speed kept dropping to 000 in the playtest video.
        private Vector3 preStepVelocity;

        private readonly float[] contactNormalsX = new float[MaxContacts];
        private readonly float[] contactNormalsZ = new float[MaxContacts];

        public event Action<float, Vector3> Impacted;
        public float LastImpactSpeed { get; private set; }

        /// <summary>
        /// Most recent aggregated planar contact normal (away from the
        /// obstacle) and when it was seen. ArcadeCarController reads this
        /// for anti-wedge detection; freshness is AntiWedgePolicy's call.
        /// </summary>
        public Vector3 LastContactNormal { get; private set; }
        public float LastContactAtTime { get; private set; } = -100f;
        public bool HasFreshContact =>
            Time.time - LastContactAtTime <= AntiWedgePolicy.ContactFreshSeconds;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            controller = GetComponent<ArcadeCarController>();
        }

        private void FixedUpdate()
        {
            if (body != null)
                preStepVelocity = body.linearVelocity;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision.contactCount == 0) return;
            if (!TryAggregatePlanarNormal(collision, out var normalX, out var normalZ))
                return;
            RecordContact(normalX, normalZ);

            // Ghosting after respawn: no slide response, no impact event.
            if (controller != null && controller.IsGhosting)
                return;

            var steer = controller != null ? controller.CurrentSteerInput : 0f;
            var resolved = CollisionSlidePolicy.ResolveImpact(
                preStepVelocity.x, preStepVelocity.z,
                normalX, normalZ,
                transform.forward.x, transform.forward.z,
                steer);
            if (resolved.Applied)
            {
                body.linearVelocity = new Vector3(
                    resolved.VelocityX, body.linearVelocity.y, resolved.VelocityZ);
                body.angularVelocity *= 0.55f;
            }

            var impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed < 7f || Time.time - lastImpactAt < .08f) return;
            lastImpactAt = Time.time;
            LastImpactSpeed = impactSpeed;
            Impacted?.Invoke(impactSpeed, collision.GetContact(0).point);
        }

        private void OnCollisionStay(Collision collision)
        {
            // Sustained wall/car contact: keep sliding along the surface
            // instead of friction-locking, with separation/pushback from
            // CollisionSlidePolicy.ResolveScrape. All planar contacts are
            // aggregated so a corner wedge pushes out along the bisector.
            if (collision.contactCount == 0) return;
            if (!TryAggregatePlanarNormal(collision, out var normalX, out var normalZ))
                return;
            RecordContact(normalX, normalZ);

            if (controller != null && controller.IsGhosting)
                return;

            var velocity = body.linearVelocity;
            var resolved = CollisionSlidePolicy.ResolveScrape(
                velocity.x, velocity.z, normalX, normalZ);
            if (resolved.Applied)
                body.linearVelocity = new Vector3(resolved.VelocityX, velocity.y, resolved.VelocityZ);
        }

        private void RecordContact(float normalX, float normalZ)
        {
            LastContactNormal = new Vector3(normalX, 0f, normalZ);
            LastContactAtTime = Time.time;
        }

        /// <summary>
        /// Aggregate every mostly-horizontal contact normal (walls, buildings,
        /// guide barriers, other cars). Ground contacts (|normal.y| large)
        /// are excluded so driving on the road never reads as a wall scrape.
        /// </summary>
        private bool TryAggregatePlanarNormal(
            Collision collision, out float normalX, out float normalZ)
        {
            var count = 0;
            var contacts = Math.Min(collision.contactCount, MaxContacts);
            for (var i = 0; i < contacts; i++)
            {
                var normal = collision.GetContact(i).normal;
                if (Mathf.Abs(normal.y) > 0.7f)
                    continue;
                contactNormalsX[count] = normal.x;
                contactNormalsZ[count] = normal.z;
                count++;
            }

            return CollisionSlidePolicy.AggregateNormal(
                contactNormalsX, contactNormalsZ, count, out normalX, out normalZ);
        }
    }
}
