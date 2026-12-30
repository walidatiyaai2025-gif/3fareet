using UnityEngine;

namespace Afareet.World.Environment
{
    internal static partial class EnvironmentDetailBuilders
    {
        // ---------------------------------------------------------------
        // Sky dome, stars, moon/sun, clouds, distant skyline layers.
        // Radii scale with route extent so no layer ever intersects the
        // circuit; the two skyline rings + dome at different radii give
        // natural parallax as the camera moves (static geometry, no
        // per-frame sky tracking needed at these distances).
        // ---------------------------------------------------------------

        public static void BuildSkyAndSkyline(EnvironmentContext ctx,
            EnvironmentMeshBatch batch)
        {
            var nearRadius = Mathf.Max(EnvironmentDetailPolicy.SkylineNearRadius,
                ctx.RouteExtent + 75f);
            var farRadius = nearRadius + 80f;
            var skyRadius = Mathf.Min(430f, farRadius + 50f);

            BuildSkylineRing(ctx, batch, nearRadius, far: false);
            BuildSkylineRing(ctx, batch, farRadius, far: true);
            BuildSkyDome(ctx, batch, skyRadius);
            BuildStars(ctx, batch, skyRadius - 12f);
            BuildMoonAndSun(ctx, batch, skyRadius - 18f);
            BuildClouds(ctx, batch, skyRadius - 55f);
        }

        private static void BuildSkyDome(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, float radius)
        {
            var pal = ctx.Palette;
            var centre = ctx.Centroid;
            // Band boundaries (elevation heights), horizon to zenith.
            var heights = new[] { -14f, 26f, 62f, 112f, 178f, 265f };
            const int segments = 40;
            for (var band = 0; band < pal.SkyBands.Length; band++)
            {
                var y0 = heights[band];
                var y1 = heights[band + 1];
                // Sphere-ish radius shrink with height so the dome closes.
                var r0 = radius * Mathf.Cos(Mathf.Atan2(Mathf.Max(0f, y0), radius) * 0.55f);
                var r1 = radius * Mathf.Cos(Mathf.Atan2(Mathf.Max(0f, y1), radius) * 0.55f);
                for (var s = 0; s < segments; s++)
                {
                    var a0 = s / (float)segments * Mathf.PI * 2f;
                    var a1 = (s + 1) / (float)segments * Mathf.PI * 2f;
                    var p00 = centre + new Vector3(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0);
                    var p01 = centre + new Vector3(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0);
                    var p10 = centre + new Vector3(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1);
                    var p11 = centre + new Vector3(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);
                    // Wound to face inward (toward the circuit).
                    batch.AddQuad(pal.SkyBands[band], p01, p00, p10, p11, White);
                }
            }
            // Zenith cap.
            var topY = heights[heights.Length - 1];
            var topR = radius * Mathf.Cos(Mathf.Atan2(topY, radius) * 0.55f);
            batch.AddDisc(pal.SkyBands[pal.SkyBands.Length - 1],
                centre + Vector3.up * topY, topR, Vector3.down, segments, White, White);
        }

        private static void BuildStars(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, float radius)
        {
            var pal = ctx.Palette;
            var count = ctx.Profile.StarCount;
            for (var i = 0; i < count; i++)
            {
                var azimuth = ctx.Hash(i * 3 + 201) * Mathf.PI * 2f;
                // Bias toward zenith; keep stars above the skyline/rooftops.
                var elevation = Mathf.Lerp(0.32f, 1.45f,
                    Mathf.Pow(ctx.Hash(i * 3 + 202), 0.7f));
                var dir = new Vector3(
                    Mathf.Cos(azimuth) * Mathf.Cos(elevation),
                    Mathf.Sin(elevation),
                    Mathf.Sin(azimuth) * Mathf.Cos(elevation));
                var pos = ctx.Centroid + dir * radius;
                var size = 0.8f + ctx.Hash(i * 3 + 203) * 1.5f;
                var mat = ctx.Hash(i * 3 + 204) < 0.3f ? pal.StarBright : pal.StarDim;
                // Camera-facing quad (facing route centre is close enough at
                // dome distance) with a cross sparkle on the brightest.
                var u = Vector3.Cross(Vector3.up, dir).normalized;
                if (u.sqrMagnitude < 0.01f) u = Vector3.right;
                var v = Vector3.Cross(dir, u).normalized;
                batch.AddQuad(mat,
                    pos - u * size - v * size, pos + u * size - v * size,
                    pos + u * size + v * size, pos - u * size + v * size, White);
                if (mat == pal.StarBright && ctx.Hash(i * 3 + 205) < 0.4f)
                {
                    var arm = size * 2.6f;
                    var thin = size * 0.22f;
                    batch.AddQuad(mat,
                        pos - u * arm - v * thin, pos + u * arm - v * thin,
                        pos + u * arm + v * thin, pos - u * arm + v * thin, White);
                    batch.AddQuad(mat,
                        pos - u * thin - v * arm, pos + u * thin - v * arm,
                        pos + u * thin + v * arm, pos - u * thin + v * arm, White);
                }
            }
        }

