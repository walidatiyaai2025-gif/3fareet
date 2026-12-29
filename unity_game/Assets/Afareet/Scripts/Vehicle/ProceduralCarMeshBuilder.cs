using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Authored procedural car geometry v2 (AAA uplift, original designs
    /// only — no branded cars, badges or logos). One lofted body mesh per
    /// style/LOD with eight submeshes (paint / dark trim / glass / accent /
    /// headlight / taillight / interior / bright trim), plus a separate
    /// spoked wheel mesh (tire / rim / accent / brake) so the
    /// WheelPivot/WheelSpin rig can steer and roll it.
    ///
    /// Sculpting: 20-point cross-sections (High) carry a crowned deck,
    /// fender haunches, a shoulder crease, an inset door and a sill flare;
    /// panel shut-lines, hood creases/vents, grille slats, projector lamp
    /// housings with lens rings, segmented tail lamps, diffuser, quad
    /// exhausts, mirrors, handles and per-style livery geometry are
    /// appended into the same mesh. The glasshouse wraps an interior hint
    /// (dash, wheel, seats, console) that reads once the glass material is
    /// transparent. Vertex colours carry a baked AO gradient (dark sills /
    /// arch wells) and decal tint; UVs are a planar top projection so a
    /// future paint/decal shader can sample them without re-authoring.
    ///
    /// Forward is +Z, ground plane y=0, wheel centres y=0.38, z=±1.35,
    /// x=±1.02 — the envelope CarFactory and the grounding rig already use.
    ///
    /// Mobile triangle budgets (body / one wheel / whole car):
    ///   High   4800 / 2300 / ~11800  (hero + rivals near camera)
    ///   Medium 3000 / 1300 /  ~6900  (rivals mid-field)
    ///   Low    1500 /  700 /  ~3500  (far field / low-end devices)
    /// Draw calls per car at any LOD: 8 body + 4 wheels x 4 = 24.
    /// </summary>
    public static class ProceduralCarMeshBuilder
    {
        public enum CarStyle
        {
            HeroCoupe = 0,
            RivalCoupe = 1,
            RivalMuscle = 2,
            RivalWedge = 3,
        }

        public enum CarLod
        {
            High = 0,
            Medium = 1,
            Low = 2,
        }

        public const int SubmeshPaint = 0;
        public const int SubmeshDark = 1;
        public const int SubmeshGlass = 2;
        public const int SubmeshAccent = 3;
        public const int SubmeshHeadlight = 4;
        public const int SubmeshTaillight = 5;
        public const int SubmeshInterior = 6;
        public const int SubmeshBrightTrim = 7;
        public const int BodySubmeshCount = 8;

        public const int WheelSubmeshTire = 0;
        public const int WheelSubmeshRim = 1;
        public const int WheelSubmeshAccent = 2;
        public const int WheelSubmeshBrake = 3;
        public const int WheelSubmeshCount = 4;

        public const float WheelRadius = .37f;
        public const float WheelWidth = .30f;

        /// <summary>Documented per-LOD triangle ceilings (body, wheel).</summary>
        public static readonly int[] BodyTriangleBudgets = { 4800, 3000, 1500 };
        public static readonly int[] WheelTriangleBudgets = { 2300, 1300, 700 };

        private static readonly Mesh[,] BodyCache = new Mesh[4, 3];
        private static readonly Mesh[] WheelCache = new Mesh[3];

        /// <summary>High-detail body (back-compat entry point).</summary>
        public static Mesh BodyMesh(CarStyle style) => BodyMesh(style, CarLod.High);

        public static Mesh BodyMesh(CarStyle style, CarLod lod)
        {
            var cached = BodyCache[(int)style, (int)lod];
            if (cached != null) return cached;
            var builder = new Builder(BodySubmeshCount);
            BuildBody(builder, style, lod);
            var mesh = builder.ToMesh($"AFAREET_CAR_{style}_LOD{(int)lod}");
            BodyCache[(int)style, (int)lod] = mesh;
            return mesh;
        }

        /// <summary>High-detail wheel (back-compat entry point).</summary>
        public static Mesh WheelMesh() => WheelMesh(CarLod.High);

        public static Mesh WheelMesh(CarLod lod)
        {
            var cached = WheelCache[(int)lod];
            if (cached != null) return cached;
            var builder = new Builder(WheelSubmeshCount);
            BuildWheel(builder, lod);
            var mesh = builder.ToMesh($"AFAREET_WHEEL_LOD{(int)lod}");
            WheelCache[(int)lod] = mesh;
            return mesh;
        }

        public static int TriangleCount(Mesh mesh)
        {
            var total = 0;
            for (var i = 0; i < mesh.subMeshCount; i++)
                total += (int)mesh.GetIndexCount(i) / 3;
            return total;
        }

        // ------------------------------------------------------------------
        // Body
        // ------------------------------------------------------------------

        private struct Section
        {
            public float Z, HalfWidth, Bottom, Top, TopHalfWidth, Shoulder;
            public Section(float z, float halfWidth, float bottom, float top, float topHalfWidth, float shoulder)
            {
                Z = z; HalfWidth = halfWidth; Bottom = bottom;
                Top = top; TopHalfWidth = topHalfWidth; Shoulder = shoulder;
            }
        }

        private static bool AtLeast(CarLod lod, CarLod level) => lod <= level;

        private static Section[] Pick(Section[] all, CarLod lod)
        {
            if (lod == CarLod.High) return all;
            var indices = lod == CarLod.Medium
                ? new[] { 0, 1, 3, 5, 7, 9, 10, 12, 13 }
                : new[] { 0, 3, 5, 7, 10, 12, 13 };
            // Glasshouse arrays are shorter; clamp into range, dedupe.
            var picked = new List<Section>();
            foreach (var raw in indices)
            {
                var index = Mathf.Min(raw, all.Length - 1);
                if (picked.Count == 0 || picked[picked.Count - 1].Z != all[index].Z)
                    picked.Add(all[index]);
            }
            if (picked[picked.Count - 1].Z != all[all.Length - 1].Z)
                picked.Add(all[all.Length - 1]);
            return picked.ToArray();
        }

        private static void BuildBody(Builder b, CarStyle style, CarLod lod)
        {
            var muscle = style == CarStyle.RivalMuscle;
            var wedge = style == CarStyle.RivalWedge;
            var hero = style == CarStyle.HeroCoupe;
            var high = lod == CarLod.High;
            var mediumPlus = AtLeast(lod, CarLod.Medium);

            // Lofted lower body, rear (z=-2.14) to nose (z=+2.14). Muscle
            // sits taller and squarer; the wedge drops its nose; the hero
            // carries the widest rear haunch.
            var noseTop = wedge ? .50f : muscle ? .72f : .58f;
            var hoodTop = muscle ? .88f : .82f;
            var deckTop = muscle ? .98f : .93f;
            var haunch = hero ? .965f : .94f;
            var sections = new[]
            {
                new Section(-2.14f, .84f, .32f, deckTop - .03f, .58f, .76f),
                new Section(-2.02f, .90f, .24f, deckTop, .66f, .81f),
                new Section(-1.78f, .93f, .21f, deckTop - .01f, .69f, .82f),
                new Section(-1.35f, haunch, .20f, .90f, .70f, .79f), // rear haunch
                new Section(-.95f, .92f, .185f, .865f, .69f, .765f),
                new Section(-.55f, .90f, .18f, .85f, .68f, .75f),    // tucked waist
                new Section(-.10f, .89f, .18f, .84f, .67f, .74f),
                new Section(.35f, .89f, .18f, .83f, .66f, .73f),
                new Section(.80f, .91f, .18f, hoodTop - .01f, .67f, .72f),
                new Section(1.15f, .93f, .19f, hoodTop, .68f, .715f),
                new Section(1.35f, .945f, .20f, hoodTop - .02f, .68f, .71f), // front fender
                new Section(1.72f, .915f, .215f, noseTop + .17f, .64f, noseTop + .08f),
                new Section(1.96f, .875f, .24f, noseTop + .09f, .58f, noseTop + .02f),
                new Section(2.14f, .74f, .32f, noseTop, .44f, noseTop - .06f),
            };
            // Baked AO: sills and underbody darken toward the road.
            b.TintByPosition = p => Color.Lerp(
                new Color(.45f, .45f, .5f), Color.white,
                Mathf.Clamp01((p.y - .15f) / .55f));
            b.Loft(SubmeshPaint, Pick(sections, lod), lod);
            b.TintByPosition = null;

            // Glasshouse. Muscle cabin sits back, wedge glass runs long.
            var roofTop = muscle ? 1.36f : 1.31f;
            var cabinShift = muscle ? -.22f : wedge ? .10f : 0f;
            var glass = new[]
            {
                new Section(-1.36f + cabinShift, .56f, .76f, .96f, .30f, .90f),
                new Section(-1.12f + cabinShift, .63f, .76f, roofTop - .13f, .42f, roofTop - .24f),
                new Section(-.82f + cabinShift, .675f, .76f, roofTop - .045f, .48f, roofTop - .18f),
                new Section(-.38f + cabinShift, .69f, .76f, roofTop, .50f, roofTop - .15f),
                new Section(.05f + cabinShift, .685f, .76f, roofTop - .008f, .495f, roofTop - .155f),
                new Section(.38f + cabinShift, .66f, .76f, roofTop - .07f, .46f, roofTop - .20f),
                new Section(.70f + cabinShift, .61f, .76f, 1.06f, .40f, .97f),
                new Section(1.00f + cabinShift, .52f, .76f, .845f, .33f, .825f),
            };
            b.Loft(SubmeshGlass, PickGlass(glass, lod), lod);

            BuildInterior(b, lod, cabinShift, roofTop);

            // Painted roof panel following the glasshouse crown, pillars and
            // bright window surround so the cabin reads as structure.
            b.Strip(SubmeshPaint, 0f, new Vector2(-1.04f + cabinShift, roofTop - .05f),
                new Vector2(-.38f + cabinShift, roofTop + .014f), 1.00f, .035f);
            b.Strip(SubmeshPaint, 0f, new Vector2(-.38f + cabinShift, roofTop + .014f),
                new Vector2(.34f + cabinShift, roofTop - .012f), 1.00f, .035f);
            for (var side = -1; side <= 1; side += 2)
            {
                b.Strip(SubmeshPaint, side * .545f, new Vector2(.34f + cabinShift, roofTop - .07f),
                    new Vector2(.98f + cabinShift, .83f), .09f, .05f);   // A-pillar
                b.Strip(SubmeshPaint, side * .555f, new Vector2(-.92f + cabinShift, roofTop - .11f),
                    new Vector2(-1.36f + cabinShift, .89f), .17f, .05f); // C-pillar
                b.Box(SubmeshDark, new Vector3(side * .685f, 1.04f, -.10f + cabinShift),
                    new Vector3(.035f, .48f, .07f), Vector3.zero);       // B-pillar
                if (mediumPlus)
                {
                    // Bright beltline window surround + roof rail.
                    b.Strip(SubmeshBrightTrim, side * .695f, new Vector2(.62f + cabinShift, .86f),
                        new Vector2(-1.02f + cabinShift, .88f), .025f, .035f);
                    b.Strip(SubmeshBrightTrim, side * .52f, new Vector2(.30f + cabinShift, roofTop - .035f),
                        new Vector2(-.90f + cabinShift, roofTop - .075f), .025f, .03f);
                }
            }

            // Wheel-arch wells: dark disc, sculpted flare lip (segmented at
            // High), accent pinstripe on the hero.
            var archSides = high ? 22 : mediumPlus ? 16 : 12;
            for (var side = -1; side <= 1; side += 2)
            for (var axle = -1; axle <= 1; axle += 2)
            {
                var center = new Vector3(side * .945f, .38f, axle * 1.35f);
                b.Tint = new Color(.3f, .3f, .34f);
                b.Disc(SubmeshDark, center, .455f, side, archSides);
                b.Tint = Color.white;
                b.Ring(SubmeshDark, center + new Vector3(side * .014f, 0f, 0f),
                    .455f, .50f, side, archSides);
                if (high)
                    b.Ring(SubmeshPaint, center + new Vector3(side * .026f, 0f, 0f),
                        .50f, .525f, side, archSides);
                if (hero && mediumPlus)
                    b.Ring(SubmeshAccent, center + new Vector3(side * .034f, 0f, 0f),
                        .525f, .54f, side, archSides);
            }

            BuildSides(b, lod, hero, cabinShift);
            BuildFrontFascia(b, lod, hero, noseTop, hoodTop);
            BuildRearFascia(b, lod, hero, deckTop);
            BuildLiveryAndAero(b, style, lod, noseTop, hoodTop, deckTop, roofTop);
        }

        private static Section[] PickGlass(Section[] all, CarLod lod)
        {
            if (lod == CarLod.High) return all;
            var indices = lod == CarLod.Medium
                ? new[] { 0, 1, 3, 4, 6, 7 }
                : new[] { 0, 3, 6, 7 };
            var picked = new Section[indices.Length];
            for (var i = 0; i < indices.Length; i++) picked[i] = all[indices[i]];
            return picked;
        }

        /// <summary>Interior hint behind the glass: tub, dash, wheel,
        /// bucket seats with headrests, console, rear bench. Low keeps a
        /// single dark silhouette slab so the cabin never reads hollow.</summary>
        private static void BuildInterior(Builder b, CarLod lod, float cabinShift, float roofTop)
        {
            if (lod == CarLod.Low)
            {
                b.Box(SubmeshInterior, new Vector3(0f, .95f, -.15f + cabinShift),
                    new Vector3(1.05f, .38f, 1.55f), Vector3.zero);
                return;
            }
            var high = lod == CarLod.High;
            // Floor tub + rear parcel shelf.
            b.Box(SubmeshInterior, new Vector3(0f, .74f, -.18f + cabinShift),
                new Vector3(1.18f, .10f, 1.95f), Vector3.zero);
            b.Box(SubmeshInterior, new Vector3(0f, .90f, -1.08f + cabinShift),
                new Vector3(1.05f, .06f, .42f), new Vector3(8f, 0f, 0f));
            // Dashboard with accent stitch line and centre screen slab.
            b.Box(SubmeshInterior, new Vector3(0f, .97f, .72f + cabinShift),
                new Vector3(1.16f, .20f, .34f), new Vector3(-10f, 0f, 0f));
            b.Box(SubmeshAccent, new Vector3(0f, 1.045f, .665f + cabinShift),
                new Vector3(1.10f, .018f, .03f), new Vector3(-10f, 0f, 0f));
            if (high)
                b.Box(SubmeshGlass, new Vector3(0f, 1.06f, .60f + cabinShift),
                    new Vector3(.34f, .20f, .03f), new Vector3(-14f, 0f, 0f));
            // Steering wheel: rim segments + hub + column (left seat).
            var wheelCenter = new Vector3(-.34f, 1.02f, .48f + cabinShift);
            var segments = high ? 12 : 8;
            for (var i = 0; i < segments; i++)
            {
                var a = i / (float)segments * 360f;
                var rad = a * Mathf.Deg2Rad;
                b.Box(SubmeshInterior,
                    wheelCenter + new Vector3(Mathf.Cos(rad) * .165f, Mathf.Sin(rad) * .165f, 0f),
                    new Vector3(.085f, .035f, .035f), new Vector3(0f, 0f, a + 90f));
            }
            b.Box(SubmeshInterior, wheelCenter, new Vector3(.16f, .09f, .05f), Vector3.zero);
            b.Box(SubmeshInterior, new Vector3(-.34f, .97f, .60f + cabinShift),
                new Vector3(.06f, .06f, .24f), new Vector3(18f, 0f, 0f));
            // Centre console + rear-view mirror.
            b.Box(SubmeshInterior, new Vector3(0f, .84f, .18f + cabinShift),
                new Vector3(.24f, .16f, .85f), Vector3.zero);
            b.Box(SubmeshDark, new Vector3(0f, roofTop - .13f, .42f + cabinShift),
                new Vector3(.30f, .09f, .03f), Vector3.zero);
            // Front bucket seats: cushion, back, headrest, bolsters (High).
            for (var side = -1; side <= 1; side += 2)
            {
                var x = side * .34f;
                b.Box(SubmeshInterior, new Vector3(x, .82f, -.02f + cabinShift),
                    new Vector3(.50f, .13f, .52f), new Vector3(-4f, 0f, 0f));
                b.Box(SubmeshInterior, new Vector3(x, 1.04f, -.34f + cabinShift),
                    new Vector3(.50f, .58f, .13f), new Vector3(14f, 0f, 0f));
                b.Box(SubmeshInterior, new Vector3(x, 1.335f, -.425f + cabinShift),
                    new Vector3(.26f, .14f, .09f), new Vector3(14f, 0f, 0f));
                b.Box(SubmeshAccent, new Vector3(x, 1.06f, -.265f + cabinShift),
                    new Vector3(.07f, .50f, .025f), new Vector3(14f, 0f, 0f));
                if (high)
                    for (var bolster = -1; bolster <= 1; bolster += 2)
                    {
                        b.Box(SubmeshInterior,
                            new Vector3(x + bolster * .255f, .87f, -.02f + cabinShift),
                            new Vector3(.07f, .17f, .48f), Vector3.zero);
                        b.Box(SubmeshInterior,
                            new Vector3(x + bolster * .255f, 1.05f, -.33f + cabinShift),
                            new Vector3(.07f, .52f, .12f), new Vector3(14f, 0f, 0f));
                    }
            }
            // Rear bench silhouette.
            b.Box(SubmeshInterior, new Vector3(0f, .84f, -.78f + cabinShift),
                new Vector3(1.05f, .14f, .42f), Vector3.zero);
            b.Box(SubmeshInterior, new Vector3(0f, 1.02f, -1.00f + cabinShift),
                new Vector3(1.05f, .44f, .12f), new Vector3(12f, 0f, 0f));
        }

        /// <summary>Side sculpting: skirts, door blade + shut-lines,
        /// handles, mirrors with indicator, fuel flap, side repeater.</summary>
        private static void BuildSides(Builder b, CarLod lod, bool hero, float cabinShift)
        {
            var high = lod == CarLod.High;
            var mediumPlus = AtLeast(lod, CarLod.Medium);
            for (var side = -1; side <= 1; side += 2)
            {
                // Side skirt with accent fin.
                b.Box(SubmeshDark, new Vector3(side * .905f, .20f, -.05f),
                    new Vector3(.11f, .17f, 1.98f), Vector3.zero);
                if (mediumPlus)
                    b.Box(hero ? SubmeshAccent : SubmeshDark,
                        new Vector3(side * .95f, .145f, -.05f),
                        new Vector3(.035f, .035f, 1.98f), Vector3.zero);
                // Diagonal door blade rising toward the rear haunch.
                b.Strip(SubmeshAccent, side * .918f, new Vector2(.78f, .33f),
                    new Vector2(-.88f, .59f), .045f, .11f);
                if (mediumPlus)
                {
                    // Door shut-lines (front + rear edges, sill line) and a
                    // shoulder crease highlight above the blade.
                    b.Tint = new Color(.25f, .25f, .28f);
                    b.Strip(SubmeshDark, side * .912f, new Vector2(.72f, .30f),
                        new Vector2(.66f, .80f), .02f, .022f);
                    b.Strip(SubmeshDark, side * .918f, new Vector2(-.62f, .32f),
                        new Vector2(-.58f, .82f), .02f, .022f);
                    b.Strip(SubmeshDark, side * .905f, new Vector2(.70f, .30f),
                        new Vector2(-.60f, .32f), .02f, .022f);
                    b.Tint = Color.white;
                    b.Strip(SubmeshBrightTrim, side * .925f, new Vector2(.95f, .735f),
                        new Vector2(-1.55f, .80f), .02f, .028f);
                    // Flush door handle + side repeater lamp.
                    b.Box(SubmeshBrightTrim, new Vector3(side * .912f, .725f, -.40f),
                        new Vector3(.03f, .032f, .21f), Vector3.zero);
                    b.Box(SubmeshAccent, new Vector3(side * .935f, .66f, .98f),
                        new Vector3(.025f, .045f, .16f), Vector3.zero);
                }
                if (high)
                {
                    // Fuel flap (right rear haunch) / charge port (left).
                    b.DiscFull(SubmeshDark, new Vector3(side * .938f, .74f, -1.62f),
                        .085f, side, 14);
                    b.RingFull(SubmeshBrightTrim, new Vector3(side * .942f, .74f, -1.62f),
                        .085f, .098f, side, 14);
                }
                // Mirror: stalk, painted head, glass face, indicator strip.
                b.Box(SubmeshDark, new Vector3(side * .94f, .94f, .58f + cabinShift),
                    new Vector3(.17f, .035f, .05f), Vector3.zero);
                b.Box(SubmeshPaint, new Vector3(side * 1.035f, .995f, .58f + cabinShift),
                    new Vector3(.095f, .125f, .21f), new Vector3(0f, side * -8f, 0f));
                b.Box(SubmeshGlass, new Vector3(side * 1.035f, .995f, .472f + cabinShift),
                    new Vector3(.075f, .095f, .015f), new Vector3(0f, side * -8f, 0f));
                if (mediumPlus)
                    b.Box(SubmeshAccent, new Vector3(side * 1.085f, .965f, .60f + cabinShift),
                        new Vector3(.02f, .028f, .16f), new Vector3(0f, side * -8f, 0f));
            }
        }

        /// <summary>Front fascia: splitter + canards, slatted grille,
        /// corner intakes, projector headlights with lens rings and DRL
        /// brow, hood creases and vents.</summary>
        private static void BuildFrontFascia(
            Builder b, CarLod lod, bool hero, float noseTop, float hoodTop)
        {
            var high = lod == CarLod.High;
            var mediumPlus = AtLeast(lod, CarLod.Medium);
            b.Box(SubmeshDark, new Vector3(0f, .155f, 2.00f),
                new Vector3(1.86f, .07f, .48f), Vector3.zero);
            b.Box(SubmeshAccent, new Vector3(0f, .135f, 2.235f),
                new Vector3(1.86f, .035f, .05f), Vector3.zero);
            // Grille: dark mouth, bright slats, accent brow bar.
            b.Box(SubmeshDark, new Vector3(0f, .405f, 2.105f),
                new Vector3(1.08f, .28f, .09f), new Vector3(10f, 0f, 0f));
            if (mediumPlus)
                for (var slat = 0; slat < (high ? 4 : 3); slat++)
                    b.Box(SubmeshBrightTrim,
                        new Vector3(0f, .325f + slat * .062f, 2.145f - slat * .011f),
                        new Vector3(1.00f, .022f, .03f), new Vector3(10f, 0f, 0f));
            b.Box(SubmeshAccent, new Vector3(0f, .555f, 2.135f),
                new Vector3(1.08f, .03f, .04f), new Vector3(10f, 0f, 0f));
            // Blank plate recess (unbranded, every LOD).
            b.Box(SubmeshBrightTrim, new Vector3(0f, .235f, 2.16f),
                    new Vector3(.50f, .13f, .03f), new Vector3(6f, 0f, 0f));

            for (var side = -1; side <= 1; side += 2)
            {
                // Corner intake with vertical fin.
                b.Box(SubmeshDark, new Vector3(side * .69f, .34f, 2.06f),
                    new Vector3(.42f, .21f, .10f), new Vector3(8f, side * -14f, 0f));
                if (high)
                    b.Box(SubmeshAccent, new Vector3(side * .69f, .34f, 2.105f),
                        new Vector3(.035f, .18f, .04f), new Vector3(8f, side * -14f, 0f));
                // Canard winglet on the bumper corner.
                if (mediumPlus)
                    b.Box(SubmeshDark, new Vector3(side * .90f, .42f, 1.98f),
                        new Vector3(.16f, .025f, .34f), new Vector3(-6f, side * -18f, side * 10f));
                // Headlight: dark housing, emissive lens, DRL brow; High
                // adds twin projector barrels with bright lens rings.
                b.Box(SubmeshDark, new Vector3(side * .565f, .60f, 2.005f),
                    new Vector3(.57f, .14f, .32f), new Vector3(-8f, side * -26f, side * 5f));
                b.Box(SubmeshHeadlight, new Vector3(side * .56f, .60f, 2.03f),
                    new Vector3(.53f, .10f, .30f), new Vector3(-8f, side * -26f, side * 5f));
                b.Box(SubmeshAccent, new Vector3(side * .56f, .685f, 2.01f),
                    new Vector3(.56f, .03f, .30f), new Vector3(-8f, side * -26f, side * 5f));
                if (high)
                    for (var lamp = 0; lamp < 2; lamp++)
                    {
                        var x = side * (.44f + lamp * .24f);
                        var z = 2.135f - lamp * .055f;
                        b.PrismZ(SubmeshBrightTrim, new Vector3(x, .60f, z - .03f),
                            .052f, .07f, 12);
                        b.RingZ(SubmeshHeadlight, new Vector3(x, .60f, z + .008f),
                            .030f, .052f, 12);
                    }
                // Hood vent with slats + hood crease line to the nose.
                b.Box(SubmeshDark, new Vector3(side * .42f, hoodTop + .006f, 1.18f),
                    new Vector3(.30f, .028f, .44f), new Vector3(-3f, side * 6f, 0f));
                if (high)
                    for (var slat = 0; slat < 3; slat++)
                        b.Box(SubmeshBrightTrim,
                            new Vector3(side * .42f, hoodTop + .022f, 1.06f + slat * .12f),
                            new Vector3(.26f, .012f, .035f), new Vector3(-3f, side * 6f, 0f));
                if (mediumPlus)
                    b.Strip(SubmeshDark, side * .60f, new Vector2(1.95f, noseTop + .075f),
                        new Vector2(.95f, hoodTop + .008f), .022f, .018f);
            }
            _ = hero;
        }

        /// <summary>Rear fascia: segmented light bar, diffuser with fins,
        /// quad exhausts with bright tips, plate, reflectors.</summary>
        private static void BuildRearFascia(Builder b, CarLod lod, bool hero, float deckTop)
        {
            var high = lod == CarLod.High;
            var mediumPlus = AtLeast(lod, CarLod.Medium);
            // Dark housing + emissive bar; High segments it into cells.
            b.Box(SubmeshDark, new Vector3(0f, .79f, -2.125f),
                new Vector3(1.52f, .15f, .05f), Vector3.zero);
            if (high)
            {
                for (var cell = -3; cell <= 3; cell++)
                    b.Box(SubmeshTaillight, new Vector3(cell * .205f, .79f, -2.145f),
                        new Vector3(.175f, .095f, .04f), Vector3.zero);
            }
            else
            {
                b.Box(SubmeshTaillight, new Vector3(0f, .79f, -2.14f),
                    new Vector3(1.44f, .095f, .05f), Vector3.zero);
            }
            for (var side = -1; side <= 1; side += 2)
            {
                b.Box(SubmeshTaillight, new Vector3(side * .79f, .79f, -2.06f),
                    new Vector3(.26f, .09f, .22f), new Vector3(0f, side * 24f, 0f));
                if (mediumPlus)
                    b.Box(SubmeshTaillight, new Vector3(side * .72f, .47f, -2.13f),
                        new Vector3(.30f, .05f, .04f), Vector3.zero); // reflector
            }
            // Diffuser tray + fins.
            b.Box(SubmeshDark, new Vector3(0f, .345f, -2.10f),
                new Vector3(1.54f, .30f, .14f), new Vector3(-8f, 0f, 0f));
            var fins = high ? 7 : mediumPlus ? 5 : 3;
            for (var fin = 0; fin < fins; fin++)
            {
                var x = fins == 1 ? 0f : Mathf.Lerp(-.66f, .66f, fin / (float)(fins - 1));
                b.Box(SubmeshDark, new Vector3(x, .24f, -2.16f),
                    new Vector3(.035f, .20f, .21f), Vector3.zero);
            }
            // Exhausts: quad tips (High/Medium), dual at Low.
            for (var side = -1; side <= 1; side += 2)
            {
                var tips = mediumPlus ? 2 : 1;
                for (var tip = 0; tip < tips; tip++)
                {
                    var x = side * (.50f + tip * .17f);
                    b.PrismZ(SubmeshBrightTrim, new Vector3(x, .32f, -2.17f),
                        .066f, .20f, high ? 14 : 10);
                    b.RingZ(SubmeshDark, new Vector3(x, .32f, -2.272f),
                        .042f, .066f, high ? 14 : 10);
                }
            }
            // Plate recess + blank plate.
            b.Box(SubmeshDark, new Vector3(0f, .60f, -2.14f),
                new Vector3(.54f, .17f, .03f), Vector3.zero);
            b.Box(SubmeshBrightTrim, new Vector3(0f, .60f, -2.158f),
                    new Vector3(.48f, .13f, .02f), Vector3.zero);
            _ = hero;
            _ = deckTop;
        }

        /// <summary>Original livery geometry + aero per style: this is what
        /// separates the four silhouettes at speed.</summary>
        private static void BuildLiveryAndAero(
            Builder b, CarStyle style, CarLod lod,
            float noseTop, float hoodTop, float deckTop, float roofTop)
        {
            var mediumPlus = AtLeast(lod, CarLod.Medium);
            switch (style)
            {
                case CarStyle.HeroCoupe:
                    // Twin centre stripes nose -> hood -> roof -> deck,
                    // side swoosh, swan-neck wing.
                    for (var side = -1; side <= 1; side += 2)
                    {
                        b.Strip(SubmeshAccent, side * .155f,
                            new Vector2(2.10f, noseTop + .012f),
                            new Vector2(.98f, hoodTop + .014f), .17f, .02f);
                        b.Strip(SubmeshAccent, side * .155f,
                            new Vector2(.32f, roofTop + .038f),
                            new Vector2(-1.0f, roofTop - .018f), .17f, .02f);
                        b.Strip(SubmeshAccent, side * .155f,
                            new Vector2(-1.38f, .945f),
                            new Vector2(-2.10f, deckTop + .006f), .17f, .02f);
                        if (mediumPlus)
                            b.Strip(SubmeshAccent, side * .922f,
                                new Vector2(.55f, .52f), new Vector2(-1.30f, .68f),
                                .04f, .07f);
                    }
                    Wing(b, lod, 1.16f, 1.88f, -1.96f, true);
                    break;
                case CarStyle.RivalCoupe:
                    // Offset twin stripes, door roundels, low lip spoiler.
                    for (var side = -1; side <= 1; side += 2)
                    {
                        b.Strip(SubmeshAccent, side * .20f,
                            new Vector2(2.08f, noseTop + .012f),
                            new Vector2(.98f, hoodTop + .014f), .13f, .02f);
                        if (mediumPlus)
                        {
                            b.DiscFull(SubmeshAccent,
                                new Vector3(side * .918f, .57f, .05f), .21f, side, 18);
                            b.DiscFull(SubmeshDark,
                                new Vector3(side * .926f, .57f, .05f), .155f, side, 18);
                            b.Box(SubmeshAccent, new Vector3(side * .934f, .57f, .05f),
                                new Vector3(.02f, .20f, .07f), Vector3.zero);
                        }
                    }
                    b.Box(SubmeshDark, new Vector3(0f, .985f, -2.02f),
                        new Vector3(1.66f, .05f, .30f), new Vector3(12f, 0f, 0f));
                    if (mediumPlus)
                        b.Box(SubmeshAccent, new Vector3(0f, 1.005f, -2.13f),
                            new Vector3(1.66f, .025f, .06f), new Vector3(12f, 0f, 0f));
                    break;
                case CarStyle.RivalMuscle:
                    // Hood scoop with accent mouth, ducktail, rear band,
                    // side spear.
                    b.Box(SubmeshDark, new Vector3(0f, hoodTop + .07f, 1.05f),
                        new Vector3(.56f, .15f, .72f), new Vector3(-2f, 0f, 0f));
                    b.Box(SubmeshAccent, new Vector3(0f, hoodTop + .075f, 1.42f),
                        new Vector3(.44f, .09f, .04f), Vector3.zero);
                    if (mediumPlus)
                        for (var slat = -1; slat <= 1; slat++)
                            b.Box(SubmeshBrightTrim,
                                new Vector3(slat * .15f, hoodTop + .075f, 1.445f),
                                new Vector3(.03f, .09f, .03f), Vector3.zero);
                    b.Box(SubmeshPaint, new Vector3(0f, 1.02f, -2.04f),
                        new Vector3(1.70f, .07f, .34f), new Vector3(18f, 0f, 0f));
                    b.Strip(SubmeshAccent, 0f, new Vector2(-1.45f, .968f),
                        new Vector2(-2.08f, deckTop + .045f), .52f, .02f);
                    if (mediumPlus)
                        for (var side = -1; side <= 1; side += 2)
                            b.Strip(SubmeshAccent, side * .928f,
                                new Vector2(1.55f, .62f), new Vector2(-1.70f, .66f),
                                .04f, .09f);
                    break;
                default: // RivalWedge
                    // Tall wing on a centre fin, diagonal slash livery.
                    b.Box(SubmeshAccent, new Vector3(0f, 1.08f, -1.88f),
                        new Vector3(.045f, .42f, .55f), new Vector3(-10f, 0f, 0f));
                    Wing(b, lod, 1.32f, 1.72f, -1.94f, false);
                    b.Strip(SubmeshAccent, 0f, new Vector2(2.10f, noseTop + .012f),
                        new Vector2(1.15f, hoodTop - .03f), .34f, .02f);
                    if (mediumPlus)
                        for (var side = -1; side <= 1; side += 2)
                        {
                            b.Strip(SubmeshAccent, side * .922f,
                                new Vector2(.85f, .30f), new Vector2(-.45f, .74f),
                                .04f, .13f);
                            b.Strip(SubmeshAccent, side * .922f,
                                new Vector2(.45f, .30f), new Vector2(-.85f, .74f),
                                .04f, .07f);
                        }
                    break;
            }
        }

        private static void Wing(
            Builder b, CarLod lod, float height, float width, float z, bool swanSupports)
        {
            // Main plane, accent under-plane, endplates, Gurney flap.
            b.Box(SubmeshPaint, new Vector3(0f, height, z),
                new Vector3(width, .045f, .34f), new Vector3(10f, 0f, 0f));
            b.Box(SubmeshAccent, new Vector3(0f, height - .038f, z + .02f),
                new Vector3(width, .025f, .30f), new Vector3(10f, 0f, 0f));
            if (AtLeast(lod, CarLod.Medium))
                b.Box(SubmeshDark, new Vector3(0f, height + .035f, z - .155f),
                    new Vector3(width * .96f, .05f, .025f), new Vector3(10f, 0f, 0f));
            for (var side = -1; side <= 1; side += 2)
            {
                b.Box(SubmeshAccent, new Vector3(side * (width * .5f), height - .02f, z),
                    new Vector3(.035f, .24f, .42f), Vector3.zero);
                if (swanSupports)
                    b.Strip(SubmeshDark, side * .52f, new Vector2(z + .28f, .92f),
                        new Vector2(z - .02f, height - .03f), .06f, .09f);
            }
        }

        // ------------------------------------------------------------------
        // Wheel: tire profile with tread blocks / grooves, sidewall rings,
        // rim barrel + lip, twin spokes, hub with lug nuts, brake disc and
        // accent caliper behind the spokes. Axle along X, outer face +X
        // (mirror by rotating 180 degrees about Y on the left side).
        // ------------------------------------------------------------------

        private static void BuildWheel(Builder b, CarLod lod)
        {
            var high = lod == CarLod.High;
            var mediumPlus = AtLeast(lod, CarLod.Medium);
            var sides = high ? 28 : mediumPlus ? 22 : 16;

            // Tire carcass: (x, radius) profile, inner bead to outer bead.
            var profile = new[]
            {
                new Vector2(-.15f, .295f), new Vector2(-.148f, .342f),
                new Vector2(-.10f, .366f), new Vector2(-.04f, WheelRadius),
                new Vector2(.04f, WheelRadius), new Vector2(.10f, .366f),
                new Vector2(.148f, .342f), new Vector2(.15f, .295f),
            };
            for (var p = 0; p < profile.Length - 1; p++)
                b.RevolvedBand(WheelSubmeshTire, profile[p], profile[p + 1], sides);
            // Outer sidewall down to the rim, inner cap.
            b.RevolvedBand(WheelSubmeshTire, new Vector2(.15f, .295f),
                new Vector2(.132f, .218f), sides);
            b.RevolvedBand(WheelSubmeshTire, new Vector2(-.15f, .10f),
                new Vector2(-.15f, .295f), sides);
            if (mediumPlus)
            {
                // Raised sidewall rings (lettering hint) + rim protector.
                b.RevolvedBand(WheelSubmeshTire, new Vector2(.150f, .272f),
                    new Vector2(.150f, .258f), sides);
                b.RevolvedBand(WheelSubmeshTire, new Vector2(.138f, .232f),
                    new Vector2(.146f, .220f), sides);
            }

            if (high)
            {
                // Chevron tread blocks: two angled rows, alternating.
                const int blocks = 24;
                for (var i = 0; i < blocks; i++)
                {
                    var angle = i / (float)blocks * 360f;
                    var rad = angle * Mathf.Deg2Rad;
                    for (var row = -1; row <= 1; row += 2)
                    {
                        var center = new Vector3(row * .068f,
                            Mathf.Cos(rad) * .358f, Mathf.Sin(rad) * .358f);
                        b.Box(WheelSubmeshTire, center,
                            new Vector3(.115f, .024f, .085f),
                            new Vector3(angle, row * 22f, 0f));
                    }
                }
            }
            else if (mediumPlus)
            {
                // Circumferential tread grooves (dark recessed bands).
                b.Tint = new Color(.35f, .35f, .38f);
                foreach (var x in new[] { -.07f, 0f, .07f })
                    b.RevolvedBand(WheelSubmeshTire, new Vector2(x - .012f, .371f),
                        new Vector2(x + .012f, .371f), sides);
                b.Tint = Color.white;
            }

            // Brake disc + hat behind the spokes, accent caliper at the
            // trailing edge. Disc is steel (Brake submesh), caliper accent.
            if (mediumPlus)
            {
                b.RevolvedBand(WheelSubmeshBrake, new Vector2(.015f, .185f),
                    new Vector2(.045f, .185f), sides);
                b.RevolvedBand(WheelSubmeshBrake, new Vector2(.045f, .185f),
                    new Vector2(.045f, .075f), sides);
                b.RevolvedBand(WheelSubmeshBrake, new Vector2(.015f, .075f),
                    new Vector2(.015f, .185f), sides);
                if (high)
                {
                    // Drilled-rotor hint: two groove rings on the face.
                    b.RevolvedBand(WheelSubmeshBrake, new Vector2(.047f, .160f),
                        new Vector2(.047f, .150f), sides);
                    b.RevolvedBand(WheelSubmeshBrake, new Vector2(.047f, .120f),
                        new Vector2(.047f, .110f), sides);
                }
                b.Box(WheelSubmeshAccent, new Vector3(.05f, .03f, -.14f),
                    new Vector3(.07f, .15f, .09f), new Vector3(-16f, 0f, 0f));
            }

            if (!mediumPlus)
            {
                b.RevolvedBand(WheelSubmeshBrake, new Vector2(.04f, .175f),
                    new Vector2(.04f, .07f), sides);
                b.Box(WheelSubmeshAccent, new Vector3(.05f, .03f, -.135f),
                    new Vector3(.07f, .14f, .085f), new Vector3(-16f, 0f, 0f));
            }

            // Rim barrel, recessed face, polished lip + accent pinstripe.
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.02f, .218f),
                new Vector2(.132f, .218f), sides);
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.02f, .218f),
                new Vector2(.02f, .06f), sides);
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.132f, .218f),
                new Vector2(.148f, .205f), sides);
            b.RevolvedBand(WheelSubmeshAccent, new Vector2(.140f, .196f),
                new Vector2(.146f, .212f), sides);

            // Spokes: five twin-spokes (High), five single (Medium/Low).
            var spokeCount = 5;
            for (var spoke = 0; spoke < spokeCount; spoke++)
            {
                var angle = spoke * 72f;
                if (high)
                {
                    for (var twin = -1; twin <= 1; twin += 2)
                    {
                        var a = angle + twin * 9f;
                        var rad = a * Mathf.Deg2Rad;
                        var center = new Vector3(.108f,
                            Mathf.Cos(rad) * .122f, Mathf.Sin(rad) * .122f);
                        b.Box(WheelSubmeshRim, center,
                            new Vector3(.052f, .255f, .052f), new Vector3(a, 0f, 0f));
                    }
                }
                else
                {
                    var rad = angle * Mathf.Deg2Rad;
                    var center = new Vector3(.105f,
                        Mathf.Cos(rad) * .118f, Mathf.Sin(rad) * .118f);
                    b.Box(WheelSubmeshRim, center,
                        new Vector3(.055f, .27f, .082f), new Vector3(angle, 0f, 0f));
                }
            }
            // Hub, centre cap, lug nuts (High/Medium).
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.065f, .074f),
                new Vector2(.148f, .074f), sides);
            b.RevolvedBand(WheelSubmeshAccent, new Vector2(.148f, .050f),
                new Vector2(.148f, .0f), sides);
            if (mediumPlus)
                for (var lug = 0; lug < 5; lug++)
                {
                    var rad = (lug * 72f + 36f) * Mathf.Deg2Rad;
                    b.Box(WheelSubmeshBrake,
                        new Vector3(.140f, Mathf.Cos(rad) * .058f, Mathf.Sin(rad) * .058f),
                        new Vector3(.028f, .026f, .026f), new Vector3(lug * 72f, 0f, 0f));
                }
        }

        // ------------------------------------------------------------------
        // Mesh accumulation. Loft/revolved vertices are shared (smooth
        // shading via RecalculateNormals); boxes/quads use split vertices
        // (flat shading). Vertex colours + planar UVs ride along.
        // ------------------------------------------------------------------

        private sealed class Builder
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Color> colors = new();
            private readonly List<Vector2> uvs = new();
            private readonly List<int>[] triangles;

            public Color Tint = Color.white;
            public Func<Vector3, Color> TintByPosition;

            public Builder(int submeshCount)
            {
                triangles = new List<int>[submeshCount];
                for (var i = 0; i < submeshCount; i++) triangles[i] = new List<int>();
            }

            private void Tri(int submesh, int a, int bIndex, int c)
            {
                triangles[submesh].Add(a);
                triangles[submesh].Add(bIndex);
                triangles[submesh].Add(c);
            }

            private int Add(Vector3 vertex)
            {
                vertices.Add(vertex);
                colors.Add(TintByPosition != null ? TintByPosition(vertex) : Tint);
                uvs.Add(new Vector2(vertex.x * .22f + .5f, vertex.z * .11f + .5f));
                return vertices.Count - 1;
            }

            /// <summary>Sweeps sculpted cross-section rings along +Z.
            /// Ring resolution follows LOD: 20 / 16 / 12 points.</summary>
            public void Loft(int submesh, Section[] sections, CarLod lod)
            {
                var ringStarts = new int[sections.Length];
                var ringPoints = 0;
                for (var s = 0; s < sections.Length; s++)
                {
                    ringStarts[s] = vertices.Count;
                    var ring = Ring(sections[s], lod);
                    ringPoints = ring.Length;
                    foreach (var point in ring) Add(point);
                }
                for (var s = 0; s < sections.Length - 1; s++)
                for (var j = 0; j < ringPoints; j++)
                {
                    var jNext = (j + 1) % ringPoints;
                    var a = ringStarts[s] + j;
                    var bIndex = ringStarts[s] + jNext;
                    var c = ringStarts[s + 1] + jNext;
                    var d = ringStarts[s + 1] + j;
                    Tri(submesh, a, bIndex, c);
                    Tri(submesh, a, c, d);
                }
                Cap(submesh, sections[0], lod, false);
                Cap(submesh, sections[sections.Length - 1], lod, true);
            }

            private void Cap(int submesh, Section section, CarLod lod, bool front)
            {
                var ring = Ring(section, lod);
                var center = Add(new Vector3(0f, (section.Top + section.Bottom) * .5f, section.Z));
                var start = vertices.Count;
                foreach (var point in ring) Add(point);
                for (var j = 0; j < ring.Length; j++)
                {
                    var next = (j + 1) % ring.Length;
                    if (front) Tri(submesh, center, start + j, start + next);
                    else Tri(submesh, center, start + next, start + j);
                }
            }

            // Counter-clockwise in XY viewed from +Z, from top centre down
            // the -X side, under, and up the +X side.
            private static Vector3[] Ring(Section s, CarLod lod)
            {
                var half = HalfProfile(s, lod);
                var ring = new Vector3[half.Length * 2 - 2];
                ring[0] = new Vector3(0f, half[0].y, s.Z);
                var write = 1;
                for (var i = 1; i < half.Length - 1; i++)
                    ring[write++] = new Vector3(-half[i].x, half[i].y, s.Z);
                ring[write++] = new Vector3(0f, half[half.Length - 1].y, s.Z);
                for (var i = half.Length - 2; i >= 1; i--)
                    ring[write++] = new Vector3(half[i].x, half[i].y, s.Z);
                return ring;
            }

            /// <summary>Half cross-section (x &gt;= 0), top centre to bottom
            /// centre: crown, deck edge, fender crown, shoulder crease,
            /// door inset, sill flare, underbody tuck.</summary>
            private static Vector2[] HalfProfile(Section s, CarLod lod)
            {
                var w = s.HalfWidth;
                var mid = (s.Shoulder + s.Bottom) * .5f;
                switch (lod)
                {
                    case CarLod.High:
                        return new[]
                        {
                            new Vector2(0f, s.Top),
                            new Vector2(s.TopHalfWidth * .55f, s.Top - .008f),
                            new Vector2(s.TopHalfWidth, s.Top - .032f),
                            new Vector2(w * .935f, s.Shoulder + .048f),
                            new Vector2(w * .995f, s.Shoulder),
                            new Vector2(w, mid + .07f),
                            new Vector2(w * .972f, mid - .09f),
                            new Vector2(w * .99f, s.Bottom + .17f),
                            new Vector2(w * .93f, s.Bottom + .055f),
                            new Vector2(w * .72f, s.Bottom),
                            new Vector2(0f, s.Bottom),
                        };
                    case CarLod.Medium:
                        return new[]
                        {
                            new Vector2(0f, s.Top),
                            new Vector2(s.TopHalfWidth, s.Top - .028f),
                            new Vector2(w * .96f, s.Shoulder + .032f),
                            new Vector2(w, s.Shoulder - .05f),
                            new Vector2(w * .982f, mid),
                            new Vector2(w * .97f, s.Bottom + .13f),
                            new Vector2(w * .90f, s.Bottom + .045f),
                            new Vector2(w * .72f, s.Bottom),
                            new Vector2(0f, s.Bottom),
                        };
                    default:
                        return new[]
                        {
                            new Vector2(0f, s.Top),
                            new Vector2(s.TopHalfWidth, s.Top - .025f),
                            new Vector2(w * .985f, s.Shoulder),
                            new Vector2(w, mid),
                            new Vector2(w * .965f, s.Bottom + .09f),
                            new Vector2(w * .76f, s.Bottom),
                            new Vector2(0f, s.Bottom),
                        };
                }
            }

            /// <summary>Flat strip in the YZ plane at fixed x (stripes,
            /// pillars, blades). Points are (z, y); width across X,
            /// thickness along the strip normal.</summary>
            public void Strip(int submesh, float x, Vector2 from, Vector2 to,
                float width, float thickness)
            {
                var dz = to.x - from.x;
                var dy = to.y - from.y;
                var length = Mathf.Sqrt(dz * dz + dy * dy);
                var center = new Vector3(x, (from.y + to.y) * .5f, (from.x + to.x) * .5f);
                var pitch = -Mathf.Atan2(dy, dz) * Mathf.Rad2Deg;
                Box(submesh, center, new Vector3(width, thickness, length),
                    new Vector3(pitch, 0f, 0f));
            }

            public void Box(int submesh, Vector3 center, Vector3 size, Vector3 eulerDegrees)
            {
                var rotation = Quaternion.Euler(eulerDegrees);
                var h = size * .5f;
                var faces = new[]
                {
                    new[] { new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z) },
                    new[] { new Vector3(h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z) },
                    new[] { new Vector3(h.x, -h.y, h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z) },
                    new[] { new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, h.z), new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, h.y, -h.z) },
                    new[] { new Vector3(-h.x, h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z) },
                    new[] { new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z) },
                };
                foreach (var face in faces)
                {
                    var start = vertices.Count;
                    foreach (var corner in face) Add(center + rotation * corner);
                    Tri(submesh, start, start + 1, start + 2);
                    Tri(submesh, start, start + 2, start + 3);
                }
            }

            /// <summary>Upper-arc disc in the YZ plane facing ±X (arch well;
            /// never dips below the road).</summary>
            public void Disc(int submesh, Vector3 center, float radius, int facing, int sides)
            {
                var centerIndex = Add(center);
                var start = vertices.Count;
                for (var i = 0; i <= sides; i++)
                {
                    var a = Mathf.Lerp(-25f, 205f, i / (float)sides) * Mathf.Deg2Rad;
                    Add(center + new Vector3(0f, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius));
                }
                for (var i = 0; i < sides; i++)
                {
                    if (facing > 0) Tri(submesh, centerIndex, start + i + 1, start + i);
                    else Tri(submesh, centerIndex, start + i, start + i + 1);
                }
            }

            /// <summary>Full disc in the YZ plane facing ±X (roundel, flap).</summary>
            public void DiscFull(int submesh, Vector3 center, float radius, int facing, int sides)
            {
                var centerIndex = Add(center);
                var start = vertices.Count;
                for (var i = 0; i < sides; i++)
                {
                    var a = i / (float)sides * Mathf.PI * 2f;
                    Add(center + new Vector3(0f, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius));
                }
                for (var i = 0; i < sides; i++)
                {
                    var next = (i + 1) % sides;
                    if (facing > 0) Tri(submesh, centerIndex, start + next, start + i);
                    else Tri(submesh, centerIndex, start + i, start + next);
                }
            }

            /// <summary>Upper-arc annulus in the YZ plane facing ±X (arch lip).</summary>
            public void Ring(int submesh, Vector3 center, float inner, float outer,
                int facing, int sides)
            {
                var start = vertices.Count;
                for (var i = 0; i <= sides; i++)
                {
                    var a = Mathf.Lerp(-25f, 205f, i / (float)sides) * Mathf.Deg2Rad;
                    var dir = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                    Add(center + dir * inner);
                    Add(center + dir * outer);
                }
                for (var i = 0; i < sides; i++)
                {
                    var i0 = start + i * 2; var o0 = i0 + 1;
                    var i1 = start + (i + 1) * 2; var o1 = i1 + 1;
                    if (facing > 0) { Tri(submesh, i0, o1, o0); Tri(submesh, i0, i1, o1); }
                    else { Tri(submesh, i0, o0, o1); Tri(submesh, i0, o1, i1); }
                }
            }

            /// <summary>Full annulus in the YZ plane facing ±X.</summary>
            public void RingFull(int submesh, Vector3 center, float inner, float outer,
                int facing, int sides)
            {
                var start = vertices.Count;
                for (var i = 0; i < sides; i++)
                {
                    var a = i / (float)sides * Mathf.PI * 2f;
                    var dir = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                    Add(center + dir * inner);
                    Add(center + dir * outer);
                }
                for (var i = 0; i < sides; i++)
                {
                    var next = (i + 1) % sides;
                    var i0 = start + i * 2; var o0 = i0 + 1;
                    var i1 = start + next * 2; var o1 = i1 + 1;
                    if (facing > 0) { Tri(submesh, i0, o1, o0); Tri(submesh, i0, i1, o1); }
                    else { Tri(submesh, i0, o0, o1); Tri(submesh, i0, o1, i1); }
                }
            }

            /// <summary>Short cylinder along Z, capped at the rear face
            /// (exhaust tip, projector barrel).</summary>
            public void PrismZ(int submesh, Vector3 center, float radius, float length, int sides)
            {
                var start = vertices.Count;
                for (var end = 0; end < 2; end++)
                {
                    var z = center.z + (end == 0 ? -length * .5f : length * .5f);
                    for (var i = 0; i < sides; i++)
                    {
                        var a = i / (float)sides * Mathf.PI * 2f;
                        Add(new Vector3(center.x + Mathf.Cos(a) * radius,
                            center.y + Mathf.Sin(a) * radius, z));
                    }
                }
                for (var i = 0; i < sides; i++)
                {
                    var next = (i + 1) % sides;
                    Tri(submesh, start + i, start + next, start + sides + next);
                    Tri(submesh, start + i, start + sides + next, start + sides + i);
                }
                var capCenter = Add(new Vector3(center.x, center.y, center.z - length * .5f));
                for (var i = 0; i < sides; i++)
                    Tri(submesh, capCenter, start + (i + 1) % sides, start + i);
            }

            /// <summary>Flat annulus in the XY plane facing -Z (exhaust /
            /// lens ring).</summary>
            public void RingZ(int submesh, Vector3 center, float inner, float outer, int sides)
            {
                var start = vertices.Count;
                for (var i = 0; i < sides; i++)
                {
                    var a = i / (float)sides * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    Add(center + dir * inner);
                    Add(center + dir * outer);
                }
                for (var i = 0; i < sides; i++)
                {
                    var next = (i + 1) % sides;
                    var i0 = start + i * 2; var o0 = i0 + 1;
                    var i1 = start + next * 2; var o1 = i1 + 1;
                    Tri(submesh, i0, o1, o0);
                    Tri(submesh, i0, i1, o1);
                }
            }

            /// <summary>Band of a surface of revolution about the X axis.
            /// Profile points are (x, radius); winding faces away from the
            /// profile direction of travel.</summary>
            public void RevolvedBand(int submesh, Vector2 from, Vector2 to, int sides)
            {
                var start = vertices.Count;
                foreach (var point in new[] { from, to })
                for (var i = 0; i < sides; i++)
                {
                    var a = i / (float)sides * Mathf.PI * 2f;
                    Add(new Vector3(point.x, Mathf.Cos(a) * point.y, Mathf.Sin(a) * point.y));
                }
                for (var i = 0; i < sides; i++)
                {
                    var next = (i + 1) % sides;
                    Tri(submesh, start + i, start + next, start + sides + next);
                    Tri(submesh, start + i, start + sides + next, start + sides + i);
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uvs);
                mesh.subMeshCount = triangles.Length;
                for (var i = 0; i < triangles.Length; i++)
                    mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
