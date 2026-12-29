using UnityEngine;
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
            var paint = spirit ? new Color(.015f, .28f, .36f) : new Color(.15f, .015f, .36f);
            var accent = spirit ? new Color(.02f, .82f, 1f) : new Color(1f, .48f, .035f);
            var car = Create("PLAYER HERO — AFAREET", position, rotation, paint, accent,
                ProceduralCarMeshBuilder.CarStyle.HeroCoupe, parent, config, true);
            car.AcceptsPlayerInput = true;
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
            // one authored procedural mesh (lofted panels, glasshouse,
            // fascia, lamps, spoiler) — see ProceduralCarMeshBuilder.
            var bodyVisual = new GameObject("BodyVisual");
            bodyVisual.transform.SetParent(root.transform, false);
            var bodyMesh = new GameObject("Body");
            bodyMesh.transform.SetParent(bodyVisual.transform, false);
            bodyMesh.AddComponent<MeshFilter>().sharedMesh =
                ProceduralCarMeshBuilder.BodyMesh(style);
            bodyMesh.AddComponent<MeshRenderer>().sharedMaterials = BodyMaterials(paint, accent, isHero);

            for (var side = -1; side <= 1; side += 2)
            for (var axle = -1; axle <= 1; axle += 2)
                CreateWheel(root.transform, side, axle, accent, isHero);

            var underglow = new GameObject("Spirit Underglow").AddComponent<Light>();
            underglow.transform.SetParent(root.transform, false);
            underglow.transform.localPosition = new Vector3(0f, .15f, 0f);
            underglow.type = LightType.Point;
            underglow.color = accent;
            underglow.range = isHero ? 6.5f : 5f;
            underglow.intensity = isHero ? 5.2f : 4f;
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

            CreateTrail(root.transform, new Vector3(-.62f, .2f, -1.9f), accent, isHero ? .24f : .18f);
            CreateTrail(root.transform, new Vector3(.62f, .2f, -1.9f), accent, isHero ? .24f : .18f);
            _ = body;
            var controller = root.AddComponent<ArcadeCarController>();
            controller.Configure(config);
            root.AddComponent<VehicleGroundingPresentation>().Configure(config);
            if (isHero) root.AddComponent<HeroCarVfx>();
            return controller;
        }

        /// <summary>Shared cached materials per submesh; paint is deep and
        /// glossy with a whisper of emission so it holds its colour at
        /// night without glowing like the old flat accent slab.</summary>
        private static Material[] BodyMaterials(Color paint, Color accent, bool isHero)
        {
            return new[]
            {
                RuntimeMaterials.Lit(paint, .55f, .88f, isHero ? .22f : .14f),
                RuntimeMaterials.Lit(new Color(.012f, .012f, .02f), .35f, .55f),
                RuntimeMaterials.Lit(new Color(.02f, .08f, .14f), .85f, .95f, .35f),
                RuntimeMaterials.Lit(accent, .25f, .9f, 1.9f),
                RuntimeMaterials.Lit(new Color(.85f, .95f, 1f), .1f, .9f, 3.4f),
                RuntimeMaterials.Lit(new Color(1f, .04f, .07f), .1f, .9f, 2.8f),
            };
        }

        private static void CreateWheel(Transform root, int side, int axle, Color accent, bool isHero)
        {
            // Pivot yaws for steering (front axle), WheelSpin child rolls with
            // travel speed; the spoked wheel mesh shares the spin so tire,
            // rim and hub never separate.
            var pivot = new GameObject($"WheelPivot {(axle > 0 ? "F" : "R")}{(side < 0 ? "L" : "R")}");
            pivot.transform.SetParent(root, false);
            pivot.transform.localPosition = new Vector3(side * 1.02f, .38f, axle * 1.35f);
            var spin = new GameObject("WheelSpin");
            spin.transform.SetParent(pivot.transform, false);

            var wheel = new GameObject("Wheel");
            wheel.transform.SetParent(spin.transform, false);
            // Mesh outer face is +X; flip it outward on the left side.
            if (side < 0) wheel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            wheel.AddComponent<MeshFilter>().sharedMesh = ProceduralCarMeshBuilder.WheelMesh();
            wheel.AddComponent<MeshRenderer>().sharedMaterials = new[]
            {
                RuntimeMaterials.Lit(new Color(.008f, .008f, .012f), .05f, .35f),
                RuntimeMaterials.Lit(isHero ? new Color(.55f, .34f, .08f) : new Color(.32f, .34f, .38f),
                    .85f, .8f),
                RuntimeMaterials.Lit(accent, .25f, .9f, 1.9f),
            };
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

        private static void CreateTrail(Transform parent, Vector3 position, Color color, float width)
        {
            var trail = new GameObject("Spirit Trail").AddComponent<TrailRenderer>();
            trail.transform.SetParent(parent, false);
            trail.transform.localPosition = position;
            trail.time = .55f;
            trail.startWidth = width;
            trail.endWidth = 0f;
            trail.material = RuntimeMaterials.Trail(color);
            trail.startColor = color;
            trail.endColor = new Color(color.r, color.g, color.b, 0f);
            trail.emitting = false;
        }
    }
}
