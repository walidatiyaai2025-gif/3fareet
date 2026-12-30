using Afareet.Rendering.AdvancedGraphics;
using Afareet.World.Environment;
using UnityEngine;

namespace Afareet.World.NeonDensity
{
    /// <summary>
    /// Street-prop density: lamps, barriers, cones, hydrants, bins, bus
    /// stops, traffic lights, power poles + sagging lines. Simple repeated
    /// shapes are offered to the existing InstancedPropCollector first
    /// (GPU instancing when the tier/bootstrap allow it); when it declines,
    /// the same shape lands in the merged chunk batch, so the street looks
    /// identical either way and Low tier never depends on instancing.
    /// Frame origin = prop base, +Z toward the road, +X along street.
    /// </summary>
    public static class NeonStreetProps
    {
        private static void Box(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, Material material, NeonFrame f,
            float x, float y, float z, Vector3 size)
        {
            var centre = f.P(x, y, z);
            if (collector != null &&
                collector.TryAddBox(material, centre, size, f.Rotation)) return;
            batch.AddBox(material, centre, size, f.Rotation, Color.white);
        }

        private static void Cyl(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, Material material, NeonFrame f,
            Vector3 from, Vector3 to, float radius, int sides = 8)
        {
            if (collector != null &&
                collector.TryAddCylinder(material, from, to, radius)) return;
            batch.AddCylinder(material, from, to, radius, sides, Color.white);
        }

        public static void Lamp(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, NeonFrame f, bool doubleArm = false)
        {
            Cyl(batch, collector, NeonDensityMaterials.DarkMetal, f,
                f.P(0f, 0f, 0f), f.P(0f, 7.2f, 0f), .09f);
            Box(batch, collector, NeonDensityMaterials.DarkMetal, f,
                0f, .35f, 0f, new Vector3(.34f, .7f, .34f));
            Arm(batch, collector, f, 1f);
            if (doubleArm) Arm(batch, collector, f, -1f);
        }

        private static void Arm(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, NeonFrame f, float dir)
        {
            var elbow = f.P(0f, 7.2f, 0f);
            var head = f.P(0f, 7.55f, 2.1f * dir);
            Cyl(batch, collector, NeonDensityMaterials.DarkMetal, f, elbow, head, .06f, 6);
            Box(batch, collector, NeonDensityMaterials.LampHead, f,
                0f, 7.5f, 2.25f * dir, new Vector3(.34f, .14f, .95f));
            NeonGlow.Halo(batch, f.P(0f, 7.5f, 2.25f * dir), 1.5f,
                f.Forward, new Color(1f, .8f, .5f), .15f);
            NeonGlow.GroundStreak(batch, f, 0f, 2.25f * dir, 1.1f,
                6f * dir, new Color(1f, .8f, .5f), .85f);
            // No solid ground glow-pool disc: LampHead is an opaque lit
            // material with vertex colour disabled, so the disc's
            // falloff colours were ignored and it rendered as a solid
            // yellow slab across the lane (playtest defect). The
            // additive streak + halo above sell the pool instead.
        }

        public static void Barrier(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, NeonFrame f)
        {
            for (int i = 0; i < 4; i++)
                Box(batch, collector,
                    i % 2 == 0 ? NeonDensityMaterials.BarrierRed
                               : NeonDensityMaterials.BarrierWhite, f,
                    -0.9f + i * .6f, .62f, 0f, new Vector3(.6f, .34f, .08f));
            foreach (float x in new[] { -.95f, .95f })
            {
                Cyl(batch, collector, NeonDensityMaterials.Galvanised, f,
                    f.P(x, 0f, 0f), f.P(x, .8f, 0f), .045f, 6);
                Box(batch, collector, NeonDensityMaterials.DarkMetal, f,
                    x, .05f, 0f, new Vector3(.5f, .1f, .34f));
            }
            Box(batch, collector, NeonDensityMaterials.LampHead, f,
                0f, .95f, 0f, new Vector3(.16f, .16f, .16f)); // warning beacon
        }

        public static void Cone(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, NeonFrame f, float tiltDegrees = 0f)
        {
            var centre = f.P(0f, 0f, 0f);
            bool instanced = collector != null && tiltDegrees == 0f &&
                collector.TryAddCone(NeonDensityMaterials.ConeOrange, centre, .19f, .55f);
            if (!instanced)
                batch.AddCone(NeonDensityMaterials.ConeOrange, centre, .19f, .55f, 10, Color.white);
            Box(batch, collector, NeonDensityMaterials.BarrierWhite, f,
                0f, .3f, 0f, new Vector3(.24f, .1f, .24f)); // reflective band
            Box(batch, collector, NeonDensityMaterials.ConeOrange, f,
                0f, .03f, 0f, new Vector3(.42f, .06f, .42f));
        }

