using Afareet.World;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    public sealed class MaterialLibraryTests
    {
        private static readonly Color Paint = new(.15f, .015f, .36f);
        private static readonly Color Accent = new(1f, .48f, .035f);

        [Test]
        public void DocumentedCarMaterialNamesAndShaders()
        {
            Assert.That(MaterialLibrary.CarPaintVertexColor(Paint).name,
                Does.StartWith("CarPaintVertexColor"));
            Assert.That(MaterialLibrary.CarGlassTinted().name, Is.EqualTo("CarGlassTinted"));
            Assert.That(MaterialLibrary.CarBrightTrim().name, Is.EqualTo("CarBrightTrim"));
            Assert.That(MaterialLibrary.CarBrakeSteel().name, Is.EqualTo("CarBrakeSteel"));
            Assert.That(MaterialLibrary.CarInteriorMatte().name, Is.EqualTo("CarInteriorMatte"));
            Assert.That(MaterialLibrary.CarGlassTinted().shader.name, Is.EqualTo("Afareet/Glass"));
            Assert.That(MaterialLibrary.CarPaintVertexColor(Paint).shader.name,
                Is.EqualTo("Afareet/RuntimeLit"));
        }

        [Test]
        public void PaintIsClearcoatVertexColourAndGlassIsTransparent()
        {
            var paint = MaterialLibrary.CarPaintVertexColor(Paint);
            Assert.That(paint.GetFloat("_Clearcoat"), Is.GreaterThan(.9f));
            Assert.That(paint.GetFloat("_UseVertexColor"), Is.EqualTo(1f));
            Assert.That(paint.GetTexture("_MainTex"), Is.Not.Null);
            var glass = MaterialLibrary.CarGlassTinted();
            Assert.That(glass.renderQueue, Is.GreaterThanOrEqualTo(3000));
            Assert.That(glass.GetColor("_Color").a, Is.InRange(.15f, .6f),
                "face-on alpha must let the interior read");
        }

        [Test]
        public void CarSetsSizeToBuilderSubmeshCounts()
        {
            // Pre-AAA 6/3 and AAA 8/4 (interior+trim / brake) both sized.
            Assert.That(MaterialLibrary.CarBodySet(Paint, Accent, true, 6).Length, Is.EqualTo(6));
            var aaa = MaterialLibrary.CarBodySet(Paint, Accent, true, 8);
            Assert.That(aaa.Length, Is.EqualTo(8));
            Assert.That(aaa[6].name, Is.EqualTo("CarInteriorMatte"));
            Assert.That(aaa[7].name, Is.EqualTo("CarBrightTrim"));
            Assert.That(MaterialLibrary.CarWheelSet(Accent, true, 3).Length, Is.EqualTo(3));
            var wheel = MaterialLibrary.CarWheelSet(Accent, true, 4);
            Assert.That(wheel[3].name, Is.EqualTo("CarBrakeSteel"));
            foreach (var material in aaa) Assert.That(material, Is.Not.Null);
        }

        [Test]
        public void MaterialsAndTexturesAreCachedSharedInstances()
        {
            Assert.That(MaterialLibrary.Asphalt(), Is.SameAs(MaterialLibrary.Asphalt()));
            Assert.That(MaterialLibrary.Asphalt(true), Is.Not.SameAs(MaterialLibrary.Asphalt()));
            Assert.That(ProceduralTextures.Asphalt(), Is.SameAs(ProceduralTextures.Asphalt()));
            Assert.That(MaterialLibrary.Facade(Color.gray, 1).GetTexture("_EmissionMap"),
                Is.Not.Null);
        }

        [Test]
        public void StageGradesCoverAllStagesAndFallBack()
        {
            foreach (var id in new[] { "cairo_night", "nile_corniche", "downtown", "giza", "ring_road" })
            {
                var grade = StageGradeHooks.GradeForStage(id);
                Assert.That(grade.Exposure, Is.InRange(.9f, 1.2f), id);
                Assert.That(grade.Saturation, Is.InRange(.9f, 1.4f), id);
            }
            Assert.That(StageGradeHooks.GradeForStage("giza").WetRoads, Is.False);
            Assert.That(StageGradeHooks.GradeForStage("ring_road").WetRoads, Is.True);
            Assert.That(StageGradeHooks.GradeForStage("unknown").Exposure,
                Is.EqualTo(StageGradeHooks.GradeForStage("cairo_night").Exposure));
            Assert.That(StageGradeHooks.GradeForStage(null).Exposure,
                Is.EqualTo(StageGradeHooks.GradeForStage("cairo_night").Exposure));
        }
    }
}
