using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemPlanar")]
    [Category("Segment")]
    public class OffsetShaperTests
    {
        // Fixture --------------------
        // A baseline through some Nodes, and what goes along it.
        private class Scene : IDisposable
        {
            public Planar.Node[] Nodes { get; }
            public Planar.Segment Baseline { get; }
            public OffsetShaper Shaper { get; }

            private readonly List<IDisposable> _owned = new();


            public Scene(params Vector2[] points)
            {
                Nodes = new[] { new Planar.Node(points[0]), new Planar.Node(points[points.Length - 1]) };
                Baseline = new Planar.Segment(Nodes[0], Nodes[1], new LegShaper().CreateEntry());
                Baseline.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 1000f;
                foreach (var point in points.Skip(1).Take(points.Length - 2))
                    Baseline.ShaperEntry.Handles.Add(Own(new Planar.ControlHandle(point)));
                Shaper = new OffsetShaper(Baseline);
            }

            public T Own<T>(T item) where T : IDisposable
            {
                _owned.Add(item);
                return item;
            }

            public Planar.Node CreateNode() => Own(new Planar.Node());

            public Planar.Segment AddWay(
                Planar.INode from, Planar.INode to, float start, float end, float startSide, float endSide) =>
                Own(new Planar.Segment(from, to, CreateEntry(Shaper, start, end, startSide, endSide)));

            public Planar.Segment AddWay(float start, float end, float startSide, float endSide) =>
                AddWay(CreateNode(), CreateNode(), start, end, startSide, endSide);

            public void Dispose()
            {
                foreach (var item in Enumerable.Reverse(_owned)) item.Dispose();
                Shaper.Dispose();
                Baseline.Dispose();
                foreach (var node in Nodes) node.Dispose();
            }
        }

        private static ShaperEntry<Vector2> CreateEntry(
            OffsetShaper shaper, float start, float end, float startSide, float endSide)
        {
            var entry = shaper.CreateEntry();
            entry.Values[ShaperValues.TargetSegmentLength] = 1000f;
            (entry.Values[OffsetShaper.From], entry.Values[OffsetShaper.To]) = (start, end);
            (entry.Values[OffsetShaper.FromSide], entry.Values[OffsetShaper.ToSide]) = (startSide, endSide);
            return entry;
        }

        private static bool IsShape(int events) => (events & (int)GeoEvents.Shape) != 0;

        private static Vector2[] GetPositions(IReadOnlySegment<Vector2, float> segment) =>
            segment.Hinges.Select(hinge => hinge.Position).ToArray();

        private static void CheckNear(IEnumerable<Vector2> actual, params Vector2[] expected)
        {
            var positions = actual.ToArray();
            Assert.That(positions.Length, Is.EqualTo(expected.Length), string.Join(" ", positions));
            for (int i = 0; i < expected.Length; i++) CheckNear(positions[i], expected[i]);
        }

        private static void CheckNear(Vector2 actual, Vector2 expected) =>
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(1e-4f), $"{actual} is not {expected}");

        // Places --------------------
        [Test]
        public void AWayLiesToTheRightOfItsSource()
        {
            // Along +X the right is -Y, and along +Y it is +X.
            using var across = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            CheckNear(GetPositions(across.AddWay(2f, 8f, 3f, 3f)), new Vector2(2f, -3f), new Vector2(8f, -3f));
            CheckNear(GetPositions(across.AddWay(2f, 8f, -3f, -3f)), new Vector2(2f, 3f), new Vector2(8f, 3f));
            CheckNear(GetPositions(across.AddWay(0f, 10f, 0f, 0f)), Vector2.Zero, new Vector2(10f, 0f));

            using var up = new Scene(new Vector2(1f, 1f), new Vector2(1f, 11f));
            CheckNear(GetPositions(up.AddWay(0f, 10f, 3f, 3f)), new Vector2(4f, 1f), new Vector2(4f, 11f));
        }

        // A single place is where a way beside the source goes through, also around a bend and at the ends.
        [TestCase(-2f)]
        [TestCase(0f)]
        [TestCase(3f)]
        public void APlaceLiesOnTheWayThatLeadsThere(float side)
        {
            using var scene = new Scene(
                Vector2.Zero, new Vector2(10f, 0f), new Vector2(10f, 10f), new Vector2(25f, 10f));
            var way = scene.AddWay(0f, 35f, side, side);
            way.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 1f;

            foreach (var distance in new[] { 0f, 4f, 10f, 15f, 20f, 35f })
            {
                Assert.That(scene.Shaper.TryGetPosition(distance, side, out var position), Is.True);
                Assert.That(GetPositions(way).Min(each => Vector2.Distance(each, position)),
                    Is.LessThan(1e-4f), $"{distance}");
            }

            Assert.That(scene.Shaper.TryGetPosition(4f, side, out var place), Is.True);
            CheckNear(place, new Vector2(4f, -side));
            Assert.That(scene.Shaper.TryGetPosition(15f, side, out place), Is.True);
            CheckNear(place, new Vector2(10f + side, 5f));
            scene.Nodes[0].Position = new Vector2(-2f, 0f);
            Assert.That(scene.Shaper.TryGetPosition(4f, side, out place), Is.True);
            CheckNear(place, new Vector2(2f, -side));
        }

        [Test]
        public void APlaceOutsideOfTheSourceIsNotFound()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            foreach (var (distance, side) in new[]
            {
                (-0.1f, 0f), (10.1f, 0f), (float.NaN, 0f), (float.PositiveInfinity, 0f), (5f, float.NaN),
                (5f, float.NegativeInfinity),
            })
            {
                Assert.That(scene.Shaper.TryGetPosition(distance, side, out var position), Is.False);
                Assert.That(position, Is.EqualTo(Vector2.Zero));
            }

            // A small error of a float is still inside.
            Assert.That(scene.Shaper.TryGetPosition(10.000001f, 1f, out var end), Is.True);
            CheckNear(end, new Vector2(10f, -1f));

            // Without a shape, and after its end.
            scene.Nodes[1].Position = Vector2.Zero;
            Assert.That(scene.Shaper.TryGetPosition(0f, 1f, out _), Is.EqualTo(scene.Baseline.Hinges.Count > 1));
            scene.Nodes[1].Position = new Vector2(10f, 0f);
            Assert.That(scene.Shaper.TryGetPosition(5f, 1f, out _), Is.True);
            scene.Shaper.Dispose();
            Assert.That(scene.Shaper.TryGetPosition(5f, 1f, out _), Is.False);
        }

        [TestCase(0f)]
        [TestCase(0.5f)]
        [TestCase(1f)]
        public void AWayMovesOverBetweenItsEnds(float smooth)
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(20f, 0f));
            var way = scene.AddWay(4f, 12f, 1f, 5f);
            way.ShaperEntry.Values[OffsetShaper.Smooth] = smooth;
            way.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 1f;

            var positions = GetPositions(way);
            Assert.That(positions.Length, Is.EqualTo(9));

            for (int i = 0; i < positions.Length; i++)
            {
                var t = i / 8f;
                var rate = t + (t * t * (3f - 2f * t) - t) * smooth;
                CheckNear(positions[i], new Vector2(4f + i, -(1f + 4f * rate)));
            }
        }

        [Test]
        public void PlacesAreEvenlySpreadBetweenTheHingesOfTheSource()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(5f, 0f), new Vector2(12f, 0f));
            var way = scene.AddWay(1f, 12f, 2f, 2f);
            way.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 3f;

            // Four units up to the hinge and seven behind it.
            var places = GetPositions(way).Select(position => position.X).ToArray();
            Assert.That(places, Is.EqualTo(new[] { 1f, 3f, 5f, 7.3333f, 9.6667f, 12f }).Within(1e-3f));
            Assert.That(way.Length, Is.EqualTo(11f).Within(1e-4f));
        }

        [Test]
        public void AWayKeepsItsDistanceAroundATurn()
        {
            // The source turns to the left, so its right side is the outside.
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f), new Vector2(10f, 10f));
            CheckNear(GetPositions(scene.AddWay(0f, 20f, 2f, 2f)),
                new Vector2(0f, -2f), new Vector2(12f, -2f), new Vector2(12f, 10f));
            CheckNear(GetPositions(scene.AddWay(0f, 20f, -2f, -2f)),
                new Vector2(0f, 2f), new Vector2(8f, 2f), new Vector2(8f, 10f));

            // A way that ends at the turn meets the one that goes on from there, on both sides.
            foreach (var side in new[] { 2f, -2f })
            {
                var before = scene.AddWay(5f, 10f, side, side);
                var behind = scene.AddWay(10f, 15f, side, side);
                Assert.That(behind.From.Position, Is.EqualTo(before.To.Position));
                CheckNear(before.To.Position, new Vector2(10f + side, -side));
            }
        }

        [Test]
        public void TheInsideOfATurnNeverGoesBack()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f), new Vector2(10f, 10f));
            var way = scene.AddWay(0f, 20f, -4f, -4f);
            way.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.7f;

            var positions = GetPositions(way);
            Assert.That(positions.Contains(new Vector2(6f, 4f)), Is.True);
            Assert.That(way.Length, Is.EqualTo(12f).Within(1e-3f));
            foreach (var (from, to) in positions.Zip(positions.Skip(1)))
            {
                Assert.That(Vector2.Distance(from, to), Is.InRange(1e-4f, 0.7001f));
                Assert.That(from.X <= to.X + 1e-4f && from.Y <= to.Y + 1e-4f, Is.True);
            }

            // Beside the turn it starts and ends a little before the corner, and not behind it.
            CheckNear(GetPositions(scene.AddWay(8f, 12f, -4f, -4f)),
                new Vector2(5.6f, 4f), new Vector2(6f, 4f), new Vector2(6f, 4.4f));
            // Far from it nothing is different.
            CheckNear(scene.AddWay(0f, 9f, -0.4f, -0.4f).To.Position, new Vector2(9f, 0.4f));
        }

        [TestCase(-4f, -1f)]
        [TestCase(-1f, -4f)]
        [TestCase(1f, 4f)]
        [TestCase(-2f, 3f)]
        public void AWayThatMovesOverDoesNotJumpAtATurn(float from, float to)
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f), new Vector2(10f, 10f));
            var way = scene.AddWay(4f, 16f, from, to);
            way.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.5f;

            // It turns as far as the source does, but nowhere farther, and hardly to the other side.
            var positions = GetPositions(way);
            var legs = positions.Skip(1).Zip(positions, (next, position) => next - position).ToArray();
            var turns = legs.Skip(1).Zip(legs, (next, leg) =>
                MathF.Atan2(leg.X * next.Y - leg.Y * next.X, Vector2.Dot(leg, next)) * 180f / MathF.PI).ToArray();
            Assert.That(turns.Sum(), Is.EqualTo(90f).Within(1f));
            Assert.That(turns, Is.All.InRange(-30f, 95f));
        }

        [Test]
        public void ACurvedSourceGivesTheWayItsHinges()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f), new Vector2(10f, 10f));
            scene.Baseline.ShaperEntry = new QuadraticBezierShaper().CreateEntry();
            scene.Baseline.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.5f;

            var way = scene.AddWay(0f, scene.Baseline.Length, 3f, 3f);
            Assert.That(way.Hinges.Count, Is.EqualTo(scene.Baseline.Hinges.Count));

            foreach (var hinge in way.Hinges)
            {
                Assert.That(scene.Baseline.TryGetLocation(
                    hinge.Position, 0f, scene.Baseline.Length, out _, out var errorSquared, epsilon: 10f), Is.True);
                Assert.That(Math.Sqrt(errorSquared), Is.EqualTo(3d).Within(0.01d));
            }
        }

        // Values --------------------
        [Test]
        public void AWayHasNoShapeWithoutItsValues()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            var way = scene.AddWay(2f, 8f, 1f, 2f);
            var keys = new[] { OffsetShaper.From, OffsetShaper.To, OffsetShaper.FromSide, OffsetShaper.ToSide };

            foreach (var key in keys)
            {
                var value = way.ShaperEntry.Values[key];
                way.ShaperEntry.Values.Remove(key);
                Assert.That((way.Hinges.Count, way.Length), Is.EqualTo((0, 0f)), key);
                way.ShaperEntry.Values[key] = value;
                Assert.That(way.Hinges.Count, Is.EqualTo(2), key);
            }

            way.ShaperEntry.Values[OffsetShaper.To] = 2f;
            Assert.That(way.Hinges, Is.Empty);
            way.ShaperEntry.Values[OffsetShaper.To] = 1f;
            Assert.That(way.Hinges, Is.Empty);
            way.ShaperEntry.Values[OffsetShaper.To] = 8f;

            var handle = scene.Own(new Planar.ControlHandle(Vector2.One));
            way.ShaperEntry.Handles.Add(handle);
            Assert.That(way.Hinges, Is.Empty);
            way.ShaperEntry.Handles.Remove(handle);
            CheckNear(GetPositions(way), new Vector2(2f, -1f), new Vector2(8f, -2f));
        }

        [Test]
        public void AWayEndsWithItsSource()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(100f, 0f));
            var exact = scene.AddWay(0f, 100f, 1f, 1f);
            var near = scene.AddWay(-0.0005f, 100.0005f, 1f, 1f);
            Assert.That(GetPositions(near), Is.EqualTo(GetPositions(exact)));
            Assert.That(scene.AddWay(0f, 100.1f, 1f, 1f).Hinges, Is.Empty);
            Assert.That(scene.AddWay(-0.1f, 100f, 1f, 1f).Hinges, Is.Empty);

            // What lies behind the end of a shorter source is gone until it is long enough again.
            var first = scene.AddWay(0f, 50f, 1f, 1f);
            scene.Nodes[1].Position = new Vector2(60f, 0f);
            Assert.That((exact.Hinges.Count, first.Hinges.Count), Is.EqualTo((0, 2)));
            scene.Nodes[1].Position = new Vector2(100f, 0f);
            Assert.That((exact.Hinges.Count, first.Hinges.Count), Is.EqualTo((2, 2)));
        }

        // Ends --------------------
        [Test]
        public void TheShaperPutsTheNodesToTheirPlaces()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            var way = scene.AddWay(2f, 8f, 1f, 1f);
            var seen = new List<(Vector2 From, Vector2 To, int Hinges)>();
            var updates = 0;

            // The shape is complete before anybody hears of a Node.
            way.From.EventHub.Connect(this).OnUpdatedWhere(IsShape, () => seen.Add(Describe()));
            way.EventHub.Connect(this).OnUpdated(_ => updates++);
            way.ShaperEntry.Values[OffsetShaper.FromSide] = 4f;

            Assert.That(seen, Is.EqualTo(new[] { (new Vector2(2f, -4f), new Vector2(8f, -1f), 2) }));
            Assert.That(updates, Is.EqualTo(1));
            Assert.That(way.From.Position, Is.EqualTo(way.Hinges[0].Position));

            (Vector2, Vector2, int) Describe() => (way.Hinges[0].Position, way.Hinges[1].Position, way.Hinges.Count);
        }

        [Test]
        public void WaysFollowTheirSource()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            var middle = scene.CreateNode();
            var first = scene.AddWay(scene.CreateNode(), middle, 0f, 4f, 2f, 3f);
            var second = scene.AddWay(middle, scene.CreateNode(), 4f, 10f, 3f, 3f);

            scene.Nodes[1].Position = new Vector2(0f, 10f);
            CheckNear(GetPositions(first), new Vector2(2f, 0f), new Vector2(3f, 4f));
            CheckNear(GetPositions(second), new Vector2(3f, 4f), new Vector2(3f, 10f));
            CheckNear(middle.Position, new Vector2(3f, 4f));
        }

        [Test]
        public void AWayThatNoLongerFitsASharedNodeHasNoShape()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            var middle = scene.CreateNode();
            var first = scene.AddWay(scene.CreateNode(), middle, 0f, 5f, 1f, 1f);
            var second = scene.AddWay(middle, scene.CreateNode(), 5f, 10f, 1f, 1f);
            CheckShapes(true, true, -1f);

            // The one that changes takes the Node along, and the other one loses its shape.
            first.ShaperEntry.Values[OffsetShaper.ToSide] = 2f;
            CheckShapes(true, false, -2f);

            // That stays so while the source moves.
            scene.Nodes[1].Position = new Vector2(0f, 10f);
            Assert.That((first.Hinges.Count, second.Hinges.Count), Is.EqualTo((2, 0)));
            CheckNear(middle.Position, new Vector2(2f, 5f));
            scene.Nodes[1].Position = new Vector2(10f, 0f);
            CheckShapes(true, false, -2f);

            second.ShaperEntry.Values[OffsetShaper.FromSide] = 2f;
            CheckShapes(true, true, -2f);
            second.ShaperEntry.Values[OffsetShaper.FromSide] = 3f;
            CheckShapes(false, true, -3f);
            second.ShaperEntry.Values[OffsetShaper.FromSide] = 2f;
            CheckShapes(true, true, -2f);

            void CheckShapes(bool hasFirst, bool hasSecond, float y)
            {
                Assert.That((first.Hinges.Count > 0, second.Hinges.Count > 0), Is.EqualTo((hasFirst, hasSecond)));
                CheckNear(middle.Position, new Vector2(5f, y));
            }
        }

        [Test]
        public void ANodeThatSomebodyElseMovedStaysThere()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            var node = scene.CreateNode();
            var way = scene.AddWay(node, scene.CreateNode(), 0f, 5f, 1f, 1f);

            node.Position = new Vector2(7f, 7f);
            Assert.That((way.Hinges.Count, node.Position), Is.EqualTo((0, new Vector2(7f, 7f))));
            scene.Nodes[1].Position = new Vector2(0f, 10f);
            Assert.That((way.Hinges.Count, node.Position), Is.EqualTo((0, new Vector2(7f, 7f))));
            node.Position = new Vector2(1f, 0f);
            Assert.That(way.Hinges.Count, Is.EqualTo(2));

            // Its own values count again.
            node.Position = new Vector2(7f, 7f);
            way.ShaperEntry.Values[OffsetShaper.FromSide] = 2f;
            Assert.That(way.Hinges.Count, Is.EqualTo(2));
            CheckNear(node.Position, new Vector2(2f, 0f));
        }

        [Test]
        public void APinHasToBeThereAlready()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            using var other = new Planar.Segment(
                scene.Own(new Planar.Node(new Vector2(5f, -5f))), scene.Own(new Planar.Node(new Vector2(5f, 5f))));
            using var pin = new SegmentPin(other, new Location(3f));
            var way = scene.AddWay(scene.CreateNode(), pin, 0f, 5f, 1f, 1f);
            Assert.That((way.Hinges.Count, pin.Location.Value), Is.EqualTo((0, 3f)));

            way.ShaperEntry.Values[OffsetShaper.ToSide] = 2f;
            CheckNear(GetPositions(way), new Vector2(0f, -1f), new Vector2(5f, -2f));
            pin.Location = new Location(4f);
            Assert.That(way.Hinges, Is.Empty);
        }

        [Test]
        public void ALongChainOfWaysFollows()
        {
            const int Count = 400;
            using var scene = new Scene(Vector2.Zero, new Vector2(Count, 0f));
            var nodes = Enumerable.Range(0, Count + 1).Select(_ => scene.CreateNode()).ToArray();
            var ways = Enumerable.Range(0, Count)
                .Select(i => scene.AddWay(nodes[i], nodes[i + 1], i, i + 1, i % 3, (i + 1) % 3)).ToArray();

            scene.Nodes[1].Position = new Vector2(0f, Count);
            for (int i = 0; i < Count; i++) CheckNear(nodes[i].Position, new Vector2(i % 3, i));
            Assert.That(ways.All(way => way.Hinges.Count == 2), Is.True);
        }

        [Test]
        public void AListenerCanChangeTheWayWhileItsNodesMove()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            var way = scene.AddWay(0f, 5f, 1f, 1f);
            way.From.EventHub.Connect(this)
                .OnUpdatedWhere(IsShape, () => way.ShaperEntry.Values[OffsetShaper.ToSide] = 3f);
            way.ShaperEntry.Values[OffsetShaper.FromSide] = 2f;

            CheckNear(GetPositions(way), new Vector2(0f, -2f), new Vector2(5f, -3f));
            CheckNear(way.To.Position, new Vector2(5f, -3f));
        }

        // Dependencies and lifetime --------------------
        [Test]
        public void ASourceCannotDependOnItsWay()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            Assert.Throws<ArgumentException>(() => scene.Baseline.ShaperEntry = scene.Shaper.CreateEntry());
            Assert.Throws<ArgumentException>(
                () => scene.AddWay(scene.Nodes[0], scene.CreateNode(), 0f, 5f, 1f, 1f));

            var way = scene.AddWay(0f, 5f, 1f, 1f);
            using var pin = new SegmentPin(way, new Location(1f));
            scene.Baseline.DisconnectNode(ConnectionSide.To);
            Assert.Throws<ArgumentException>(() => scene.Baseline.ConnectNode(ConnectionSide.To, pin));
            Assert.Throws<ArgumentException>(() => scene.Baseline.ConnectNode(ConnectionSide.To, way.To));

            // Another way beside the first one is fine.
            scene.Baseline.ConnectNode(ConnectionSide.To, scene.Nodes[1]);
            using var shaper = new OffsetShaper(way);
            var beside = scene.AddWay(0f, 5f, 1f, 1f);
            beside.ShaperEntry = CreateEntry(shaper, 0f, 5f, 1f, 1f);
            CheckNear(GetPositions(beside), new Vector2(0f, -2f), new Vector2(5f, -2f));
            Assert.Throws<ArgumentException>(() => way.ShaperEntry = shaper.CreateEntry());
            Assert.That(way.ShaperEntry.Shaper, Is.SameAs(scene.Shaper));
        }

        [Test]
        public void ANewShaperReplacesTheOldOne()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            using var other = new Scene(new Vector2(0f, 20f), new Vector2(10f, 20f));
            var way = scene.AddWay(0f, 5f, 1f, 1f);
            var updates = 0;
            way.ShaperEntry = CreateEntry(other.Shaper, 0f, 5f, 1f, 1f);
            way.EventHub.Connect(this).OnUpdated(_ => updates++);

            scene.Nodes[1].Position = new Vector2(0f, 10f);
            Assert.That(updates, Is.Zero);
            CheckNear(GetPositions(way), new Vector2(0f, 19f), new Vector2(5f, 19f));
            other.Nodes[1].Position = new Vector2(0f, 30f);
            CheckNear(GetPositions(way), new Vector2(1f, 20f), new Vector2(1f, 25f));
        }

        [Test]
        public void AWayLosesItsShapeWithItsShaper()
        {
            using var scene = new Scene(Vector2.Zero, new Vector2(10f, 0f));
            var first = scene.AddWay(0f, 5f, 1f, 1f);
            var second = scene.AddWay(5f, 10f, 1f, 1f);

            first.Dispose();
            scene.Nodes[1].Position = new Vector2(0f, 10f);
            Assert.That((first.Hinges.Count, second.Hinges.Count), Is.EqualTo((0, 2)));
            // A listener can only be connected once, so the way is no longer one.
            Assert.DoesNotThrow(() => scene.Shaper.EventHub.Connect(first));

            var updates = 0;
            second.EventHub.Connect(this).OnUpdated(_ => updates++);
            scene.Baseline.Dispose();
            Assert.That((scene.Shaper.IsDisposed, second.IsDisposed), Is.EqualTo((true, false)));
            Assert.That((second.Hinges.Count, second.Length, updates), Is.EqualTo((0, 0f, 1)));

            Assert.Throws<ArgumentException>(() => new OffsetShaper(scene.Baseline));
            Assert.Throws<ArgumentNullException>(() => new OffsetShaper(null));
            second.ShaperEntry = null;
            Assert.That(second.Hinges.Count, Is.EqualTo(2));
        }
    }
}
