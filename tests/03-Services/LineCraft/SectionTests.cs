using System;
using System.Linq;
using System.Numerics;
using BlackThunder.LineCraft;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class SectionTests
    {
        [Test]
        public void RectanglesLieAroundTheAxis()
        {
            var outline = Section.Rectangle(0.2f, 0.4f).Outline;

            Assert.That(outline, Is.EqualTo(new[]
            {
                new Vector2(-0.1f, -0.2f), new Vector2(0.1f, -0.2f), new Vector2(0.1f, 0.2f), new Vector2(-0.1f, 0.2f),
            }));
        }

        [Test]
        public void OutlinesCanBeGivenInEitherOrder()
        {
            var outline = new[] { Vector2.Zero, Vector2.UnitX, Vector2.UnitY };

            Assert.That(new Section(outline).Outline, Is.EqualTo(outline));
            Assert.That(new Section(outline.Reverse().ToArray()).Outline, Is.EqualTo(outline));
        }

        [Test]
        public void SectionsDoNotFollowTheGivenArray()
        {
            var outline = new[] { Vector2.Zero, Vector2.UnitX, Vector2.UnitY };
            var section = new Section(outline);

            outline[0] = new Vector2(-5f, 0f);
            Assert.That(section.Outline[0], Is.EqualTo(Vector2.Zero));
        }

        [Test]
        public void OpenSectionsKeepTheOrderOfTheirPoints()
        {
            var outline = new[] { Vector2.Zero, Vector2.UnitY, Vector2.One, Vector2.Zero };
            var section = Section.Open(outline);

            Assert.That(section.Outline, Is.EqualTo(outline));
            Assert.That(section.IsOpen, Is.True);
            Assert.That(new Section(Vector2.Zero, Vector2.UnitY, Vector2.One).IsOpen, Is.False);
            Assert.DoesNotThrow(() => Section.Open(Vector2.Zero, Vector2.UnitX));
        }

        [Test]
        public void InvalidOutlinesAreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => new Section(null));
            Assert.Throws<ArgumentException>(() => new Section(Vector2.Zero, Vector2.UnitX));
            Assert.Throws<ArgumentException>(() => new Section(Vector2.Zero, Vector2.UnitX, Vector2.UnitX * 2f));
            Assert.Throws<ArgumentException>(() => new Section(
                Vector2.Zero, Vector2.One * 2f, Vector2.UnitX * 2f, Vector2.UnitY * 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Section(
                Vector2.Zero, Vector2.UnitX, new Vector2(float.NaN, 1f)));
            Assert.Throws<ArgumentNullException>(() => Section.Open(null));
            Assert.Throws<ArgumentException>(() => Section.Open(Vector2.Zero));
            Assert.Throws<ArgumentException>(() => Section.Open(Vector2.Zero, Vector2.Zero, Vector2.UnitX));
            Assert.Throws<ArgumentOutOfRangeException>(() => Section.Open(Vector2.Zero, new Vector2(0f, float.NaN)));
            Assert.Throws<ArgumentOutOfRangeException>(() => Section.Rectangle(0f, 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => Section.Rectangle(1f, float.PositiveInfinity));
        }
    }
}
