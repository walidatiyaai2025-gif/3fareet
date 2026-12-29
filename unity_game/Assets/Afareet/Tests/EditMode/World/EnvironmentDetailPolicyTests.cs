using System.Collections.Generic;
using Afareet.World.Environment;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    /// <summary>
    /// AAA environment detail pass contract: five stage profiles matched to
    /// each stage's established time of day, deterministic facade window
    /// patterns, original Arabic signage coverage, route-clearance math and
    /// the mobile draw-call/triangle budgets.
    /// </summary>
    public sealed class EnvironmentDetailPolicyTests
    {
        [Test]
        public void ContractIsInternallyValid()
        {
            Assert.DoesNotThrow(EnvironmentDetailPolicy.ValidateContract);
            Assert.DoesNotThrow(ArabicSignageStrokes.ValidateCatalogue);
        }

        [Test]
        public void EveryStageHasAProfileMatchedToItsTimeOfDay()
        {
            Assert.That(EnvironmentDetailPolicy.ProfileFor("cairo_night").TimeOfDay,
                Is.EqualTo(EnvironmentTimeOfDay.Night));
            Assert.That(EnvironmentDetailPolicy.ProfileFor("nile_corniche").TimeOfDay,
                Is.EqualTo(EnvironmentTimeOfDay.VioletDusk));
            Assert.That(EnvironmentDetailPolicy.ProfileFor("downtown").TimeOfDay,
                Is.EqualTo(EnvironmentTimeOfDay.Night));
            Assert.That(EnvironmentDetailPolicy.ProfileFor("giza").TimeOfDay,
                Is.EqualTo(EnvironmentTimeOfDay.GoldenDusk));
            Assert.That(EnvironmentDetailPolicy.ProfileFor("ring_road").TimeOfDay,
                Is.EqualTo(EnvironmentTimeOfDay.Night));
            // Unknown ids fall back safely instead of crashing the pass.
            Assert.That(EnvironmentDetailPolicy.ProfileFor("nope").StageId,
                Is.EqualTo("cairo_night"));
            Assert.That(EnvironmentDetailPolicy.ProfileFor(null).StageId,
                Is.EqualTo("cairo_night"));
        }

        [Test]
        public void PlacementRulesRespectStageGeography()
        {
            // Nile: facades only on the city (infield) side, river stays open.
            Assert.That(EnvironmentDetailPolicy.ProfileFor("nile_corniche").Facades,
                Is.EqualTo(FacadePlacement.InfieldOnly));
            // Giza: sparse low village houses, not a city street wall.
            var giza = EnvironmentDetailPolicy.ProfileFor("giza");
            Assert.That(giza.Facades, Is.EqualTo(FacadePlacement.SparseLow));
            Assert.That(giza.FacadeMaxHeight, Is.LessThan(14f));
            // Ring Road: towers rise from the city floor below the deck.
            Assert.That(EnvironmentDetailPolicy.ProfileFor("ring_road").Facades,
                Is.EqualTo(FacadePlacement.TowersFromGround));
            // Dusk stages show the sun glow; night stages show the moon.
            Assert.That(giza.SunGlowVisible, Is.True);
            Assert.That(EnvironmentDetailPolicy.ProfileFor("downtown").MoonVisible, Is.True);
            Assert.That(EnvironmentDetailPolicy.ProfileFor("downtown").StarCount,
                Is.GreaterThan(giza.StarCount));
        }

        [Test]
        public void EstimatesStayInsideMobileBudgetsForEveryStage()
        {
            foreach (var profile in EnvironmentDetailPolicy.AllProfiles)
            {
                EnvironmentDetailPolicy.EstimateCounts(profile, 96,
                    out var draws, out var tris);
                Assert.That(draws, Is.LessThanOrEqualTo(EnvironmentDetailPolicy.MaxDrawCalls),
                    profile.StageId);
                Assert.That(tris, Is.LessThanOrEqualTo(EnvironmentDetailPolicy.MaxTriangles),
                    $"{profile.StageId}: {tris} tris");
                Assert.That(tris, Is.GreaterThan(10000),
                    $"{profile.StageId}: estimate suspiciously empty");
            }
        }

        [Test]
        public void HashIsDeterministicAndInRange()
        {
            for (var seed = -500; seed < 500; seed++)
            {
                var a = EnvironmentDetailPolicy.Hash01(seed);
                var b = EnvironmentDetailPolicy.Hash01(seed);
                Assert.That(a, Is.EqualTo(b));
                Assert.That(a, Is.InRange(0f, 1f));
            }
        }

        [Test]
        public void FacadePlanIsDeterministicAndVariesBySeed()
        {
            var a = EnvironmentDetailPolicy.FacadePlan(1234, 6, 5, 0.5f);
            var b = EnvironmentDetailPolicy.FacadePlan(1234, 6, 5, 0.5f);
            var c = EnvironmentDetailPolicy.FacadePlan(9876, 6, 5, 0.5f);
            var differences = 0;
            for (var f = 0; f < 6; f++)
            for (var col = 0; col < 5; col++)
            {
                Assert.That(a[f, col].State, Is.EqualTo(b[f, col].State));
                Assert.That(a[f, col].HasAcUnit, Is.EqualTo(b[f, col].HasAcUnit));
                if (a[f, col].State != c[f, col].State) differences++;
            }
            Assert.That(differences, Is.GreaterThan(4),
                "Neighbouring buildings must not share a window rhythm.");
        }

        [Test]
        public void FacadePlanLitRatioTracksProfileAndDressingExists()
        {
            foreach (var litRatio in new[] { 0.2f, 0.55f })
            {
                var lit = 0;
                var total = 0;
                var ac = 0;
                var balconies = 0;
                for (var seed = 0; seed < 40; seed++)
                {
                    var plan = EnvironmentDetailPolicy.FacadePlan(seed * 17 + 3, 8, 5, litRatio);
                    for (var f = 0; f < 8; f++)
                    for (var col = 0; col < 5; col++)
                    {
                        total++;
                        var state = plan[f, col].State;
                        if (state == EnvironmentDetailPolicy.WindowState.LitWarm ||
                            state == EnvironmentDetailPolicy.WindowState.LitCool ||
                            state == EnvironmentDetailPolicy.WindowState.LitTelevision)
                            lit++;
                        if (plan[f, col].HasAcUnit) ac++;
                        if (plan[f, col].HasBalcony) balconies++;
                    }
                }
                var actual = lit / (float)total;
                Assert.That(actual, Is.InRange(litRatio - 0.16f, litRatio + 0.16f),
                    $"litRatio {litRatio} produced {actual:F2}");
                Assert.That(ac, Is.GreaterThan(total / 8), "AC units should be common.");
                Assert.That(balconies, Is.GreaterThan(total / 10), "Balconies should be common.");
            }
        }

        [Test]
        public void SignageCatalogueIsOriginalAndFullyDrawable()
        {
            Assert.That(ArabicSignageStrokes.ShopNames.Length, Is.GreaterThanOrEqualTo(12));
            var seen = new HashSet<string>();
            foreach (var name in ArabicSignageStrokes.ShopNames)
            {
                Assert.That(seen.Add(name), Is.True, $"duplicate {name}");
                foreach (var c in name)
                    Assert.That(ArabicSignageStrokes.HasGlyph(c), Is.True,
                        $"{name}: missing glyph U+{(int)c:X4}");
                var segments = ArabicSignageStrokes.LayoutSegments(name);
                Assert.That(segments.Count, Is.GreaterThanOrEqualTo(12), name);
                foreach (var (a, b) in segments)
                {
                    Assert.That(a.x, Is.InRange(-0.55f, 0.55f), name);
                    Assert.That(b.x, Is.InRange(-0.55f, 0.55f), name);
                    Assert.That(a.y, Is.InRange(-0.05f, 1.2f), name);
                    Assert.That(b.y, Is.InRange(-0.05f, 1.2f), name);
                }
            }
        }

        [Test]
        public void SignageLayoutIsRightToLeft()
        {
            // First character of an Arabic word sits at the right edge.
            var segments = ArabicSignageStrokes.LayoutSegments("مقهى");
            var maxX = float.MinValue;
            foreach (var (a, b) in segments)
                maxX = Mathf.Max(maxX, Mathf.Max(a.x, b.x));
            Assert.That(maxX, Is.GreaterThan(0.35f));
            Assert.That(ArabicSignageStrokes.MeasureWidth("مقهى السهرة"),
                Is.GreaterThan(ArabicSignageStrokes.MeasureWidth("قهوة")));
        }

        [Test]
        public void RouteClearanceMathProtectsTheRoad()
        {
            var route = new[]
            {
                new Vector3(0f, 0f, 0f), new Vector3(50f, 0f, 0f),
                new Vector3(50f, 0f, 50f), new Vector3(0f, 0f, 50f)
            };
            // Point on the road centreline: zero clearance.
            Assert.That(EnvironmentDetailPolicy.MinDistanceToRouteXZ(
                new Vector3(25f, 0f, 0f), route), Is.EqualTo(0f).Within(0.001f));
            // Point 10 m outside the loop.
            Assert.That(EnvironmentDetailPolicy.MinDistanceToRouteXZ(
                new Vector3(25f, 0f, -10f), route), Is.EqualTo(10f).Within(0.001f));
            // Hairpin fold: near the far leg even though far from own leg.
            Assert.That(EnvironmentDetailPolicy.MinDistanceToRouteXZ(
                new Vector3(25f, 0f, 44f), route), Is.EqualTo(6f).Within(0.001f));
            Assert.That(EnvironmentDetailPolicy.MinRouteClearance,
                Is.GreaterThan(8f), "Clearance must exceed the widest road half width + margin.");
        }

        [Test]
        public void SkyLayersSitInsideFarPlaneAndOutsideRoute()
        {
            Assert.That(EnvironmentDetailPolicy.SkylineNearRadius,
                Is.LessThan(EnvironmentDetailPolicy.SkylineFarRadius));
            Assert.That(EnvironmentDetailPolicy.SkylineFarRadius,
                Is.LessThan(EnvironmentDetailPolicy.SkyRadius));
            Assert.That(EnvironmentDetailPolicy.SkyRadius, Is.LessThan(800f),
                "Camera far plane is 850 m.");
            Assert.That(EnvironmentDetailPolicy.PropCullDistance,
                Is.InRange(100f, 220f));
        }
    }
}
