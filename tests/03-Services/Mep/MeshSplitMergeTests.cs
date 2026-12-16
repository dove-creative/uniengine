using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.MeshFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("Mep")]
    public class MeshSplitMergeTests
    {
        private Model _model;
        private Element _element;


        [SetUp]
        public void SetUp()
        {
            _model = new Model();
            _element = _model.CreateElement();
        }

        [TearDown]
        public void TearDown() => _model.Dispose();

        // Vertex
        [Test]
        public void AVertexSplitsOffAPolyAndMergesBack()
        {
            var grid = CreateGrid(_element, 2, 2);
            var (center, poly) = (grid[1, 1], _element.Polys[0]);
            var edges = _element.Edges.ToArray();
            var changes = Record(center);
            var seam = Record(GetEdge(center, grid[0, 1]));
            var added = center.Split(poly);

            Assert.That(seam.Single().Type, Is.EqualTo(MeshEvents.Replace));
            Assert.That(seam.Single().Other, Is.SameAs(GetEdge(added, grid[0, 1])));

            Assert.That(center.Polys, Has.Count.EqualTo(3));
            Assert.That(added.Polys, Is.EqualTo(new[] { poly }));
            Assert.That(added.Position, Is.EqualTo(center.Position));
            Assert.That(_element.Edges, Has.Count.EqualTo(14), "both Edges beside the Poly got a copy");
            Assert.That(edges.All(edge => _element.Edges.Contains(edge)), Is.True);
            Assert.That(changes.Single().Type, Is.EqualTo(MeshEvents.Split));
            Assert.That(changes.Single().Other, Is.SameAs(added));
            AssertSound(_element);

            var removed = Record(added);
            var copy = Record(GetEdge(added, grid[0, 1]));
            changes.Clear();
            center.Merge(added);

            Assert.That(added.IsDisposed, Is.True);
            Assert.That(_element.Edges, Is.EquivalentTo(edges));
            Assert.That(changes.Single().Type, Is.EqualTo(MeshEvents.Merge));
            Assert.That(changes.Single().Other, Is.SameAs(added));
            Assert.That(removed.Single().Other, Is.SameAs(center));
            Assert.That(copy.Single().Type, Is.EqualTo(MeshEvents.Replace));
            Assert.That(copy.Single().Other, Is.SameAs(GetEdge(center, grid[0, 1])));
            AssertSound(_element);
        }

        [Test]
        public void AVertexKeepsItsPositionWhenAnotherIsMerged()
        {
            var first = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            var second = _element.CreatePoly(Vector3.One, Vector3.One * 2f, new Vector3(3f, 0f, 0f));
            first.Vertices[0].Merge(second.Vertices[0]);

            Assert.That(second.Vertices[0], Is.SameAs(first.Vertices[0]));
            Assert.That(second.Vertices[0].Position, Is.EqualTo(Vector3.Zero));
            Assert.That(_element.Vertices, Has.Count.EqualTo(5));
            AssertSound(_element);
        }

        [Test]
        public void VerticesThatDoNotFitAreRejected()
        {
            var grid = CreateGrid(_element, 2, 1);
            var copy = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, new Vector3(5f, 5f, 0f));
            var foreign = _model.CreateElement().CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);

            AssertRejected<ArgumentException>(_element, () => grid[0, 0].Split());
            AssertRejected<ArgumentException>(_element, () => grid[0, 0].Split(_element.Polys[0]));
            AssertRejected<ArgumentException>(_element, () => grid[1, 0].Split(_element.Polys[0], _element.Polys[1]));
            AssertRejected<ArgumentException>(_element, () => grid[1, 0].Split(copy));
            AssertRejected<ArgumentNullException>(_element, () => grid[1, 0].Split(null));
            AssertRejected<ArgumentException>(_element, () => grid[0, 0].Merge(grid[0, 0]));
            AssertRejected<ArgumentException>(_element, () => grid[0, 0].Merge(foreign.Vertices[0]));
            AssertRejected<ArgumentNullException>(_element, () => grid[0, 0].Merge(null));
            AssertRejected<InvalidOperationException>(_element, () => grid[0, 0].Merge(grid[0, 1]));
            AssertRejected<InvalidOperationException>(_element, () => grid[0, 0].Merge(grid[1, 1]));

            // Both Polys would run along the joined Edge the same way.
            grid[0, 0].Merge(copy.Vertices[0]);
            AssertRejected<InvalidOperationException>(_element, () => grid[0, 1].Merge(copy.Vertices[1]));
            AssertSound(_element);
        }

        // Edge
        [TestCase(0.25f), TestCase(0.5f), TestCase(0.9f)]
        public void AnEdgeSplitsAndMergesBack(float rate)
        {
            var grid = CreateGrid(_element, 2, 1);
            var edge = GetEdge(grid[1, 0], grid[1, 1]);
            var (from, to) = (edge.From, edge.To);
            edge.IsSmooth = true;
            foreach (var poly in _element.Polys) poly.ProjectUV(Vector3.Zero, Vector3.UnitX, Vector3.UnitY);
            var before = _element.Edges.ToArray();
            var changes = Record(edge);
            var untouched = Record(GetEdge(grid[0, 0], grid[0, 1]));
            var added = edge.Split(rate);

            Assert.That((edge.From, added.From, added.To), Is.EqualTo((from, edge.To, to)));
            Assert.That(edge.To.Position, Is.EqualTo(Vector3.Lerp(from.Position, to.Position, rate)));
            Assert.That(added.IsSmooth, Is.True);
            Assert.That(_element.Polys.All(poly => poly.Vertices.Count == 5), Is.True);
            AssertTypes(changes, MeshEvents.Split, MeshEvents.Shape);
            Assert.That(changes[0].Other, Is.SameAs(added));
            AssertUVs();
            AssertSound(_element);

            var (middle, gone) = (edge.To, Record(added));
            changes.Clear();
            edge.Merge(added);

            Assert.That((edge.From, edge.To), Is.EqualTo((from, to)));
            Assert.That(added.IsDisposed && middle.IsDisposed, Is.True);
            Assert.That(_element.Edges, Is.EquivalentTo(before));
            AssertTypes(changes, MeshEvents.Merge, MeshEvents.Shape);
            Assert.That(changes[0].Other, Is.SameAs(added));
            Assert.That(gone.Single().Other, Is.SameAs(edge));
            Assert.That(untouched, Is.Empty);
            AssertUVs();
            AssertSound(_element);
        }

        // Every Edge has another place in the lists of its Poly, and either half can be the one that stays.
        [Test]
        public void EveryEdgeSplitsAndMergesFromEitherSide([Range(0, 3)] int index, [Values] bool keepsAdded)
        {
            CreateGrid(_element, 1, 1);
            var poly = _element.Polys[0];
            var corners = poly.Vertices.ToArray();
            var edge = poly.Edges[index];
            var added = edge.Split();
            AssertSound(_element);

            if (keepsAdded) added.Merge(edge);
            else edge.Merge(added);

            AssertSound(_element);
            Assert.That(poly.Vertices, Is.EqualTo(corners));
            Assert.That(poly.Edges[index], Is.SameAs(keepsAdded ? added : edge));
        }

        [Test]
        public void EveryCornerCanBeMergedAway([Range(0, 3)] int index, [Values] bool keepsNext)
        {
            CreateGrid(_element, 1, 1);
            var poly = _element.Polys[0];
            var corner = poly.Vertices[index];
            var (previous, next) = (poly.Edges[(index + 3) % 4], poly.Edges[index]);

            if (keepsNext) next.Merge(previous);
            else previous.Merge(next);

            Assert.That(corner.IsDisposed, Is.True);
            Assert.That(poly.Vertices, Has.Count.EqualTo(3));
            AssertSound(_element);
        }

        [Test]
        public void EdgesThatDoNotFitAreRejected()
        {
            var grid = CreateGrid(_element, 2, 2);
            var triangle = _element.CreatePoly(
                new Vector3(5f, 0f, 0f), new Vector3(5f, 1f, 0f), new Vector3(6f, 0f, 0f));
            var edge = GetEdge(grid[0, 0], grid[1, 0]);

            foreach (var rate in new[] { 0f, 1f, -1f, 2f, float.NaN })
                AssertRejected<ArgumentOutOfRangeException>(_element, () => edge.Split(rate));
            AssertRejected<ArgumentException>(_element, () => edge.Merge(edge));
            AssertRejected<ArgumentNullException>(_element, () => edge.Merge(null));
            AssertRejected<ArgumentException>(_element, () => edge.Merge(GetEdge(grid[1, 1], grid[2, 1])));
            AssertRejected<InvalidOperationException>(_element, () => edge.Merge(GetEdge(grid[1, 0], grid[2, 0])));
            AssertRejected<InvalidOperationException>(_element, () => triangle.Edges[0].Merge(triangle.Edges[1]));

            // Reaching over the corner would lay the Edge on one that is already there.
            var square = _element.CreatePoly(
                new Vector3(9f, 0f, 0f), new Vector3(9f, 1f, 0f), new Vector3(10f, 1f, 0f), new Vector3(10f, 0f, 0f));
            _element.CreatePoly(square.Vertices[0], square.Vertices[2], _element.CreateVertex(Vector3.One * 9f));
            AssertRejected<InvalidOperationException>(_element, () => square.Edges[0].Merge(square.Edges[1]));
        }

        // Poly
        [Test]
        public void APolySplitsAndMergesBack([Range(0, 3)] int start)
        {
            CreateGrid(_element, 2, 1);
            var poly = _element.Polys[0];
            foreach (var each in _element.Polys) each.ProjectUV(Vector3.Zero, Vector3.UnitX, Vector3.UnitY);
            poly.Material = 3;
            var corners = poly.Vertices.ToArray();
            var before = _element.Edges.ToArray();
            var (changes, neighbor) = (Record(poly), Record(_element.Polys[1]));
            var (first, second) = (corners[start], corners[(start + 2) % 4]);
            var added = poly.Split(first, second);

            Assert.That(poly.Vertices, Is.EqualTo(new[] { first, corners[(start + 1) % 4], second }));
            Assert.That(added.Vertices, Is.EqualTo(new[] { second, corners[(start + 3) % 4], first }));
            Assert.That(added.Material, Is.EqualTo(3));
            Assert.That(GetEdge(first, second).Polys, Is.EquivalentTo(new[] { poly, added }));
            Assert.That(before.All(edge => _element.Edges.Contains(edge)), Is.True);
            AssertTypes(changes, MeshEvents.Split, MeshEvents.Shape);
            Assert.That(changes[0].Other, Is.SameAs(added));
            AssertUVs();
            AssertSound(_element);

            var gone = Record(added);
            changes.Clear();
            poly.Merge(added);

            Assert.That(added.IsDisposed, Is.True);
            Assert.That(poly.Vertices, Is.EquivalentTo(corners));
            Assert.That(_element.Edges, Is.EquivalentTo(before));
            AssertTypes(changes, MeshEvents.Merge, MeshEvents.Shape);
            Assert.That(changes[0].Other, Is.SameAs(added));
            Assert.That(gone.Single().Other, Is.SameAs(poly));
            Assert.That(neighbor, Is.Empty);
            AssertUVs();
            AssertSound(_element);
        }

        [Test]
        public void PolysThatShareSeveralEdgesMergeIntoOneOutline()
        {
            var grid = CreateGrid(_element, 2, 1);
            GetEdge(grid[1, 0], grid[1, 1]).Split().Split();
            _element.Polys[0].Merge(_element.Polys[1]);

            Assert.That(_element.Polys.Single().Vertices, Has.Count.EqualTo(6));
            Assert.That((_element.Vertices.Count, _element.Edges.Count), Is.EqualTo((6, 6)));
            AssertSound(_element);
        }

        [Test]
        public void PolysThatDoNotFitAreRejected()
        {
            var grid = CreateGrid(_element, 3, 3);
            var polys = _element.Polys.ToArray();
            var poly = polys[0];
            var foreign = _model.CreateElement().CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);

            AssertRejected<ArgumentException>(_element, () => poly.Split(grid[0, 0], grid[0, 1]));
            AssertRejected<ArgumentException>(_element, () => poly.Split(grid[0, 0], grid[1, 0]));
            AssertRejected<ArgumentException>(_element, () => poly.Split(grid[0, 0], grid[0, 0]));
            AssertRejected<ArgumentException>(_element, () => poly.Split(grid[0, 0], grid[3, 3]));
            AssertRejected<ArgumentNullException>(_element, () => poly.Split(grid[0, 0], null));
            AssertRejected<ArgumentException>(_element, () => poly.Merge(poly));
            AssertRejected<ArgumentNullException>(_element, () => poly.Merge(null));
            AssertRejected<ArgumentException>(_element, () => poly.Merge(foreign));
            AssertRejected<ArgumentException>(_element, () => poly.Merge(polys[2]));
            AssertRejected<ArgumentException>(_element, () => poly.Merge(polys[4]));

            // Seven of the eight squares around the middle one make a C. The last one would close it to a ring.
            foreach (var index in new[] { 1, 2, 5, 8, 7, 6 }) poly.Merge(polys[index]);
            AssertSound(_element);
            AssertRejected<InvalidOperationException>(_element, () => poly.Merge(polys[3]));

            poly.Merge(polys[4]);
            poly.Merge(polys[3]);
            Assert.That(_element.Polys.Single().Vertices, Has.Count.EqualTo(12));
            AssertSound(_element);
        }

        [Test]
        public void PolysThatAlsoTouchAtAnotherVertexAreRejected()
        {
            CreateGrid(_element, 1, 1);
            var poly = _element.Polys[0];
            var (first, second) = (_element.CreateVertex(Vector3.One * 3f), _element.CreateVertex(Vector3.One * 4f));
            var other = _element.CreatePoly(poly.Vertices[3], poly.Vertices[2], first, poly.Vertices[1], second);

            AssertRejected<InvalidOperationException>(_element, () => poly.Merge(other));
            AssertRejected<InvalidOperationException>(_element, () => other.Merge(poly));
        }

        [Test]
        public void ADiagonalThatIsTakenIsRejected()
        {
            var poly = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, new Vector3(1f, 1f, 0f), Vector3.UnitX);
            _element.CreatePoly(poly.Vertices[0], poly.Vertices[2], _element.CreateVertex(Vector3.One * 3f));
            AssertRejected<InvalidOperationException>(_element, () => poly.Split(poly.Vertices[0], poly.Vertices[2]));
        }

        [Test]
        public void ClosedPolysCannotMergeIntoNothing()
        {
            var front = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            var back = _element.CreatePoly(front.Vertices[0], front.Vertices[2], front.Vertices[1]);
            AssertRejected<InvalidOperationException>(_element, () => front.Merge(back));
        }

        // Element
        [Test]
        public void AnElementSplitsAndMergesBack()
        {
            var grid = CreateGrid(_element, 3, 2);
            var polys = _element.Polys.ToArray();
            var taken = new[] { polys[2], polys[5] };
            var inside = new MeshPart[] { grid[3, 0], grid[3, 1], GetEdge(grid[3, 0], grid[3, 1]), polys[2], polys[5] };
            var seam = new MeshPart[] { grid[2, 0], grid[2, 1], GetEdge(grid[2, 0], grid[2, 1]) };
            var (changes, vertex, model) = (Record(_element), Record(grid[2, 1]), Record(_model));
            var added = _element.Split(taken);

            Assert.That(added.Polys, Is.EquivalentTo(taken));
            Assert.That(inside.All(part => part.Element == added && !part.IsDisposed), Is.True);
            Assert.That(seam.All(part => part.Element == _element && !part.IsDisposed), Is.True);
            Assert.That((_element.Vertices.Count, added.Vertices.Count), Is.EqualTo((9, 6)));
            Assert.That((_element.Edges.Count, added.Edges.Count), Is.EqualTo((12, 7)));
            AssertTypes(changes, MeshEvents.Split, MeshEvents.Shape);
            Assert.That(changes[0].Other, Is.SameAs(added));
            Assert.That(added.Vertices, Does.Contain(vertex.Single().Other));
            Assert.That(model, Has.Count.EqualTo(1));
            AssertSound(_element);
            AssertSound(added);

            var gone = Record(added);
            changes.Clear();
            model.Clear();
            _element.Merge(added);

            Assert.That(added.IsDisposed, Is.True);
            Assert.That(_model.Elements, Is.EqualTo(new[] { _element }));
            Assert.That(inside.All(part => part.Element == _element && !part.IsDisposed), Is.True);
            AssertTypes(changes, MeshEvents.Merge, MeshEvents.Shape);
            Assert.That(changes[0].Other, Is.SameAs(added));
            Assert.That(gone.Single().Other, Is.SameAs(_element));
            Assert.That(model, Has.Count.EqualTo(1));
            Assert.That(_element.Vertices, Has.Count.EqualTo(15), "the seam is still open");
            AssertSound(_element);

            foreach (var kept in new[] { grid[2, 0], grid[2, 1], grid[2, 2] })
                kept.Merge(_element.Vertices.Single(other => other != kept && other.Position == kept.Position));
            Assert.That((_element.Vertices.Count, _element.Edges.Count), Is.EqualTo((12, 17)));
            AssertSound(_element);
        }

        [Test]
        public void PartsReportThroughTheElementTheyMovedTo()
        {
            var grid = CreateGrid(_element, 3, 1);
            var poly = _element.Polys[2];
            var changes = Record(poly);

            using (_element.Edit())
            {
                grid[3, 0].Move(-Vector3.UnitY);
                _element.Split(poly);
            }
            Assert.That(changes, Has.Count.EqualTo(1), "a move before the split is not lost or repeated");

            poly.Move(Vector3.UnitX);
            Assert.That(changes, Has.Count.EqualTo(2));
            Assert.That(grid[2, 0].Position, Is.EqualTo(new Vector3(2f, 0f, 0f)));

            _element.Merge(poly.Element);
            poly.Move(Vector3.UnitX);
            Assert.That(changes, Has.Count.EqualTo(3));
        }

        [Test]
        public void ElementsThatDoNotFitAreRejected()
        {
            CreateGrid(_element, 2, 1);
            var other = _model.CreateElement();
            var foreign = other.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            using var elsewhere = new Model();
            var far = elsewhere.CreateElement();

            AssertRejected<ArgumentException>(_element, () => _element.Split());
            AssertRejected<ArgumentNullException>(_element, () => _element.Split(null));
            AssertRejected<ArgumentException>(_element, () => _element.Split(_element.Polys.ToArray()));
            AssertRejected<ArgumentException>(_element, () => _element.Split(foreign));
            AssertRejected<ArgumentException>(_element, () => _element.Merge(_element));
            AssertRejected<ArgumentNullException>(_element, () => _element.Merge(null));
            AssertRejected<ArgumentException>(_element, () => _element.Merge(far));
            using (other.Edit()) AssertRejected<InvalidOperationException>(_element, () => _element.Merge(other));
            Assert.That(_model.Elements, Has.Count.EqualTo(2));
        }

        private static void AssertTypes(IEnumerable<MeshChange> changes, params MeshEvents[] types) =>
            Assert.That(changes.Select(change => change.Type), Is.EqualTo(types));

        // The UVs were laid on the XY plane, so every corner has to keep its own position as its UV.
        private void AssertUVs()
        {
            foreach (var poly in _element.Polys)
            {
                for (int i = 0; i < poly.Vertices.Count; i++)
                {
                    var position = poly.Vertices[i].Position;
                    Assert.That(Vector2.Distance(poly.UVs[i], new Vector2(position.X, position.Y)), Is.LessThan(1e-6f));
                }
            }
        }
    }
}
