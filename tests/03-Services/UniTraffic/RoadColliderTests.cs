using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TdlFixture;

namespace BlackThunder.UniEngine.Tests
{
    // The roads of an editor in a space of Rapier, and how a rectangle finds them there.
    [TestFixture, Category("UniTraffic"), Category("RoadColliders")]
    public class RoadColliderTests
    {
        private CollisionAgency2DRapier _agency;
        private CollisionSpace2D _space;
        private TdlEditor _editor;
        private RoadColliders _colliders;


        // Content --------------------
        [SetUp]
        public void SetUp()
        {
            _agency = new CollisionAgency2DRapier();
            _space = new CollisionSpace2D();
            _space.Connect(_agency);
        }

        [TearDown]
        public void TearDown()
        {
            _colliders?.Dispose();
            _editor?.Dispose();
            _space.Dispose();
            _agency.Dispose();
        }

        private void Begin(string text = "")
        {
            _editor = CreateEditor(text);
            _colliders = new RoadColliders(_editor, _space);
            _space.Update(1f);
        }

        private void Run(string text)
        {
            _editor.Run(text);
            _space.Update(1f);
        }

        private Avenue FindRoad(string name) => _editor.FindRoads(name).Single();

        // The roads at a place, by the names of their lines.
        private string FindAt(float x, float y) => string.Join(" ", _space.OverlapCircle(new Vector2(x, y), 0.001f)
            .Select(handle => _editor.GetName(BrushHand.GetLine((Avenue)handle.Subject)))
            .Distinct().OrderBy(name => name));

        private RoadSelector Select(float startX, float startY, float endX, float endY, bool isEnclosing = false) =>
            new(_colliders)
            {
                Start = new Vector2(startX, startY), End = new Vector2(endX, endY), IsEnclosing = isEnclosing,
            };

        private string Write(IEnumerable<ColliderHandle> found) => string.Join(" ", found
            .Select(handle => _editor.GetName(BrushHand.GetLine((Avenue)handle.Subject)))
            .Distinct().OrderBy(name => name));


        // Colliders --------------------
        [Test]
        public void ARoadIsFoundOnItsPavement()
        {
            // Four lanes of 3 m and shoulders of 1 m, and one with lanes on the right side only.
            Begin("DEFINE road a FROM (0, 0), (100, 0) WITH four "
                + "DEFINE template right AS (1.5f, 4.5f) WIDTH 3 SHOULDER 0.5 "
                + "DEFINE road b FROM (0, 50), (0, 90) WITH right");
            foreach (var (x, y, expected) in new[]
            {
                (50f, 6.9f, "a"), (50f, 7.1f, ""), (50f, -6.9f, "a"), (0.1f, 0f, "a"), (99.9f, 0f, "a"),
                (100.1f, 0f, ""), (6.4f, 70f, "b"), (6.6f, 70f, ""), (-0.4f, 70f, "b"), (-0.6f, 70f, ""),
            }) Assert.That(FindAt(x, y), Is.EqualTo(expected), $"({x}, {y})");

            var box = _colliders.Find(FindRoad("a")).Single();
            Assert.That((box.Subject, box.Layers), Is.EqualTo((FindRoad("a"), 1U)));
            Assert.That(_space.Raycast(new Vector2(50f, 20f), -Vector2.UnitY, out var hit), Is.True);
            Assert.That((hit.Collider, MathF.Round(hit.Distance, 3)), Is.EqualTo((box, 13f)));
        }

