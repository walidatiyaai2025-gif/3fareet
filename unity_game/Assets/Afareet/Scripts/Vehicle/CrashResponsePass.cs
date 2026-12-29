using System;
using Afareet.Vehicle.Handling;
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
        // Post-impact angular caps: a hit may yaw-shove the car, but
        // pitch/roll spin is what flips it unrecoverably (Q2 §3).
        private const float MaxPostImpactYawRadiansPerSecond = 1.4f;
        private const float PitchRollAngularRetention = 0.25f;
        private const float MaxPostImpactUpwardSpeed = 2f;
        private const float ScrapeEventIntervalSeconds = 0.06f;
        private const float MaxSeparationNudgeMeters = 0.1f;

        private Rigidbody body;
        private float lastImpactAt = -10f;
        private float lastScrapeAt = -10f;
        private float flipSeconds;
        private bool flipRecoveryPending;

        // Velocity captured in FixedUpdate, i.e. BEFORE the physics solver
        // removes the into-wall component. Resolving an impact from the
        // post-solve velocity (the old behaviour) left ~0 m/s on any steep
        // hit, which is why speed kept dropping to 0 in the trial video.
        private Vector3 preStepVelocity;

        public event Action<float, Vector3> Impacted;
        /// <summary>Sparks hook: (sparkIntensity 0..1, contact point).
        /// Fires for scrapes/grazes that never reach the Impacted
        /// threshold, and repeatedly during a sustained scrape.
        /// Integration: PooledVehicleVfxPass (not edited here) should
        /// subscribe alongside Impacted to emit scrape sparks.</summary>
        public event Action<float, Vector3> Scraped;
        public float LastImpactSpeed { get; private set; }
        public ImpactKind LastImpactKind { get; private set; }
        public float LastSparkIntensity { get; private set; }

        private void Awake() => body = GetComponent<Rigidbody>();

        private void FixedUpdate()
        {
            if (body == null) return;
            preStepVelocity = body.linearVelocity;

            // Flip recovery: only the player hero (has the checkpoint
            // tracker) teleports via ResetToSpawn; rivals keep their
            // own reset path and must not be sent to a spawn point.
            if (GetComponent<LastCheckpointTracker>() == null) return;
            var speedKph = new Vector2(body.linearVelocity.x, body.linearVelocity.z)
                .magnitude * 3.6f;
            flipSeconds = VehicleRecoveryPolicy.AdvanceFlipTimer(
                flipSeconds,
                Vector3.Dot(transform.up, Vector3.up),
                speedKph,
                Time.fixedDeltaTime);
            if (VehicleRecoveryPolicy.ShouldAutoRecoverFromFlip(flipSeconds))
            {
                flipSeconds = 0f;
                flipRecoveryPending = true;
            }
        }

        private void Update()
        {
            if (!flipRecoveryPending) return;
            flipRecoveryPending = false;
            // Outside the physics step: teleporting a Rigidbody from
            // FixedUpdate/collision callbacks fights the solver.
            GetComponent<ArcadeCarController>()?.ResetToSpawn();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (body == null || collision.contactCount == 0) return;
            var impactSpeed = collision.relativeVelocity.magnitude;

            // Most-opposing contact, not contact 0: in a corner/wedge
            // the first contact may be the glancing one.
            var contact = MostOpposingContact(collision, preStepVelocity);
            var target = TargetKindFor(collision, out var otherBody);
            var classification = ImpactClassificationPolicy.Classify(
                preStepVelocity.x, preStepVelocity.z,
                contact.normal.x, contact.normal.z, target);
            LastImpactKind = classification.Kind;
            LastSparkIntensity = classification.SparkIntensity;

            if (target == ImpactTargetKind.Wall)
            {
                var resolved = CollisionSlidePolicy.ResolveImpact(
                    preStepVelocity.x, preStepVelocity.z,
                    contact.normal.x, contact.normal.z,
                    transform.forward.x, transform.forward.z);
                if (resolved.Applied)
                    ApplySelfVelocity(resolved.VelocityX, resolved.VelocityZ);
            }
            else if (OwnsVehicleResolution(collision))
            {
                // Car-to-car / traffic: relative-velocity shove, split
                // impulse, capped other-car delta. Exactly one relay
                // of the pair resolves it, or both would rewrite both
                // velocities from stale pre-step values.
                var otherVelocity = otherBody != null
                    ? otherBody.linearVelocity : Vector3.zero;
                var resolved = CollisionSlidePolicy.ResolveVehicleImpact(
                    preStepVelocity.x, preStepVelocity.z,
                    otherVelocity.x, otherVelocity.z,
                    contact.normal.x, contact.normal.z,
                    transform.forward.x, transform.forward.z,
                    target == ImpactTargetKind.TrafficVehicle);
                if (resolved.Applied)
                {
                    ApplySelfVelocity(resolved.SelfVelocityX, resolved.SelfVelocityZ);
                    if (otherBody != null && !otherBody.isKinematic)
                    {
                        otherBody.linearVelocity = new Vector3(
                            resolved.OtherVelocityX,
                            Mathf.Min(otherBody.linearVelocity.y,
                                MaxPostImpactUpwardSpeed),
                            resolved.OtherVelocityZ);
                        CapAngularVelocity(otherBody);
                    }
                    SeparateFrom(contact, otherBody);
                }
            }

            if (classification.ShouldEmitSparks)
                EmitScrape(classification.SparkIntensity, contact.point);

            if (impactSpeed < 7f || Time.time - lastImpactAt < .08f) return;
            lastImpactAt = Time.time;
            LastImpactSpeed = impactSpeed;
            Impacted?.Invoke(impactSpeed, contact.point);
        }

        private void OnCollisionStay(Collision collision)
        {
            // Sustained wall/car contact: keep sliding along the surface
            // instead of friction-locking. Resolve against up to four
            // contacts sequentially so a corner wedge cannot push the
            // car back into the second wall.
            if (body == null || collision.contactCount == 0) return;
            var velocity = body.linearVelocity;
            var applied = false;
            var count = Mathf.Min(collision.contactCount, 4);
            for (var i = 0; i < count; i++)
            {
                var contact = collision.GetContact(i);
                var resolved = CollisionSlidePolicy.ResolveScrape(
                    velocity.x, velocity.z,
                    contact.normal.x, contact.normal.z,
                    Time.fixedDeltaTime);
                if (!resolved.Applied) continue;
                velocity = new Vector3(
                    resolved.VelocityX, velocity.y, resolved.VelocityZ);
                applied = true;
            }
            if (!applied) return;
            body.linearVelocity = velocity;

            // Sustained scrape sparks, throttled, scaled by slide speed.
            var slideSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            if (slideSpeed > 8f)
            {
                var spark = Mathf.Clamp01(slideSpeed / 45f);
                LastSparkIntensity = spark;
                EmitScrape(spark, collision.GetContact(0).point);
            }
        }

        private void EmitScrape(float sparkIntensity, Vector3 point)
        {
            if (Time.time - lastScrapeAt < ScrapeEventIntervalSeconds) return;
            lastScrapeAt = Time.time;
            Scraped?.Invoke(sparkIntensity, point);
        }

        private void ApplySelfVelocity(float velocityX, float velocityZ)
        {
            body.linearVelocity = new Vector3(
                velocityX,
                Mathf.Min(body.linearVelocity.y, MaxPostImpactUpwardSpeed),
                velocityZ);
            CapAngularVelocity(body);
        }

        private static void CapAngularVelocity(Rigidbody target)
        {
            var angular = target.angularVelocity;
            var yaw = Mathf.Clamp(
                angular.y,
                -MaxPostImpactYawRadiansPerSecond,
                MaxPostImpactYawRadiansPerSecond);
            target.angularVelocity = new Vector3(
                angular.x * PitchRollAngularRetention,
                yaw,
                angular.z * PitchRollAngularRetention);
        }

        private void SeparateFrom(ContactPoint contact, Rigidbody otherBody)
        {
            // contact.separation is negative when penetrating. Nudge
            // out by at most a few cm (split with the other car) so
            // the pair does not stay interpenetrating and re-trigger.
            if (contact.separation >= 0f) return;
            var nudge = Mathf.Min(-contact.separation, MaxSeparationNudgeMeters);
            var normal = contact.normal;
            normal.y = 0f;
            if (normal.sqrMagnitude <= 0.0001f) return;
            normal.Normalize();
            var share = otherBody != null && !otherBody.isKinematic ? 0.5f : 1f;
            body.position += normal * (nudge * share);
            if (otherBody != null && !otherBody.isKinematic)
                otherBody.position -= normal * (nudge * (1f - share));
        }

        private static ContactPoint MostOpposingContact(
            Collision collision, Vector3 velocity)
        {
            var best = collision.GetContact(0);
            var bestDot = Vector3.Dot(velocity, best.normal);
            for (var i = 1; i < collision.contactCount; i++)
            {
                var candidate = collision.GetContact(i);
                var dot = Vector3.Dot(velocity, candidate.normal);
                if (dot >= bestDot) continue;
                best = candidate;
                bestDot = dot;
            }
            return best;
        }

        private ImpactTargetKind TargetKindFor(
            Collision collision, out Rigidbody otherBody)
        {
            otherBody = collision.rigidbody;
            if (otherBody == null)
            {
                // Traffic cars are currently visual-only (no colliders),
                // but if a traffic/parked collider exists without a
                // Rigidbody it is still solid-but-forgiving, not a wall.
                var name = collision.gameObject.name;
                return name.IndexOf("TRAFFIC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       name.IndexOf("PARKED", StringComparison.OrdinalIgnoreCase) >= 0
                    ? ImpactTargetKind.TrafficVehicle
                    : ImpactTargetKind.Wall;
            }
            return otherBody.GetComponent<ArcadeCarController>() != null
                ? ImpactTargetKind.RivalVehicle
                : ImpactTargetKind.TrafficVehicle;
        }

        private bool OwnsVehicleResolution(Collision collision)
        {
            var otherRelay = collision.rigidbody != null
                ? collision.rigidbody.GetComponent<CrashResponseRelay>()
                : null;
            return otherRelay == null ||
                   GetInstanceID() < otherRelay.GetInstanceID();
        }
    }
}
