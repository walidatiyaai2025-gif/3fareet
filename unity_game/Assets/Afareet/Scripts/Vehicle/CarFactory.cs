using System.Collections.Generic;
using UnityEngine;
using Afareet.Vehicle.Handling;
using Afareet.World;

namespace Afareet.Vehicle
{
    public static class CarFactory
    {
        // Rival liveries: deep paint + emissive accent, one silhouette each
        // (coupe / muscle / wedge) so rivals read apart at speed and at
        // night, instead of three recolours of the same slab.
        private static readonly Color[] RivalPaints =
        {
            new Color(.52f, .03f, .20f), new Color(.60f, .20f, .015f), new Color(.02f, .40f, .16f)
        };
        private static readonly Color[] RivalAccents =
        {
            new Color(.05f, .75f, 1f), new Color(.55f, .05f, 1f), new Color(1f, .48f, .03f)
        };
        private static readonly ProceduralCarMeshBuilder.CarStyle[] RivalStyles =
        {
            ProceduralCarMeshBuilder.CarStyle.RivalCoupe,
            ProceduralCarMeshBuilder.CarStyle.RivalMuscle,
            ProceduralCarMeshBuilder.CarStyle.RivalWedge
        };

        public static ArcadeCarController CreatePlayer(Vector3 position, Quaternion rotation, Transform parent, ArcadeCarConfig config)
        {
            return CreatePlayer(position, rotation, parent, config, null);
        }

        /// <summary>
        /// Equipped-vehicle aware spawn (garage equip wiring): the boss
        /// unlock (djinn_spirit) gets its cyan spirit livery; any other or
        /// unknown id falls back to the starter hero livery. The root name
        /// keeps the PLAYER HERO prefix contract every pass matches on.
        /// </summary>
        public static ArcadeCarController CreatePlayer(
            Vector3 position, Quaternion rotation, Transform parent,
            ArcadeCarConfig config, string equippedVehicleId)
        {
            var spirit = equippedVehicleId == "djinn_spirit";
            // Hero scheme: deep violet paint lifted enough to read as
            // purple (not black) at night, with a true gold accent
            // instead of the old orange-yellow blocks.
            // Must match CarPresentationPolicy.FactoryHeroPaint or the
            // concept-paint swap silently never applies.
            var paint = spirit ? new Color(.015f, .28f, .36f) : new Color(.30f, .06f, .62f);
            var accent = spirit ? new Color(.02f, .82f, 1f) : new Color(1f, .72f, .18f);
            var car = Create("PLAYER HERO — AFAREET", position, rotation, paint, accent,
                ProceduralCarMeshBuilder.CarStyle.HeroCoupe, parent, config, true);
            car.AcceptsPlayerInput = true;

            // AAA handling activation: player drives on the arcade-sim
            // model by default. Authority follows the kill-switch pref
            // (pause HANDLING toggle); with it off the adapter observes
            // and the legacy controller forces drive, exactly as before.
            // Rivals intentionally keep the legacy controller (their AI
            // pace/nitro logic is tuned against it).
            var handling = car.gameObject.AddComponent<ArcadeHandlingAdapter>();
            handling.Configure(
                HandlingActivation.ProfileForEquippedVehicle(equippedVehicleId));
            handling.PhysicsAuthority = HandlingActivation.AuthorityEnabled;
            Debug.Log(
                "AFAREET_HANDLING_ACTIVE car=player class=" +
                handling.Profile.Class +
                " authority=" + handling.PhysicsAuthority +
                " topSpeed=" + handling.Profile.MaxSpeedMetersPerSecond.ToString("F1") +
                " verified=false");
            return car;
        }

        public static ArcadeCarController CreateRival(int index, Vector3 position, Quaternion rotation, Transform parent, ArcadeCarConfig config)
        {
            var variant = ((index % RivalPaints.Length) + RivalPaints.Length) % RivalPaints.Length;
            return Create($"RIVAL {index + 1}", position, rotation,
                RivalPaints[variant], RivalAccents[variant], RivalStyles[variant],
                parent, config, false);
        }