        [Test]
        public void TheRoadsAreFoundWhereATextHasPutThem()
        {
            Begin("DEFINE road a FROM (0, 0), (100, 0) WITH two");
            var (road, box) = (FindRoad("a"), _colliders.Find(FindRoad("a")).Single());

            Run("MOVE a BY (0, 30)");
            Assert.That((FindAt(50f, 0f), FindAt(50f, 30f)), Is.EqualTo(("", "a")));
            Assert.That(_colliders.Find(road), Is.EqualTo(new[] { box }), "it is the same one");
            Run("DEFINE template wide AS (-1.5b, 1.5f) WIDTH 3 SHOULDER 3 APPLY wide TO a");
            Assert.That((box.IsDisposed, FindAt(50f, 35.9f), _colliders.Find(road)), Is.EqualTo((true, "a",
                Array.Empty<ColliderHandle2D>())));
            Run("DEFINE point c ON a AT 40 SPLIT a AT c INTO a, b");
            Assert.That((FindAt(20f, 30f), FindAt(70f, 30f)), Is.EqualTo(("a", "b")));
            Run("DROP a");
            Assert.That((FindAt(20f, 30f), FindAt(70f, 30f)), Is.EqualTo(("", "b")));

            foreach (var expected in new[] { ("a", "b"), ("a", "a") })
            {
                _editor.Undo();
                _space.Update(1f);
                Assert.That((FindAt(20f, 30f), FindAt(70f, 30f)), Is.EqualTo(expected));
            }
            while (_editor.Sentences.Count > 4) _editor.Undo();
            _space.Update(1f);
            Assert.That((FindRoad("a"), FindAt(50f, 0f), FindAt(50f, 30f)), Is.EqualTo((road, "a", "")));
        }

        // A curve has many boxes, and keeps those that it can when it gets another shape.
        [Test]
        public void ACurveIsFoundAllAlongIt()
        {
            Begin("DEFINE road a FROM (0, 0), (60, 60) WITH two, quadratic((60, 0))");
            var road = FindRoad("a");
            Check();
            var first = _colliders.Find(road)[0];
            foreach (var text in new[] { "MOVE a.handles[0] TO (0, 60)", "MOVE a BY (5, 5)", "MOVE p2 TO (90, 70)" })
            {
                Run(text);
                Check();
                Assert.That(_colliders.Find(road)[0], Is.SameAs(first));
            }

            void Check()
            {
                var shape = ((RoadLine)BrushHand.GetLine(road)).Shape;
                Assert.That(_colliders.Find(road), Has.Count.EqualTo(shape.Positions.Count - 1));
                Assert.That(shape.Positions, Has.Count.GreaterThan(10));
                for (float along = 0.5f; along < shape.Length - 0.5f; along += 1.7f)
                    foreach (var (side, expected) in new[]
                    {
                        (0f, "a"), (3.9f, "a"), (-3.9f, "a"), (4.1f, ""), (-4.1f, ""),
                    })
                    {
                        var place = shape.GetPosition(along, side);
                        Assert.That(FindAt(place.X, place.Y), Is.EqualTo(expected), $"{along}, {side}");
                    }
            }
        }

        // Someone else can change the lanes, or end a road or the colliders.
        [Test]
        public void WhatHasEndedIsNotThereAnyMore()
        {
            Begin("DEFINE road a FROM (0, 0), (50, 0) WITH two DEFINE road b FROM (0, 30), (50, 30) WITH two "
                + "DEFINE road c FROM (0, 60), (50, 60) WITH two");
            var (a, b, c) = (FindRoad("a"), FindRoad("b"), FindRoad("c"));
            var boxes = new[] { a, b, c }.Select(road => _colliders.Find(road).Single()).ToArray();
            a.Dispose();
            Assert.That((boxes[0].IsDisposed, _colliders.Find(a).Count), Is.EqualTo((true, 0)));
            foreach (var lane in b.Lanes.ToArray()) b.RemoveLane(lane);
            Run("MOVE p6 TO (60, 60)");
            Assert.That((_colliders.Find(b).Count, FindAt(25f, 30f), FindAt(55f, 60f)), Is.EqualTo((0, "", "c")));

            _colliders.Dispose();
            _colliders.Dispose();
            Assert.That((_colliders.IsDisposed, boxes[2].IsDisposed, c.IsDisposed), Is.EqualTo((true, true, false)));
            Run("MOVE p6 TO (50, 60)");
            Assert.That(_colliders.Find(c), Is.Empty);
        }

