using Afareet.World.Environment;
using UnityEngine;

namespace Afareet.World.NeonDensity
{
    /// <summary>
    /// Bridges/tunnels feel without new stage geometry: overhead sign
    /// gantries and neon arches spanning the road, tunnel-mouth portals
    /// with interior light strips, and bridge parapet light runs. All
    /// merged, no colliders (visual only; stage builders own collision).
    /// Frame origin = road centre at deck level, +X across the road,
    /// +Z along travel direction the sign faces.
    /// </summary>
    public static class NeonStructures
    {
        /// <summary>Truss gantry with an original Arabic direction panel
        /// and an under-glow light strip.</summary>
        public static void Gantry(EnvironmentMeshBatch batch, NeonFrame f,
            float roadHalfWidth, int seed, int index)
        {
            if (batch == null) return;
            var white = Color.white;
            float span = roadHalfWidth + 1.6f;
            float top = 6.4f;
            foreach (float sx in new[] { -span, span })
            {
                batch.AddCylinder(NeonDensityMaterials.Galvanised,
                    f.P(sx, 0f, 0f), f.P(sx, top, 0f), .17f, 10, white);
                batch.AddBox(NeonDensityMaterials.ConcreteDark,
                    f.P(sx, .4f, 0f), new Vector3(.9f, .8f, .9f), f.Rotation, white);
            }
            // Twin chords + diagonal truss.
            foreach (float y in new[] { top, top - .85f })
                batch.AddBeam(NeonDensityMaterials.Galvanised,
                    f.P(-span, y, 0f), f.P(span, y, 0f), .13f, white);
            int bays = Mathf.Max(4, Mathf.RoundToInt(span));
            for (int i = 0; i < bays; i++)
            {
                float x0 = -span + 2f * span * i / bays;
                float x1 = -span + 2f * span * (i + 1) / bays;
                batch.AddBeam(NeonDensityMaterials.DarkMetal,
                    f.P(x0, top - .85f, 0f), f.P(x1, top, 0f), .07f, white);
            }
            // Direction panel (fictional district names) + neon border.
            // Frame +Z is the travel direction, so the approaching
            // driver is on the -Z side: panel, border and strokes must
            // sit on the upstream (-Z) face or the driver sees the
            // panel back with the Arabic occluded/mirrored at the
            // edges. The face frame flips Right/Forward so
            // NeonSignStrokes' toward-viewer contract (Forward =
            // toward the viewer) holds for the approaching driver.
            float panelW = Mathf.Min(span * 1.15f, 13f);
            batch.AddBox(NeonDensityMaterials.SignBack, f.P(0f, top - .42f, -.22f),
                new Vector3(panelW, 1.7f, .14f), f.Rotation, white);
            var neon = NeonDensityMaterials.Neon(
                NeonDensityPolicy.Pick(seed, index, 8, 61));
            var face = new NeonFrame(f.Origin, -f.Right, -f.Forward);
            NeonSignStrokes.Border(batch, neon, face, 0f, top - .42f, .31f,
                panelW, 1.7f, .07f);
            string[] districts = { "وسط البلد", "كورنيش النيل", "الطريق الدائري", "الجيزة" };
            NeonSignStrokes.Draw(batch, neon, face,
                districts[NeonDensityPolicy.Pick(seed, index, districts.Length, 62)],
                0f, top - .42f, .33f, panelW * .72f, 1.05f);
            // Under-glow strip washing the road.
            batch.AddBox(NeonDensityMaterials.TunnelStrip, f.P(0f, top - .98f, 0f),
                new Vector3(span * 2f, .07f, .3f), f.Rotation, white);
        }

        /// <summary>Neon arch (start/finish/district gate feel).</summary>
        public static void Arch(EnvironmentMeshBatch batch, NeonFrame f,
            float roadHalfWidth, int seed, int index)
        {
            if (batch == null) return;
            var white = Color.white;
            float span = roadHalfWidth + 1.2f;
            float height = 7.5f;
            var neon = NeonDensityMaterials.Neon(
                NeonDensityPolicy.Pick(seed, index, 8, 63));
            var accent = NeonDensityMaterials.Neon(
                NeonDensityPolicy.Pick(seed, index, 8, 64) + 3);
            foreach (float sx in new[] { -span, span })
            {
                batch.AddBox(NeonDensityMaterials.DarkMetal, f.P(sx, height * .5f, 0f),
                    new Vector3(.55f, height, .55f), f.Rotation, white);
                batch.AddBox(neon, f.P(sx, height * .5f, -.3f),
                    new Vector3(.14f, height, .08f), f.Rotation, white);
            }
            // Segmented arc.
            int segments = 14;
            var prev = f.P(-span, height, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                float x = Mathf.Lerp(-span, span, t);
                float y = height + Mathf.Sin(t * Mathf.PI) * 1.7f;
                var p = f.P(x, y, 0f);
                batch.AddBeam(NeonDensityMaterials.DarkMetal, prev, p, .34f, white);
                // Neon arc strip on the approach (-Forward) face.
                batch.AddBeam(i % 2 == 0 ? neon : accent,
                    prev - f.Forward * .2f, p - f.Forward * .2f, .11f, white);
                prev = p;
            }
        }