        private static ArcadeCarController Create(
            string name, Vector3 position, Quaternion rotation, Color paint, Color accent,
            ProceduralCarMeshBuilder.CarStyle style, Transform parent, ArcadeCarConfig config, bool isHero)
        {
            var root = new GameObject(name);
            // Built-in Player tag: QA diagnostics heartbeat resolves the
            // player by tag; rivals stay Untagged so it is unambiguous.
            if (isHero) root.tag = "Player";
            root.transform.SetParent(parent);
            root.transform.SetPositionAndRotation(position, rotation);
            var body = root.AddComponent<Rigidbody>();
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(1.9f, 1.05f, 4.1f);
            collider.center = new Vector3(0f, .62f, 0f);

            // Sprung body parts live under BodyVisual so the grounding
            // presentation can roll/pitch/heave them relative to the planted
            // wheels without touching the physics root. The body itself is
            // one authored procedural mesh per LOD (lofted panels,
            // glasshouse + interior, fascia, lamps, spoiler) — see
            // ProceduralCarMeshBuilder. Naming contract is unchanged:
            // BodyVisual/Body is LOD0, Body_LOD1/Body_LOD2 sit beside it;
            // WheelPivot FL/FR/RL/RR > WheelSpin > Wheel (+ _LOD1/_LOD2).
            var bodyVisual = new GameObject("BodyVisual");
            bodyVisual.transform.SetParent(root.transform, false);
            var bodyMaterials = BodyMaterials(paint, accent, isHero);
            var lodRenderers = new List<Renderer>[3];
            for (var lod = 0; lod < 3; lod++) lodRenderers[lod] = new List<Renderer>();
            for (var lod = 0; lod < 3; lod++)
            {
                var bodyMesh = new GameObject(lod == 0 ? "Body" : $"Body_LOD{lod}");
                bodyMesh.transform.SetParent(bodyVisual.transform, false);
                bodyMesh.AddComponent<MeshFilter>().sharedMesh =
                    ProceduralCarMeshBuilder.BodyMesh(style, (ProceduralCarMeshBuilder.CarLod)lod);
                var renderer = bodyMesh.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = bodyMaterials;
                lodRenderers[lod].Add(renderer);
            }

            for (var side = -1; side <= 1; side += 2)
            for (var axle = -1; axle <= 1; axle += 2)
                CreateWheel(root.transform, side, axle, accent, isHero, lodRenderers);

            // One LODGroup drives body + all four wheels together so a car
            // never mixes a High body with Low wheels. Screen-height
            // transitions: hero stays LOD0 in chase view, rivals step down
            // as they pull away, cull only when truly tiny.
            var lodGroup = root.AddComponent<LODGroup>();
            lodGroup.SetLODs(new[]
            {
                new LOD(.22f, lodRenderers[0].ToArray()),
                new LOD(.09f, lodRenderers[1].ToArray()),
                new LOD(.015f, lodRenderers[2].ToArray()),
            });
            lodGroup.RecalculateBounds();

            var underglow = new GameObject("Spirit Underglow").AddComponent<Light>();
            underglow.transform.SetParent(root.transform, false);
            underglow.transform.localPosition = new Vector3(0f, .15f, 0f);
            underglow.type = LightType.Point;
            // G95: subtle violet wash only — the soft ground pool quad
            // (CarPresentationRig) carries the visible underglow; a hot
            // point light read as a neon blob/orb in device screenshots.
            underglow.color = isHero ? new Color(.45f, .18f, 1f) : accent;
            underglow.range = isHero ? 3.6f : 2.8f;
            underglow.intensity = isHero ? 1.1f : 0.6f;
            // U3D-LGT-002 budget truth: only the hero underglow (and nitro
            // glow) may compete for per-pixel slots; rival underglows are
            // vertex accents so the practical-light cap stays honest.
            if (!isHero) underglow.renderMode = LightRenderMode.ForceVertex;

            if (isHero)
            {
                // Headlight glow pools (vertex lights, same budget class as
                // the signature pass) so the emissive lamps throw light on
                // the road ahead instead of floating on the nose.
                CreateAccentLight(bodyVisual.transform, "Left Spirit Lamp",
                    new Vector3(-.56f, .62f, 2.25f), accent);
                CreateAccentLight(bodyVisual.transform, "Right Spirit Lamp",
                    new Vector3(.56f, .62f, 2.25f), accent);
            }

            CreateTrail(root.transform, new Vector3(-.62f, .2f, -1.9f), accent, isHero);
            CreateTrail(root.transform, new Vector3(.62f, .2f, -1.9f), accent, isHero);
            _ = body;
            var controller = root.AddComponent<ArcadeCarController>();
            controller.Configure(config);
            root.AddComponent<VehicleGroundingPresentation>().Configure(config);
            if (isHero) root.AddComponent<HeroCarVfx>();
            return controller;
        }