        [Test]
        public void TheLayersAreThoseThatAreGiven()
        {
            Begin();
            _colliders.Dispose();
            _editor.Run("DEFINE road a FROM (0, 0), (50, 0), (50, 50) WITH two");
            _colliders = new RoadColliders(_editor, _space, 4U, 2U);
            _space.Update(1f);
            var boxes = _editor.Roads.SelectMany(_colliders.Find).ToArray();
            Assert.That(boxes.Select(box => (box.Layers, box.Masks)), Is.EqualTo(new[] { (4U, 2U), (4U, 2U) }));
            Assert.That(boxes.SelectMany(box => box.Collisions), Is.Empty, "they do not meet each other");
            var selector = Select(-10f, -10f, 60f, 60f);
            Assert.That(selector.Select(), Is.Empty);
            selector.Layers = 2U;
            Assert.That(selector.Select(), Is.EquivalentTo(boxes));

            Assert.Throws<ArgumentNullException>(() => new RoadColliders(null, _space));
            Assert.Throws<ArgumentNullException>(() => new RoadColliders(_editor, null));
            Assert.Throws<ArgumentNullException>(() => _colliders.Find(null));
            Assert.Throws<ArgumentNullException>(() => new RoadSelector(null));
        }

        // Selector --------------------
        [Test]
        public void ARoadIsSelectedAsAWhole()
        {
            Begin("DEFINE road a FROM (0, 0), (100, 0) WITH two "
                + "DEFINE road b FROM (0, 40), (60, 100) WITH two, quadratic((60, 40)) "
                + "DEFINE road c FROM p2, (100, 60) WITH two");
            // Other things in the space, also one that has a road as its Subject.
            _space.CreateBoxCollider(new object(), Vector2.One, new UniEngine.Objects.Transform2D(new(50f, 0f), 0f));
            var foreign = _space.CreateBoxCollider(
                FindRoad("c"), Vector2.One, new UniEngine.Objects.Transform2D(new(50f, -30f), 0f));
            _space.Update(1f);

            Assert.That(Write(Select(40f, -2f, 60f, 2f).Select()), Is.EqualTo("a"));
            Assert.That(Write(Select(90f, -8f, 110f, 8f).Select()), Is.EqualTo("a c"), "both reach to their point");
            Assert.That(Write(Select(30f, 30f, 32f, 50f).Select()), Is.EqualTo("b"));
            Assert.That(Select(30f, 30f, 32f, 50f).Select(), Is.EquivalentTo(_colliders.Find(FindRoad("b"))));
            Assert.That(Select(10f, 10f, 20f, 20f).Select(), Is.Empty);
            Assert.That(Write(Select(45f, -35f, 55f, -25f).Select()), Is.EqualTo("c"));
            Assert.That(Select(45f, -35f, 55f, -25f).Select(), Has.None.SameAs(foreign));

            // Enclosing, the shoulders and both ends count as well.
            Assert.That(Select(40f, -2f, 60f, 2f, true).Select(), Is.Empty);
            Assert.That(Write(Select(-1f, -4.1f, 101f, 4.1f, true).Select()), Is.EqualTo("a"));
            Assert.That(Select(-1f, -4.1f, 101f, 3.9f, true).Select(), Is.Empty);
            Assert.That(Select(1f, -4.1f, 101f, 4.1f, true).Select(), Is.Empty);
            Assert.That(Write(Select(-1f, 30f, 65f, 101f, true).Select()), Is.EqualTo("b"));
            Assert.That(Select(-1f, 30f, 55f, 101f, true).Select(), Is.Empty);
            Assert.That(Write(Select(-10f, -10f, 110f, 110f, true).Select()), Is.EqualTo("a b c"));
        }
    }
}