        public static void Hydrant(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, NeonFrame f)
        {
            Cyl(batch, collector, NeonDensityMaterials.HydrantRed, f,
                f.P(0f, 0f, 0f), f.P(0f, .62f, 0f), .16f, 10);
            var dome = f.P(0f, .68f, 0f);
            if (collector == null || !collector.TryAddSphere(
                    NeonDensityMaterials.HydrantRed, dome, new Vector3(.17f, .14f, .17f)))
                batch.AddEllipsoid(NeonDensityMaterials.HydrantRed, dome,
                    new Vector3(.17f, .14f, .17f), 10, 5, Color.white);
            Cyl(batch, collector, NeonDensityMaterials.Galvanised, f,
                f.P(-.22f, .45f, 0f), f.P(.22f, .45f, 0f), .07f, 8);
            Box(batch, collector, NeonDensityMaterials.Galvanised, f,
                0f, .85f, 0f, new Vector3(.12f, .12f, .12f));
        }

        public static void Bin(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, NeonFrame f, int seed, int index)
        {
            Cyl(batch, collector, NeonDensityMaterials.Neon(
                    NeonDensityPolicy.Pick(seed, index, 8, 41)), f,
                f.P(0f, .08f, 0f), f.P(0f, .85f, 0f), .3f, 10);
            Cyl(batch, collector, NeonDensityMaterials.DarkMetal, f,
                f.P(0f, .85f, 0f), f.P(0f, .95f, 0f), .33f, 10);
        }

        public static void BusStop(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, NeonFrame f, int seed, int index)
        {
            var white = Color.white;
            foreach (float x in new[] { -2.2f, 2.2f })
                Cyl(batch, collector, NeonDensityMaterials.Galvanised, f,
                    f.P(x, 0f, -.5f), f.P(x, 2.6f, -.5f), .06f, 8);
            // Roof + lit ad panel (fictional brand) + glass back + bench.
            batch.AddBox(NeonDensityMaterials.DarkMetal, f.P(0f, 2.65f, 0f),
                new Vector3(5f, .12f, 1.7f), f.Rotation, white);
            batch.AddBox(NeonDensityMaterials.Neon(
                    NeonDensityPolicy.Pick(seed, index, 8, 42)),
                f.P(0f, 2.52f, .82f), new Vector3(5f, .1f, .06f), f.Rotation, white);
            batch.AddBox(NeonDensityMaterials.ShopGlass, f.P(-.9f, 1.3f, -.55f),
                new Vector3(3.2f, 2.2f, .05f), f.Rotation, white);
            batch.AddBox(NeonDensityMaterials.BillboardFace(), f.P(1.75f, 1.3f, -.5f),
                new Vector3(1.15f, 2.1f, .08f), f.Rotation,
                NeonDensityPolicy.NeonPalette[NeonDensityPolicy.Pick(seed, index, 8, 43)]);
            NeonSignStrokes.Draw(batch, NeonDensityMaterials.Neon(
                    NeonDensityPolicy.Pick(seed, index, 8, 44)), f,
                NeonDensityPolicy.BillboardBrands[NeonDensityPolicy.Pick(
                    seed, index, NeonDensityPolicy.BillboardBrands.Length, 45)],
                1.75f, 1.55f, -.42f, 1f, .5f);
            batch.AddBox(NeonDensityMaterials.Galvanised, f.P(-.9f, .55f, -.15f),
                new Vector3(3f, .08f, .45f), f.Rotation, white);
            // Route pole with round sign.
            Cyl(batch, collector, NeonDensityMaterials.Galvanised, f,
                f.P(3f, 0f, .4f), f.P(3f, 3.1f, .4f), .05f, 8);
            batch.AddDisc(NeonDensityMaterials.Neon(1), f.P(3f, 3f, .4f),
                .34f, f.Forward, 14, white, white, doubleSided: true);
        }