        /// <summary>Shared cached materials per submesh from the AAA
        /// material library (clearcoat vertex-colour paint, transparent
        /// tinted glass, matte interior, bright trim). Sized by the
        /// builder's submesh count, so the 6-slot body and the AAA
        /// 8-slot body (interior + bright trim) both work unchanged.</summary>
        private static Material[] BodyMaterials(Color paint, Color accent, bool isHero) =>
            MaterialLibrary.CarBodySet(paint, accent, isHero,
                ProceduralCarMeshBuilder.BodySubmeshCount);

        private static void CreateWheel(
            Transform root, int side, int axle, Color accent, bool isHero,
            List<Renderer>[] lodRenderers)
        {
            // Pivot yaws for steering (front axle), WheelSpin child rolls with
            // travel speed; the spoked wheel mesh shares the spin so tire,
            // rim and hub never separate.
            var pivot = new GameObject($"WheelPivot {(axle > 0 ? "F" : "R")}{(side < 0 ? "L" : "R")}");
            pivot.transform.SetParent(root, false);
            pivot.transform.localPosition = new Vector3(side * 1.02f, .38f, axle * 1.35f);
            var spin = new GameObject("WheelSpin");
            spin.transform.SetParent(pivot.transform, false);

            var wheelMaterials = MaterialLibrary.CarWheelSet(accent, isHero,
                ProceduralCarMeshBuilder.WheelSubmeshCount);
            for (var lod = 0; lod < 3; lod++)
            {
                var wheel = new GameObject(lod == 0 ? "Wheel" : $"Wheel_LOD{lod}");
                wheel.transform.SetParent(spin.transform, false);
                // Mesh outer face is +X; flip it outward on the left side.
                if (side < 0) wheel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                wheel.AddComponent<MeshFilter>().sharedMesh =
                    ProceduralCarMeshBuilder.WheelMesh((ProceduralCarMeshBuilder.CarLod)lod);
                var renderer = wheel.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = wheelMaterials;
                lodRenderers[lod].Add(renderer);
            }
        }

        private static void CreateAccentLight(Transform root, string name, Vector3 localPosition, Color color)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = localPosition;
            light.type = LightType.Point;
            light.color = color;
            light.range = 3.4f;
            light.intensity = 2.2f;
            light.renderMode = LightRenderMode.ForceVertex;
        }

        private static void CreateTrail(Transform parent, Vector3 position, Color color, bool isHero)
        {
            var trail = new GameObject("Spirit Trail").AddComponent<TrailRenderer>();
            trail.transform.SetParent(parent, false);
            trail.transform.localPosition = position;
            // Defect fix: was time .55 / width .24-.18 / alpha 1 with the
            // accent in BOTH material and vertex colour (additive shader
            // multiplies them) — solid neon ribbons. Now short, narrow,
            // desaturated, single-strength alpha (policy-capped).
            trail.time = isHero
                ? Presentation.CarPresentationPolicy.HeroTrailTime
                : Presentation.CarPresentationPolicy.RivalTrailTime;
            trail.startWidth = isHero
                ? Presentation.CarPresentationPolicy.HeroTrailWidth
                : Presentation.CarPresentationPolicy.RivalTrailWidth;
            trail.endWidth = 0f;
            trail.minVertexDistance = .08f;
            var tint = Color.Lerp(color, Color.white, .25f);
            tint.a = isHero
                ? Presentation.CarPresentationPolicy.HeroTrailAlpha
                : Presentation.CarPresentationPolicy.RivalTrailAlpha;
            trail.material = RuntimeMaterials.Trail(Color.white);
            trail.startColor = tint;
            trail.endColor = new Color(tint.r, tint.g, tint.b, 0f);
            trail.emitting = false;
        }
    }
}
