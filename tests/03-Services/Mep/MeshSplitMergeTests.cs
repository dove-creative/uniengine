using System;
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
        public void AVertexSplitsOffFacesAndMergesBack()
        {
            var grid = CreateGrid(_element, 2, 2);
            var (center, poly) = (grid[1, 1], Record(_element.Polys[0]));
            var taken = center.Faces.Where(face => face.Center.X < 1f && face.Center.Y < 1f).ToArray();
            var line = _element.CreateSegment(grid[0, 1], center, grid[2, 1]);
            var edges = GetEdges(_element);
            var (shared, rest) = (GetEdge(grid[0, 1], center), GetEdge(center, grid[2, 1]));
            var (changes, seam, segment) = (Record(center), Record(shared), Record(line));
            poly.Clear();
            var added = center.Split(taken);
            var copy = GetEdge(added, grid[0, 1]);

            Assert.That(added.Faces, Is.EquivalentTo(taken));
            Assert.That(center.Faces.Intersect(taken), Is.Empty);
            Assert.That(added.Position, Is.EqualTo(center.Position));
            Assert.That(GetEdges(_element), Has.Length.EqualTo(18), "both Edges beside the square got a copy");
            Assert.That(edges.All(edge => GetEdges(_element).Contains(edge)), Is.True);
            Assert.That(_element.Polys, Has.Count.EqualTo(1), "the square still hangs on its other corners");
            Assert.That(line.Edges, Is.EqualTo(new[] { shared, rest }));
            Assert.That(copy.Segment.Edges, Is.EqualTo(new[] { copy }), "the other side of the gap has a line too");
            AssertChanges(changes, (MeshEvents.Split, added));
            AssertChanges(seam, (MeshEvents.Replace, copy));
            AssertChanges(segment, (MeshEvents.Replace, copy.Segment));
            AssertChanges(poly, (MeshEvents.Shape, null));
            AssertSound(_element);

            var (removed, copied, copiedLine) = (Record(added), Record(copy), Record(copy.Segment));
            foreach (var record in new[] { changes, seam, segment }) record.Clear();
            center.Merge(added);

            Assert.That(added.IsDisposed && copy.IsDisposed, Is.True);
            Assert.That(GetEdges(_element), Is.EquivalentTo(edges));
            Assert.That(GetSegments(_element), Is.EqualTo(new[] { line }));
            AssertChanges(changes, (MeshEvents.Merge, added));
            AssertChanges(removed, (MeshEvents.Merge, center));
            AssertChanges(copied, (MeshEvents.Replace, shared));
            AssertChanges(copiedLine, (MeshEvents.Replace, line));
            Assert.That(seam.Concat(segment), Is.Empty);
            AssertSound(_element);
        }

        [Test]
        public void AVertexKeepsItsPositionWhenAnotherIsMerged()
        {
            var first = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            var second = _element.CreatePoly(Vector3.One, Vector3.One * 2f, new Vector3(3f, 0f, 0f));
            var (kept, gone) = (Record(first), Record(second));
            var (corner, other) = (first.Vertices[0], second.Vertices[0]);
            corner.Merge(other);

            Assert.That(other.IsDisposed && second.IsDisposed, Is.True);
            Assert.That(corner.Position, Is.EqualTo(Vector3.Zero));
            Assert.That(corner.Faces, Has.Count.EqualTo(2));
            Assert.That(_element.Polys, Is.EqualTo(new[] { first }), "what shares a Vertex is one Poly");
            Assert.That(Count(_element), Is.EqualTo((5, 6, 2)));
            AssertChanges(kept, (MeshEvents.Merge, second), (MeshEvents.Shape, null));
            AssertChanges(gone, (MeshEvents.Merge, first));
            AssertSound(_element);

            var added = corner.Split(first.Faces[1]);
            Assert.That(added.Poly, Is.Not.SameAs(corner.Poly), "and comes apart again");
            Assert.That(_element.Polys, Has.Count.EqualTo(2));
            AssertSound(_element);
        }

        // The Edge that stays has no line of its own here, so it goes into the line of the one that goes.
        [Test]
        public void ASegmentGoesOnOverTheEdgeThatReplacesItsOwn([Values] bool isTurned)
        {
            var lower = CreateSquare();
            var upper = _element.CreatePoly(
                new Vector3(0f, 1f, 0f), new Vector3(0f, 2f, 0f), new Vector3(1f, 2f, 0f), new Vector3(1f, 1f, 0f));
            lower.Segments[1].Dispose();
            var line = upper.Segments.Single(segment => segment.From == upper.Vertices[3]);

            if (isTurned)
            {
                line.Dispose();
                line = _element.CreateSegment(upper.Vertices[0], upper.Vertices[3]);
            }

            var (from, to, changes) = (line.From.Position, line.To.Position, Record(line));
            lower.Merge(upper);

            Assert.That(line.IsDisposed, Is.False);
            Assert.That(line.Edges.Single(), Is.SameAs(GetEdge(lower.Vertices[1], lower.Vertices[2])));
            Assert.That((line.From.Position, line.To.Position), Is.EqualTo((from, to)));
            AssertChanges(changes, (MeshEvents.Shape, null));
            AssertSound(_element);
        }

        [Test]
        public void VerticesThatDoNotFitAreRejected()
        {
            var grid = CreateGrid(_element, 2, 1);
            var copy = _element.CreatePoly(Vector3.Zero, Vector3.UnitY, new Vector3(5f, 5f, 0f));
            var foreign = _model.CreateElement().CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);
            var (one, all) = (grid[0, 0].Faces.ToArray(), grid[1, 0].Faces.ToArray());

            AssertRejected<ArgumentException>(_element, () => grid[0, 0].Split());
            AssertRejected<ArgumentException>(_element, () => grid[0, 0].Split(one));
            AssertRejected<ArgumentException>(_element, () => grid[1, 0].Split(all));
            AssertRejected<ArgumentException>(_element, () => grid[1, 0].Split(copy.Faces[0]));
            AssertRejected<ArgumentNullException>(_element, () => grid[1, 0].Split(null));
            AssertRejected<ArgumentException>(_element, () => grid[0, 0].Merge(grid[0, 0]));
            AssertRejected<ArgumentException>(_element, () => grid[0, 0].Merge(foreign.Vertices[0]));
            AssertRejected<ArgumentNullException>(_element, () => grid[0, 0].Merge(null));
            AssertRejected<InvalidOperationException>(_element, () => grid[0, 0].Merge(grid[0, 1]));

            // Both Faces would run along the joined Edge the same way.
            var (first, second) = (copy.Vertices[0], copy.Vertices[1]);
            grid[0, 0].Merge(first);
            AssertRejected<InvalidOperationException>(_element, () => grid[0, 1].Merge(second));
            AssertSound(_element);
        }

        // Edge
        [TestCase(0.25f), TestCase(0.5f), TestCase(0.9f)]
        public void AnEdgeSplitsAndMergesBack(float rate)
        {
            var grid = CreateGrid(_element, 2, 1);
            var line = _element.CreateSegment(grid[1, 0], grid[1, 1]);
            var edge = line.Edges[0];
            var (from, to, face) = (edge.From, edge.To, edge.Faces[0]);
            edge.IsSmooth = true;
            face.Material = 3;
            foreach (var each in GetFaces(_element)) each.ProjectUV(Vector3.Zero, Vector3.UnitX, Vector3.UnitY);
            var (edges, faces, beside) = (GetEdges(_element), GetFaces(_element), edge.Faces.ToArray());
            var (changes, segment, faceChanges) = (Record(edge), Record(line), Record(face));
            var untouched = Record(GetEdge(grid[0, 0], grid[0, 1]));
            var added = edge.Split(rate);
            var middle = edge.To;

            Assert.That((edge.From, added.From, added.To), Is.EqualTo((from, middle, to)));
            Assert.That(middle.Position, Is.EqualTo(Vector3.Lerp(from.Position, to.Position, rate)));
            Assert.That(added.IsSmooth, Is.True);
            Assert.That(Count(_element), Is.EqualTo((7, 12, 6)));
            Assert.That(middle.Edges.Where(inner => inner != edge && inner != added)
                .All(inner => inner.IsSmooth && inner.Segment == null), Is.True);
            Assert.That(edge.Faces, Is.EquivalentTo(beside), "the Faces keep the side of From");
            Assert.That(line.Vertices, Is.EqualTo(new[] { grid[1, 0], middle, grid[1, 1] }));
            var half = added.Faces.Single(each => each.Material == 3);
            AssertChanges(changes, (MeshEvents.Split, added), (MeshEvents.Shape, null));
            AssertChanges(faceChanges, (MeshEvents.Split, half), (MeshEvents.Shape, null));
            AssertChanges(segment, (MeshEvents.Shape, null));
            AssertUVs();
            AssertSound(_element);

            var (gone, goneFace) = (Record(added), Record(half));
            foreach (var record in new[] { changes, segment, faceChanges }) record.Clear();
            edge.Merge(added);

            Assert.That((edge.From, edge.To), Is.EqualTo((from, to)));
            Assert.That(added.IsDisposed && middle.IsDisposed && half.IsDisposed, Is.True);
            Assert.That(GetEdges(_element), Is.EquivalentTo(edges));
            Assert.That(GetFaces(_element), Is.EquivalentTo(faces));
            Assert.That(line.Edges, Is.EqualTo(new[] { edge }));
            AssertChanges(changes, (MeshEvents.Merge, added), (MeshEvents.Shape, null));
            AssertChanges(faceChanges, (MeshEvents.Merge, half), (MeshEvents.Shape, null));
            AssertChanges(segment, (MeshEvents.Shape, null));
            AssertChanges(gone, (MeshEvents.Merge, edge));
            AssertChanges(goneFace, (MeshEvents.Merge, face));
            Assert.That(untouched, Is.Empty);
            AssertUVs();
            AssertSound(_element);
        }

        // Every Edge has another place in its Faces, runs another way, and either half can be the one that stays.
        [Test]
        public void EveryEdgeSplitsAndMergesFromEitherSide([Range(0, 4)] int index, [Values] bool keepsAdded)
        {
            var poly = CreateSquare();
            foreach (var face in poly.Faces) face.ProjectUV(Vector3.Zero, Vector3.UnitX, Vector3.UnitY);
            var (corners, sides, edge) = (poly.Vertices.ToArray(), poly.Segments.ToArray(), poly.Edges[index]);
            var ends = sides.Select(side => (side.From, side.To)).ToArray();
            var added = edge.Split(0.3f);
            AssertUVs();
            AssertSound(_element);

            if (keepsAdded) added.Merge(edge);
            else edge.Merge(added);

            Assert.That(poly.Vertices, Is.EquivalentTo(corners));
            Assert.That(poly.Edges, Has.Count.EqualTo(5));
            Assert.That(poly.Edges, Does.Contain(keepsAdded ? added : edge));
            Assert.That(sides.Select(side => (side.From, side.To)), Is.EqualTo(ends));
            AssertUVs();
            AssertSound(_element);
        }

        // Whether the corner lies on the diagonal or beside it makes no difference.
        [Test]
        public void EveryCornerCanBeMergedAway([Range(0, 3)] int index, [Values] bool keepsNext)
        {
            var poly = CreateSquare();
            foreach (var face in poly.Faces) face.ProjectUV(Vector3.Zero, Vector3.UnitX, Vector3.UnitY);
            var corners = poly.Vertices.ToArray();
            var (previous, next) = (poly.Segments[(index + 3) % 4], poly.Segments[index]);
            var (kept, gone) = keepsNext ? (next, previous) : (previous, next);
            var edge = kept.Edges[0];
            edge.Merge(gone.Edges[0]);

            Assert.That(corners[index].IsDisposed && gone.IsDisposed, Is.True);
            Assert.That(poly.Vertices, Is.EquivalentTo(corners.Where(corner => corner != corners[index])));
            Assert.That((poly.Edges.Count, poly.Faces.Count), Is.EqualTo((3, 1)));
            Assert.That(kept.Edges, Is.EqualTo(new[] { edge }));
            Assert.That(kept.Vertices, Is.EqualTo(new[] { corners[(index + 3) % 4], corners[(index + 1) % 4] }));
            Assert.That(poly.Faces[0].Normal, Is.EqualTo(-Vector3.UnitZ));
            AssertUVs();
            AssertSound(_element);
        }

        // Everything around the Vertex follows it, with the UVs on both sides.
        [Test]
        public void AVertexInTheMiddleOfAWallCanBeMergedAway()
        {
            var grid = CreateGrid(_element, 3, 2);
            foreach (var face in GetFaces(_element)) face.ProjectUV(Vector3.Zero, Vector3.UnitX, Vector3.UnitY);
            var edge = GetEdge(grid[0, 1], grid[1, 1]);
            edge.Merge(GetEdge(grid[1, 1], grid[2, 1]));

            Assert.That(grid[1, 1].IsDisposed, Is.True);
            Assert.That(GetEdge(grid[0, 1], grid[2, 1]), Is.SameAs(edge));
            Assert.That(Count(_element), Is.EqualTo((11, 20, 10)));
            AssertUVs();
            AssertSound(_element);
        }

        // A texture that ends at the line has to stay on its own side.
        [Test]
        public void UVsDoNotCrossASeam([Values] bool keepsAdded)
        {
            var grid = CreateGrid(_element, 1, 2);

            foreach (var face in GetFaces(_element))
            {
                var origin = new Vector3(face.Center.Y > 1f ? 0f : 9f, 1f, 0f);
                face.ProjectUV(origin, Vector3.UnitX, Vector3.UnitY);
            }

            var edge = GetEdge(grid[0, 1], grid[1, 1]);
            var added = edge.Split();
            if (keepsAdded) added.Merge(edge);
            else edge.Merge(added);

            foreach (var face in GetFaces(_element))
            {
                var offset = face.Center.Y > 1f ? 0f : 9f;
                foreach (var (vertex, uv) in face.Vertices.Zip(face.UVs))
                    Assert.That(uv, Is.EqualTo(new Vector2(vertex.Position.X - offset, vertex.Position.Y - 1f)));
            }
        }

        // Two textures meet above the line as well. Only the one the Vertex moves along is stretched with it.
        [Test]
        public void ATextureThatEndsAtTheVertexKeepsItsUVs()
        {
            var grid = CreateGrid(_element, 2, 2);
            var left = GetFaces(_element).Where(face => face.Center.X < 1f).ToArray();
            foreach (var face in GetFaces(_element))
                face.ProjectUV(Vector3.UnitX * (left.Contains(face) ? 9f : 0f), Vector3.UnitX, Vector3.UnitY);
            var before = left.Select(face => face.UVs).ToArray();

            GetEdge(grid[0, 1], grid[1, 1]).Merge(GetEdge(grid[1, 1], grid[2, 1]));

            Assert.That(left.Select(face => face.UVs), Is.EqualTo(before));
            var right = GetFaces(_element).Except(left);
            foreach (var (vertex, uv) in right.SelectMany(face => face.Vertices.Zip(face.UVs)))
                Assert.That(uv, Is.EqualTo(new Vector2(vertex.Position.X, vertex.Position.Y)));
            AssertSound(_element);
        }

        // What hung on the removed Vertex is gone with it, and does not jump to another line.
        [Test]
        public void AnInnerEdgeGoesWithItsVertex()
        {
            var edge = CreateSquare().Segments[0].Edges[0];
            var added = edge.Split();
            var inner = edge.To.Edges.Single(each => each != edge && each != added);
            var line = _element.CreateSegment(inner.From, inner.To);
            var (changes, lineChanges, disposed) = (Record(inner), Record(line), 0);
            inner.EventHub.Connect(this).OnDisposing(() => disposed++);
            line.EventHub.Connect(this).OnDisposing(() => disposed++);
            edge.Merge(added);

            Assert.That(changes.Concat(lineChanges), Is.Empty);
            Assert.That(disposed, Is.EqualTo(2));
            AssertSound(_element);
        }

        [Test]
        public void MergingTwoSidesOfAHoleClosesIt([Values] bool hasLine)
        {
            var corners = Enumerable.Range(0, 3).Select(i => _element.CreateVertex(Vector3.UnitX * i)).ToArray();
            for (int i = 0; i < 3; i++)
                _element.CreateFace(corners[(i + 1) % 3], corners[i], _element.CreateVertex(new Vector3(i, 5f, 1f)));

            var (edge, across) = (GetEdge(corners[0], corners[1]), GetEdge(corners[2], corners[0]));
            var line = _element.CreateSegment(corners[2], corners[0]);
            var own = hasLine ? _element.CreateSegment(corners[0], corners[1]) : null;
            var (changes, lineChanges) = (Record(across), Record(line));
            edge.Merge(GetEdge(corners[1], corners[2]));

            Assert.That(GetEdge(corners[0], corners[2]), Is.SameAs(edge));
            Assert.That(edge.Faces, Has.Count.EqualTo(2));
            Assert.That(GetFaces(_element), Has.Length.EqualTo(2));
            Assert.That((edge.Segment, line.IsDisposed), Is.EqualTo((own ?? line, hasLine)));
            AssertChanges(changes, (MeshEvents.Replace, edge));
            AssertChanges(lineChanges, hasLine ? (MeshEvents.Replace, own) : (MeshEvents.Shape, (MeshObject)null));
            AssertSound(_element);
        }

        // An inner Edge above the line and one below would come to lie on each other. With the Faces around the Vertex
        // taken away first there is nothing left that can be in the way.
        [Test]
        public void ALineCanAlwaysBeEditedInAGap()
        {
            var line = Enumerable.Range(0, 5).Select(x => _element.CreateVertex(Vector3.UnitX * x)).ToArray();
            var (start, middle, end, next, last) = (line[0], line[1], line[2], line[3], line[4]);
            var (above, below) = (_element.CreateVertex(Vector3.UnitY), _element.CreateVertex(-Vector3.UnitY));
            _element.CreateFace(middle, end, next);
            _element.CreateFace(middle, next, last);
            _element.CreateFace(middle, last, below);
            _element.CreateFace(start, middle, below);
            _element.CreateFace(last, next, end);
            _element.CreateFace(last, end, above);
            _element.CreateFace(end, middle, above);
            _element.CreateFace(middle, start, above);
            var (segment, kept) = (_element.CreateSegment(line), GetEdge(start, middle));
            AssertRejected<InvalidOperationException>(_element, () => kept.Merge(GetEdge(middle, end)));

            var changes = Record(segment);
            using (_element.Edit())
            {
                foreach (var face in middle.Faces) face.Dispose();
                kept.Merge(GetEdge(middle, end));
                _element.CreateFace(end, start, above);
                _element.CreateFace(start, end, below);
                _element.CreateFace(end, next, below);
                _element.CreateFace(next, last, below);
            }

            Assert.That(segment.Vertices, Is.EqualTo(new[] { start, end, next, last }));
            Assert.That(segment.Edges[0], Is.SameAs(kept));
            AssertChanges(changes, (MeshEvents.Shape, null));
            AssertSound(_element);

            using (_element.Edit())
            {
                foreach (var face in kept.Faces) face.Dispose();
                middle = kept.Split().From;
                _element.CreateFaces(end, middle, start, above);
            }

            Assert.That(segment.Vertices, Is.EqualTo(new[] { start, middle, end, next, last }));
            Assert.That(middle.Faces, Has.Count.EqualTo(2));
            AssertSound(_element);
        }

        // The Vertices still have an Edge between them when its Faces are gone.
        [Test]
        public void VerticesOfAnEdgeCanBeMergedInAGap()
        {
            var grid = CreateGrid(_element, 3, 1);
            var line = _element.CreateSegment(grid[0, 1], grid[1, 1], grid[2, 1], grid[3, 1]);

            using (_element.Edit())
            {
                foreach (var face in GetSquare(_element, 1)) face.Dispose();
                grid[1, 1].Merge(grid[2, 1]);
                AssertLine();
                _element.CreateFace(grid[1, 0], grid[1, 1], grid[2, 0]);
            }

            AssertLine();
            Assert.That(Count(_element), Is.EqualTo((7, 11, 5)));
            AssertSound(_element);

            void AssertLine() =>
                Assert.That(line.Vertices, Is.EqualTo(new[] { grid[0, 1], grid[1, 1], grid[3, 1] }));
        }

        [Test]
        public void WhatIsLeftWithoutAFaceIsGoneAfterTheEdit()
        {
            var edge = CreateSquare().Segments[0].Edges[0];
            var changes = Record(edge);
            Edge added;

            using (_element.Edit())
            {
                foreach (var face in GetFaces(_element)) face.Dispose();
                added = edge.Split();
                Assert.That(edge.IsDisposed || added.IsDisposed, Is.False);
                AssertChanges(changes, (MeshEvents.Split, added));
            }

            Assert.That(edge.IsDisposed && added.IsDisposed && added.From.IsDisposed, Is.True);
            Assert.That(_element.Polys, Is.Empty);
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
            AssertRejected<InvalidOperationException>(_element, () => triangle.Edges[0].Merge(triangle.Edges[1]));

            // Both sides of a sheet would cut across the same three Vertices.
            _element.CreateFaces(triangle.Vertices.Reverse().ToArray());
            AssertRejected<InvalidOperationException>(_element, () => triangle.Edges[0].Split());
        }

        // Segment
        [Test]
        public void ASegmentStaysOneWhenItIsBent()
        {
            var side = CreateSquare().Segments[1];
            var changes = Record(side);
            var edge = side.Edges[0];
            edge.Split();
            edge.To.Move(Vector3.UnitY * 0.5f);

            Assert.That(side.Edges, Has.Count.EqualTo(2));
            Assert.That(side.Poly.Segments, Has.Count.EqualTo(4));
            AssertChanges(changes, (MeshEvents.Shape, null), (MeshEvents.Shape, null));
            AssertSound(_element);
        }

        // The other Segment can go on at either end, and can run either way.
        [Test]
        public void ASegmentSplitsAndMergesBack([Values] bool isTurned, [Values] bool keepsAdded)
        {
            var grid = CreateGrid(_element, 3, 1);
            var corners = Enumerable.Range(0, 4).Select(x => grid[x, 0]).ToArray();
            var line = _element.CreateSegment(corners);
            var (changes, edges) = (Record(line), line.Edges.ToArray());
            var added = line.Split(grid[1, 0]);

            Assert.That(line.Vertices, Is.EqualTo(corners.Take(2)));
            Assert.That(added.Vertices, Is.EqualTo(corners.Skip(1)));
            AssertChanges(changes, (MeshEvents.Split, added), (MeshEvents.Shape, null));
            AssertSound(_element);

            if (isTurned)
            {
                added.Dispose();
                added = _element.CreateSegment(grid[3, 0], grid[2, 0], grid[1, 0]);
            }

            var (kept, other) = keepsAdded ? (added, line) : (line, added);
            changes = Record(kept);
            var gone = Record(other);
            kept.Merge(other);

            Assert.That(kept.Vertices, Is.EqualTo(isTurned && keepsAdded ? corners.Reverse() : corners));
            Assert.That(kept.Edges, Is.EquivalentTo(edges));
            Assert.That(GetSegments(_element), Is.EqualTo(new[] { kept }));
            AssertChanges(changes, (MeshEvents.Merge, other), (MeshEvents.Shape, null));
            AssertChanges(gone, (MeshEvents.Merge, kept));
            AssertSound(_element);
        }

        [Test]
        public void SegmentsThatStartAtTheSameVertexMerge()
        {
            var grid = CreateGrid(_element, 2, 1);
            var line = _element.CreateSegment(grid[1, 0], grid[0, 0]);
            line.Merge(_element.CreateSegment(grid[1, 0], grid[2, 0]));

            Assert.That(line.Vertices, Is.EqualTo(new[] { grid[2, 0], grid[1, 0], grid[0, 0] }));
            AssertSound(_element);
        }

        [Test]
        public void SegmentsThatDoNotFitAreRejected()
        {
            var grid = CreateGrid(_element, 3, 1);
            var line = _element.CreateSegment(grid[0, 0], grid[1, 0], grid[2, 0]);
            var apart = _element.CreateSegment(grid[0, 1], grid[1, 1]);

            AssertRejected<ArgumentException>(_element, () => line.Split(grid[0, 0]));
            AssertRejected<ArgumentException>(_element, () => line.Split(grid[2, 0]));
            AssertRejected<ArgumentException>(_element, () => line.Split(grid[1, 1]));
            AssertRejected<ArgumentNullException>(_element, () => line.Split(null));
            AssertRejected<ArgumentException>(_element, () => line.Merge(line));
            AssertRejected<ArgumentException>(_element, () => line.Merge(apart));
            AssertRejected<ArgumentNullException>(_element, () => line.Merge(null));
        }

        // Poly
        [Test]
        public void APolySplitsAndMergesBack()
        {
            var grid = CreateGrid(_element, 3, 3);
            var corners = new[] { grid[1, 1], grid[1, 2], grid[2, 2], grid[2, 1] };
            var sides = corners.Select((corner, i) => _element.CreateSegment(corner, corners[(i + 1) % 4])).ToArray();
            var across = _element.CreateSegment(grid[0, 0], grid[0, 1], grid[1, 1]);
            var (poly, glass) = (_element.Polys[0], GetSquare(_element, 4));
            _element.Smooth(180f);
            var (changes, side, count) = (Record(poly), Record(sides[0]), Count(_element));
            var window = poly.Split(glass);

            Assert.That(_element.Polys, Is.EqualTo(new[] { poly, window }));
            Assert.That(window.Faces, Is.EquivalentTo(glass));
            Assert.That((window.Vertices.Count, window.Edges.Count, window.Segments.Count), Is.EqualTo((4, 5, 4)));
            Assert.That(corners.Concat<PolyPart>(sides).Append(across).All(part => part.Poly == poly), Is.True);
            AssertChanges(changes, (MeshEvents.Split, window), (MeshEvents.Shape, null));
            var copy = (Segment)side.Single().Other;
            Assert.That(side.Single().Type, Is.EqualTo(MeshEvents.Replace));
            Assert.That(copy.Vertices.Select(v => v.Position), Is.EqualTo(sides[0].Vertices.Select(v => v.Position)));
            Assert.That(copy.Poly, Is.SameAs(window));
            Assert.That(window.Edges.All(edge => edge.IsSmooth), Is.True);
            AssertSound(_element);

            window.Move(Vector3.UnitZ);
            Assert.That(corners.Select(corner => corner.Position.Z), Has.All.Zero);
            AssertRejected<InvalidOperationException>(_element, () => poly.Merge(window));
            window.Move(new Vector3(0.00002f, 0f, -1f));

            var (gone, copied) = (Record(window), Record(copy));
            changes.Clear();
            poly.Merge(window);

            Assert.That(_element.Polys, Is.EqualTo(new[] { poly }));
            Assert.That(Count(_element), Is.EqualTo(count));
            Assert.That(poly.Segments, Is.EquivalentTo(sides.Append(across)));
            Assert.That(grid[1, 1].Position, Is.EqualTo(new Vector3(1f, 1f, 0f)));
            AssertChanges(changes, (MeshEvents.Merge, window), (MeshEvents.Shape, null));
            AssertChanges(gone, (MeshEvents.Merge, poly));
            AssertChanges(copied, (MeshEvents.Replace, sides[0]));
            AssertSound(_element);
        }

        // Taking out the middle leaves two pieces, which are no longer attached to each other.
        [Test]
        public void WhatFallsApartBecomesPolysOfItsOwn()
        {
            var grid = CreateGrid(_element, 4, 1);
            var line = _element.CreateSegment(grid[0, 0], grid[1, 0], grid[2, 0], grid[3, 0], grid[4, 0]);
            var poly = _element.Polys[0];
            var changes = Record(poly);
            var middle = poly.Split(GetSquare(_element, 1));

            Assert.That(_element.Polys, Has.Count.EqualTo(3));
            var rest = _element.Polys.Single(each => each != poly && each != middle);
            Assert.That((poly.Faces.Count, middle.Faces.Count, rest.Faces.Count), Is.EqualTo((4, 2, 2)));
            AssertChanges(changes, (MeshEvents.Split, middle), (MeshEvents.Split, rest), (MeshEvents.Shape, null));
            Assert.That(_element.Polys.Select(each => each.Segments.Count), Has.All.EqualTo(1));
            Assert.That(line.Poly, Is.SameAs(poly), "the longest piece is the one that stays");
            AssertSound(_element);
        }

        [Test]
        public void PolysThatDoNotFitAreRejected()
        {
            CreateGrid(_element, 3, 1);
            var poly = _element.Polys[0];
            var (first, last) = (GetSquare(_element, 0), GetSquare(_element, 2));
            var apart = CreateFarTriangle();
            var foreign = _model.CreateElement().CreatePoly(Vector3.Zero, Vector3.UnitY, Vector3.UnitX);

            AssertRejected<ArgumentNullException>(_element, () => poly.Split(null));
            AssertRejected<ArgumentNullException>(_element, () => poly.Split((Face)null));
            AssertRejected<ArgumentException>(_element, () => poly.Split());
            AssertRejected<ArgumentException>(_element, () => poly.Split(poly.Faces.ToArray()));
            AssertRejected<ArgumentException>(_element, () => poly.Split(first.Concat(last).ToArray()));
            AssertRejected<ArgumentException>(_element, () => poly.Split(apart.Faces[0]));
            AssertRejected<ArgumentException>(_element, () => poly.Split(foreign.Faces[0]));
            AssertRejected<ArgumentException>(_element, () => poly.Merge(poly));
            AssertRejected<ArgumentNullException>(_element, () => poly.Merge(null));
            AssertRejected<ArgumentException>(_element, () => poly.Merge(foreign));
            AssertRejected<InvalidOperationException>(_element, () => poly.Merge(apart));
            AssertRejected<InvalidOperationException>(_element, () => poly.Merge(apart, 100f));
            foreach (var distance in new[] { -1f, float.NaN })
                AssertRejected<ArgumentOutOfRangeException>(_element, () => poly.Merge(apart, distance));

            // A second Face on the same place has no room on the Edges.
            var corners = first[0].Vertices.Select(vertex => vertex.Position).ToArray();
            var second = _element.CreatePoly(corners);
            AssertRejected<InvalidOperationException>(_element, () => poly.Merge(second));
            AssertSound(_element);
        }

        // Element
        [Test]
        public void AnElementSplitsAndMergesBack()
        {
            CreateGrid(_element, 2, 1);
            var (poly, other) = (_element.Polys[0], CreateFarTriangle());
            var (changes, model, moved) = (Record(_element), Record(_model), Record(other));
            var added = _element.Split(other);

            Assert.That((_element.Polys.Single(), added.Polys.Single()), Is.EqualTo((poly, other)));
            Assert.That(other.Element == added && other.Parts.All(part => part.Element == added), Is.True);
            AssertChanges(changes, (MeshEvents.Split, added), (MeshEvents.Shape, null));
            Assert.That(model, Has.Count.EqualTo(1));
            Assert.That(moved, Is.Empty);
            AssertSound(_element);
            AssertSound(added);

            var gone = Record(added);
            changes.Clear();
            model.Clear();
            _element.Merge(added);

            Assert.That(added.IsDisposed, Is.True);
            Assert.That(_model.Elements, Is.EqualTo(new[] { _element }));
            Assert.That(_element.Polys, Is.EqualTo(new[] { poly, other }));
            AssertChanges(changes, (MeshEvents.Merge, added), (MeshEvents.Shape, null));
            AssertChanges(gone, (MeshEvents.Merge, _element));
            Assert.That(model, Has.Count.EqualTo(1));
            AssertSound(_element);
        }

        [Test]
        public void PartsReportThroughTheElementTheyMovedTo()
        {
            CreateGrid(_element, 1, 1);
            var poly = CreateFarTriangle();
            var (changes, face) = (Record(poly), Record(poly.Faces[0]));

            using (_element.Edit())
            {
                poly.Vertices[0].Move(-Vector3.UnitY);
                _element.Split(poly);
            }

            Assert.That((changes.Count, face.Count), Is.EqualTo((1, 1)), "the move is not lost or repeated");

            _element.Merge(poly.Element);
            poly.Move(Vector3.UnitX);
            Assert.That((changes.Count, face.Count), Is.EqualTo((2, 2)));

            using (_element.Edit())
            {
                _element.Split(poly);
                _element.Merge(poly.Element);
                poly.Move(Vector3.UnitX);
            }

            Assert.That((changes.Count, face.Count), Is.EqualTo((3, 3)), "coming back does not connect it twice");
        }

        // The new Element reports as soon as it has its Polys, while the edit around the Split goes on.
        [Test]
        public void AMoveBeforeASplitIsReportedOnce()
        {
            CreateGrid(_element, 1, 1);
            var (moved, other) = (CreateFarTriangle(), CreateFarTriangle());
            var changes = Record(moved);

            using (_element.Edit())
            {
                moved.Move(Vector3.UnitX);
                _element.Split(moved, other);
                other.Move(Vector3.UnitX);
            }

            AssertChanges(changes, (MeshEvents.Shape, null));
        }

        [Test]
        public void ElementsThatDoNotFitAreRejected()
        {
            CreateGrid(_element, 2, 1);
            CreateFarTriangle();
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

        private Poly CreateSquare() =>
            _element.CreatePoly(Vector3.Zero, Vector3.UnitY, new Vector3(1f, 1f, 0f), Vector3.UnitX);
        private Poly CreateFarTriangle() =>
            _element.CreatePoly(Vector3.One * 5f, Vector3.One * 6f, new Vector3(7f, 5f, 5f));

        // The UVs were laid on the XY plane, so every corner has to keep its own position as its UV.
        private void AssertUVs()
        {
            foreach (var (vertex, uv) in GetFaces(_element).SelectMany(face => face.Vertices.Zip(face.UVs)))
            {
                var expected = new Vector2(vertex.Position.X, vertex.Position.Y);
                Assert.That(Vector2.Distance(uv, expected), Is.LessThan(1e-6f));
            }
        }
    }
}
