using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Self-installing haptics pass, same pattern as CrashResponsePass:
    /// scans for the player car and attaches a relay. No scene wiring,
    /// no edits to the car controller, so parallel AAA work merges clean.
    /// Only the player car (AcceptsPlayerInput) ever vibrates the phone.
    /// </summary>
    public sealed class HapticsPass : MonoBehaviour
    {
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<HapticsPass>() != null) return;
            var host = new GameObject("AFAREET HAPTICS PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<HapticsPass>();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;

            var cars = FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None);
            foreach (var car in cars)
            {
                // Player only: a relay on a rival is dead weight, and
                // its OnDisable would cancel the player's vibration
                // when the rival despawns. A car that becomes the
                // player later is picked up by the next scan.
                if (!car.AcceptsPlayerInput) continue;
                if (car.GetComponent<HapticsRelay>() == null)
                    car.gameObject.AddComponent<HapticsRelay>();
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) Haptics.Cancel();
        }
    }

    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(ArcadeCarController))]
    public sealed class HapticsRelay : MonoBehaviour
    {
        private ArcadeCarController car;
        private Rigidbody body;

        private bool wasGrounded = true;
        private float airTime;
        private float peakFallSpeed;
        private float previousVerticalVelocity;
        private float previousLateralVelocity;
        private ArcadeSurfaceKind previousSurface = ArcadeSurfaceKind.Asphalt;
        private bool nitroWasActive;
        private float nextNearMissScan;
        private ArcadeCarController[] nearMissOthers;
        private float nextNearMissOthersScan;
        private readonly Dictionary<ulong, float> nearMissCooldownUntil =
            new Dictionary<ulong, float>();

        private bool IsPlayer => car != null && car.AcceptsPlayerInput;

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            body = GetComponent<Rigidbody>();
        }

        private void FixedUpdate()
        {
            if (!IsPlayer || body == null) return;

            var dt = Time.fixedDeltaTime;
            var velocity = body.linearVelocity;
            var localVelocity = transform.InverseTransformDirection(velocity);
            var speedKph = Mathf.Abs(car.SpeedKph);
            var grounded = car.IsGrounded;

            // Landing: airborne -> grounded with real fall speed / air time.
            var justLanded = false;
            if (!grounded)
            {
                airTime += dt;
                peakFallSpeed = Mathf.Max(peakFallSpeed, -velocity.y);
            }
            else if (!wasGrounded)
            {
                justLanded = true;
                Haptics.Landing(Mathf.Max(peakFallSpeed, -previousVerticalVelocity), airTime);
                airTime = 0f;
                peakFallSpeed = 0f;
            }
            wasGrounded = grounded;

            if (grounded)
            {
                // Speed bump / undulation: sharp vertical acceleration
                // while grounded (suspension proxy; no wheel colliders).
                // Skipped on the landing frame, whose vertical-velocity
                // step is the landing itself, not a bump on top of it.
                if (!justLanded)
                {
                    var verticalAccel = (velocity.y - previousVerticalVelocity) / dt;
                    Haptics.Bump(verticalAccel, speedKph);
                }

                // Kerb strike: sudden lateral velocity change on ground.
                var lateralDelta = localVelocity.x - previousLateralVelocity;
                if (Mathf.Abs(lateralDelta) > 1.2f && speedKph > 25f)
                    Haptics.KerbStrike(lateralDelta);

                // Surface feel: continuous rumble off-road/sand, faint on
                // slippery, one thump entering a boost pad.
                var surface = car.CurrentSurface;
                if (surface == ArcadeSurfaceKind.Boost
                    && previousSurface != ArcadeSurfaceKind.Boost)
                    Haptics.SurfaceRumble(surface, speedKph);
                else if (surface == ArcadeSurfaceKind.OffRoad
                         || surface == ArcadeSurfaceKind.Slippery)
                    Haptics.SurfaceRumble(surface, speedKph);
                previousSurface = surface;

                if (car.IsDrifting)
                    Haptics.DriftScrub(localVelocity.x, speedKph);
            }

            // Nitro: strong pulse on activation edge, low sustain pulses.
            var nitroActive = car.NitroActive;
            if (nitroActive && !nitroWasActive)
                Haptics.NitroPulse(activationEdge: true);
            else if (nitroActive)
                Haptics.NitroPulse(activationEdge: false);
            nitroWasActive = nitroActive;

            previousVerticalVelocity = velocity.y;
            previousLateralVelocity = localVelocity.x;

            ScanNearMiss(velocity);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsPlayer) return;
            // Closing speed along the contact normal reads as impact;
            // pure tangential grazes route to scrape (OnCollisionStay)
            // instead of also firing a crash thump.
            var impact = collision.contactCount > 0
                ? Mathf.Abs(Vector3.Dot(
                    collision.relativeVelocity,
                    collision.GetContact(0).normal))
                : collision.relativeVelocity.magnitude;
            Haptics.Crash(impact);
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!IsPlayer || collision.contactCount == 0) return;
            var normal = collision.GetContact(0).normal;
            var velocity = body.linearVelocity;
            var tangential = velocity - Vector3.Project(velocity, normal);
            Haptics.WallScrape(tangential.magnitude);
        }

        private void ScanNearMiss(Vector3 ownVelocity)
        {
            if (Time.unscaledTime < nextNearMissScan) return;
            nextNearMissScan = Time.unscaledTime + 0.1f;
            if (ownVelocity.magnitude < 11f) return; // ~40 kph floor

            // Cache the field: FindObjectsByType every 0.1 s allocates;
            // a 1 s refresh still catches respawns/stage teardown, and
            // destroyed entries read as null below.
            if (nearMissOthers == null ||
                Time.unscaledTime >= nextNearMissOthersScan)
            {
                nextNearMissOthersScan = Time.unscaledTime + 1f;
                nearMissOthers = FindObjectsByType<ArcadeCarController>(
                    FindObjectsSortMode.None);
            }
            foreach (var other in nearMissOthers)
            {
                if (other == null || other == car) continue;
                var offset = other.transform.position - transform.position;
                var distance = offset.magnitude;
                if (distance < 2.0f || distance > 5.0f) continue;

                var otherBody = other.GetComponent<Rigidbody>();
                if (otherBody == null) continue;
                var relativeSpeed = (ownVelocity - otherBody.linearVelocity).magnitude;
                if (relativeSpeed < 8f) continue;

                // Passing, not approaching head-on or following: the other
                // car must be roughly alongside.
                var alongside = Mathf.Abs(Vector3.Dot(offset.normalized, transform.forward));
                if (alongside > 0.72f) continue;

                var id = EntityId.ToULong(other.GetEntityId());
                if (nearMissCooldownUntil.TryGetValue(id, out var until)
                    && Time.unscaledTime < until)
                    continue;
                nearMissCooldownUntil[id] = Time.unscaledTime + 2.5f;
                Haptics.NearMiss(distance, relativeSpeed);
            }
        }

        private void OnDisable()
        {
            // Only the player's relay may cancel: disabling any other
            // car must never kill a live player pattern.
            if (IsPlayer) Haptics.Cancel();
        }
    }
}
