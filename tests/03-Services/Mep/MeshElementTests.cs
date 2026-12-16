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
    public class MeshElementTests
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

        // Construction
        [Test]
        public void NeighborsShareVerticesAndEdges()
        {
            var grid = CreateGrid(_element, 2, 2);
            var shared = GetEdge(grid[1, 0], grid[1, 1]);

            Assert.That((_element.Vertices.Count, _element.Edges.Count, _element.Polys.Count), Is.EqualTo((9, 12, 4)));
            Assert.That(shared.Polys, Is.EquivalentTo(new[] { _element.Polys[0], _element.Polys[1] }));
            Assert.That(shared.IsBorder, Is.False);
            Assert.That(shared.GetOther(_element.Polys[0]), Is.SameAs(_element.Polys[1]));
            Assert.That(() => shared.GetOther(_element.Polys[2]), Throws.ArgumentException);
            Assert.That(() => shared.GetOther(grid[2, 2]), Throws.ArgumentException);
            Assert.That(GetEdge(grid[0, 0], grid[0, 1]).GetRate(new Vector3(5f, 0.25f, 1f)), Is.EqualTo(0.25f));
            Assert.That(GetEdge(grid[0, 0], grid[0, 1]).GetRate(new Vector3(0f, 9f, 0f)), Is.EqualTo(1f));
            Assert.That(grid[1, 1].Polys, Is.EquivalentTo(_element.Polys));
            Assert.That(_element.Polys[0].Normal, Is.EqualTo(-Vector3.UnitZ));
            Assert.That(_element.Polys[0].Center, Is.EqualTo(new Vector3(0.5f, 0.5f, 0f)));
            AssertSound(_element);
        }

        [Test]
        public void AnOutlineThatIsNotPossibleIsRejected()
        {
            var grid = CreateGrid(_element, 1, 1);
            var loose = _element.CreateVertex(Vector3.One);
            var foreign = _model.CreateElement().CreateVertex(Vector3.One);
            var (a, b) = (grid[0, 0], grid[0, 1]);

            AssertRejected<ArgumentNullException>(_element, () => _element.CreatePoly((Vertex[])null));
            AssertRejected<ArgumentNullException>(_element, () => _element.CreatePoly((Vector3[])null));
            AssertRejected<ArgumentNullException>(_element, () => _element.CreatePoly(b, a, null));
            AssertRejected<ArgumentException>(_element, () => _element.CreatePoly(a, b));
            AssertRejected<ArgumentException>(_element, () => _element.CreatePoly(Vector3.Zero, Vector3.One));
            AssertRejected<ArgumentException>(_element, () => _element.CreatePoly(b, a, loose, b));
            AssertRejected<ArgumentException>(_element, () => _element.CreatePoly(b, a, foreign));
            AssertRejected<InvalidOperationException>(_element, () => _element.CreatePoly(a, b, loose));
            AssertRejected<ArgumentOutOfRangeException>(
                _element, () => _element.CreateVertex(new Vector3(float.NaN, 0f, 0f)));
            AssertRejected<ArgumentOutOfRangeException>(
                _element, () => _element.CreatePoly(Vector3.Zero, Vector3.One, new Vector3(float.PositiveInfinity)));
            AssertRejected<ArgumentOutOfRangeException>(
                _element, () => a.Position = new Vector3(0f, float.NaN, 0f));
            AssertRejected<ArgumentOutOfRangeException>(_element, () => _element.Polys[0].Material = -1);

            Assert.That(_element.CreatePoly(b, a, loose).Edges[0], Is.SameAs(GetEdge(a, b)));
            AssertSound(_element);
        }

        // Removal
        [Test]
        public void RemovingAPolyKeepsWhatItsNeighborsUse()
        {
            var grid = CreateGrid(_element, 2, 1);
            var shared = GetEdge(grid[1, 0], grid[1, 1]);
            var lonely = GetEdge(grid[0, 0], grid[0, 1]);
            _element.Polys[0].Dispose();

            Assert.That(shared.IsDisposed || grid[1, 0].IsDisposed, Is.False);
            Assert.That(shared.IsBorder, Is.True);
            Assert.That(lonely.IsDisposed && grid[0, 0].IsDisposed && grid[0, 1].IsDisposed, Is.True);
            Assert.That((_element.Vertices.Count, _element.Edges.Count, _element.Polys.Count), Is.EqualTo((4, 4, 1)));
            AssertSound(_element);
        }

        [Test]
        public void RemovingAnEdgeOrAVertexRemovesThePolysAroundIt()
        {
            var grid = CreateGrid(_element, 3, 2);
            GetEdge(grid[1, 0], grid[1, 1]).Dispose();
            Assert.That(_element.Polys, Has.Count.EqualTo(4));
            AssertSound(_element);

            grid[2, 1].Dispose();
            Assert.That(_element.Polys, Has.Count.EqualTo(1));
            AssertSound(_element);

            _element.CreateVertex(Vector3.One).Dispose();
            AssertSound(_element);
        }

        [Test]
        public void AnEditCanPutANewPolyWhereItRemovedOne()
        {
            var grid = CreateGrid(_element, 1, 1);
            var edges = _element.Edges.ToArray();
            var corners = _element.Polys[0].Vertices.ToArray();

            using (_element.Edit())
            {
                _element.Polys[0].Dispose();
                _element.CreatePoly(corners);
            }

            Assert.That(_element.Edges, Is.EqualTo(edges));
            Assert.That(grid.Cast<Vertex>().Any(vertex => vertex.IsDisposed), Is.False);
            AssertSound(_element);
        }

        [Test]
        public void RemovedPartsTellTheirListenersOnceAndRejectEdits()
        {
            var grid = CreateGrid(_element, 1, 1);
            var (vertex, edge, poly) = (grid[0, 0], _element.Edges[0], _element.Polys[0]);
            var disposed = new List<MeshPart>();
            foreach (var part in new MeshPart[] { vertex, edge, poly })
                part.EventHub.Connect(this).OnDisposing(() => disposed.Add(part));

            poly.Dispose();
            poly.Dispose();

            Assert.That(disposed, Is.EquivalentTo(new MeshPart[] { vertex, edge, poly }));
            Assert.That(() => vertex.Position = Vector3.One, Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => edge.Split(), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => edge.Move(Vector3.One), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => edge.IsSmooth = true, Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => poly.Material = 1, Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => poly.Move(Vector3.One), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => new EdgePin(edge), Throws.InstanceOf<ObjectDisposedException>());
        }

        // Reports
        [Test]
        public void AMoveReachesWhatItTouchesOnce()
        {
            var grid = CreateGrid(_element, 3, 1);
            var (near, far) = (Record(_element.Polys[0]), Record(_element.Polys[2]));
            var vertex = Record(grid[0, 0]);
            var (moved, still) = (Record(GetEdge(grid[0, 0], grid[0, 1])), Record(GetEdge(grid[2, 0], grid[2, 1])));
            var (element, model) = (Record(_element), Record(_model));

            _element.Polys[0].Move(Vector3.UnitX * 0.1f);
            Assert.That(new[] { near, vertex, moved, element, model }, Has.All.Count.EqualTo(1));
            Assert.That(near[0].Type, Is.EqualTo(MeshEvents.Shape));
            Assert.That(near[0].Other, Is.Null);

            using (_element.Edit())
            {
                grid[0, 0].Move(Vector3.UnitX);
                _element.Polys[0].Material = 2;
                grid[0, 1].Move(Vector3.UnitX);
                Assert.That(near, Has.Count.EqualTo(1));
            }

            Assert.That(new[] { near, vertex, moved, element, model }, Has.All.Count.EqualTo(2));
            Assert.That(far.Concat(still), Is.Empty);
        }

        [Test]
        public void AnEditThatChangesNothingIsSilent()
        {
            var grid = CreateGrid(_element, 1, 1);
            var (element, model) = (Record(_element), Record(_model));

            grid[0, 0].Position = grid[0, 0].Position;
            _element.Polys[0].Material = 0;
            _element.Edges[0].IsSmooth = false;
            _element.Polys[0].SetUV(grid[0, 0], Vector2.Zero);
            using (_element.Edit()) { }

            Assert.That(element.Concat(model), Is.Empty);
        }

        [Test]
        public void AnEdgeReportsADirectionThatChangedWithoutItsEnds()
        {
            var grid = CreateGrid(_element, 2, 1);
            var changes = Record(GetEdge(grid[1, 0], grid[1, 1]));
            var border = GetEdge(grid[0, 0], grid[0, 1]);

            border.Move(-Vector3.UnitX);
            Assert.That(changes, Is.Empty, "the Poly only got wider");

            border.Move(Vector3.UnitZ);
            Assert.That(changes, Has.Count.EqualTo(1), "the Poly was tilted");

            GetEdge(grid[2, 0], grid[2, 1]).Move(Vector3.UnitX);
            Assert.That(changes, Has.Count.EqualTo(1), "the tilt was reported before");

            border.Move(Vector3.UnitZ);
            Assert.That(changes, Has.Count.EqualTo(2), "the Poly was tilted further");
        }

        [Test]
        public void AnElementCannotBeEditedByItsOwnListeners()
        {
            var poly = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            var follower = _model.CreateElement().CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            var errors = new List<Exception>();
            poly.EventHub.Updated += _ =>
            {
                errors.Add(Assert.Catch(() => poly.Move(Vector3.One)));
                errors.Add(Assert.Catch(() => _element.Dispose()));
                follower.Move(Vector3.UnitX);
            };
            _model.EventHub.Updated += _ =>
            {
                errors.Add(Assert.Catch(() => follower.Move(Vector3.One)));
                errors.Add(Assert.Catch(() => _model.CreateElement()));
                errors.Add(Assert.Catch(() => follower.Element.Dispose()));
                errors.Add(Assert.Catch(() => _model.Dispose()));
            };
            poly.Move(Vector3.UnitY);

            Assert.That(errors, Has.Count.EqualTo(6));
            Assert.That(errors, Has.All.InstanceOf<InvalidOperationException>());
            Assert.That(follower.Vertices[0].Position, Is.EqualTo(Vector3.UnitX));
            Assert.That(poly.Vertices[0].Position, Is.EqualTo(Vector3.UnitY));

            using (_element.Edit())
            {
                Assert.That(() => _element.Dispose(), Throws.InvalidOperationException);
                Assert.That(() => _model.Dispose(), Throws.InvalidOperationException);
                Assert.That(() => _element.Save(), Throws.InvalidOperationException);
            }
        }

        // Lifetime
        [Test]
        public void DisposingReachesEverythingThatFollows()
        {
            var other = _model.CreateElement();
            var poly = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            poly.EventHub.Connect(this).OnDisposing(other.Dispose);
            var model = Record(_model);
            _element.Dispose();
            _element.Dispose();

            Assert.That(_model.Elements, Is.Empty);
            Assert.That(poly.IsDisposed && other.IsDisposed, Is.True);
            Assert.That(model, Has.Count.EqualTo(1));
            Assert.That(() => _element.Edit(), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => _element.Save(), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => _element.TryWriteTo(new MeshBuffer()), Throws.InstanceOf<ObjectDisposedException>());

            var last = _model.CreateElement();
            _model.Dispose();
            Assert.That(last.IsDisposed && _model.IsDisposed, Is.True);
            Assert.That(() => _model.CreateElement(), Throws.InstanceOf<ObjectDisposedException>());
        }
    }
}
