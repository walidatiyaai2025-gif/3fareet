using System;
using System.Collections.Generic;
using Afareet.Vehicle.Presentation;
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
    /// Rear readability (playtest fix): the deck tapers in plan and
    /// drops toward the tail while the haunches over the rear axle stay
    /// the widest point, so from the chase camera the car reads as
    /// haunches + tapered deck + wing, not a slab. The tail carries a
    /// full-width light bar with indicator/reverse segments, a bright
    /// divider strip, a raised diffuser with a bright lower edge and
    /// protruding exhaust tips; arch wells are lighter than the tyre
    /// and sit inboard of it so the rear tyres silhouette against them.
    ///
    /// Mobile triangle budgets (body / one wheel / whole car):
    ///   High   6800 / 2800 / ~18000  (hero + rivals near camera)
    ///   Medium 3800 / 1500 /  ~9800  (rivals mid-field)
    ///   Low    1700 /  800 /  ~4900  (far field / low-end devices)
    /// 95% wave: High/Medium lofts are Catmull-Rom subdivided and the
    /// cross-section profile is denser/rounder (26-point ring), with angle-based
    /// smoothing groups (42 deg) in ToMesh — no slab facets from the
    /// chase camera, creases stay crisp. Budgets rose only at the
    /// near-camera LODs; Low is unchanged in spirit.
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
        public const float WheelWidth = .32f;

        /// <summary>Documented per-LOD triangle ceilings (body, wheel).</summary>
        public static readonly int[] BodyTriangleBudgets = { 6800, 3800, 1700 };
        public static readonly int[] WheelTriangleBudgets = { 2800, 1500, 800 };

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

        /// <summary>Catmull-Rom subdivision of loft sections: inserts
        /// smooth interpolated rings so panel curvature reads continuous
        /// instead of faceted between authored stations. Tier-gated via
        /// policy (High 2 passes, Medium 1, Low 0); build-time only.</summary>
        private static Section[] Subdivide(Section[] all, CarLod lod)
        {
            var passes = CarPresentationPolicy.LoftSubdivisions(
                lod == CarLod.High ? 2 : lod == CarLod.Medium ? 1 : 0);
            var current = all;
            for (var pass = 0; pass < passes; pass++)
            {
                var next = new List<Section>(current.Length * 2 - 1);
                for (var i = 0; i < current.Length - 1; i++)
                {
                    next.Add(current[i]);
                    var p0 = current[Mathf.Max(0, i - 1)];
                    var p1 = current[i];
                    var p2 = current[i + 1];
                    var p3 = current[Mathf.Min(current.Length - 1, i + 2)];
                    next.Add(new Section(
                        (p1.Z + p2.Z) * .5f,
                        Catmull(p0.HalfWidth, p1.HalfWidth, p2.HalfWidth, p3.HalfWidth),
                        Catmull(p0.Bottom, p1.Bottom, p2.Bottom, p3.Bottom),
                        Catmull(p0.Top, p1.Top, p2.Top, p3.Top),
                        Catmull(p0.TopHalfWidth, p1.TopHalfWidth, p2.TopHalfWidth, p3.TopHalfWidth),
                        Catmull(p0.Shoulder, p1.Shoulder, p2.Shoulder, p3.Shoulder)));
                }
                next.Add(current[current.Length - 1]);
                current = next.ToArray();
            }
            return current;
        }

        private static float Catmull(float p0, float p1, float p2, float p3)
        {
            // Midpoint (t=.5) Catmull-Rom, clamped to the segment range so
            // haunch/nose stations never overshoot into bulges.
            var v = .5f * (2f * p1 + (p2 - p0) * .5f
                + (2f * p0 - 5f * p1 + 4f * p2 - p3) * .25f
                + (3f * (p1 - p2) + p3 - p0) * .125f);
            return Mathf.Clamp(v, Mathf.Min(p1, p2) - .01f, Mathf.Max(p1, p2) + .01f);
        }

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
            var haunch = hero ? .985f : .945f; // concept: widest rear haunches
            var sections = new[]
            {
                // Tapered tail: narrower and lower than the haunch, deck
                // crown pulled in, valance raised so the diffuser and
                // rear tyres are not buried in a full-height slab.
                new Section(-2.14f, .78f, .37f, deckTop - .065f, .44f, .71f),
                new Section(-2.02f, .865f, .27f, deckTop - .015f, .58f, .79f),
                new Section(-1.78f, .925f, .215f, deckTop - .005f, .67f, .82f),
                new Section(-1.35f, haunch, .20f, .90f, .70f, .79f), // rear haunch
                new Section(-.95f, .92f, .185f, .865f, .69f, .765f),
                new Section(-.55f, .885f, .18f, .85f, .68f, .75f),   // tucked waist
                new Section(-.10f, .89f, .18f, .84f, .67f, .74f),
                new Section(.35f, .89f, .18f, .83f, .66f, .73f),
                new Section(.80f, .91f, .18f, hoodTop - .01f, .67f, .72f),
                new Section(1.15f, .93f, .19f, hoodTop, .68f, .715f),
                new Section(1.35f, .945f, .20f, hoodTop - .02f, .68f, .71f), // front fender
                new Section(1.72f, .915f, .215f, noseTop + .17f, .64f, noseTop + .08f),
                new Section(1.96f, .845f, .24f, noseTop + .07f, .54f, noseTop + .01f),
                new Section(2.14f, .68f, .34f, noseTop - .02f, .40f, noseTop - .07f),
            };
            // Baked AO: sills and underbody darken toward the road.
            b.TintByPosition = p => Color.Lerp(
                new Color(.45f, .45f, .5f), Color.white,
                Mathf.Clamp01((p.y - .15f) / .55f));
            b.Loft(SubmeshPaint, Subdivide(Pick(sections, lod), lod), lod);
            b.TintByPosition = null;

            // Glasshouse. Muscle cabin sits back, wedge glass runs long.
            // Concept hero sits lower/sleeker than the rivals.
            var roofTop = muscle ? 1.36f : hero ? 1.27f : 1.31f;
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
            b.Loft(SubmeshGlass, Subdivide(PickGlass(glass, lod), lod), lod);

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
                // Fake arch well on the body surface (the loft is solid
                // over the wheel): tinted lighter than the tyre so the
                // tyre silhouettes against it from behind instead of
                // merging into a black arch, and well inboard of the
                // tyre's outer face (x=±1.18). Disc radius leaves ~70mm
                // of arch clearance over the .37 tyre.
                var center = new Vector3(side * .95f, .38f, axle * 1.35f);
                b.Tint = new Color(.62f, .62f, .68f);
                b.Disc(SubmeshDark, center, .425f, side, archSides);
                b.Tint = Color.white;
                b.Ring(SubmeshDark, center + new Vector3(side * .012f, 0f, 0f),
                    .425f, .46f, side, archSides);
                if (mediumPlus)
                    b.Ring(SubmeshPaint, center + new Vector3(side * .024f, 0f, 0f),
                        .46f, .492f, side, archSides);
                if (hero && mediumPlus)
                    b.Ring(SubmeshAccent, center + new Vector3(side * .034f, 0f, 0f),
                        .492f, .504f, side, archSides);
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

        /// <summary>Rear fascia, layered so the tail reads in bands
        /// from the chase camera instead of one slab: deck lip, dark
        /// lamp housing with a continuous full-width light bar (amber
        /// indicator segments at the outer ends, white reverse lamps
        /// inboard, wrap-around corner lamps), bright divider strip,
        /// inset valance with plate and reflectors, raised diffuser
        /// with fins and a bright lower edge, protruding exhaust tips
        /// in dark surrounds. Every band exists at every LOD; High adds
        /// segment grooves and extra fins.</summary>
        private static void BuildRearFascia(Builder b, CarLod lod, bool hero, float deckTop)
        {
            var high = lod == CarLod.High;
            var mediumPlus = AtLeast(lod, CarLod.Medium);

            // Ducktail deck lip: painted blade overhanging the lamp
            // housing, thin accent edge on the hero only.
            b.Box(SubmeshPaint, new Vector3(0f, deckTop - .035f, -2.10f),
                new Vector3(1.42f, .045f, .22f), new Vector3(14f, 0f, 0f));
            if (hero)
                b.Box(SubmeshAccent, new Vector3(0f, deckTop - .062f, -2.185f),
                    new Vector3(1.42f, .018f, .035f), new Vector3(14f, 0f, 0f));

            // Lamp housing + continuous light bar. The bar is one
            // emissive strip at every LOD (no dark gaps); High overlays
            // thin dark segment grooves on its face.
            b.Box(SubmeshDark, new Vector3(0f, .795f, -2.115f),
                new Vector3(1.62f, .16f, .06f), Vector3.zero);
            // Five-segment bar wrapping the tail curvature (centre proud,
            // ends swept forward into the haunches) — one continuous
            // emissive line, no flat slab, no dark gaps.
            for (var seg = -2; seg <= 2; seg++)
                b.Box(SubmeshTaillight,
                    new Vector3(seg * .315f, .795f, -2.148f + Mathf.Abs(seg) * .022f),
                    new Vector3(.325f, .095f, .045f),
                    new Vector3(0f, seg * -9f, 0f));
            if (high)
                for (var groove = -3; groove <= 3; groove++)
                    if (groove != 0)
                        b.Box(SubmeshDark,
                            new Vector3(groove * .20f, .795f, -2.163f),
                            new Vector3(.016f, .10f, .01f), Vector3.zero);
            for (var side = -1; side <= 1; side += 2)
            {
                // Amber indicator segment at the outer end of the bar
                // (accent submesh is the car's gold/amber emitter) and a
                // white reverse lamp inboard, below the bar.
                b.Box(SubmeshAccent, new Vector3(side * .705f, .795f, -2.148f),
                    new Vector3(.15f, .10f, .04f), Vector3.zero);
                b.Box(SubmeshHeadlight, new Vector3(side * .30f, .662f, -2.135f),
                    new Vector3(.17f, .045f, .04f), Vector3.zero);
                // Wrap-around corner lamp tying the bar into the haunch.
                b.Box(SubmeshTaillight, new Vector3(side * .795f, .795f, -2.03f),
                    new Vector3(.20f, .09f, .26f), new Vector3(0f, side * 28f, 0f));
                // Reflector low on the valance corner.
                if (mediumPlus)
                    b.Box(SubmeshTaillight, new Vector3(side * .66f, .475f, -2.125f),
                        new Vector3(.26f, .045f, .04f), Vector3.zero);
            }

            // Bright divider strip: the horizontal break between the
            // lamp band and the bumper/valance below it.
            b.Box(SubmeshBrightTrim, new Vector3(0f, .705f, -2.13f),
                new Vector3(1.50f, .028f, .035f), Vector3.zero);

            // Inset dark valance panel + plate recess + blank plate.
            b.Box(SubmeshDark, new Vector3(0f, .555f, -2.115f),
                new Vector3(1.34f, .24f, .05f), Vector3.zero);
            b.Box(SubmeshBrightTrim, new Vector3(0f, .565f, -2.145f),
                new Vector3(.48f, .13f, .025f), Vector3.zero);

            // Raised diffuser: narrower than the haunches so the rear
            // tyres stay visible outboard of it, fins, and a bright
            // lower edge that catches light against the road.
            b.Box(SubmeshDark, new Vector3(0f, .36f, -2.06f),
                new Vector3(1.36f, .26f, .20f), new Vector3(-10f, 0f, 0f));
            var fins = high ? 7 : mediumPlus ? 5 : 3;
            for (var fin = 0; fin < fins; fin++)
            {
                var x = Mathf.Lerp(-.58f, .58f, fin / (float)(fins - 1));
                b.Box(SubmeshDark, new Vector3(x, .255f, -2.13f),
                    new Vector3(.032f, .19f, .24f), Vector3.zero);
            }
            b.Box(SubmeshBrightTrim, new Vector3(0f, .175f, -2.16f),
                new Vector3(1.30f, .03f, .05f), Vector3.zero);
            if (hero)
                b.Box(SubmeshAccent, new Vector3(0f, .205f, -2.165f),
                    new Vector3(1.30f, .016f, .04f), Vector3.zero);

            // Exhausts: quad tips (High/Medium), dual at Low, larger and
            // protruding past the diffuser face, each in a dark surround
            // so the bright rim reads against the valance.
            for (var side = -1; side <= 1; side += 2)
            {
                var tips = mediumPlus ? 2 : 1;
                for (var tip = 0; tip < tips; tip++)
                {
                    var x = side * (.44f + tip * .185f);
                    b.Box(SubmeshDark, new Vector3(x, .315f, -2.14f),
                        new Vector3(.16f, .16f, .06f), Vector3.zero);
                    // Dark heat-stained tip body; only a thin machined
                    // rim catches light. No emissive halo/orb geometry.
                    b.PrismZ(SubmeshDark, new Vector3(x, .315f, -2.17f),
                        .068f, .22f, high ? 16 : 12);
                    b.RingZ(SubmeshBrightTrim, new Vector3(x, .315f, -2.282f),
                        .056f, .068f, high ? 16 : 12);
                    b.RingZ(SubmeshDark, new Vector3(x, .315f, -2.283f),
                        .0f, .056f, high ? 16 : 12);
                }
            }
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
                    // Concept silhouette (original geometry): glossy
                    // violet body, wide metallic-gold roof + rear-deck
                    // panels, slim gold hood pinstripes, gold side
                    // intake blade behind the door, and a taller,
                    // wider swan-neck GT wing (still inside the
                    // haunch width) with gold endplate caps.
                    for (var side = -1; side <= 1; side += 2)
                    {
                        b.Strip(SubmeshAccent, side * .075f,
                            new Vector2(2.10f, noseTop + .012f),
                            new Vector2(.98f, hoodTop + .014f), .045f, .016f);
                        if (mediumPlus)
                        {
                            // Dark side intake + gold blade sweeping
                            // into the rear haunch.
                            b.Box(SubmeshDark,
                                new Vector3(side * .925f, .58f, -.72f),
                                new Vector3(.05f, .30f, .62f),
                                new Vector3(0f, 0f, side * -6f));
                            b.Strip(SubmeshAccent, side * .945f,
                                new Vector2(-.35f, .44f),
                                new Vector2(-1.42f, .74f), .05f, .10f);
                            b.Strip(SubmeshAccent, side * .922f,
                                new Vector2(.55f, .52f), new Vector2(-.30f, .60f),
                                .04f, .045f);
                        }
                    }
                    // Gold roof panel + gold deck panel (concept's
                    // two-tone crown), following the glasshouse/deck.
                    // Crowned gold roof/deck: centre panel + two
                    // shoulder panels angled down the glasshouse crown,
                    // so the gold wraps the form instead of a flat slab.
                    for (var panel = -1; panel <= 1; panel++)
                    {
                        var drop = panel == 0 ? 0f : .045f;
                        b.Strip(SubmeshAccent, panel * .27f,
                            new Vector2(.30f, roofTop + .040f - drop),
                            new Vector2(-1.02f, roofTop - .016f - drop), .28f, .018f);
                        b.Strip(SubmeshAccent, panel * .25f,
                            new Vector2(-1.40f, .948f - drop * .7f),
                            new Vector2(-1.98f, deckTop + .004f - drop * .7f), .26f, .018f);
                    }
                    Wing(b, lod, 1.20f, 1.86f, -2.02f, true, hero: true);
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
                    Wing(b, lod, 1.32f, 1.72f, -1.94f, false, hero: false);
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
            Builder b, CarLod lod, float height, float width, float z,
            bool swanSupports, bool hero)
        {
            // Main plane + Gurney flap. The hero wing is painted/dark
            // with only a thin accent trailing edge and endplate caps —
            // the old full-width emissive under-plane and endplates were
            // the glowing slab seen from behind. The wedge rival keeps
            // the loud accent wing as its silhouette signature.
            // Airfoil read: thick leading edge tapering to a thin
            // trailing edge, in three spanwise panels with slight
            // dihedral/sweep so it integrates with the haunches.
            for (var panel = -1; panel <= 1; panel++)
            {
                var px = panel * width * .333f;
                var lift = Mathf.Abs(panel) * .018f;
                b.Box(SubmeshPaint, new Vector3(px, height + lift, z + .07f),
                    new Vector3(width * .34f, .05f, .16f),
                    new Vector3(10f, panel * -4f, panel * 3f));
                b.Box(SubmeshPaint, new Vector3(px, height - .012f + lift, z - .08f),
                    new Vector3(width * .34f, .026f, .17f),
                    new Vector3(10f, panel * -4f, panel * 3f));
            }
            b.Box(hero ? SubmeshDark : SubmeshAccent,
                new Vector3(0f, height - .038f, z + .02f),
                new Vector3(width, .025f, .28f), new Vector3(10f, 0f, 0f));
            if (hero)
                b.Box(SubmeshAccent, new Vector3(0f, height - .018f, z - .155f),
                    new Vector3(width, .02f, .03f), new Vector3(10f, 0f, 0f));
            if (AtLeast(lod, CarLod.Medium))
                b.Box(SubmeshDark, new Vector3(0f, height + .035f, z - .145f),
                    new Vector3(width * .96f, .05f, .025f), new Vector3(10f, 0f, 0f));
            for (var side = -1; side <= 1; side += 2)
            {
                // Shaped endplate: tall front, tapered rear (two angled
                // plates), gold cap on the hero.
                b.Box(hero ? SubmeshDark : SubmeshAccent,
                    new Vector3(side * (width * .5f), height - .01f, z + .09f),
                    new Vector3(.032f, hero ? .21f : .24f, .22f), Vector3.zero);
                b.Box(hero ? SubmeshDark : SubmeshAccent,
                    new Vector3(side * (width * .5f), height - .045f, z - .12f),
                    new Vector3(.032f, hero ? .14f : .18f, .22f),
                    new Vector3(-12f, 0f, 0f));
                if (hero && AtLeast(lod, CarLod.Medium))
                    b.Box(SubmeshAccent,
                        new Vector3(side * (width * .5f), height + .085f, z),
                        new Vector3(.04f, .025f, .40f), Vector3.zero);
                if (swanSupports)
                {
                    // Swan-neck supports with visible foot pads on the
                    // deck, so the wing reads as mounted, not floating.
                    b.Strip(SubmeshDark, side * .50f, new Vector2(z + .30f, .90f),
                        new Vector2(z - .02f, height - .03f), .085f, .10f);
                    b.Box(SubmeshDark, new Vector3(side * .50f, .905f, z + .30f),
                        new Vector3(.13f, .035f, .20f), Vector3.zero);
                }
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
            var sides = high ? 36 : mediumPlus ? 26 : 18;

            // Tire carcass: (x, radius) profile, inner bead to outer
            // bead. .32 wide so a real band of tyre shows outboard of
            // the haunch from directly behind.
            // Torus-ish carcass: rounded shoulders rolling into a
            // slightly crowned tread band, no slab sidewalls.
            var profile = new[]
            {
                new Vector2(-.16f, .292f), new Vector2(-.162f, .322f),
                new Vector2(-.152f, .348f), new Vector2(-.128f, .362f),
                new Vector2(-.09f, .369f), new Vector2(-.04f, WheelRadius),
                new Vector2(.04f, WheelRadius), new Vector2(.09f, .369f),
                new Vector2(.128f, .362f), new Vector2(.152f, .348f),
                new Vector2(.162f, .322f), new Vector2(.16f, .292f),
            };
            for (var p = 0; p < profile.Length - 1; p++)
                b.RevolvedBand(WheelSubmeshTire, profile[p], profile[p + 1], sides);
            // Outer sidewall down to the rim, inner cap.
            b.RevolvedBand(WheelSubmeshTire, new Vector2(.16f, .295f),
                new Vector2(.140f, .218f), sides);
            b.RevolvedBand(WheelSubmeshTire, new Vector2(-.16f, .10f),
                new Vector2(-.16f, .295f), sides);
            // Gold sidewall ring (rim submesh) at every LOD: the bright
            // circle that makes the rear wheel read at night.
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.161f, .286f),
                new Vector2(.161f, .270f), sides);
            if (mediumPlus)
            {
                // Raised sidewall ring (lettering hint) + rim protector.
                b.RevolvedBand(WheelSubmeshTire, new Vector2(.160f, .258f),
                    new Vector2(.160f, .246f), sides);
                b.RevolvedBand(WheelSubmeshTire, new Vector2(.146f, .232f),
                    new Vector2(.154f, .220f), sides);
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
            else
            {
                // Circumferential tread grooves at Medium AND Low: from
                // behind, the tread band is most of what shows of the
                // tyre, so it needs structure at every LOD.
                b.Tint = new Color(.35f, .35f, .38f);
                foreach (var x in mediumPlus
                             ? new[] { -.075f, 0f, .075f }
                             : new[] { -.06f, .06f })
                    b.RevolvedBand(WheelSubmeshTire, new Vector2(x - .013f, .371f),
                        new Vector2(x + .013f, .371f), sides);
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
                new Vector2(.140f, .218f), sides);
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.02f, .218f),
                new Vector2(.02f, .06f), sides);
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.140f, .218f),
                new Vector2(.156f, .205f), sides);
            b.RevolvedBand(WheelSubmeshAccent, new Vector2(.148f, .196f),
                new Vector2(.154f, .212f), sides);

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
                new Vector2(.156f, .074f), sides);
            b.RevolvedBand(WheelSubmeshAccent, new Vector2(.156f, .050f),
                new Vector2(.156f, .0f), sides);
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
                        // Rounded crown -> deck-edge roll -> fender
                        // haunch -> shoulder crease -> door inset curve
                        // -> sill flare -> underbody tuck. Extra roll
                        // points + 42deg smoothing = no slab facets.
                        return new[]
                        {
                            new Vector2(0f, s.Top),
                            new Vector2(s.TopHalfWidth * .72f, s.Top - .012f),
                            new Vector2(s.TopHalfWidth, s.Top - .034f),
                            new Vector2((s.TopHalfWidth + w) * .5f, (s.Top + s.Shoulder) * .5f + .012f),
                            new Vector2(w * .945f, s.Shoulder + .042f),
                            new Vector2(w * .992f, s.Shoulder + .008f),
                            new Vector2(w, s.Shoulder - .045f),
                            new Vector2(w * .995f, mid + .06f),
                            new Vector2(w * .972f, mid - .05f),
                            new Vector2(w * .988f, s.Bottom + .16f),
                            new Vector2(w * .955f, s.Bottom + .085f),
                            new Vector2(w * .88f, s.Bottom + .028f),
                            new Vector2(w * .70f, s.Bottom),
                            new Vector2(0f, s.Bottom),
                        };
                    case CarLod.Medium:
                        return new[]
                        {
                            new Vector2(0f, s.Top),
                            new Vector2(s.TopHalfWidth * .6f, s.Top - .008f),
                            new Vector2(s.TopHalfWidth, s.Top - .03f),
                            new Vector2(w * .95f, s.Shoulder + .04f),
                            new Vector2(w * .995f, s.Shoulder - .01f),
                            new Vector2(w, mid + .04f),
                            new Vector2(w * .972f, mid - .08f),
                            new Vector2(w * .985f, s.Bottom + .14f),
                            new Vector2(w * .93f, s.Bottom + .05f),
                            new Vector2(w * .71f, s.Bottom),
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
                mesh.SetNormals(SmoothedNormals());
                mesh.RecalculateBounds();
                return mesh;
            }

            /// <summary>Smoothing groups by angle: faces meeting at a
            /// shared position average their normals only when within
            /// SmoothingAngleDegrees of the vertex's own faces. Loft /
            /// profile / revolved surfaces shade smooth (even across
            /// split cap/strip vertices); shoulder creases and box
            /// edges stay hard. Build-time only, cached with the mesh.</summary>
            private Vector3[] SmoothedNormals()
            {
                var faceNormals = new List<Vector3>();
                var incident = new List<int>[vertices.Count];
                for (var i = 0; i < incident.Length; i++) incident[i] = new List<int>();
                foreach (var sub in triangles)
                    for (var t = 0; t + 2 < sub.Count; t += 3)
                    {
                        var a = sub[t]; var bIdx = sub[t + 1]; var c = sub[t + 2];
                        var n = Vector3.Cross(vertices[bIdx] - vertices[a],
                            vertices[c] - vertices[a]);
                        if (n.sqrMagnitude < 1e-12f) continue;
                        var face = faceNormals.Count;
                        faceNormals.Add(n); // area-weighted (unnormalized)
                        incident[a].Add(face);
                        incident[bIdx].Add(face);
                        incident[c].Add(face);
                    }
                // Group vertex indices by quantized position.
                var byPosition = new Dictionary<long, List<int>>();
                for (var i = 0; i < vertices.Count; i++)
                {
                    var key = PositionKey(vertices[i]);
                    if (!byPosition.TryGetValue(key, out var group))
                        byPosition[key] = group = new List<int>();
                    group.Add(i);
                }
                var cosLimit = Mathf.Cos(
                    CarPresentationPolicy.SmoothingAngleDegrees * Mathf.Deg2Rad);
                var normals = new Vector3[vertices.Count];
                for (var i = 0; i < vertices.Count; i++)
                {
                    var own = Vector3.zero;
                    foreach (var f in incident[i]) own += faceNormals[f];
                    if (own.sqrMagnitude < 1e-12f) { normals[i] = Vector3.up; continue; }
                    var ownDir = own.normalized;
                    var sum = Vector3.zero;
                    foreach (var peer in byPosition[PositionKey(vertices[i])])
                    foreach (var f in incident[peer])
                        if (Vector3.Dot(faceNormals[f].normalized, ownDir) >= cosLimit)
                            sum += faceNormals[f];
                    normals[i] = sum.sqrMagnitude < 1e-12f ? ownDir : sum.normalized;
                }
                return normals;
            }

            private static long PositionKey(Vector3 v)
            {
                // 0.1mm quantization; coordinates are within +-4m.
                long x = Mathf.RoundToInt(v.x * 10000f) + 50000;
                long y = Mathf.RoundToInt(v.y * 10000f) + 50000;
                long z = Mathf.RoundToInt(v.z * 10000f) + 50000;
                return (x * 100000 + y) * 100000 + z;
            }
        }
    }
}
