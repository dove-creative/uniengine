using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.MeshFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("Mep")]
    public class MeshSearchTests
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

        // Radius
        [Test]
        public void PartsAreFoundWithinARadiusTheNearestFirst()
        {
            var grid = CreateGrid(_element, 4, 4);
            var position = new Vector3(1.1f, 1.2f, 0f);

            Assert.That(_model.FindVertices(position, 0.9f), Is.EqualTo(new[] { grid[1, 1], grid[1, 2] }));
            Assert.That(_model.FindVertices(position, 0.1f), Is.Empty);
            Assert.That(_model.FindEdges(position, 0.21f), Is.EqualTo(new[]
            {
                GetEdge(grid[1, 1], grid[1, 2]), GetEdge(grid[1, 1], grid[2, 1]),
            }));
            Assert.That(_model.FindFaces(position, 0f).Single().Vertices, Is.EquivalentTo(new[]
            {
                grid[1, 1], grid[1, 2], grid[2, 1],
            }));
            Assert.That(_model.FindFaces(new Vector3(1.1f, 1.2f, 0.5f), 0.4f), Is.Empty);
            Assert.That(_model.FindVertices(grid[2, 2].Position, 1f), Has.Count.EqualTo(5), "the radius is included");
        }

        [Test]
        public void PartsOfEveryElementInTheModelAreFound()
        {
            var other = _model.CreateElement();
            CreateGrid(_element, 1, 1);
            CreateGrid(other, 1, 1);
            using var model = new Model();
            CreateGrid(model.CreateElement(), 1, 1);

            var vertices = _model.FindVertices(Vector3.Zero, 0.1f);

            Assert.That(vertices.Select(vertex => vertex.Element), Is.EquivalentTo(new[] { _element, other }));
            Assert.That(model.FindVertices(Vector3.Zero, 0.1f), Has.Count.EqualTo(1));
        }

        [Test]
        public void ASearchSeesEditsThatAreStillGoingOn()
        {
            var grid = CreateGrid(_element, 2, 2);
            var (far, corner) = (new Vector3(9f, 9f, 0f), grid[2, 2]);
            var (edges, faces) = (corner.Edges.ToArray(), corner.Faces);
            Assert.That(_model.FindVertices(far, 1f).Concat<PolyPart>(_model.FindEdges(far, 1f))
                .Concat(_model.FindFaces(far, 1f)), Is.Empty);

            using (_element.Edit())
            {
                corner.Position = far;
                Assert.That(_model.FindVertices(far, 1f), Is.EqualTo(new[] { corner }));
                Assert.That(_model.FindEdges(far, 1f), Is.EquivalentTo(edges));
                Assert.That(_model.FindFaces(far, 1f), Is.EquivalentTo(faces));

                var added = _element.CreateVertex(far);
                Assert.That(_model.FindVertices(far, 0f), Is.EquivalentTo(new[] { corner, added }));

                corner.Dispose();
                Assert.That(_model.FindFaces(far, 1f), Is.Empty);
                added.Dispose();
            }

            Assert.That(_model.FindVertices(far, 1f), Is.Empty);
            Assert.That(_model.FindEdges(far, 1f), Is.Empty);
        }

        [Test]
        public void SplitAndMergedPartsAreFoundWhereTheyAre()
        {
            var grid = CreateGrid(_element, 1, 1);
            FindAll();

            var edge = GetEdge(grid[0, 0], grid[1, 0]);
            var added = edge.Split(0.25f);
            AssertAll();

            var copy = grid[0, 1].Split(grid[0, 1].Faces[0]);
            copy.Move(new Vector3(2f, 2f, 0f));
            AssertAll();

            grid[0, 1].Merge(copy);
            edge.Merge(added);
            AssertAll();

            void AssertAll()
            {
                var (vertices, edges, faces) = FindAll();
                Assert.That(vertices, Is.EquivalentTo(GetVertices(_element)));
                Assert.That(edges, Is.EquivalentTo(GetEdges(_element)));
                Assert.That(faces, Is.EquivalentTo(GetFaces(_element)));
                foreach (var each in GetEdges(_element))
                    Assert.That(_model.FindEdges(each.Center, 1e-4f), Does.Contain(each));
                foreach (var each in GetFaces(_element))
                    Assert.That(_model.FindFaces(each.Center, 1e-4f), Does.Contain(each));
            }

            (IReadOnlyList<Vertex>, IReadOnlyList<Edge>, IReadOnlyList<Face>) FindAll() => (
                _model.FindVertices(Vector3.Zero, 99f), _model.FindEdges(Vector3.Zero, 99f),
                _model.FindFaces(Vector3.Zero, 99f));
        }

        [Test]
        public void ElementsThatComeAndGoAreFollowed()
        {
            CreateGrid(_element, 1, 1);
            Assert.That(_model.FindFaces(Vector3.Zero, 9f), Has.Count.EqualTo(2));

            var restored = _model.CreateElement(_element.Save());
            Assert.That(_model.FindFaces(Vector3.Zero, 9f), Is.EquivalentTo(
                GetFaces(_element).Concat(GetFaces(restored))));

            restored.Merge(_element);
            Assert.That(_model.FindFaces(Vector3.Zero, 9f), Is.EquivalentTo(GetFaces(restored)));

            var split = restored.Split(restored.Polys[0]);
            restored.Dispose();
            Assert.That(_model.FindFaces(Vector3.Zero, 9f), Is.EquivalentTo(GetFaces(split)));
        }

        [Test]
        public void ABrokenSaveLeavesNothingToFind()
        {
            CreateGrid(_element, 1, 1);
            var data = _element.Save();
            data.SmoothEdges[0] = !data.SmoothEdges[0];
            data.Materials = Array.Empty<int>();
            data.FaceVertices = Array.Empty<int>();
            data.FaceUVs = Array.Empty<Vector2>();
            _model.FindVertices(Vector3.Zero, 9f);

            Assert.That(() => _model.CreateElement(data), Throws.ArgumentException);

            Assert.That(_model.FindVertices(Vector3.Zero, 9f), Is.EquivalentTo(GetVertices(_element)));
        }

        [Test]
        public void AListenerCanSearch()
        {
            var grid = CreateGrid(_element, 1, 1);
            var found = Array.Empty<Vertex>();
            _model.FindVertices(Vector3.Zero, 1f);
            _element.EventHub.Updated += _ => found = _model.FindVertices(Vector3.One * 5f, 0f).ToArray();

            grid[0, 0].Position = Vector3.One * 5f;

            Assert.That(found, Is.EqualTo(new[] { grid[0, 0] }));
        }

        [Test]
        public void SearchArgumentsAreChecked()
        {
            var invalid = new Vector3(0f, float.NaN, 0f);
            var model = new Model();
            model.Dispose();

            Assert.That(() => _model.FindVertices(invalid, 1f), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => _model.FindEdges(Vector3.Zero, -1f), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => _model.FindFaces(Vector3.Zero, float.NaN),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => model.FindVertices(Vector3.Zero, 1f), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => model.FindCollisions(), Throws.InstanceOf<ObjectDisposedException>());
        }

        // Collision
        [Test]
        public void FacesThatPassThroughEachOtherAreFound()
        {
            var other = _model.CreateElement();
            var wall = _element.CreatePoly(Vector3.Zero, new Vector3(0f, 4f, 0f), new Vector3(4f, 0f, 0f)).Faces[0];
            var pipe = other.CreatePoly(
                new Vector3(1f, 1f, -1f), new Vector3(1f, 1f, 3f), new Vector3(2f, 1f, -1f)).Faces[0];

            var collision = _model.FindCollisions().Single();

            Assert.That((collision.Face, collision.Other), Is.EqualTo((wall, pipe)));
            AssertEnds(collision, new Vector3(1f, 1f, 0f), new Vector3(1.75f, 1f, 0f));
            Assert.That(_element.FindCollisions(other).Single().Face, Is.EqualTo(wall));
            Assert.That(other.FindCollisions(_element).Single().Face, Is.EqualTo(pipe));
            Assert.That(_element.FindCollisions(_element), Is.Empty);

            pipe.Move(new Vector3(0f, 0f, 2f));
            Assert.That(_model.FindCollisions(), Is.Empty);
        }

        [Test]
        public void FacesThatOnlyTouchDoNotCollide()
        {
            var other = _model.CreateElement();
            CreateCube(_element);
            CreateCube(other);
            Assert.That(_model.FindCollisions(), Is.Empty, "two cubes at the same place have their sides in common");

            foreach (var poly in other.Polys) poly.Move(Vector3.UnitX);
            Assert.That(_model.FindCollisions(), Is.Empty, "side by side");

            foreach (var poly in other.Polys) poly.Move(new Vector3(-0.5f, 0.5f, 0.5f));
            Assert.That(_element.FindCollisions(other), Is.Not.Empty);
            Assert.That(_model.FindCollisions(), Has.Count.EqualTo(_element.FindCollisions(other).Count));
        }

        [Test]
        public void FacesOfOneElementCanCollide()
        {
            var grid = CreateGrid(_element, 3, 1);
            Assert.That(_model.FindCollisions(), Is.Empty);

            // Folds the last square back through the first one.
            grid[3, 0].Position = new Vector3(0.25f, 0.25f, -1f);
            grid[2, 0].Position = new Vector3(0.5f, 0.25f, 1f);

            var collisions = _model.FindCollisions();
            Assert.That(collisions, Is.Not.Empty);
            Assert.That(_element.FindCollisions(_element), Is.EqualTo(collisions));
            Assert.That(collisions.Select(pair => new HashSet<Face> { pair.Face, pair.Other }),
                Is.Unique.Using<HashSet<Face>>((a, b) => a.SetEquals(b) ? 0 : 1));
        }

        [Test]
        public void CollisionsNeedElementsOfOneModel()
        {
            using var model = new Model();
            var (foreign, disposed) = (model.CreateElement(), _model.CreateElement());
            disposed.Dispose();

            Assert.That(() => _element.FindCollisions(null), Throws.ArgumentNullException);
            Assert.That(() => _element.FindCollisions(foreign), Throws.ArgumentException);
            Assert.That(() => _element.FindCollisions(disposed), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => disposed.FindCollisions(_element), Throws.InstanceOf<ObjectDisposedException>());
        }

        // Weld
        [Test]
        public void WeldingAttachesPolysWhoseVerticesAreNear()
        {
            var first = CreateSquare(Vector3.Zero);
            var second = CreateSquare(new Vector3(1.01f, 0.01f, 0f));
            var (right, changes) = (first.Vertices[3], Record(_element));

            var count = _element.Weld(0.1f);

            Assert.That(count, Is.EqualTo(2));
            Assert.That(_element.Polys, Is.EqualTo(new[] { first }));
            Assert.That(second.IsDisposed, Is.True);
            Assert.That(Count(_element), Is.EqualTo((6, 9, 4)));
            Assert.That(right.Position, Is.EqualTo(new Vector3(1f, 0f, 0f)), "the first one keeps its position");
            Assert.That(GetEdge(first.Vertices[2], right).IsBorder, Is.False);
            AssertChanges(changes, (MeshEvents.Shape, null));
            AssertSound(_element);

            changes.Clear();
            Assert.That(_element.Weld(0.1f), Is.Zero);
            Assert.That(changes, Is.Empty);
        }

        [Test]
        public void WeldingRemovesTheFacesBetweenWeldedVertices()
        {
            var grid = CreateGrid(_element, 3, 1);
            var top = _element.CreateSegment(grid[0, 1], grid[1, 1], grid[2, 1], grid[3, 1]);
            grid[2, 0].Position = new Vector3(1.05f, 0f, 0f);
            grid[2, 1].Position = new Vector3(1.05f, 1f, 0f);
            var (middle, pin) = (GetFaces(_element).Skip(2).Take(2).ToArray(),
                new EdgePin(GetEdge(grid[2, 0], grid[2, 1])));
            var gone = Record(middle[0]);

            Assert.That(_element.Weld(0.1f), Is.EqualTo(2));

            Assert.That(middle.All(face => face.IsDisposed), Is.True);
            Assert.That(middle[0].EventHub.IsDisposed, Is.True);
            Assert.That(gone, Is.Empty);
            Assert.That(Count(_element), Is.EqualTo((6, 9, 4)));
            Assert.That(top.Vertices, Is.EqualTo(new[] { grid[0, 1], grid[1, 1], grid[3, 1] }));
            Assert.That(pin.Edge, Is.EqualTo(GetEdge(grid[1, 0], grid[1, 1])), "the pin goes on with what stays");
            AssertSound(_element);
            pin.Dispose();
        }

        [Test]
        public void WeldingAVertexDoesNotPullInWhatIsFartherAway()
        {
            var row = Enumerable.Range(0, 4).Select(i => _element.CreateVertex(new Vector3(i, 0f, 0f))).ToArray();

            Assert.That(_element.Weld(new[] { row[1], row[0], row[2], row[3] }, 1f), Is.EqualTo(2));

            Assert.That(GetVertices(_element), Is.EquivalentTo(new[] { row[1], row[3] }));
            Assert.That(row[1].Position, Is.EqualTo(Vector3.UnitX));
            AssertSound(_element);
        }

        [Test]
        public void WeldingTakesOnlyTheGivenVerticesOfThisElement()
        {
            var other = _model.CreateElement();
            var vertices = Enumerable.Range(0, 3).Select(_ => _element.CreateVertex(Vector3.Zero)).ToArray();
            var outside = other.CreateVertex(Vector3.Zero);

            Assert.That(_element.Weld(new[] { vertices[0], vertices[1], vertices[0] }, 1f), Is.EqualTo(1));
            Assert.That(GetVertices(_element), Is.EquivalentTo(new[] { vertices[0], vertices[2] }));
            Assert.That(_element.Weld(1f), Is.EqualTo(1));
            Assert.That(outside.IsDisposed, Is.False);

            AssertRejected<ArgumentException>(_element, () => _element.Weld(new[] { vertices[0], outside }, 1f));
            AssertRejected<ObjectDisposedException>(_element, () => _element.Weld(new[] { vertices[1] }, 1f));
            AssertRejected<ArgumentNullException>(_element, () => _element.Weld(null, 1f));
            AssertRejected<ArgumentOutOfRangeException>(_element, () => _element.Weld(-1f));
        }

        [Test]
        public void WeldingLeavesApartWhatWouldGiveAnEdgeTooManyFaces()
        {
            // Two squares that face the same way at the same place can only share a corner.
            var (first, second) = (CreateSquare(Vector3.Zero), CreateSquare(Vector3.Zero));

            Assert.That(_element.Weld(0f), Is.EqualTo(2));

            Assert.That(_element.Polys, Has.Count.EqualTo(1));
            Assert.That(Count(_element), Is.EqualTo((6, 10, 4)));
            Assert.That(first.Faces, Has.Count.EqualTo(4));
            Assert.That(second.IsDisposed, Is.True);
            AssertSound(_element);
        }

        [Test]
        public void WeldingEverythingLeavesNothing()
        {
            CreateGrid(_element, 3, 3);

            _element.Weld(99f);

            Assert.That(_element.Polys, Is.Empty);
            Assert.That(_model.FindVertices(Vector3.Zero, 99f), Is.Empty);
        }

        [Test]
        public void WeldingTriesAgainWhatDidNotFitAtFirst()
        {
            var first = _element.CreateVertex(Vector3.Zero);
            var near = _element.CreateVertex(new Vector3(0.05f, 0f, 0f));
            var end = _element.CreateVertex(Vector3.UnitX);
            var above = _element.CreateVertex(new Vector3(1f, 0.05f, 0f));
            _element.CreateFace(first, end, _element.CreateVertex(new Vector3(0.5f, -1f, 0f)));
            var blocking = _element.CreateFace(near, end, above);
            var other = _element.CreateFace(
                near, _element.CreateVertex(new Vector3(-1f, 1f, 0f)), _element.CreateVertex(Vector3.UnitY));

            // The outer two fit only after the inner two, which take the blocking Face with them.
            var count = _element.Weld(new[] { first, end, above, near }, 0.1f);

            Assert.That(count, Is.EqualTo(2));
            Assert.That(blocking.IsDisposed, Is.True);
            Assert.That(other.Vertices[0], Is.SameAs(first));
            Assert.That(_element.Polys, Has.Count.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AVertexWhoseFacesAreAllGoneIsNotLeftBehindByAMerge(bool isFirstKept)
        {
            var face = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX).Faces[0];
            var corners = face.Vertices;

            using (_element.Edit())
            {
                face.Dispose();
                corners[0].Merge(corners[1]);
                if (isFirstKept) corners[0].Merge(corners[2]);
                else corners[2].Merge(corners[0]);
            }

            Assert.That(_element.Polys, Is.Empty);
        }

        // Support
        private Poly CreateSquare(Vector3 origin) => _element.CreatePoly(
            origin, origin + Vector3.UnitY, origin + new Vector3(1f, 1f, 0f), origin + Vector3.UnitX);

        private static void AssertEnds(FaceCollision collision, Vector3 first, Vector3 second)
        {
            var isTurned = Vector3.Distance(collision.From, first) > 1e-5f;
            var (from, to) = isTurned ? (collision.To, collision.From) : (collision.From, collision.To);
            Assert.That(Vector3.Distance(from, first), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(to, second), Is.LessThan(1e-5f));
        }
    }
}
