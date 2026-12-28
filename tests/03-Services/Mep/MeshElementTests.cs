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
            var (shared, border) = (GetEdge(grid[1, 0], grid[1, 1]), GetEdge(grid[0, 0], grid[0, 1]));
            var faces = shared.Faces;

            Assert.That(_element.Polys, Has.Count.EqualTo(1));
            Assert.That(Count(_element), Is.EqualTo((9, 16, 8)));
            Assert.That(faces, Has.Count.EqualTo(2));
            Assert.That((shared.IsBorder, border.IsBorder), Is.EqualTo((false, true)));
            Assert.That(shared.GetOther(faces[0]), Is.SameAs(faces[1]));
            Assert.That(() => shared.GetOther(border.Faces[0]), Throws.ArgumentException);
            Assert.That(() => shared.GetOther(grid[2, 2]), Throws.ArgumentException);
            var rate = border.From == grid[0, 0] ? 0.25f : 0.75f;
            Assert.That(border.GetRate(new Vector3(5f, 0.25f, 1f)), Is.EqualTo(rate));
            Assert.That(border.GetRate(border.To.Position * 9f - border.From.Position * 8f), Is.EqualTo(1f));
            Assert.That(grid[1, 1].Faces, Has.Count.EqualTo(6));
            Assert.That(GetFaces(_element).Select(face => face.Normal), Has.All.EqualTo(-Vector3.UnitZ));
            AssertSound(_element);
        }

        [Test]
        public void APolyHasASegmentForEverySideAndNoneForItsDiagonals()
        {
            var corners = new[] { Vector3.Zero, Vector3.UnitY, new Vector3(1f, 1f, 0f), Vector3.UnitX };
            var poly = _element.CreatePoly(corners);

            Assert.That(poly.Vertices.Select(vertex => vertex.Position), Is.EqualTo(corners));
            Assert.That((poly.Segments.Count, poly.Edges.Count, poly.Faces.Count), Is.EqualTo((4, 5, 2)));

            for (int i = 0; i < 4; i++)
            {
                var ends = new[] { poly.Vertices[i], poly.Vertices[(i + 1) % 4] };
                Assert.That(poly.Segments[i].Vertices, Is.EqualTo(ends));
            }

            var diagonal = poly.Edges.Single(edge => edge.Segment == null);
            Assert.That(diagonal.Faces, Is.EquivalentTo(poly.Faces));
            Assert.That(poly.Edges.Where(edge => edge.IsSmooth), Is.EqualTo(new[] { diagonal }));
            AssertSound(_element);
        }

        [Test]
        public void AConcaveOutlineIsFilledExactly()
        {
            var poly = _element.CreatePoly(
                new Vector3(0f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(0f, 2f, 0f), new Vector3(1f, 2f, 0f),
                new Vector3(1f, 1f, 0f), new Vector3(2f, 1f, 0f), new Vector3(2f, 0f, 0f));
            Assert.That(poly.Faces, Has.Count.EqualTo(5));
            Assert.That(AssertFilled(poly, 3f).Min(), Is.GreaterThan(0.1f), "no Face lies flat on the straight side");

            // The shortest cut of this arch is the one over its top, but the inner corner is in the way.
            var arch = _element.CreatePoly(
                new Vector3(4f, 5f, 0f), new Vector3(5f, 15f, 0f), new Vector3(6f, 5f, 0f),
                new Vector3(6f, 0f, 0f), new Vector3(5f, 8f, 0f), new Vector3(4f, 0f, 0f));
            AssertFilled(arch, 12f);
            AssertSound(_element);

            static float[] AssertFilled(Poly poly, float area)
            {
                var areas = poly.Faces.Select(face => Vector3.Cross(
                    face.Vertices[1].Position - face.Vertices[0].Position,
                    face.Vertices[2].Position - face.Vertices[0].Position).Length() / 2f).ToArray();
                Assert.That(poly.Faces.Select(face => face.Normal), Has.All.EqualTo(-Vector3.UnitZ));
                Assert.That(areas.Sum(), Is.EqualTo(area).Within(1e-5f));

                return areas;
            }
        }

        [Test]
        public void AnOutlineWithoutAnInsideIsNotFilled()
        {
            var star = Enumerable.Range(0, 5).Select(i =>
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * i * 2f / 5f);
                return new Vector3(sin, cos, 0f);
            }).ToArray();

            var crossed = new[]
            {
                new Vector3(5f, 0f, 0f), new Vector3(8f, 2f, 0f), new Vector3(8f, 0f, 0f), new Vector3(5f, 1f, 0f),
            };

            var flat = new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitX * 2f };

            foreach (var outline in new[] { star, crossed, flat })
            {
                AssertRejected<InvalidOperationException>(_element, () => _element.CreatePoly(outline));
                var vertices = outline.Select(_element.CreateVertex).ToArray();
                AssertRejected<InvalidOperationException>(_element, () => _element.CreateFaces(vertices));

                var before = Describe(_element);
                Assert.That(_element.TryCreateFaces(vertices, out var faces), Is.False);
                Assert.That(faces, Is.Empty);
                Assert.That(Describe(_element), Is.EqualTo(before));
            }

            // There is nothing to divide in a single Face, so its Vertices can be placed afterwards.
            var corners = Enumerable.Range(0, 3).Select(_ => _element.CreateVertex(Vector3.Zero)).ToArray();
            var face = _element.CreateFace(corners[0], corners[1], corners[2]);
            Assert.That(face.Normal, Is.EqualTo(Vector3.Zero));
            corners[1].Move(Vector3.UnitY);
            corners[2].Move(Vector3.UnitX);
            Assert.That(face.Normal, Is.EqualTo(-Vector3.UnitZ));
            AssertSound(_element);
        }

        [Test]
        public void AnOutlineThatIsNotPossibleIsRejected()
        {
            var grid = CreateGrid(_element, 1, 1);
            var loose = _element.CreateVertex(Vector3.One);
            var foreign = _model.CreateElement().CreateVertex(Vector3.One);
            var (a, b) = (grid[0, 0], grid[0, 1]);

            AssertRejected<ArgumentNullException>(_element, () => _element.CreateFaces(null));
            AssertRejected<ArgumentNullException>(_element, () => _element.CreatePoly(null));
            AssertRejected<ArgumentNullException>(_element, () => _element.CreateFace(b, a, null));
            AssertRejected<ArgumentException>(_element, () => _element.CreateFaces(a, b));
            AssertRejected<ArgumentException>(_element, () => _element.CreatePoly(Vector3.Zero, Vector3.One));
            AssertRejected<ArgumentException>(_element, () => _element.CreateFaces(b, a, loose, b));
            AssertRejected<ArgumentException>(_element, () => _element.CreateFace(b, a, foreign));
            foreach (var (one, other, third) in new[] { (loose, loose, a), (a, loose, loose), (loose, a, loose) })
                AssertRejected<ArgumentException>(_element, () => _element.CreateFace(one, other, third));
            AssertRejected<InvalidOperationException>(_element, () => _element.CreateFace(a, b, loose));
            AssertRejected<ArgumentOutOfRangeException>(
                _element, () => _element.CreateVertex(new Vector3(float.NaN, 0f, 0f)));
            AssertRejected<ArgumentOutOfRangeException>(
                _element, () => _element.CreatePoly(Vector3.Zero, Vector3.One, new Vector3(float.PositiveInfinity)));
            AssertRejected<ArgumentOutOfRangeException>(
                _element, () => a.Position = new Vector3(0f, float.NaN, 0f));
            AssertRejected<ArgumentOutOfRangeException>(_element, () => GetFaces(_element)[0].Material = -1);

            Assert.That(_element.CreateFace(b, a, loose).Edges, Does.Contain(GetEdge(a, b)));
            AssertSound(_element);
        }

        // The other side of a sheet has no room on the diagonal of the front.
        [Test]
        public void ADiagonalThatIsTakenIsAvoided()
        {
            var poly = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, new Vector3(1f, 1f, 0f), Vector3.UnitX);
            _element.CreateFaces(poly.Vertices.Reverse().ToArray());
            var diagonals = poly.Edges.Where(edge => edge.Segment == null).ToArray();

            Assert.That((poly.Faces.Count, diagonals.Length), Is.EqualTo((4, 2)));
            AssertSound(_element);

            var corners = new[]
            {
                new Vector3(5f, 0f, 0f), new Vector3(5f, 1f, 0f), new Vector3(6f, 1f, 0f), new Vector3(6f, 0f, 0f),
            }.Select(_element.CreateVertex).ToArray();

            _element.CreateFace(corners[0], corners[2], _element.CreateVertex(new Vector3(5f, 0f, 5f)));
            _element.CreateFace(corners[1], corners[3], _element.CreateVertex(new Vector3(5f, 0f, 9f)));
            AssertRejected<InvalidOperationException>(_element, () => _element.CreateFaces(corners));
        }

        // Polys
        [Test]
        public void WhatIsAttachedIsOnePoly()
        {
            var left = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            var right = _element.CreatePoly(
                new Vector3(3f, 0f, 0f), new Vector3(3f, 1f, 0f), new Vector3(4f, 1f, 0f), new Vector3(4f, 0f, 0f));
            var alone = _element.CreateVertex(new Vector3(2f, 2f, 0f));
            Assert.That(_element.Polys, Is.EqualTo(new[] { left, right, alone.Poly }));
            AssertSound(_element);

            var (kept, gone) = (Record(right), Record(left));
            var (corner, parts) = (left.Vertices[2], left.Parts.Concat(right.Parts).ToArray());
            var bridge = _element.CreateFace(corner, alone, right.Vertices[0]);

            Assert.That(_element.Polys, Is.EqualTo(new[] { right }), "the larger one stays");
            Assert.That(left.IsDisposed, Is.True);
            Assert.That(parts.All(part => part.Poly == right && !part.IsDisposed), Is.True);
            AssertChanges(gone, (MeshEvents.Merge, right));
            Assert.That(kept.Select(change => change.Type),
                Is.EqualTo(new[] { MeshEvents.Merge, MeshEvents.Merge, MeshEvents.Shape }));
            AssertSound(_element);

            kept.Clear();
            bridge.Dispose();
            var added = corner.Poly;
            Assert.That(_element.Polys, Is.EqualTo(new[] { right, added }));
            Assert.That((right.Faces.Count, added.Faces.Count, added.Segments.Count), Is.EqualTo((2, 1, 3)));
            Assert.That(alone.IsDisposed, Is.True);
            AssertChanges(kept, (MeshEvents.Split, added), (MeshEvents.Shape, null));
            AssertSound(_element);
        }

        // The smaller Poly goes to the larger one before it is clear that only one of its two pieces is attached.
        [Test]
        public void APieceThatCameLooseIsNotTakenAlong()
        {
            var small = CreateGrid(_element, 3, 1);
            var large = CreateGrid(_element, 5, 1);

            using (_element.Edit())
            {
                foreach (var face in GetSquare(_element, 1)) face.Dispose();
                _element.CreateFace(small[0, 0], small[1, 0], large[0, 1]);
            }

            Assert.That(_element.Polys, Is.EqualTo(new[] { large[0, 0].Poly, small[3, 0].Poly }));
            Assert.That(_element.Polys.Select(poly => poly.Faces.Count), Is.EqualTo(new[] { 13, 2 }));
            AssertSound(_element);
        }

        // Segments
        [Test]
        public void ASegmentIsAnyLineOfEdges()
        {
            var grid = CreateGrid(_element, 3, 1);
            var line = _element.CreateSegment(grid[0, 0], grid[1, 0], grid[2, 0]);
            var bent = _element.CreateSegment(grid[1, 0], grid[1, 1], grid[2, 1], grid[2, 0]);

            Assert.That((line.From, line.To, line.Edges.Count), Is.EqualTo((grid[0, 0], grid[2, 0], 2)));
            Assert.That(line.Edges.All(edge => edge.Segment == line), Is.True);
            AssertSound(_element);

            AssertRejected<ArgumentNullException>(_element, () => _element.CreateSegment(null));
            AssertRejected<ArgumentException>(_element, () => _element.CreateSegment(grid[0, 0]));
            AssertRejected<ArgumentException>(_element, () => _element.CreateSegment(grid[0, 0], grid[2, 1]));
            AssertRejected<ArgumentException>(_element, () => _element.CreateSegment(grid[0, 0], grid[0, 0]));
            AssertRejected<InvalidOperationException>(_element, () => _element.CreateSegment(grid[1, 0], grid[2, 0]));
            AssertRejected<InvalidOperationException>(
                _element, () => _element.CreateSegment(grid[0, 0], grid[0, 1], grid[0, 0]));

            var edges = line.Edges.ToArray();
            line.Dispose();
            Assert.That(line.IsDisposed && edges.All(edge => !edge.IsDisposed && edge.Segment == null), Is.True);
            Assert.That(GetSegments(_element), Is.EqualTo(new[] { bent }));
            Assert.That(_element.CreateSegment(grid[2, 0], grid[1, 0]).Edges.Single(), Is.SameAs(edges[1]));
            AssertSound(_element);
        }

        [Test]
        public void ASegmentKeepsWhatIsLeftOfIt()
        {
            var grid = CreateGrid(_element, 4, 1);
            var line = _element.CreateSegment(grid[0, 0], grid[1, 0], grid[2, 0], grid[3, 0], grid[4, 0]);
            var changes = Record(line);

            using (_element.Edit())
                foreach (var face in GetSquare(_element, 1)) face.Dispose();

            var rest = GetSegments(_element).Single(segment => segment != line);
            Assert.That(line.Vertices, Is.EqualTo(new[] { grid[2, 0], grid[3, 0], grid[4, 0] }), "the longer one");
            Assert.That(rest.Vertices, Is.EqualTo(new[] { grid[0, 0], grid[1, 0] }));
            AssertChanges(changes, (MeshEvents.Split, rest), (MeshEvents.Shape, null));
            AssertSound(_element);

            line.Edges[1].Dispose();
            Assert.That(line.Edges, Has.Count.EqualTo(1));
            rest.Poly.Dispose();
            Assert.That(rest.IsDisposed, Is.True);
            AssertSound(_element);
        }

        // A closed line has no first Edge, so it opens into one piece.
        [Test]
        public void AClosedSegmentOpensIntoOnePiece()
        {
            var grid = CreateGrid(_element, 3, 3);
            var ring = _element.CreateSegment(grid[1, 1], grid[1, 2], grid[2, 2], grid[2, 1], grid[1, 1]);
            Assert.That(ring.From, Is.SameAs(ring.To));
            AssertSound(_element);

            // Both Faces beside an Edge have to go, and the other sides keep the ones outside the ring.
            GetEdge(grid[1, 2], grid[2, 2]).Dispose();
            Assert.That(GetSegments(_element), Is.EqualTo(new[] { ring }));
            Assert.That((ring.From, ring.To, ring.Edges.Count), Is.EqualTo((grid[2, 2], grid[1, 2], 3)));
            AssertSound(_element);
        }

        // The gap is in the middle of the list then, while no Edge is missing.
        [Test]
        public void AClosedSegmentOpensWhereAVertexIsSplit()
        {
            var grid = CreateGrid(_element, 3, 3);
            var (start, glass) = (grid[1, 1], GetSquare(_element, 4));
            var corners = new[] { start, grid[1, 2], grid[2, 2], grid[2, 1], start };

            // Both sides of the ring at this corner have their own Faces only when the diagonal ends there.
            if (glass.All(face => face.Vertices.Contains(start)))
                corners = corners.Skip(1).Append(grid[1, 2]).ToArray();

            var ring = _element.CreateSegment(corners);
            var corner = corners.First(each => glass.All(face => face.Vertices.Contains(each)));
            var (before, after) = (ring.Edges.First(edge => edge.To == corner || edge.From == corner), ring.Edges);
            var added = corner.Split(before.Faces.ToArray());

            Assert.That(GetSegments(_element), Is.EqualTo(new[] { ring }));
            Assert.That(ring.Edges, Is.EquivalentTo(after));
            Assert.That(new[] { ring.From, ring.To }, Is.EquivalentTo(new[] { corner, added }));
            AssertSound(_element);
        }

        // Removal
        [Test]
        public void RemovingAFaceKeepsWhatItsNeighborsUse()
        {
            var grid = CreateGrid(_element, 2, 1);
            var (shared, lonely) = (GetEdge(grid[1, 0], grid[1, 1]), GetEdge(grid[0, 0], grid[0, 1]));
            foreach (var face in GetSquare(_element, 0)) face.Dispose();

            Assert.That(shared.IsDisposed || grid[1, 0].IsDisposed, Is.False);
            Assert.That(shared.IsBorder, Is.True);
            Assert.That(lonely.IsDisposed && grid[0, 0].IsDisposed && grid[0, 1].IsDisposed, Is.True);
            Assert.That(Count(_element), Is.EqualTo((4, 5, 2)));
            AssertSound(_element);
        }

        [Test]
        public void RemovingAnEdgeOrAVertexRemovesTheFacesAroundIt()
        {
            var grid = CreateGrid(_element, 3, 2);
            GetEdge(grid[1, 0], grid[1, 1]).Dispose();
            Assert.That(GetFaces(_element), Has.Length.EqualTo(10));
            AssertSound(_element);

            var around = grid[2, 1].Faces.Count;
            grid[2, 1].Dispose();
            Assert.That(GetFaces(_element), Has.Length.EqualTo(10 - around));
            AssertSound(_element);

            _element.CreateVertex(Vector3.One).Dispose();
            _element.CreateVertex(Vector3.One).Poly.Dispose();
            AssertSound(_element);

            foreach (var poly in _element.Polys.ToArray()) poly.Dispose();
            Assert.That(_element.Polys, Is.Empty);
        }

        [Test]
        public void AnEditCanPutNewFacesWhereItRemovedSome()
        {
            var grid = CreateGrid(_element, 3, 1);
            var line = _element.CreateSegment(grid[1, 1], grid[2, 1]);
            var (edges, vertices) = (GetEdges(_element), GetVertices(_element));
            var changes = Record(_element.Polys[0]);

            using (_element.Edit())
            {
                foreach (var face in GetSquare(_element, 1)) face.Dispose();
                _element.CreateFaces(grid[1, 0], grid[1, 1], grid[2, 1], grid[2, 0]);
            }

            Assert.That(GetEdges(_element), Is.EqualTo(edges));
            Assert.That(GetVertices(_element), Is.EqualTo(vertices));
            Assert.That(line.IsDisposed || line.Edges.Single().Segment != line, Is.False);
            AssertChanges(changes, (MeshEvents.Shape, null));
            AssertSound(_element);
        }

        [Test]
        public void RemovedPartsTellTheirListenersOnceAndRejectEdits()
        {
            var poly = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, new Vector3(1f, 1f, 0f), Vector3.UnitX);
            var (vertex, edge, segment, face) = (poly.Vertices[0], poly.Edges[0], poly.Segments[0], poly.Faces[0]);
            var parts = new MeshPart[] { vertex, edge, segment, face, poly };
            var disposed = new List<MeshPart>();
            foreach (var part in parts) part.EventHub.Connect(this).OnDisposing(() => disposed.Add(part));

            poly.Dispose();
            foreach (var part in parts) part.Dispose();

            Assert.That(disposed, Is.EquivalentTo(parts));
            Assert.That(() => vertex.Position = Vector3.One, Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => edge.Split(), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => edge.Move(Vector3.One), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => edge.IsSmooth = true, Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => segment.Move(Vector3.One), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => segment.Split(vertex), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => face.Material = 1, Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => face.Move(Vector3.One), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => poly.Move(Vector3.One), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => new EdgePin(edge), Throws.InstanceOf<ObjectDisposedException>());
        }

        // Reports
        [Test]
        public void AMoveReachesWhatItTouchesOnce()
        {
            var grid = CreateGrid(_element, 3, 1);
            var other = Record(_element.CreatePoly(Vector3.One * 5f, Vector3.One * 6f, new Vector3(7f, 5f, 5f)));
            var line = _element.CreateSegment(grid[0, 0], grid[0, 1], grid[1, 1]);
            var face = grid[0, 0].Faces[0];
            var (near, far) = (Record(face), Record(GetSquare(_element, 2)[1]));
            var (vertex, segment, poly) = (Record(grid[0, 0]), Record(line), Record(_element.Polys[0]));
            var (moved, still) = (Record(GetEdge(grid[0, 0], grid[0, 1])), Record(GetEdge(grid[3, 0], grid[3, 1])));
            var (element, model) = (Record(_element), Record(_model));
            var touched = new[] { near, vertex, segment, poly, moved, element, model };

            face.Move(Vector3.UnitX * 0.1f);
            Assert.That(touched, Has.All.Count.EqualTo(1));
            AssertChanges(near, (MeshEvents.Shape, null));

            using (_element.Edit())
            {
                grid[0, 0].Move(Vector3.UnitX);
                face.Material = 2;
                grid[0, 1].Move(Vector3.UnitX);
                Assert.That(near, Has.Count.EqualTo(1));
            }

            Assert.That(touched, Has.All.Count.EqualTo(2));
            var start = grid[1, 1].Position;
            line.Move(Vector3.UnitY);
            Assert.That(touched, Has.All.Count.EqualTo(3));
            Assert.That(grid[1, 1].Position, Is.EqualTo(start + Vector3.UnitY));
            Assert.That(far.Concat(still).Concat(other), Is.Empty);
        }

        [Test]
        public void TheModelReportsAnyNumberOfElementsOnce()
        {
            var poly = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            var (element, model) = (Record(_element), Record(_model));
            Element added;

            using (_model.Edit())
            {
                poly.Move(Vector3.UnitX);
                poly.Move(Vector3.UnitX);
                added = _model.CreateElement();
                added.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);

                using (_model.Edit()) _model.CreateElement(added.Save());
                Assert.That(() => _model.Dispose(), Throws.InvalidOperationException);
                Assert.That((element.Count, model.Count), Is.EqualTo((2, 0)), "only the Model waits");
            }

            AssertChanges(model, (MeshEvents.Shape, null));

            // No Element has to stay.
            var edit = _model.Edit();
            foreach (var each in _model.Elements.ToArray()) each.Dispose();
            Assert.That(model, Has.Count.EqualTo(1));
            edit.Dispose();
            edit.Dispose();
            Assert.That((_model.Elements.Count, model.Count), Is.EqualTo((0, 2)));

            using (_model.Edit()) _model.CreateElement();
            Assert.That(model, Has.Count.EqualTo(2), "nothing has changed");
            _model.Dispose();
            Assert.That(() => _model.Edit(), Throws.InstanceOf<ObjectDisposedException>());
        }

        [Test]
        public void AnEditThatChangesNothingIsSilent()
        {
            var grid = CreateGrid(_element, 1, 1);
            var (element, model) = (Record(_element), Record(_model));
            var face = GetFaces(_element)[0];

            grid[0, 0].Position = grid[0, 0].Position;
            face.Material = 0;
            GetEdge(grid[0, 0], grid[0, 1]).IsSmooth = false;
            face.SetUV(face.Vertices[0], Vector2.Zero);
            using (_element.Edit()) { }

            Assert.That(element.Concat(model), Is.Empty);
        }

        [Test]
        public void ALineReportsADirectionThatChangedWithoutItsEnds()
        {
            var grid = CreateGrid(_element, 2, 1);
            var segment = Record(_element.CreateSegment(grid[1, 1], grid[1, 0]));
            var edge = Record(GetEdge(grid[1, 0], grid[1, 1]));
            var border = GetEdge(grid[0, 0], grid[0, 1]);

            border.Move(-Vector3.UnitX);
            Assert.That(edge.Concat(segment), Is.Empty, "the Faces only got wider");

            border.Move(Vector3.UnitZ);
            Assert.That((edge.Count, segment.Count), Is.EqualTo((1, 1)), "the Faces were tilted");

            GetEdge(grid[2, 0], grid[2, 1]).Move(Vector3.UnitX);
            Assert.That((edge.Count, segment.Count), Is.EqualTo((1, 1)), "the tilt was reported before");

            border.Move(Vector3.UnitZ);
            Assert.That((edge.Count, segment.Count), Is.EqualTo((2, 2)), "the Faces were tilted further");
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
                errors.Add(Assert.Catch(() => _model.Edit()));
                errors.Add(Assert.Catch(() => follower.Element.Dispose()));
                errors.Add(Assert.Catch(() => _model.Dispose()));
            };

            poly.Move(Vector3.UnitY);

            Assert.That(errors, Has.Count.EqualTo(7));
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
            poly.Segments[1].EventHub.Connect(this).OnDisposing(other.Dispose);
            var model = Record(_model);
            _element.Dispose();
            _element.Dispose();

            Assert.That(_model.Elements, Is.Empty);
            Assert.That(poly.IsDisposed && poly.Parts.All(part => part.IsDisposed) && other.IsDisposed, Is.True);
            Assert.That(model, Has.Count.EqualTo(1));
            Assert.That(() => _element.Edit(), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => _element.Save(), Throws.InstanceOf<ObjectDisposedException>());
            Assert.That(() => _element.WriteTo(new MeshBuffer()), Throws.InstanceOf<ObjectDisposedException>());

            var last = _model.CreateElement();
            _model.Dispose();
            Assert.That(last.IsDisposed && _model.IsDisposed, Is.True);
            Assert.That(() => _model.CreateElement(), Throws.InstanceOf<ObjectDisposedException>());
        }
    }
}
