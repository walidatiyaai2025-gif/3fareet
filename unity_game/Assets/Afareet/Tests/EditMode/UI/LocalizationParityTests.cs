using System.Collections.Generic;
using Afareet.UI;
using Afareet.UI.Content;
using NUnit.Framework;

namespace Afareet.Tests.UI
{
    /// <summary>
    /// EN/AR parity guard for both localization tables. The static audit
    /// (tools/release/audit_localization.py) covers literal key usage and
    /// dynamically built keys; this test keeps the tables themselves
    /// honest inside Unity.
    /// </summary>
    public sealed class LocalizationParityTests
    {
        [Test]
        public void RuntimeTableHasExactKeyParity()
        {
            Assert.That(RuntimeLocalization.ValidateParity(out var failure),
                Is.True, failure);
            Assert.That(
                new HashSet<string>(RuntimeLocalization.EnglishKeys),
                Is.EquivalentTo(RuntimeLocalization.ArabicKeys));
        }

        [Test]
        public void ContentTableHasExactKeyParity()
        {
            Assert.That(ContentLocalization.ValidateParity(out var failure),
                Is.True, failure);
            Assert.That(
                new HashSet<string>(ContentLocalization.EnglishKeys),
                Is.EquivalentTo(ContentLocalization.ArabicKeys));
        }

        [Test]
        public void NoValueIsBlankInEitherLanguage()
        {
            foreach (var key in RuntimeLocalization.EnglishKeys)
            {
                Assert.That(RuntimeLocalization.LogicalText(key, false),
                    Is.Not.Null.And.Not.Empty, "EN " + key);
                Assert.That(RuntimeLocalization.LogicalText(key, true),
                    Is.Not.Null.And.Not.Empty, "AR " + key);
                // Arabic must not silently fall back to the English text
                // for keys whose translation differs by design.
                if (key != "speed_unit")
                    Assert.That(RuntimeLocalization.LogicalText(key, true),
                        Is.Not.EqualTo(
                            RuntimeLocalization.LogicalText(key, false)),
                        "untranslated AR " + key);
            }
            foreach (var key in ContentLocalization.EnglishKeys)
            {
                Assert.That(ContentLocalization.LogicalText(key, false),
                    Is.Not.Null.And.Not.Empty, "EN " + key);
                Assert.That(ContentLocalization.LogicalText(key, true),
                    Is.Not.Null.And.Not.Empty, "AR " + key);
            }
        }

        [Test]
        public void EveryAchievementHasNameAndDescriptionKeys()
        {
            foreach (var definition in AchievementCatalog.All)
            {
                Assert.That(
                    ContentLocalization.LogicalText(definition.NameKey, true),
                    Is.Not.EqualTo(definition.NameKey), definition.NameKey);
                Assert.That(
                    ContentLocalization.LogicalText(
                        definition.DescriptionKey, true),
                    Is.Not.EqualTo(definition.DescriptionKey),
                    definition.DescriptionKey);
            }
        }

        [Test]
        public void ReleaseSystemKeysExistInBothLanguages()
        {
            foreach (var key in new[]
                     {
                         "crash_sharing", "crash_sharing_hint",
                         "save_recovered", "privacy"
                     })
            {
                Assert.That(RuntimeLocalization.LogicalText(key, false),
                    Is.Not.EqualTo(key), key);
                Assert.That(RuntimeLocalization.LogicalText(key, true),
                    Is.Not.EqualTo(key), key);
            }
        }
    }
}