        public static void TrafficLight(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, NeonFrame f, int litIndex)
        {
            Cyl(batch, collector, NeonDensityMaterials.DarkMetal, f,
                f.P(0f, 0f, 0f), f.P(0f, 4.6f, 0f), .08f);
            Cyl(batch, collector, NeonDensityMaterials.DarkMetal, f,
                f.P(0f, 4.6f, 0f), f.P(0f, 4.85f, 1.6f), .06f, 6);
            Box(batch, collector, NeonDensityMaterials.DarkMetal, f,
                0f, 4.15f, 1.7f, new Vector3(.42f, 1.15f, .3f));
            var lampColors = new[]
            {
                NeonDensityMaterials.Neon(6), // red
                NeonDensityMaterials.Neon(2), // amber
                NeonDensityMaterials.Neon(3)  // green
            };
            for (int i = 0; i < 3; i++)
            {
                float y = 4.52f - i * .37f;
                batch.AddDisc(i == litIndex ? lampColors[i]
                        : NeonDensityMaterials.DarkMetal,
                    f.P(0f, y, 1.87f), .13f, f.Forward, 12,
                    Color.white, Color.white);
                Box(batch, collector, NeonDensityMaterials.DarkMetal, f,
                    0f, y + .15f, 1.95f, new Vector3(.34f, .05f, .3f)); // visor
            }
        }

        /// <summary>Power/telecom pole; returns crossarm anchor points so
        /// the caller can string lines to the next pole.</summary>
        public static Vector3[] PowerPole(EnvironmentMeshBatch batch,
            InstancedPropCollector collector, NeonFrame f)
        {
            Cyl(batch, collector, NeonDensityMaterials.ConcreteDark, f,
                f.P(0f, 0f, 0f), f.P(0f, 9f, 0f), .14f, 8);
            Box(batch, collector, NeonDensityMaterials.DarkMetal, f,
                0f, 8.55f, 0f, new Vector3(2.2f, .12f, .12f));
            Box(batch, collector, NeonDensityMaterials.DarkMetal, f,
                0f, 7.9f, 0f, new Vector3(1.6f, .1f, .1f));
            // Transformer can.
            Cyl(batch, collector, NeonDensityMaterials.Galvanised, f,
                f.P(.55f, 6.7f, 0f), f.P(.55f, 7.7f, 0f), .32f, 10);
            return new[]
            {
                f.P(-1.05f, 8.62f, 0f), f.P(0f, 8.68f, 0f), f.P(1.05f, 8.62f, 0f),
                f.P(-.75f, 7.97f, 0f), f.P(.75f, 7.97f, 0f)
            };
        }

        /// <summary>Sagging line between two anchors (3-segment catenary
        /// approximation; merged, cheap, reads perfectly at speed).</summary>
        public static void PowerLine(EnvironmentMeshBatch batch,
            Vector3 from, Vector3 to, float sag = .7f)
        {
            var prev = from;
            for (int i = 1; i <= 3; i++)
            {
                float t = i / 3f;
                var p = Vector3.Lerp(from, to, t);
                p.y -= sag * 4f * t * (1f - t);
                batch.AddBeam(NeonDensityMaterials.DarkMetal, prev, p, .035f, Color.white);
                prev = p;
            }
        }
    }

    /// <summary>
    /// Parked-car row generator: readable night silhouettes (tapered body,
    /// glass cabin, wheels, lights, mirrors, optional spoiler/roof box),
    /// varied palette paint, NO brand badges or logos anywhere.
    /// Frame origin = car centre at ground, +X = car forward.
    /// </summary>
    public static class NeonParkedCars
    {
        public const float CarLength = 4.5f;
        public const float CarWidth = 1.85f;

