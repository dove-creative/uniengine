using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniEngine.Objects;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.MeshFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("Mep")]
    public class MeshLayerTests
    {
        private Model _model;
        private Element _wall;
        private Poly _window;


        [SetUp]
        public void SetUp()
        {
            _model = new Model();
            _wall = _model.CreateElement();
            CreateGrid(_wall, 3, 3);
            _window = _wall.Polys[4];
        }

        [TearDown]
        public void TearDown() => _model.Dispose();

        // Pin
        [Test]
        public void APinStandsOnItsEdge()
        {
            using var pin = new EdgePin(Side(1), 0.25f);

            AssertNear(pin.Transform.Position, new Vector3(1.25f, 2f, 0f));
            AssertNear(Vector3.Transform(Vector3.UnitX, pin.Transform.Rotation), Vector3.UnitX);
            AssertNear(Vector3.Transform(Vector3.UnitZ, pin.Transform.Rotation), -Vector3.UnitZ);
            Assert.That(() => new EdgePin(null), Throws.ArgumentNullException);
            foreach (var rate in new[] { -0.1f, 1.1f, float.NaN })
                Assert.That(() => new EdgePin(Side(1), rate), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void APinKeepsItsPlaceThroughSplitsAndMerges([Values] bool keepsAdded)
        {
            var edge = Side(1);
            var pins = new[] { 0f, 0.2f, 0.4f, 0.7f, 1f }.Select(rate => new EdgePin(edge, rate)).ToArray();
            var starts = pins.Select(pin => pin.Transform.Position).ToArray();
            var reports = 0;
            foreach (var pin in pins) pin.EventHub.Updated += _ => reports++;

            var added = edge.Split(0.4f);
            AssertPlaces();
            Assert.That(pins.Take(3).All(pin => pin.Edge == edge), Is.True);
            Assert.That(pins.Skip(3).All(pin => pin.Edge == added), Is.True);

            if (keepsAdded) added.Merge(edge);
            else edge.Merge(added);

            AssertPlaces();
            Assert.That(pins.All(pin => pin.Edge == (keepsAdded ? added : edge) && !pin.IsDisposed), Is.True);
            Assert.That(reports, Is.Zero);

            void AssertPlaces()
            {
                foreach (var (pin, start) in pins.Zip(starts))
                {
                    AssertNear(pin.Transform.Position, start);
                    AssertNear(Vector3.Lerp(pin.Edge.From.Position, pin.Edge.To.Position, pin.Rate), start);
                }
            }
        }

        [Test]
        public void APinFollowsAMoveMadeBeforeASplitInTheSameEdit()
        {
            using var pin = new EdgePin(Side(1), 0.75f);
            var reports = 0;
            pin.EventHub.Updated += _ => reports++;

            using (_wall.Edit())
            {
                _window.Move(new Vector3(10f, 0f, 0f));
                Side(1).Split();
            }

            AssertNear(pin.Transform.Position, new Vector3(11.75f, 2f, 0f));
            Assert.That(pin.Rate, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(reports, Is.GreaterThan(0));
        }

        [Test]
        public void APinMovesToTheEdgeThatCoversItsOwn()
        {
            var corner = _window.Vertices[1];
            var added = corner.Split(_window);
            using var pin = new EdgePin(Side(1), 0.3f);
            var start = pin.Transform.Position;
            var old = pin.Edge;
            corner.Merge(added);

            Assert.That(old.IsDisposed && !pin.IsDisposed, Is.True);
            Assert.That(pin.Edge, Is.SameAs(Side(1)));
            AssertNear(pin.Transform.Position, start);
        }

        [Test]
        public void APinGoesWithItsEdgeAndCanLeaveIt()
        {
            var (kept, left) = (new EdgePin(Side(1)), new EdgePin(Side(1)));
            var disposed = 0;
            var reports = 0;
            kept.EventHub.Connect(this).OnDisposing(() => disposed++);
            left.EventHub.Updated += _ => reports++;
            left.Dispose();
            left.Dispose();

            _window.Move(Vector3.UnitX);
            Assert.That(reports, Is.Zero);
            AssertNear(kept.Transform.Position, new Vector3(2.5f, 2f, 0f));

            Side(1).Dispose();
            Assert.That(kept.IsDisposed, Is.True);
            Assert.That(disposed, Is.EqualTo(1));
        }

        // Layers
        [Test]
        public void SplittingOneSideLeavesTheOthersAlone()
        {
            using var frame = new Frame(_window);
            using var ring = new EdgePin(frame.GetRail(Side(3)));
            using var lamp = new EdgePin(frame.GetRail(Side(1)), 0.8f);
            var (ringReports, lampStart) = (0, lamp.Transform.Position);
            ring.EventHub.Updated += _ => ringReports++;
            var railReports = Record(ring.Edge);
            var others = new[] { 0, 2, 3 }.SelectMany(i => frame.GetParts(Side(i))).ToArray();
            var (polys, edge) = (frame.Element.Polys.Count, Side(1));

            var added = edge.Split();
            Assert.That(frame.Element.Polys, Has.Count.EqualTo(polys + 3));
            Assert.That(frame.GetParts(edge).Concat(frame.GetParts(added)).Distinct().Count(), Is.EqualTo(14));
            AssertNear(lamp.Transform.Position, lampStart);
            AssertFrame();

            var middle = edge.To;
            middle.Move(new Vector3(0f, 0.5f, 0f));
            var corner = frame.GetRail(edge).GetOther(frame.GetCorner(edge.From));
            AssertNear(corner.Position, new Vector3(1.5f, 2.5f, -0.1f));
            AssertFrame();

            middle.Move(new Vector3(0f, -0.5f, 0f));
            edge.Merge(added);
            Assert.That(frame.Element.Polys, Has.Count.EqualTo(polys));
            AssertNear(lamp.Transform.Position, lampStart);
            AssertFrame();

            void AssertFrame()
            {
                AssertSound(_wall);
                AssertSound(frame.Element);
                Assert.That(others.All(part => !part.IsDisposed), Is.True, "the other bars are the same objects");
                Assert.That(ringReports, Is.Zero, "the ring hears nothing of another side");
                Assert.That(railReports, Is.Empty);
                Assert.That(frame.Element.TryWriteTo(new MeshBuffer()), Is.True);
            }
        }

        [Test]
        public void OneEditReachesEveryLayerOnce()
        {
            using var frame = new Frame(_window);
            using var ring = new EdgePin(frame.GetRail(Side(3)));
            var start = ring.Transform.Position;
            var ringReports = 0;
            ring.EventHub.Updated += _ => ringReports++;
            var (element, model) = (Record(frame.Element), Record(_model));

            var offset = new Vector3(0.2f, 0.1f, 0f);
            _window.Move(offset);

            Assert.That((element.Count, ringReports, model.Count), Is.EqualTo((1, 1, 1)));
            AssertNear(ring.Transform.Position, start + offset);

            _wall.Polys[0].Vertices[0].Move(-Vector3.UnitX);
            Assert.That((element.Count, ringReports, model.Count), Is.EqualTo((1, 1, 2)), "another part of the wall");
        }

        [Test]
        public void LayersFollowTheWindowOutOfTheWallAndBack()
        {
            var frame = new Frame(_window);
            var ring = new EdgePin(frame.GetRail(Side(3)));
            var holes = _window.Vertices.ToArray();
            var parts = Enumerable.Range(0, 4).SelectMany(i => frame.GetParts(Side(i))).ToArray();

            var part = _wall.Split(_window);
            _window.Move(Vector3.UnitX);
            Side(1).Split();
            Assert.That(_window.Element, Is.SameAs(part));
            AssertNear(ring.Transform.Position, new Vector3(2.5f, 1f, -0.1f));
            Assert.That(frame.Element.Polys, Has.Count.EqualTo(15));

            Side(1).Merge(Side(2));
            _window.Move(-Vector3.UnitX);
            _wall.Merge(part);
            foreach (var hole in holes) hole.Merge(_window.Vertices.Single(v => v.Position == hole.Position));
            AssertSound(_wall);
            Assert.That(_window.Vertices, Is.EquivalentTo(holes));

            Side(1).Split();
            _window.Move(Vector3.UnitY);
            AssertNear(ring.Transform.Position, new Vector3(1.5f, 2f, -0.1f));
            Assert.That(frame.Element.Polys, Has.Count.EqualTo(15));
            Assert.That(parts.Any(each => each.IsDisposed), Is.False);
            AssertSound(frame.Element);

            _window.Dispose();
            Assert.That(frame.Element.IsDisposed && ring.IsDisposed, Is.True);
            Assert.That(_wall.IsDisposed, Is.False);
        }

        private Edge Side(int index) => _window.Edges[index];

        private static void AssertNear(Vector3 actual, Vector3 expected) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-5f), $"{actual} instead of {expected}");


        // Four Vertices at each corner of the window and three Polys along each of its sides.
        private class Frame : IDisposable
        {
            // Front
            public Element Element { get; }

            // Internal
            private const float Width = 0.1f;
            private const float Depth = 0.1f;
            private readonly Poly _window;
            private readonly Dictionary<Vertex, Vertex[]> _corners = new();


            // Content
            public Frame(Poly window)
            {
                _window = window;
                Element = window.Element.Model.CreateElement();

                using (Element.Edit())
                {
                    foreach (var vertex in window.Vertices) _corners.Add(vertex, CreateCorner());

                    for (int i = 0; i < window.Vertices.Count; i++)
                    {
                        var from = _corners[window.Vertices[i]];
                        var to = _corners[window.Vertices[(i + 1) % window.Vertices.Count]];
                        for (int j = 0; j < 3; j++) Element.CreatePoly(from[j], to[j], to[j + 1], from[j + 1]);
                    }

                    Place();
                }

                window.EventHub.Connect(this).OnUpdated(Place).OnDisposing(Dispose);
                foreach (var vertex in window.Vertices) Follow(vertex);
                foreach (var edge in window.Edges) Follow(edge);
            }

            public Vertex GetCorner(Vertex vertex) => _corners[vertex][1];
            public Edge GetRail(Edge edge) => GetEdge(_corners[edge.From][1], _corners[edge.To][1]);

            public IEnumerable<MeshPart> GetParts(Edge edge)
            {
                var rails = Enumerable.Range(0, 4).Select(i => GetEdge(_corners[edge.From][i], _corners[edge.To][i]));
                return rails.Cast<MeshPart>().Concat(rails.SelectMany(rail => rail.Polys)).Distinct();
            }

            private Vertex[] CreateCorner() =>
                Enumerable.Range(0, 4).Select(_ => Element.CreateVertex(Vector3.Zero)).ToArray();

            // The window can get another Vertex in place of this one when the wall is taken apart or put together.
            private void Follow(Vertex vertex) => vertex.EventHub.Connect(this).OnUpdated(change =>
            {
                if (change.Type == MeshEvents.Shape || !_window.Vertices.Contains(change.Other)) return;
                var other = (Vertex)change.Other;
                if (_corners.ContainsKey(other)) return;

                _corners.Remove(vertex, out var corner);
                _corners.Add(other, corner);
                vertex.EventHub.Disconnect(this);
                Follow(other);
            });

            private void Follow(Edge edge) => edge.EventHub.Connect(this).OnUpdated(change =>
            {
                if (change.Type == MeshEvents.Split) SplitBar(edge, (Edge)change.Other);
                if (change.Type == MeshEvents.Merge && !edge.IsDisposed) MergeBars((Edge)change.Other);
                if (change.Type != MeshEvents.Replace || !_window.Edges.Contains(change.Other)) return;

                edge.EventHub.Disconnect(this);
                Follow((Edge)change.Other);
            });

            private void SplitBar(Edge edge, Edge added)
            {
                using (Element.Edit())
                {
                    var (from, to) = (_corners[edge.From], _corners[added.To]);
                    var middle = Enumerable.Range(0, 4).Select(i =>
                    {
                        var rail = GetEdge(from[i], to[i]);
                        rail.Split();
                        return rail.To;
                    }).ToArray();

                    for (int i = 0; i < 3; i++)
                    {
                        var side = middle[i].Polys.Single(poly => poly.Vertices.Contains(middle[i + 1]));
                        side.Split(middle[i], middle[i + 1]);
                    }

                    _corners.Add(edge.To, middle);
                }

                Follow(edge.To);
                Follow(added);
            }

            private void MergeBars(Edge removed)
            {
                var vertex = removed.From.IsDisposed ? removed.From : removed.To;
                var corner = _corners[vertex];
                _corners.Remove(vertex);

                using (Element.Edit())
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var polys = GetEdge(corner[i], corner[i + 1]).Polys;
                        polys[0].Merge(polys[1]);
                    }

                    foreach (var each in corner) each.Edges[0].Merge(each.Edges[1]);
                }
            }

            private void Place()
            {
                var positions = _window.Vertices.Select(vertex => vertex.Position).ToArray();
                var (count, normal) = (positions.Length, _window.Normal);

                using (Element.Edit())
                {
                    for (int i = 0; i < count; i++)
                    {
                        var before = Vector3.Normalize(positions[i] - positions[(i + count - 1) % count]);
                        var after = Vector3.Normalize(positions[(i + 1) % count] - positions[i]);
                        var (first, second) = (Vector3.Cross(normal, before), Vector3.Cross(normal, after));
                        var inward = (first + second) * (Width / (1f + Vector3.Dot(first, second)));
                        var corner = _corners[_window.Vertices[i]];

                        corner[0].Position = positions[i];
                        corner[1].Position = positions[i] + normal * Depth;
                        corner[2].Position = positions[i] + normal * Depth + inward;
                        corner[3].Position = positions[i] + inward;
                    }
                }
            }

            public void Dispose() => Element.Dispose();
        }
    }
}
