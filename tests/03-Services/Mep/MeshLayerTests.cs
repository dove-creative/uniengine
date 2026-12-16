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
        private Face[] _glass;
        private Segment[] _sides;


        // The square in the middle of the wall is a window, with a Segment along each of its sides.
        [SetUp]
        public void SetUp()
        {
            _model = new Model();
            _wall = _model.CreateElement();
            var grid = CreateGrid(_wall, 3, 3);
            var corners = new[] { grid[1, 1], grid[1, 2], grid[2, 2], grid[2, 1] };
            _glass = GetSquare(_wall, 4);
            _sides = corners.Select((corner, i) => _wall.CreateSegment(corner, corners[(i + 1) % 4])).ToArray();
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
                _sides[1].Move(new Vector3(10f, 0f, 0f));
                Side(1).Split();
            }

            AssertNear(pin.Transform.Position, new Vector3(11.75f, 2f, 0f));
            Assert.That(pin.Rate, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(reports, Is.GreaterThan(0));
        }

        [Test]
        public void APinMovesToTheEdgeThatCoversItsOwn()
        {
            var edge = Side(1);
            using var stays = new EdgePin(edge, 0.3f);
            var window = _wall.Polys[0].Split(_glass);
            var copy = window.Segments.Single(side => side.From.Position == _sides[1].From.Position).Edges[0];
            using var pin = new EdgePin(copy, 0.3f);
            var start = pin.Transform.Position;
            Assert.That(stays.Edge, Is.SameAs(edge), "its own Edge is still there");

            _wall.Polys[0].Merge(window);
            Assert.That(copy.IsDisposed && !pin.IsDisposed, Is.True);
            Assert.That(pin.Edge, Is.SameAs(edge));
            AssertNear(pin.Transform.Position, start);
        }

        [Test]
        public void APinGoesWithItsEdgeAndCanLeaveIt()
        {
            var (kept, left) = (new EdgePin(Side(1)), new EdgePin(Side(1)));
            var (disposed, reports) = (0, 0);
            kept.EventHub.Connect(this).OnDisposing(() => disposed++);
            left.EventHub.Updated += _ => reports++;
            left.Dispose();
            left.Dispose();

            _sides[1].Move(Vector3.UnitX);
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
            using var frame = new Frame(_glass[0], _sides);
            using var ring = new EdgePin(frame.GetRail(3));
            using var lamp = new EdgePin(frame.GetRail(1), 0.8f);
            var (ringReports, lampStart) = (0, lamp.Transform.Position);
            ring.EventHub.Updated += _ => ringReports++;
            var railReports = Record(ring.Edge);
            var others = new[] { 0, 2, 3 }.SelectMany(frame.GetParts).ToArray();
            var edge = Side(1);
            Assert.That(GetFaces(frame.Element), Has.Length.EqualTo(24));

            var added = edge.Split();
            Assert.That(GetFaces(frame.Element), Has.Length.EqualTo(30));
            Assert.That(_sides[1].Edges, Has.Count.EqualTo(2));
            AssertNear(lamp.Transform.Position, lampStart);
            AssertFrame();

            var middle = edge.To;
            middle.Move(new Vector3(0f, 0.5f, 0f));
            AssertNear(frame.GetCorner(2).Position, new Vector3(1.5f, 2.5f, -0.1f));
            AssertFrame();

            middle.Move(new Vector3(0f, -0.5f, 0f));
            edge.Merge(added);
            Assert.That(GetFaces(frame.Element), Has.Length.EqualTo(24));
            AssertNear(lamp.Transform.Position, lampStart);
            AssertFrame();

            void AssertFrame()
            {
                AssertSound(_wall);
                AssertSound(frame.Element);
                Assert.That(others.All(part => !part.IsDisposed), Is.True, "the other bars are the same objects");
                Assert.That(ringReports, Is.Zero, "the ring hears nothing of another side");
                Assert.That(railReports, Is.Empty);
            }
        }

        [Test]
        public void OneEditReachesEveryLayerOnce()
        {
            using var frame = new Frame(_glass[0], _sides);
            using var ring = new EdgePin(frame.GetRail(3));
            var start = ring.Transform.Position;
            var ringReports = 0;
            ring.EventHub.Updated += _ => ringReports++;
            var (element, model) = (Record(frame.Element), Record(_model));

            var offset = new Vector3(0.2f, 0.1f, 0f);
            MoveGlass(offset);
            Assert.That((element.Count, ringReports, model.Count), Is.EqualTo((1, 1, 1)));
            AssertNear(ring.Transform.Position, start + offset);

            GetVertices(_wall)[0].Move(-Vector3.UnitX);
            Assert.That((element.Count, ringReports, model.Count), Is.EqualTo((1, 1, 2)), "another part of the wall");
        }

        [Test]
        public void LayersFollowTheWindowOutOfTheWallAndBack()
        {
            var frame = new Frame(_glass[0], _sides);
            var ring = new EdgePin(frame.GetRail(3));
            var (rest, original) = (_wall.Polys[0], _sides.ToArray());
            var others = new[] { 0, 2, 3 }.SelectMany(frame.GetParts).ToArray();

            var window = rest.Split(_glass);
            var part = _wall.Split(window);
            window.Move(Vector3.UnitX);
            Assert.That(frame.Sides.All(side => side.Poly == window), Is.True);
            AssertNear(ring.Transform.Position, new Vector3(2.5f, 1f, -0.1f));
            var edge = frame.Sides[1].Edges[0];
            var added = edge.Split();
            Assert.That(GetFaces(frame.Element), Has.Length.EqualTo(30));

            edge.Merge(added);
            window.Move(-Vector3.UnitX);
            _wall.Merge(part);
            rest.Merge(window);
            AssertSound(_wall);
            Assert.That(frame.Sides, Is.EqualTo(original));

            Side(1).Split();
            MoveGlass(Vector3.UnitY);
            AssertNear(ring.Transform.Position, new Vector3(1.5f, 2f, -0.1f));
            Assert.That(GetFaces(frame.Element), Has.Length.EqualTo(30));
            Assert.That(others.All(each => !each.IsDisposed), Is.True, "the other bars are the same objects");
            AssertSound(frame.Element);

            foreach (var side in _sides) side.Dispose();
            Assert.That(frame.Element.IsDisposed && ring.IsDisposed, Is.True);
            Assert.That(_wall.IsDisposed, Is.False);
        }

        private Edge Side(int index) => _sides[index].Edges[0];

        private void MoveGlass(Vector3 offset)
        {
            using (_wall.Edit())
            {
                foreach (var vertex in _sides.SelectMany(side => side.Vertices).Distinct()) vertex.Move(offset);
            }
        }

        private static void AssertNear(Vector3 actual, Vector3 expected) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-5f), $"{actual} instead of {expected}");


        // Four Vertices at each corner of the window and three quads along each of its Edges. It follows the Segments
        // around the window, and the Edges they are made of.
        private class Frame : IDisposable
        {
            // Front
            public Element Element { get; }
            public List<Segment> Sides { get; }

            // Internal
            private const float Width = 0.1f;
            private const float Depth = 0.1f;
            private readonly Face _glass;
            // The corners in order around the window, each with the Vertices of its four rails.
            private readonly List<(Vertex Vertex, Vertex[] Rails)> _corners = new();


            // Content
            public Frame(Face glass, IEnumerable<Segment> sides)
            {
                (_glass, Sides) = (glass, sides.ToList());
                Element = glass.Element.Model.CreateElement();

                using (Element.Edit())
                {
                    foreach (var vertex in GetOutline()) _corners.Add((vertex, CreateCorner()));
                    for (int i = 0; i < _corners.Count; i++) CreateBar(i, i + 1);
                    Place();
                }

                foreach (var side in Sides) Follow(side);
                foreach (var edge in Sides.SelectMany(side => side.Edges)) Follow(edge);
            }

            public Vertex GetCorner(int index) => GetRails(index)[1];
            public Edge GetRail(int bar) => GetEdge(GetRails(bar)[1], GetRails(bar + 1)[1]);

            public IEnumerable<MeshPart> GetParts(int bar)
            {
                var rails = GetRails(bar).Zip(GetRails(bar + 1)).Select(pair => GetEdge(pair.First, pair.Second));
                return rails.Cast<MeshPart>().Concat(GetFaces(bar, bar + 1));
            }

            private Vertex[] GetRails(int corner) => _corners[corner % _corners.Count].Rails;
            private Face[] GetFaces(int from, int to)
            {
                var corners = GetRails(from).Concat(GetRails(to)).ToArray();
                return MeshFixture.GetFaces(Element).Where(face => face.Vertices.All(corners.Contains)).ToArray();
            }

            private Vertex[] GetOutline() =>
                Sides.SelectMany(side => side.Vertices.Take(side.Edges.Count)).ToArray();
            private Vertex[] CreateCorner() =>
                Enumerable.Range(0, 4).Select(_ => Element.CreateVertex(Vector3.Zero)).ToArray();

            private void CreateBar(int from, int to)
            {
                var (start, end) = (GetRails(from), GetRails(to));
                for (int i = 0; i < 3; i++)
                {
                    Element.CreateFace(start[i], end[i], end[i + 1]);
                    Element.CreateFace(start[i], end[i + 1], start[i + 1]);
                }
            }

            private void Follow(Segment side) => side.EventHub.Connect(this).OnUpdated(change =>
            {
                if (change.Type == MeshEvents.Shape) Place();
                if (change.Type != MeshEvents.Replace) return;

                // The wall keeps the side and the glass gets another one when it is taken out.
                var other = (Segment)change.Other;
                if (other.Poly != _glass.Poly) return;

                Sides[Sides.IndexOf(side)] = other;
                side.EventHub.Disconnect(this);
                foreach (var edge in side.Edges) edge.EventHub.Disconnect(this);
                Follow(other);
                foreach (var edge in other.Edges) Follow(edge);
                if (Sides.Any(each => each.Poly != _glass.Poly)) return;

                var outline = GetOutline();
                for (int i = 0; i < outline.Length; i++) _corners[i] = (outline[i], _corners[i].Rails);
            }).OnDisposing(Dispose);

            private void Follow(Edge edge) => edge.EventHub.Connect(this).OnUpdated(change =>
            {
                if (change.Type == MeshEvents.Split) SplitBar(edge.To, (Edge)change.Other);
                else if (change.Type == MeshEvents.Merge && !edge.IsDisposed) MergeBars();
            });

            private void SplitBar(Vertex vertex, Edge added)
            {
                var index = Array.IndexOf(GetOutline(), vertex);
                Follow(added);

                using (Element.Edit())
                {
                    var (from, to) = (GetRails(index - 1), GetRails(index));
                    var old = GetFaces(index - 1, index);
                    var middle = from.Zip(to).Select(pair => Split(GetEdge(pair.First, pair.Second))).ToArray();
                    _corners.Insert(index, (vertex, middle));

                    // The Edges inside the bar still run as they did before there was a corner here.
                    foreach (var face in middle.SelectMany(each => each.Faces).Concat(old).Distinct().ToArray())
                        face.Dispose();
                    CreateBar(index - 1, index);
                    CreateBar(index, index + 1);
                    Place();
                }

                static Vertex Split(Edge rail)
                {
                    rail.Split();
                    return rail.To;
                }
            }

            private void MergeBars()
            {
                var index = _corners.FindIndex(corner => corner.Vertex.IsDisposed);
                var (from, middle, to) = (GetRails(index - 1), GetRails(index), GetRails(index + 1));
                _corners.RemoveAt(index);

                using (Element.Edit())
                {
                    for (int i = 0; i < 4; i++)
                        GetEdge(from[i], middle[i]).Merge(GetEdge(middle[i], to[i]));
                    Place();
                }
            }

            private void Place()
            {
                var positions = GetOutline().Select(vertex => vertex.Position).ToArray();
                var (count, normal) = (positions.Length, -Vector3.UnitZ);
                if (count != _corners.Count) return;

                using (Element.Edit())
                {
                    for (int i = 0; i < count; i++)
                    {
                        var before = Vector3.Normalize(positions[i] - positions[(i + count - 1) % count]);
                        var after = Vector3.Normalize(positions[(i + 1) % count] - positions[i]);
                        var (first, second) = (Vector3.Cross(normal, before), Vector3.Cross(normal, after));
                        var inward = (first + second) * (Width / (1f + Vector3.Dot(first, second)));
                        var rails = GetRails(i);

                        rails[0].Position = positions[i];
                        rails[1].Position = positions[i] + normal * Depth;
                        rails[2].Position = positions[i] + normal * Depth + inward;
                        rails[3].Position = positions[i] + inward;
                    }
                }
            }

            public void Dispose() => Element.Dispose();
        }
    }
}