        private static void BuildMoonAndSun(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, float radius)
        {
            var pal = ctx.Palette;
            var profile = ctx.Profile;
            if (profile.MoonVisible)
            {
                var azimuth = 2.35f + ctx.Hash(301) * 0.8f;
                var elevation = 0.62f;
                var dir = new Vector3(
                    Mathf.Cos(azimuth) * Mathf.Cos(elevation), Mathf.Sin(elevation),
                    Mathf.Sin(azimuth) * Mathf.Cos(elevation));
                var pos = ctx.Centroid + dir * radius;
                var facing = -dir;
                batch.AddDisc(pal.Halo, pos + dir * 2f, 26f, facing, 24,
                    new Color(0.9f, 0.92f, 1f), new Color(0.25f, 0.28f, 0.4f));
                batch.AddDisc(pal.MoonDisc, pos, 13.5f, facing, 28, White, White);
                // Crescent shadow: sky-coloured disc offset across the moon
                // (phase varies per stage seed), plus two crater shades.
                var u = Vector3.Cross(Vector3.up, dir).normalized;
                var phase = ctx.Hash(302);
                if (phase > 0.25f)
                    batch.AddDisc(pal.SkyBands[2],
                        pos - dir * 1.5f + u * (6f + phase * 6f) + Vector3.up * 2.5f,
                        12.2f, facing, 28, White, White);
                batch.AddDisc(pal.Halo, pos - dir * 1f + u * -4f + Vector3.up * 3f,
                    2.6f, facing, 12, White, White);
                batch.AddDisc(pal.Halo, pos - dir * 1f + u * 2f - Vector3.up * 4.5f,
                    1.9f, facing, 12, White, White);
            }
            if (profile.SunGlowVisible)
            {
                // Low sun over the horizon (river/desert side), wide halo.
                var azimuth = profile.TimeOfDay == EnvironmentTimeOfDay.GoldenDusk
                    ? -0.7f : 3.6f;
                var elevation = 0.10f;
                var dir = new Vector3(
                    Mathf.Cos(azimuth) * Mathf.Cos(elevation), Mathf.Sin(elevation),
                    Mathf.Sin(azimuth) * Mathf.Cos(elevation));
                var pos = ctx.Centroid + dir * radius;
                batch.AddDisc(pal.CloudLit, pos + dir * 3f, 58f, -dir, 28,
                    new Color(1f, 0.75f, 0.5f), new Color(0.4f, 0.25f, 0.3f));
                batch.AddDisc(pal.SunGlow, pos, 21f, -dir, 28, White, White);
            }
        }

        private static void BuildClouds(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, float radius)
        {
            var pal = ctx.Palette;
            for (var c = 0; c < ctx.Profile.CloudCount; c++)
            {
                var azimuth = ctx.Hash(c * 7 + 401) * Mathf.PI * 2f;
                var elevation = Mathf.Lerp(0.30f, 0.85f, ctx.Hash(c * 7 + 402));
                var dir = new Vector3(
                    Mathf.Cos(azimuth) * Mathf.Cos(elevation), Mathf.Sin(elevation),
                    Mathf.Sin(azimuth) * Mathf.Cos(elevation));
                var centre = ctx.Centroid + dir * radius;
                var tangent = Vector3.Cross(Vector3.up, dir).normalized;
                var puffs = 4 + Mathf.FloorToInt(ctx.Hash(c * 7 + 403) * 3f);
                for (var puff = 0; puff < puffs; puff++)
                {
                    var along = (puff - (puffs - 1) * 0.5f) * 17f;
                    var puffCentre = centre + tangent * along +
                        Vector3.up * ((ctx.Hash(c * 31 + puff + 404) - 0.5f) * 7f);
                    var radii = new Vector3(
                        15f + ctx.Hash(c * 31 + puff + 405) * 13f,
                        4.2f + ctx.Hash(c * 31 + puff + 406) * 2.6f,
                        9f + ctx.Hash(c * 31 + puff + 407) * 6f);
                    batch.AddEllipsoid(pal.CloudBody, puffCentre, radii, 9, 5, White, 0.55f);
                    // Lit underside shelf catching city/sunset light.
                    batch.AddEllipsoid(pal.CloudLit,
                        puffCentre - Vector3.up * (radii.y * 0.55f),
                        new Vector3(radii.x * 0.82f, radii.y * 0.42f, radii.z * 0.82f),
                        9, 4, White, 0.5f);
                }
            }
        }

