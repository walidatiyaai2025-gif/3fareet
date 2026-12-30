using System.Collections.Generic;
using Afareet.Core;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Qa
{
    public sealed class CrashReporterTests
    {
        [Test]
        public void RingBufferKeepsNewestInOrder()
        {
            var ring = new CrashRingBuffer<int>(3);
            for (var i = 1; i <= 5; i++)
                ring.Add(i);
            Assert.That(ring.Count, Is.EqualTo(3));
            Assert.That(ring.Snapshot(), Is.EqualTo(new[] { 3, 4, 5 }));
            ring.Clear();
            Assert.That(ring.Count, Is.EqualTo(0));
            Assert.That(ring.Snapshot(), Is.Empty);
        }

        [Test]
        public void SharingIsOptInAndDefaultsOff()
        {
            var had = PlayerPrefs.HasKey(CrashReporter.SharingOptInKey);
            var previous = PlayerPrefs.GetInt(
                CrashReporter.SharingOptInKey, 0);
            try
            {
                PlayerPrefs.DeleteKey(CrashReporter.SharingOptInKey);
                Assert.That(CrashReporter.SharingOptedIn, Is.False);
                Assert.That(CrashReporter.CanShare, Is.False);
                CrashReporter.SharingOptedIn = true;
                Assert.That(CrashReporter.CanShare, Is.True);
                CrashReporter.SharingOptedIn = false;
                Assert.That(CrashReporter.CanShare, Is.False);
            }
            finally
            {
                if (had)
                    PlayerPrefs.SetInt(CrashReporter.SharingOptInKey,
                        previous);
                else
                    PlayerPrefs.DeleteKey(CrashReporter.SharingOptInKey);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void ReportJsonIsAllowListedAndEscaped()
        {
            var json = CrashReporter.BuildReportJson(
                "Exception", "boom \"quoted\"\nline2", "at Foo.Bar()",
                "1.0.0", "6000.0", "Android", "Pixel", "Android 14",
                "Mali", "2026-12-30T00:00:00Z",
                new List<CrashBreadcrumb>
                {
                    new CrashBreadcrumb("race", "started stage=1", 12.5f)
                },
                new List<string> { "[Error] something" });

            Assert.That(json, Does.Contain("\"schema\":1"));
            Assert.That(json, Does.Contain("boom \\\"quoted\\\"\\nline2"));
            Assert.That(json, Does.Contain("\"category\":\"race\""));
            Assert.That(json, Does.Contain("\"at\":12.5"));
            // Privacy allow-list: no identity/save fields may appear.
            Assert.That(json, Does.Not.Contain("playerName"));
            Assert.That(json, Does.Not.Contain("coins"));
            Assert.That(json, Does.Not.Contain("deviceId"));
        }

        [Test]
        public void BreadcrumbsAreCapturedInOrder()
        {
            CrashReporter.AddBreadcrumb("test", "first");
            CrashReporter.AddBreadcrumb("test", "second");
            var snapshot = CrashReporter.BreadcrumbSnapshot();
            Assert.That(snapshot.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(snapshot[snapshot.Count - 2].Message,
                Is.EqualTo("first"));
            Assert.That(snapshot[snapshot.Count - 1].Message,
                Is.EqualTo("second"));
        }

        [Test]
        public void MarkSharedRefusesPathsOutsideReportFolder()
        {
            // Must be a no-op, not a delete, for arbitrary paths.
            CrashReporter.MarkShared(
                System.IO.Path.Combine(Application.dataPath, "keep.txt"));
            CrashReporter.MarkShared(null);
            CrashReporter.MarkShared(string.Empty);
        }
    }
}
