using System.Collections.Generic;
using Afareet.Core;
using NUnit.Framework;

namespace Afareet.Tests.Qa
{
    /// <summary>Q6-PERF-001: diagnostics math behind the §14 gates.</summary>
    public sealed class Q6HotpathContractTests
    {
        [Test]
        public void SummarizePercentilesIgnoreInvalidSamples()
        {
            var samples = new List<float> { 10f, 10f, 10f, 10f, float.NaN, -5f, float.PositiveInfinity };
            var stats = QaDiagnosticsPolicy.Summarize(samples);
            Assert.That(stats.Samples, Is.EqualTo(4));
            Assert.That(stats.P95FrameMs, Is.EqualTo(10f));
            Assert.That(stats.P99FrameMs, Is.EqualTo(10f));
            Assert.That(QaDiagnosticsPolicy.Percentile(samples, 95f), Is.EqualTo(10f));
        }

        [Test]
        public void MemoryCeilingsMirrorDeviceSmokeBudgets()
        {
            Assert.That(QaDiagnosticsPolicy.TryGetTierMemoryCeilingMiB("low", out var low), Is.True);
            Assert.That(low, Is.EqualTo(650f));
            Assert.That(QaDiagnosticsPolicy.TryGetTierMemoryCeilingMiB("high", out var high), Is.True);
            Assert.That(high, Is.EqualTo(1100f));
            Assert.That(QaDiagnosticsPolicy.MemoryVerdict("low", 700f), Is.EqualTo("over_budget"));
            Assert.That(QaDiagnosticsPolicy.MemoryVerdict("low", 600f), Is.EqualTo("within_budget"));
            Assert.That(QaDiagnosticsPolicy.MemoryVerdict("nope", 600f), Is.EqualTo("unknown_tier"));
            Assert.That(QaDiagnosticsPolicy.MemoryVerdict("low", 0f), Is.EqualTo("insufficient_samples"));
        }

        [Test]
        public void TenMinuteMatrixNeedsFullWindow()
        {
            Assert.That(QaDiagnosticsPolicy.TenMinuteSessionSeconds, Is.EqualTo(600));
            Assert.That(QaDiagnosticsPolicy.IsTenMinuteMatrixComplete(599.9, 36000), Is.False);
            Assert.That(QaDiagnosticsPolicy.IsTenMinuteMatrixComplete(600.0, 300), Is.True);
            Assert.That(QaDiagnosticsPolicy.IsTenMinuteMatrixComplete(600.0, 299), Is.False);
            Assert.That(QaDiagnosticsPolicy.IsTenMinuteMatrixComplete(double.NaN, 36000), Is.False);
        }
    }
}