        private static void BuildSkylineRing(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, float radius, bool far)
        {
            var pal = ctx.Palette;
            var body = far ? pal.SkylineFar : pal.SkylineNear;
            var towers = far ? 44 : 38;
            for (var t = 0; t < towers; t++)
            {
                var seed = t * 13 + (far ? 5000 : 4000);
                var angle = t / (float)towers * Mathf.PI * 2f +
                            (ctx.Hash(seed + 1) - 0.5f) * 0.09f;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var centre = ctx.Centroid + dir * (radius + (ctx.Hash(seed + 2) - 0.5f) * 26f);
                centre.y = 0f;
                var width = 15f + ctx.Hash(seed + 3) * 15f;
                var height = far
                    ? 34f + ctx.Hash(seed + 4) * 52f
                    : 20f + ctx.Hash(seed + 4) * 36f;
                var u = new Vector3(-dir.z, 0f, dir.x);
                var w = -dir; // face the circuit
                var rot = FrameRotation(u, w);

                // Minaret silhouette every ~7th tower.
                if (t % 7 == 3)
                {
                    batch.AddBox(body, centre + Vector3.up * (height * 0.42f),
                        new Vector3(3.4f, height * 0.84f, 3.4f), rot, White);
                    batch.AddCylinder(body,
                        centre + Vector3.up * (height * 0.84f),
                        centre + Vector3.up * (height * 0.90f), 2.5f, 8, White);
                    batch.AddCone(pal.NeonGold, centre + Vector3.up * (height * 0.90f),
                        2.3f, height * 0.16f, 8, White);
                    batch.AddBox(pal.WindowWarm,
                        centre + Vector3.up * (height * 0.87f) + w * 2.4f,
                        new Vector3(1.1f, 1.6f, 0.3f), rot, White);
                    continue;
                }

                batch.AddBox(body, centre + Vector3.up * (height * 0.5f),
                    new Vector3(width, height, width * 0.8f), rot, White);
                // Stepped crown on some towers + occasional neon crown strip.
                if (ctx.Hash(seed + 5) < 0.5f)
                    batch.AddBox(body, centre + Vector3.up * (height + 2.2f),
                        new Vector3(width * 0.55f, 4.4f, width * 0.45f), rot, White);
                if (ctx.Hash(seed + 6) < 0.30f)
                    batch.AddBox(pal.Neon(seed), centre + Vector3.up * (height + 0.35f),
                        new Vector3(width + 0.4f, 0.55f, width * 0.8f + 0.4f), rot, White);
                // Rooftop water-tank / antenna silhouettes.
                if (ctx.Hash(seed + 7) < 0.5f)
                    batch.AddCylinder(body,
                        centre + u * (width * 0.22f) + Vector3.up * height,
                        centre + u * (width * 0.22f) + Vector3.up * (height + 3.4f),
                        1.7f, 8, White);
                if (ctx.Hash(seed + 8) < 0.4f)
                    batch.AddBeam(body,
                        centre - u * (width * 0.25f) + Vector3.up * height,
                        centre - u * (width * 0.25f) + Vector3.up * (height + 7f),
                        0.32f, White);

                // Lit window dots on the circuit-facing facade.
                var floors = Mathf.FloorToInt(height / 4.2f);
                var columns = Mathf.FloorToInt(width / 3.4f);
                var faceZ = width * 0.4f + 0.12f;
                for (var f = 1; f < floors; f++)
                for (var c = 0; c < columns; c++)
                {
                    if (ctx.Hash(seed + f * 101 + c * 17) > ctx.Profile.LitWindowRatio)
                        continue;
                    var x = -width * 0.5f + (c + 0.5f) * (width / columns);
                    var y = f * 4.2f;
                    var mat = ctx.Hash(seed + f * 57 + c * 29) < 0.72f
                        ? pal.WindowWarm : pal.WindowCool;
                    Quad(batch, mat, centre, u, w,
                        x - 0.55f, y - 0.75f, x + 0.55f, y + 0.75f, faceZ, White);
                }
            }
        }
    }
}