        /// <summary>Tunnel mouth: portal frame, tiled-look wall cheeks and
        /// receding ceiling light strips so driving "into" it reads as a
        /// tunnel even where the stage road stays open. Depth is visual
        /// only and must be placed where the builder knows it is safe
        /// (e.g. under a bridge deck / short covered section).</summary>
        public static void TunnelMouth(EnvironmentMeshBatch batch, NeonFrame f,
            float roadHalfWidth, float depth = 26f, int seed = 0, int index = 0)
        {
            if (batch == null) return;
            var white = Color.white;
            float span = roadHalfWidth + .8f;
            float height = 6.2f;
            // Portal frame + neon edge.
            foreach (float sx in new[] { -span, span })
                batch.AddBox(NeonDensityMaterials.ConcreteDark,
                    f.P(sx, height * .5f, 0f), new Vector3(1.1f, height, 1.1f),
                    f.Rotation, white);
            batch.AddBox(NeonDensityMaterials.ConcreteDark, f.P(0f, height + .5f, 0f),
                new Vector3(span * 2f + 1.1f, 1.1f, 1.1f), f.Rotation, white);
            var neon = NeonDensityMaterials.Neon(
                NeonDensityPolicy.Pick(seed, index, 8, 65));
            batch.AddBox(neon, f.P(0f, height - .08f, .58f),
                new Vector3(span * 2f, .14f, .08f), f.Rotation, white);
            foreach (float sx in new[] { -span + .58f, span - .58f })
                batch.AddBox(neon, f.P(sx, height * .5f, .58f),
                    new Vector3(.12f, height, .08f), f.Rotation, white);
            // Interior: side walls, ceiling, light strips, wall glow line.
            foreach (float sx in new[] { -span, span })
            {
                batch.AddBox(NeonDensityMaterials.TunnelWall,
                    f.P(sx, height * .5f, -depth * .5f),
                    new Vector3(.5f, height, depth), f.Rotation, white);
                batch.AddBox(NeonDensityMaterials.TunnelStrip,
                    f.P(sx - Mathf.Sign(sx) * .28f, 1.05f, -depth * .5f),
                    new Vector3(.06f, .12f, depth), f.Rotation, white);
            }
            batch.AddBox(NeonDensityMaterials.TunnelWall, f.P(0f, height + .25f, -depth * .5f),
                new Vector3(span * 2f, .5f, depth), f.Rotation, white);
            int strips = Mathf.Max(3, Mathf.RoundToInt(depth / 4f));
            for (int i = 0; i < strips; i++)
            {
                float z = -2f - i * (depth - 3f) / strips;
                batch.AddBox(NeonDensityMaterials.TunnelStrip, f.P(0f, height - .05f, z),
                    new Vector3(span * 1.5f, .07f, .34f), f.Rotation, white);
            }
        }

        /// <summary>Bridge parapet: rail posts, twin rails and a neon
        /// handrail line along +X from the frame origin.</summary>
        public static void BridgeParapet(EnvironmentMeshBatch batch, NeonFrame f,
            float length, int seed, int index)
        {
            if (batch == null || length <= 0f) return;
            var white = Color.white;
            batch.AddBox(NeonDensityMaterials.ConcreteDark, f.P(length * .5f, .45f, 0f),
                new Vector3(length, .9f, .4f), f.Rotation, white);
            batch.AddBeam(NeonDensityMaterials.Galvanised,
                f.P(0f, 1.28f, 0f), f.P(length, 1.28f, 0f), .09f, white);
            batch.AddBeam(NeonDensityMaterials.Neon(
                    NeonDensityPolicy.Pick(seed, index, 8, 66)),
                f.P(0f, 1.05f, .22f), f.P(length, 1.05f, .22f), .055f, white);
            int posts = Mathf.Max(2, Mathf.RoundToInt(length / 3f));
            for (int i = 0; i <= posts; i++)
                batch.AddBox(NeonDensityMaterials.DarkMetal,
                    f.P(length * i / posts, 1.05f, 0f),
                    new Vector3(.12f, .5f, .12f), f.Rotation, white);
        }
    }
}
