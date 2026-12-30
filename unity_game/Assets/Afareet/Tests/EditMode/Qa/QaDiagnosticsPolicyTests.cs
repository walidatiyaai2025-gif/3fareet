using System.Collections.Generic;
using Afareet.Core;
using NUnit.Framework;

namespace Afareet.Tests.Qa
{
    public sealed class QaDiagnosticsPolicyTests
    {
        [Test]
        public void PercentileUsesNearestRank()
        {
            var samples = new List<float>();
            for (var i = 1; i <= 100; i++) samples.Add(i);

            Assert.That(QaDiagnosticsPolicy.Percentile(samples, 50f), Is.EqualTo(50f));
            Assert.That(QaDiagnosticsPolicy.Percentile(samples, 95f), Is.EqualTo(95f));
            Assert.That(QaDiagnosticsPolicy.Percentile(samples, 99f), Is.EqualTo(99f));
            Assert.That(QaDiagnosticsPolicy.Percentile(samples, 100f), Is.EqualTo(100f));
            Assert.That(QaDiagnosticsPolicy.Percentile(new List<float>(), 95f), Is.EqualTo(0f));
        }

        [Test]
        public void SummarizeCountsHitchesAndIgnoresInvalidSamples()
        {
            var samples = new List<float> { 16f, 16f, 60f, 120f, float.NaN, -5f };
            var stats = QaDiagnosticsPolicy.Summarize(samples);

            Assert.That(stats.Samples, Is.EqualTo(4));
            Assert.That(stats.WorstFrameMs, Is.EqualTo(120f));
            Assert.That(stats.HitchCount, Is.EqualTo(2));
            Assert.That(stats.SevereHitchCount, Is.EqualTo(1));
            Assert.That(stats.AvgFps, Is.GreaterThan(0f));
        }

        [Test]
        public void TierBudgetsMatchDeviceSmokeBudgets()
        {
            Assert.That(QaDiagnosticsPolicy.TryGetTierBudget("low", out var lowP95, out var lowP99), Is.True);
            Assert.That(lowP95, Is.EqualTo(33.3f).Within(0.001f));
            Assert.That(lowP99, Is.EqualTo(40f));
            Assert.That(QaDiagnosticsPolicy.TryGetTierBudget("MID", out var midP95, out var midP99), Is.True);
            Assert.That(midP95, Is.EqualTo(16.7f).Within(0.001f));
            Assert.That(midP99, Is.EqualTo(22f));
            Assert.That(QaDiagnosticsPolicy.TryGetTierBudget("high", out _, out var highP99), Is.True);
            Assert.That(highP99, Is.EqualTo(20f));
            Assert.That(QaDiagnosticsPolicy.TryGetTierBudget("ultra", out _, out _), Is.False);
        }

        [Test]
        public void BudgetVerdictRequiresEnoughSamplesAndNeverClaimsVerification()
        {
            var few = QaDiagnosticsPolicy.Summarize(new List<float> { 10f, 10f });
            Assert.That(QaDiagnosticsPolicy.BudgetVerdict("mid", few), Is.EqualTo("insufficient_samples"));

            var smooth = new List<float>();
            for (var i = 0; i < 600; i++) smooth.Add(12f);
            Assert.That(
                QaDiagnosticsPolicy.BudgetVerdict("mid", QaDiagnosticsPolicy.Summarize(smooth)),
                Is.EqualTo("within_budget"));

            var janky = new List<float>();
            for (var i = 0; i < 600; i++) janky.Add(40f);
            Assert.That(
                QaDiagnosticsPolicy.BudgetVerdict("mid", QaDiagnosticsPolicy.Summarize(janky)),
                Is.EqualTo("over_budget"));
            Assert.That(
                QaDiagnosticsPolicy.BudgetVerdict("unknown", QaDiagnosticsPolicy.Summarize(smooth)),
                Is.EqualTo("unknown_tier"));
        }

        [Test]
        public void ExactGitShaValidation()
        {
            Assert.That(QaDiagnosticsPolicy.IsExactGitSha("6d448456143ed987a45833158ff3979b6c868dc1"), Is.True);
            Assert.That(QaDiagnosticsPolicy.IsExactGitSha("6d44845"), Is.False);
            Assert.That(QaDiagnosticsPolicy.IsExactGitSha("zzzz456143ed987a45833158ff3979b6c868dc1"), Is.False);
            Assert.That(QaDiagnosticsPolicy.IsExactGitSha(null), Is.False);
        }

        [Test]
        public void MarkerFormattingEscapesAndKeepsStableFieldOrder()
        {
            var line = QaDiagnosticsPolicy.FormatMarker(
                "heartbeat",
                12.5,
                "2026-12-29T05:00:00Z",
                new[]
                {
                    new KeyValuePair<string, string>("scene", "Cairo \"Night\""),
                    new KeyValuePair<string, string>("avgFps", "59.5"),
                });

            Assert.That(line, Does.StartWith("{\"schema\":1,\"event\":\"heartbeat\",\"t\":12.5,"));
            Assert.That(line, Does.Contain("Cairo \\\"Night\\\""));
            Assert.That(line, Does.EndWith("}"));
        }

        [Test]
        public void DeveloperConsoleHiddenInNormalAndTrialPlay()
        {
            // Red bottom-left playtest text = Unity dev console.
            Assert.IsFalse(AfareetLog.DeveloperConsoleVisible(false, false));
            Assert.IsTrue(AfareetLog.DeveloperConsoleVisible(true, false));
            Assert.IsTrue(AfareetLog.DeveloperConsoleVisible(false, true));
        }
    }
}