        public static void BuildCar(EnvironmentMeshBatch batch, NeonFrame f,
            int seed, int index)
        {
            if (batch == null) return;
            var white = Color.white;
            var paint = NeonDensityMaterials.Paint(
                NeonDensityPolicy.Pick(seed, index, 8, 51));
            float lengthScale = .92f + .18f * NeonDensityPolicy.Hash01(seed, index, 52);
            float L = CarLength * lengthScale;
            bool hatch = NeonDensityPolicy.Hash01(seed, index, 53) < .35f;
            bool spoiler = NeonDensityPolicy.Hash01(seed, index, 54) < .25f;

            // Lower body + tapered nose/tail via rotated slabs.
            batch.AddBox(paint, f.P(0f, .52f, 0f),
                new Vector3(L, .62f, CarWidth), f.Rotation, white);
            var noseRot = f.Rotation * Quaternion.Euler(0f, 0f, -14f);
            batch.AddBox(paint, f.P(L * .46f, .62f, 0f),
                new Vector3(L * .22f, .4f, CarWidth * .94f), noseRot, white);
            var tailRot = f.Rotation * Quaternion.Euler(0f, 0f, 10f);
            batch.AddBox(paint, f.P(-L * .47f, .68f, 0f),
                new Vector3(L * .18f, .42f, CarWidth * .96f), tailRot, white);
            // Cabin: glass band + roof.
            float cabinX = hatch ? -L * .06f : -L * .02f;
            float cabinL = hatch ? L * .52f : L * .46f;
            batch.AddBox(NeonDensityMaterials.CarGlass, f.P(cabinX, 1.08f, 0f),
                new Vector3(cabinL, .52f, CarWidth * .86f), f.Rotation, white);
            batch.AddBox(paint, f.P(cabinX, 1.38f, 0f),
                new Vector3(cabinL * .88f, .09f, CarWidth * .8f), f.Rotation, white);
            // Pillars break the glass band into windows.
            foreach (float px in new[] { -.32f, 0f, .32f })
                batch.AddBox(paint, f.P(cabinX + px * cabinL, 1.08f, 0f),
                    new Vector3(.09f, .52f, CarWidth * .88f), f.Rotation, white);
            // Wheels + arches shadow boxes.
            foreach (float wx in new[] { L * .32f, -L * .32f })
            foreach (float wz in new[] { CarWidth * .5f, -CarWidth * .5f })
            {
                batch.AddCylinder(NeonDensityMaterials.Tire,
                    f.P(wx, .34f, wz - .11f * Mathf.Sign(wz)),
                    f.P(wx, .34f, wz + .11f * Mathf.Sign(wz)), .34f, 12, white);
                batch.AddDisc(NeonDensityMaterials.Galvanised,
                    f.P(wx, .34f, wz + .12f * Mathf.Sign(wz)), .17f,
                    f.Forward * Mathf.Sign(wz), 10, white, white);
            }
            // Lights, grille, mirrors, plate (blank, no text/badges).
            foreach (float lz in new[] { .58f, -.58f })
            {
                batch.AddBox(NeonDensityMaterials.HeadlightOff,
                    f.P(L * .52f, .68f, lz), new Vector3(.08f, .16f, .44f),
                    f.Rotation, white);
                batch.AddBox(NeonDensityMaterials.Taillight,
                    f.P(-L * .53f, .74f, lz), new Vector3(.07f, .14f, .46f),
                    f.Rotation, white);
                batch.AddBox(paint, f.P(cabinX + cabinL * .42f, 1.02f,
                        lz * 1.62f), new Vector3(.16f, .12f, .07f), f.Rotation, white);
            }
            batch.AddBox(NeonDensityMaterials.DarkMetal, f.P(L * .52f, .45f, 0f),
                new Vector3(.06f, .22f, .8f), f.Rotation, white);
            batch.AddBox(NeonDensityMaterials.BarrierWhite, f.P(-L * .54f, .5f, 0f),
                new Vector3(.04f, .18f, .5f), f.Rotation, white);
            if (spoiler)
            {
                foreach (float sz in new[] { .6f, -.6f })
                    batch.AddBox(NeonDensityMaterials.DarkMetal,
                        f.P(-L * .48f, 1.02f, sz), new Vector3(.08f, .3f, .08f),
                        f.Rotation, white);
                batch.AddBox(paint, f.P(-L * .5f, 1.2f, 0f),
                    new Vector3(.34f, .06f, CarWidth * .92f), tailRot, white);
            }
            if (NeonDensityPolicy.Hash01(seed, index, 55) < .18f)
                batch.AddBox(NeonDensityMaterials.DarkMetal, f.P(cabinX, 1.58f, 0f),
                    new Vector3(cabinL * .7f, .3f, CarWidth * .55f), f.Rotation, white);
        }

        /// <summary>Row along +X from the frame origin with gaps and slight
        /// parking angles; returns metres consumed.</summary>
        public static float BuildRow(EnvironmentMeshBatch batch, NeonFrame f,
            int seed, int startIndex, int maxCars, float availableMeters)
        {
            float cursor = 0f;
            for (int i = 0; i < maxCars; i++)
            {
                float gap = .7f + 2.2f * NeonDensityPolicy.Hash01(seed, startIndex + i, 56);
                if (cursor + gap + CarLength > availableMeters) break;
                cursor += gap;
                if (NeonDensityPolicy.Keep(seed, startIndex + i, .82f, 57))
                {
                    float angle = (NeonDensityPolicy.Hash01(seed, startIndex + i, 58) - .5f) * 5f;
                    var right = Quaternion.AngleAxis(angle, Vector3.up) * f.Right;
                    var forward = Quaternion.AngleAxis(angle, Vector3.up) * f.Forward;
                    var carFrame = new NeonFrame(
                        f.P(cursor + CarLength * .5f, 0f, 0f), right, forward);
                    BuildCar(batch, carFrame, seed, startIndex + i);
                }
                cursor += CarLength;
            }
            return cursor;
        }
    }
}
