using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class SpatialTagTests
    {
        [Test]
        public void TagsAreCopiedDistinctCaseSensitiveAndVisibleThroughViews()
        {
            using var fixture = new SpatialFixture2D();
            var source = new List<string> { "grass", "decor", "grass", "Grass" };
            var view = fixture.First.Filtered();
            Assert.That(view.Tags, Is.Empty);
            fixture.First.SetTags(source);
            source.Clear();
            Assert.That(view.Tags, Is.EqualTo(new[] { "grass", "decor", "Grass" }));
            var snapshot = view.Tags;
            fixture.First.SetTags(new[] { "stone" });
            Assert.That(view.Tags, Is.EqualTo(new[] { "stone" }));
            Assert.That(snapshot, Is.EqualTo(new[] { "grass", "decor", "Grass" }));
            Assert.Throws<NotSupportedException>(() => ((IList<string>)snapshot).Clear());
        }

        [Test]
        public void InvalidReplacementIsAtomicAndDisposedHandlesRejectAccess()
        {
            using var fixture = new SpatialFixture3D();
            var view = fixture.First.Filtered();
            fixture.First.SetTags(new[] { "grass" });
            Assert.Throws<ArgumentNullException>(() => fixture.First.SetTags(null));
            Assert.Throws<ArgumentException>(() => fixture.First.SetTags(new[] { "stone", null }));
            Assert.That(fixture.First.Tags, Is.EqualTo(new[] { "grass" }));
            fixture.First.SetTags(Array.Empty<string>());
            Assert.That(fixture.First.Tags, Is.Empty);
            fixture.First.Dispose();
            Assert.Throws<ObjectDisposedException>(() => fixture.First.SetTags(new[] { "grass" }));
            Assert.Throws<ObjectDisposedException>(() => { _ = fixture.First.Tags; });
            Assert.Throws<ObjectDisposedException>(() => { _ = view.Tags; });
        }

        [Test]
        public void BoundaryCollidersKeepEmptyTagsManagedByTheSpace()
        {
            using var fixture = new SpatialFixture2D();
            var space = fixture.Space;
            space.SetBounds(new SpatialBounds<Vector2>(-Vector2.One, Vector2.One), SpatialBoundsMode.Physical);
            var wall = fixture.Agency.ColliderObjects.Select(space.FindCollider).First(c => c?.Subject == space);
            Assert.That(wall.Tags, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => wall.SetTags(new[] { "wall" }));
            Assert.That(wall.Tags, Is.Empty);
        }
    }
}
