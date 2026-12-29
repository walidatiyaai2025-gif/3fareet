using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Authored procedural car geometry (visual-fix, candidate only — no
    /// branded assets). Replaces the old primitive slab (one flat Body cube +
    /// one Cabin cube + neon strips) with a lofted body: cross-sections swept
    /// nose-to-tail give a tapered nose, fender haunches, a tucked waist and
    /// a Kamm tail; a second loft forms the glasshouse under a painted roof
    /// with A/C pillars. Fascia, lights, mirrors, splitter/diffuser, spoiler
    /// and livery strips are appended into the same mesh, so one car body is
    /// a single renderer with six submeshes (paint / dark trim / glass /
    /// accent / headlight / taillight). Wheels are a separate spoked mesh so
    /// the WheelPivot/WheelSpin rig can steer and roll them.
    /// Forward is +Z, ground plane y=0, wheel centres y=0.38, z=±1.35,
    /// x=±1.02 — the envelope CarFactory and the grounding rig already use.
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

        public const int SubmeshPaint = 0;
        public const int SubmeshDark = 1;
        public const int SubmeshGlass = 2;
        public const int SubmeshAccent = 3;
        public const int SubmeshHeadlight = 4;
        public const int SubmeshTaillight = 5;
        public const int BodySubmeshCount = 6;

        public const int WheelSubmeshTire = 0;
        public const int WheelSubmeshRim = 1;
        public const int WheelSubmeshAccent = 2;
        public const int WheelSubmeshCount = 3;

        public const float WheelRadius = .37f;
        public const float WheelWidth = .30f;

        private static readonly Mesh[] BodyCache = new Mesh[4];
        private static Mesh wheelCache;

        public static Mesh BodyMesh(CarStyle style)
        {
            var index = (int)style;
            if (BodyCache[index] != null) return BodyCache[index];
            var builder = new Builder(BodySubmeshCount);
            BuildBody(builder, style);
            BodyCache[index] = builder.ToMesh($"AFAREET_CAR_{style}");
            return BodyCache[index];
        }

        public static Mesh WheelMesh()
        {
            if (wheelCache != null) return wheelCache;
            var builder = new Builder(WheelSubmeshCount);
            BuildWheel(builder);
            wheelCache = builder.ToMesh("AFAREET_WHEEL");
            return wheelCache;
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

        private static void BuildBody(Builder b, CarStyle style)
        {
            var muscle = style == CarStyle.RivalMuscle;
            var wedge = style == CarStyle.RivalWedge;
            var hero = style == CarStyle.HeroCoupe;

            // Lofted lower body, rear (z=-2.12) to nose (z=+2.12). Muscle
            // sits taller and squarer; the wedge drops its nose.
            var noseTop = wedge ? .50f : muscle ? .72f : .58f;
            var hoodTop = muscle ? .88f : .82f;
            var deckTop = muscle ? .98f : .93f;
            var sections = new[]
            {
                new Section(-2.12f, .85f, .30f, deckTop - .02f, .60f, .78f),
                new Section(-1.92f, .92f, .22f, deckTop, .68f, .82f),
                new Section(-1.35f, .94f, .20f, .90f, .70f, .79f),   // rear haunch
                new Section(-.60f, .90f, .18f, .85f, .68f, .75f),    // tucked waist
                new Section(.20f, .89f, .18f, .83f, .66f, .73f),
                new Section(.90f, .92f, .18f, hoodTop, .68f, .72f),  // front fender
                new Section(1.35f, .94f, .20f, hoodTop - .02f, .68f, .71f),
                new Section(1.85f, .89f, .22f, noseTop + .12f, .62f, noseTop + .04f),
                new Section(2.12f, .76f, .30f, noseTop, .48f, noseTop - .05f),
            };
            b.Loft(SubmeshPaint, sections);

            // Glasshouse. Muscle cabin sits back, wedge glass runs long.
            var roofTop = muscle ? 1.36f : 1.31f;
            var cabinShift = muscle ? -.22f : wedge ? .10f : 0f;
            var glass = new[]
            {
                new Section(-1.32f + cabinShift, .58f, .78f, .99f, .32f, .92f),
                new Section(-.98f + cabinShift, .67f, .78f, roofTop - .07f, .46f, roofTop - .20f),
                new Section(-.38f + cabinShift, .69f, .78f, roofTop, .50f, roofTop - .15f),
                new Section(.22f + cabinShift, .67f, .78f, roofTop - .02f, .48f, roofTop - .16f),
                new Section(.68f + cabinShift, .61f, .78f, 1.07f, .40f, .97f),
                new Section(.98f + cabinShift, .53f, .78f, .85f, .34f, .83f),
            };
            b.Loft(SubmeshGlass, glass);

            // Painted roof panel following the glasshouse crown, plus pillars
            // so the cabin reads as structure, not a dark blob.
            b.Strip(SubmeshPaint, 0f, new Vector2(-1.02f + cabinShift, roofTop - .045f),
                new Vector2(-.38f + cabinShift, roofTop + .012f), 1.02f, .035f);
            b.Strip(SubmeshPaint, 0f, new Vector2(-.38f + cabinShift, roofTop + .012f),
                new Vector2(.30f + cabinShift, roofTop - .01f), 1.02f, .035f);
            for (var side = -1; side <= 1; side += 2)
            {
                // A-pillar down the windshield edge, C-pillar down the rear glass.
                b.Strip(SubmeshPaint, side * .55f, new Vector2(.30f + cabinShift, roofTop - .06f),
                    new Vector2(.96f + cabinShift, .84f), .09f, .05f);
                b.Strip(SubmeshPaint, side * .56f, new Vector2(-.95f + cabinShift, roofTop - .10f),
                    new Vector2(-1.34f + cabinShift, .90f), .16f, .05f);
                // B-pillar.
                b.Box(SubmeshDark, new Vector3(side * .685f, 1.05f, -.08f + cabinShift),
                    new Vector3(.035f, .46f, .07f), Vector3.zero);
            }

            // Wheel-arch shadow discs + lip: fake the arch opening the loft
            // cannot cut, so wheels sit in dark wells instead of on a slab.
            for (var side = -1; side <= 1; side += 2)
            for (var axle = -1; axle <= 1; axle += 2)
            {
                var center = new Vector3(side * .945f, .38f, axle * 1.35f);
                b.Disc(SubmeshDark, center, .455f, side);
                b.Ring(SubmeshDark, center + new Vector3(side * .012f, 0f, 0f), .455f, .495f, side);
                if (hero)
                    b.Ring(SubmeshAccent, center + new Vector3(side * .02f, 0f, 0f), .495f, .512f, side);
            }

            // Side skirts, door blade, handles, mirrors.
            for (var side = -1; side <= 1; side += 2)
            {
                b.Box(SubmeshDark, new Vector3(side * .90f, .20f, -.05f),
                    new Vector3(.10f, .17f, 1.95f), Vector3.zero);
                if (hero)
                    b.Box(SubmeshAccent, new Vector3(side * .945f, .145f, -.05f),
                        new Vector3(.03f, .035f, 1.95f), Vector3.zero);
                // Diagonal door blade rising toward the rear haunch.
                b.Strip(SubmeshAccent, side * .915f, new Vector2(.75f, .34f),
                    new Vector2(-.85f, .58f), .045f, .10f);
                b.Box(SubmeshDark, new Vector3(side * .905f, .72f, -.42f),
                    new Vector3(.03f, .035f, .20f), Vector3.zero);
                // Mirror: stalk, painted head, glass face.
                b.Box(SubmeshDark, new Vector3(side * .94f, .94f, .58f + cabinShift),
                    new Vector3(.16f, .035f, .05f), Vector3.zero);
                b.Box(SubmeshPaint, new Vector3(side * 1.03f, .99f, .58f + cabinShift),
                    new Vector3(.09f, .12f, .20f), new Vector3(0f, side * -8f, 0f));
                b.Box(SubmeshGlass, new Vector3(side * 1.03f, .99f, .475f + cabinShift),
                    new Vector3(.07f, .09f, .015f), new Vector3(0f, side * -8f, 0f));
            }

            // Front fascia: splitter, grille, corner intakes, swept lamps.
            b.Box(SubmeshDark, new Vector3(0f, .155f, 2.00f), new Vector3(1.84f, .07f, .46f), Vector3.zero);
            b.Box(SubmeshAccent, new Vector3(0f, .135f, 2.22f), new Vector3(1.84f, .035f, .05f), Vector3.zero);
            b.Box(SubmeshDark, new Vector3(0f, .40f, 2.10f), new Vector3(1.06f, .27f, .09f),
                new Vector3(10f, 0f, 0f));
            b.Box(SubmeshAccent, new Vector3(0f, .545f, 2.13f), new Vector3(1.06f, .03f, .04f),
                new Vector3(10f, 0f, 0f));
            for (var side = -1; side <= 1; side += 2)
            {
                b.Box(SubmeshDark, new Vector3(side * .68f, .34f, 2.06f),
                    new Vector3(.42f, .20f, .10f), new Vector3(8f, side * -14f, 0f));
                // Swept headlight wrapping toward the fender, DRL brow above.
                b.Box(SubmeshHeadlight, new Vector3(side * .56f, .60f, 2.02f),
                    new Vector3(.54f, .105f, .30f), new Vector3(-8f, side * -26f, side * 5f));
                b.Box(SubmeshAccent, new Vector3(side * .56f, .685f, 2.00f),
                    new Vector3(.56f, .03f, .30f), new Vector3(-8f, side * -26f, side * 5f));
                // Hood vent.
                b.Box(SubmeshDark, new Vector3(side * .42f, hoodTop + .005f, 1.18f),
                    new Vector3(.30f, .025f, .42f), new Vector3(-3f, side * 6f, 0f));
            }

            // Rear fascia: full-width light bar, diffuser, exhausts.
            b.Box(SubmeshTaillight, new Vector3(0f, .79f, -2.135f), new Vector3(1.42f, .095f, .05f), Vector3.zero);
            for (var side = -1; side <= 1; side += 2)
                b.Box(SubmeshTaillight, new Vector3(side * .78f, .79f, -2.06f),
                    new Vector3(.26f, .09f, .22f), new Vector3(0f, side * 24f, 0f));
            b.Box(SubmeshDark, new Vector3(0f, .34f, -2.10f), new Vector3(1.52f, .30f, .14f),
                new Vector3(-8f, 0f, 0f));
            for (var fin = -2; fin <= 2; fin++)
                b.Box(SubmeshDark, new Vector3(fin * .26f, .24f, -2.16f),
                    new Vector3(.035f, .20f, .20f), Vector3.zero);
            for (var side = -1; side <= 1; side += 2)
            {
                b.PrismZ(SubmeshDark, new Vector3(side * .58f, .32f, -2.16f), .068f, .20f);
                b.RingZ(SubmeshAccent, new Vector3(side * .58f, .32f, -2.265f), .045f, .068f);
            }
            // Number-plate recess (blank, unbranded).
            b.Box(SubmeshDark, new Vector3(0f, .60f, -2.14f), new Vector3(.52f, .15f, .03f), Vector3.zero);

            // Livery + aero per style: this is what separates the silhouettes.
            if (hero)
            {
                // Gold centre stripe: nose -> hood -> roof -> deck.
                b.Strip(SubmeshAccent, 0f, new Vector2(2.10f, noseTop + .01f), new Vector2(.98f, hoodTop + .012f), .24f, .02f);
                b.Strip(SubmeshAccent, 0f, new Vector2(.30f, roofTop + .035f), new Vector2(-1.0f, roofTop - .02f), .24f, .02f);
                b.Strip(SubmeshAccent, 0f, new Vector2(-1.38f, .945f), new Vector2(-2.10f, deckTop + .005f), .24f, .02f);
                Wing(b, 1.16f, 1.88f, -1.96f, true);
            }
            else if (style == CarStyle.RivalCoupe)
            {
                // Twin offset stripes + low lip spoiler.
                for (var side = -1; side <= 1; side += 2)
                    b.Strip(SubmeshAccent, side * .20f, new Vector2(2.08f, noseTop + .01f),
                        new Vector2(.98f, hoodTop + .012f), .13f, .02f);
                b.Box(SubmeshDark, new Vector3(0f, .985f, -2.02f), new Vector3(1.66f, .05f, .30f),
                    new Vector3(12f, 0f, 0f));
            }
            else if (muscle)
            {
                // Hood scoop with accent mouth + ducktail.
                b.Box(SubmeshDark, new Vector3(0f, hoodTop + .07f, 1.05f),
                    new Vector3(.56f, .15f, .72f), new Vector3(-2f, 0f, 0f));
                b.Box(SubmeshAccent, new Vector3(0f, hoodTop + .075f, 1.42f),
                    new Vector3(.44f, .09f, .04f), Vector3.zero);
                b.Box(SubmeshPaint, new Vector3(0f, 1.02f, -2.04f), new Vector3(1.70f, .07f, .34f),
                    new Vector3(18f, 0f, 0f));
                b.Strip(SubmeshAccent, 0f, new Vector2(-1.45f, .965f), new Vector2(-2.08f, deckTop + .04f), .50f, .02f);
            }
            else // wedge
            {
                // Tall wing on a centre fin + nose stripe.
                b.Box(SubmeshAccent, new Vector3(0f, 1.08f, -1.88f), new Vector3(.045f, .42f, .55f),
                    new Vector3(-10f, 0f, 0f));
                Wing(b, 1.32f, 1.72f, -1.94f, false);
                b.Strip(SubmeshAccent, 0f, new Vector2(2.10f, noseTop + .01f),
                    new Vector2(1.15f, hoodTop - .03f), .34f, .02f);
            }
        }

        private static void Wing(Builder b, float height, float width, float z, bool swanSupports)
        {
            b.Box(SubmeshPaint, new Vector3(0f, height, z), new Vector3(width, .045f, .34f),
                new Vector3(10f, 0f, 0f));
            b.Box(SubmeshAccent, new Vector3(0f, height - .035f, z + .02f),
                new Vector3(width, .025f, .30f), new Vector3(10f, 0f, 0f));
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
        // Wheel: tyre profile, rim barrel, five spokes, hub, accent ring.
        // Axle along X, outer face toward +X (mirror by rotating the mesh
        // object 180 degrees about Y on the left side of the car).
        // ------------------------------------------------------------------

        private static void BuildWheel(Builder b)
        {
            const int sides = 20;
            // (x, radius) tyre profile, inner bead to outer bead.
            var profile = new[]
            {
                new Vector2(-.15f, .295f), new Vector2(-.145f, .350f),
                new Vector2(-.08f, WheelRadius), new Vector2(.08f, WheelRadius),
                new Vector2(.145f, .350f), new Vector2(.15f, .295f),
            };
            for (var p = 0; p < profile.Length - 1; p++)
                b.RevolvedBand(WheelSubmeshTire, profile[p], profile[p + 1], sides);
            // Outer sidewall annulus down to the rim, inner cap.
            b.RevolvedBand(WheelSubmeshTire, new Vector2(.15f, .295f), new Vector2(.135f, .215f), sides);
            b.RevolvedBand(WheelSubmeshTire, new Vector2(-.15f, .10f), new Vector2(-.15f, .295f), sides);
            // Rim barrel + recessed face.
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.02f, .215f), new Vector2(.135f, .215f), sides);
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.02f, .215f), new Vector2(.02f, .06f), sides);
            // Accent pinstripe ring on the rim lip.
            b.RevolvedBand(WheelSubmeshAccent, new Vector2(.138f, .198f), new Vector2(.142f, .218f), sides);
            // Five spokes + hub.
            for (var spoke = 0; spoke < 5; spoke++)
            {
                var angle = spoke * 72f;
                var rad = angle * Mathf.Deg2Rad;
                var center = new Vector3(.105f, Mathf.Cos(rad) * .115f, Mathf.Sin(rad) * .115f);
                b.Box(WheelSubmeshRim, center, new Vector3(.055f, .27f, .075f),
                    new Vector3(angle, 0f, 0f));
            }
            b.RevolvedBand(WheelSubmeshRim, new Vector2(.07f, .072f), new Vector2(.145f, .072f), sides);
            b.RevolvedBand(WheelSubmeshAccent, new Vector2(.145f, .048f), new Vector2(.145f, .0f), sides);
        }

        // ------------------------------------------------------------------
        // Mesh accumulation. Loft/revolved vertices are shared (smooth
        // shading via RecalculateNormals); boxes/quads use split vertices
        // (flat shading). Normals are always recalculated at the end.
        // ------------------------------------------------------------------

        private sealed class Builder
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<int>[] triangles;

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
                return vertices.Count - 1;
            }

            /// <summary>Sweeps 12-point rounded-rectangle rings along +Z.</summary>
            public void Loft(int submesh, Section[] sections)
            {
                var ringStarts = new int[sections.Length];
                for (var s = 0; s < sections.Length; s++)
                {
                    ringStarts[s] = vertices.Count;
                    foreach (var point in Ring(sections[s])) Add(point);
                }
                const int ringPoints = 12;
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
                Cap(submesh, sections[0], false);
                Cap(submesh, sections[sections.Length - 1], true);
            }

            private void Cap(int submesh, Section section, bool front)
            {
                var ring = Ring(section);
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

            // Counter-clockwise in XY viewed from +Z, starting at top centre.
            private static Vector3[] Ring(Section s)
            {
                var mid = (s.Shoulder + s.Bottom) * .5f;
                var w = s.HalfWidth;
                return new[]
                {
                    new Vector3(0f, s.Top, s.Z),
                    new Vector3(-s.TopHalfWidth, s.Top - .025f, s.Z),
                    new Vector3(-w * .985f, s.Shoulder, s.Z),
                    new Vector3(-w, mid, s.Z),
                    new Vector3(-w * .965f, s.Bottom + .09f, s.Z),
                    new Vector3(-w * .76f, s.Bottom, s.Z),
                    new Vector3(0f, s.Bottom, s.Z),
                    new Vector3(w * .76f, s.Bottom, s.Z),
                    new Vector3(w * .965f, s.Bottom + .09f, s.Z),
                    new Vector3(w, mid, s.Z),
                    new Vector3(w * .985f, s.Shoulder, s.Z),
                    new Vector3(s.TopHalfWidth, s.Top - .025f, s.Z),
                };
            }

            /// <summary>Flat strip in the YZ plane at fixed x (stripes, pillars, blades).
            /// Points are (z, y); width is across X, thickness along the strip normal.</summary>
            public void Strip(int submesh, float x, Vector2 from, Vector2 to, float width, float thickness)
            {
                var dz = to.x - from.x;
                var dy = to.y - from.y;
                var length = Mathf.Sqrt(dz * dz + dy * dy);
                var center = new Vector3(x, (from.y + to.y) * .5f, (from.x + to.x) * .5f);
                var pitch = -Mathf.Atan2(dy, dz) * Mathf.Rad2Deg;
                Box(submesh, center, new Vector3(width, thickness, length), new Vector3(pitch, 0f, 0f));
            }

            public void Box(int submesh, Vector3 center, Vector3 size, Vector3 eulerDegrees)
            {
                var rotation = Quaternion.Euler(eulerDegrees);
                var h = size * .5f;
                // Six faces as quads of local corners, CCW seen from outside.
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

            /// <summary>Filled disc in the YZ plane facing ±X (arch shadow).</summary>
            public void Disc(int submesh, Vector3 center, float radius, int facing)
            {
                // Upper arc only: the arch well must not dip below the road.
                const int sides = 14;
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

            /// <summary>Flat annulus in the YZ plane facing ±X (arch lip).</summary>
            public void Ring(int submesh, Vector3 center, float inner, float outer, int facing)
            {
                const int sides = 14;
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

            /// <summary>Short cylinder along Z with rear cap (exhaust tip).</summary>
            public void PrismZ(int submesh, Vector3 center, float radius, float length)
            {
                const int sides = 12;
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

            /// <summary>Flat annulus in the XY plane facing -Z (exhaust ring).</summary>
            public void RingZ(int submesh, Vector3 center, float inner, float outer)
            {
                const int sides = 12;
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
            /// profile direction of travel, so order points inner->outer for
            /// outward faces (see BuildWheel).</summary>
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
