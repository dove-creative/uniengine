using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniEngine.Utilities.Json;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.MeshFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("Mep")]
    public class MeshOutputTests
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

        // Normals
        [Test]
        public void ASharpCubeHasItsOwnCornersOnEverySide()
        {
            CreateCube(_element);
            var buffer = Write();

            Assert.That(buffer.Positions, Has.Count.EqualTo(24));
            Assert.That(buffer.Indices[0], Has.Count.EqualTo(36));
            Assert.That(buffer.Normals.Distinct().Count(), Is.EqualTo(6));
            var (area, volume) = Measure(buffer);
            Assert.That(area, Is.EqualTo(6f).Within(1e-5f));
            Assert.That(volume, Is.EqualTo(1f).Within(1e-5f), "every Face faces outward");
        }

        [Test]
        public void ASmoothCubeSharesItsCorners()
        {
            CreateCube(_element);
            _element.Smooth(89f);
            Assert.That(Write().Positions, Has.Count.EqualTo(24));

            // Every side is cut in two, which may not pull the corners more than a whole one.
            _element.Smooth(90f);
            var buffer = Write();
            Assert.That(buffer.Positions, Has.Count.EqualTo(8));
            for (int i = 0; i < 8; i++)
            {
                var outward = Vector3.Normalize(buffer.Positions[i] - new Vector3(0.5f));
                Assert.That(Vector3.Distance(buffer.Normals[i], outward), Is.LessThan(1e-5f));
            }

            _element.Smooth(0f);
            Assert.That(Write().Positions, Has.Count.EqualTo(24));
            foreach (var degrees in new[] { -1f, 181f, float.NaN })
                Assert.That(() => _element.Smooth(degrees), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void ASmoothSurfaceWritesEveryVertexOnce()
        {
            var grid = CreateGrid(_element, 9, 9);
            foreach (var vertex in grid)
                vertex.Move(Vector3.UnitZ * MathF.Sin(vertex.Position.X * 1.3f + vertex.Position.Y * 0.7f));
            _element.Smooth(180f);

            Assert.That(Write().Positions, Has.Count.EqualTo(100));
        }

        [Test]
        public void ASharpEdgeEndsTheBlending()
        {
            CreateCube(_element);
            var edge = GetEdges(_element).First(each => each.Forward.Normal != each.Backward.Normal);
            edge.IsSmooth = true;
            var buffer = Write();
            var blended = Vector3.Normalize(edge.Forward.Normal + edge.Backward.Normal);

            Assert.That(buffer.Positions, Has.Count.EqualTo(22));
            for (int i = 0; i < buffer.Positions.Count; i++)
            {
                var isOnEdge = buffer.Positions[i] == edge.From.Position || buffer.Positions[i] == edge.To.Position;
                var isThirdSide = isOnEdge && Vector3.Dot(buffer.Normals[i], blended) < 0.1f;
                var isBlended = Vector3.Distance(buffer.Normals[i], blended) < 1e-5f;
                Assert.That(isBlended, Is.EqualTo(isOnEdge && !isThirdSide));
            }
        }

        // Corners
        [Test]
        public void CornersAreSharedOnlyWhenTheyLookTheSame()
        {
            CreateGrid(_element, 2, 1);
            Assert.That(Write().Positions, Has.Count.EqualTo(6), "flat neighbors share their corners");

            var face = GetFaces(_element)[0];
            var inner = face.Edges.Single(edge => !edge.IsBorder && edge.Faces.All(GetSquare(_element, 0).Contains));
            face.SetUV(inner.From, Vector2.One);
            var buffer = Write();
            Assert.That(buffer.Positions, Has.Count.EqualTo(7));
            Assert.That(buffer.UVs.Count(uv => uv == Vector2.One), Is.EqualTo(1));

            var foreign = GetVertices(_element).First(vertex => !face.Vertices.Contains(vertex));
            Assert.That(() => face.SetUV(foreign, Vector2.One), Throws.ArgumentException);
            Assert.That(() => face.SetUV(face.Vertices[0], new Vector2(float.NaN, 0f)),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void AModelAddsItsElementsToWhatTheBufferHolds()
        {
            CreateGrid(_element, 2, 1);
            foreach (var face in GetSquare(_element, 1)) face.Material = 4;
            CreateCube(_model.CreateElement());
            var buffer = new MeshBuffer();
            _model.WriteTo(buffer);
            _element.WriteTo(buffer);

            Assert.That(buffer.Positions, Has.Count.EqualTo(6 + 24 + 6));
            Assert.That(buffer.Indices.Keys, Is.EqualTo(new[] { 0, 4 }));
            Assert.That((buffer.Indices[0].Count, buffer.Indices[4].Count), Is.EqualTo((6 + 36 + 6, 12)));
            Assert.That(Measure(buffer).Area, Is.EqualTo(2f + 6f + 2f).Within(1e-5f));

            buffer.Clear();
            Assert.That((buffer.Positions.Count, buffer.Normals.Count, buffer.UVs.Count, buffer.Indices.Count),
                Is.EqualTo((0, 0, 0, 0)));
            Assert.That(() => _model.WriteTo(null), Throws.ArgumentNullException);
            Assert.That(() => _element.WriteTo(null), Throws.ArgumentNullException);
        }

        // Polys that are written one after another have nothing in common, also when they have as many parts.
        [Test]
        public void EachPolyHasItsOwnNormals()
        {
            var ways = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ };
            foreach (var way in ways)
            {
                var (one, other) = (new Vector3(way.Y, way.Z, way.X), new Vector3(way.Z, way.X, way.Y));
                _element.CreatePoly(way * 3f, way * 3f + one, way * 3f + one + other, way * 3f + other);
            }
            var buffer = Write();

            Assert.That((_element.Polys.Count, buffer.Positions.Count), Is.EqualTo((3, 12)));
            for (int i = 0; i < 12; i++)
            {
                var normal = _element.Polys[i / 4].Faces[0].Normal;
                Assert.That(buffer.Normals[i], Is.EqualTo(normal));
                Assert.That(Math.Abs(Vector3.Dot(normal, ways[i / 4])), Is.EqualTo(1f).Within(1e-5f));
            }
        }

        // A Face without an area has no direction, and may not spoil the ones beside it.
        [Test]
        public void AFlatFaceLeavesTheNormalsAlone()
        {
            var grid = CreateGrid(_element, 2, 1);
            _element.Smooth(180f);
            grid[2, 0].Position = grid[1, 0].Position;
            var buffer = Write();

            Assert.That(buffer.Normals, Has.All.Matches<Vector3>(normal => normal == -Vector3.UnitZ));
            Assert.That(Measure(buffer).Area, Is.EqualTo(1.5f).Within(1e-5f));
        }

        // UV
        [Test]
        public void ATextureLiesUprightOnEverySideOfACube()
        {
            CreateCube(_element);
            _element.ProjectUV(2f);

            foreach (var face in GetFaces(_element))
            {
                // As seen from its front: right is up x forward, and a floor or a ceiling has +Z as its up.
                var up = MathF.Abs(face.Normal.Y) > 0.5f ? Vector3.UnitZ : Vector3.UnitY;
                var right = Vector3.Cross(up, -face.Normal);

                foreach (var (vertex, uv) in face.Vertices.Zip(face.UVs))
                {
                    var position = vertex.Position;
                    var expected = new Vector2(Vector3.Dot(position, right), Vector3.Dot(position, up)) / 2f;
                    Assert.That(Vector2.Distance(uv, expected), Is.LessThan(1e-6f), $"{face.Normal}");
                }
            }

            foreach (var length in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                Assert.That(() => _element.ProjectUV(length), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        // Save
        [Test]
        public void ASavedElementComesBackTheSame([Values] bool asJson)
        {
            var grid = CreateGrid(_element, 3, 2);
            _element.CreateSegment(grid[0, 0], grid[1, 0], grid[2, 0]);
            _element.CreateSegment(grid[2, 1], grid[2, 2], grid[3, 2], grid[3, 1], grid[2, 1]);
            GetSquare(_element, 1)[0].Dispose();
            GetEdge(grid[0, 0], grid[1, 0]).Split(0.3f);
            GetFaces(_element)[2].Material = 5;
            _element.CreatePoly(Vector3.One * 5f, Vector3.One * 6f, new Vector3(7f, 5f, 5f), new Vector3(6f, 4f, 4f));
            _element.CreateVertex(Vector3.One * 9f);
            _element.ProjectUV(1.5f);
            GetEdge(grid[0, 1], grid[0, 2]).IsSmooth = true;
            var data = _element.Save();

            if (asJson)
            {
                var options = new JsonSerializerOptions().AddUniEngineConverters();
                data = JsonSerializer.Deserialize<ElementData>(JsonSerializer.Serialize(data, options), options);
            }

            var model = Record(_model);
            var restored = _model.CreateElement(data);
            Assert.That(model, Has.Count.EqualTo(1));
            AssertSound(restored);
            Assert.That(restored.Polys, Has.Count.EqualTo(3));
            Assert.That(Flatten(restored), Is.EqualTo(Flatten(_element)));
            Assert.That(Flatten(restored.Save()), Is.EqualTo(Flatten(_element.Save())));

            // It can be edited again like the first one.
            var changes = Record(restored.Polys[0]);
            restored.Polys[0].Edges[0].Split();
            restored.Polys[0].Vertices[0].Move(Vector3.UnitX);
            Assert.That(changes, Is.Not.Empty);
            AssertSound(restored);
        }

        [Test]
        public void BrokenDataIsRejected()
        {
            var grid = CreateGrid(_element, 2, 1);
            _element.CreateSegment(grid[0, 0], grid[1, 0], grid[2, 0]);
            _element.CreateSegment(grid[0, 1], grid[1, 1]);
            Assert.That(_model.CreateElement(new ElementData()).Polys, Is.Empty);
            Assert.That(() => _model.CreateElement(null), Throws.ArgumentNullException);

            Rejects(data => data.Positions = null);
            Rejects(data => data.SegmentVertices = null);
            Rejects(data => data.Positions[0] = new Vector3(float.NaN));
            Rejects(data => data.FaceUVs[0] = new Vector2(float.NaN));
            Rejects(data => data.SmoothEdges = new bool[3]);
            Rejects(data => data.Materials = new int[1]);
            Rejects(data => data.Materials[0] = -1);
            Rejects(data => data.FaceUVs = new Vector2[7]);
            Rejects(data => data.FaceVertices[0] = 6);
            Rejects(data => data.EdgeVertices[0] = -1);
            Rejects(data => data.SegmentVertices[0] = 6);
            Rejects(data => data.FaceVertices[0] = data.FaceVertices[1]);
            Rejects(data => data.EdgeVertices[0] = data.EdgeVertices[1]);
            Rejects(data => Array.Copy(data.EdgeVertices, 2, data.EdgeVertices, 0, 2));
            Rejects(data => Array.Copy(data.FaceVertices, 0, data.FaceVertices, 3, 3));
            Rejects(data => data.SegmentSizes = new[] { 3, 1 });
            Rejects(data => data.SegmentSizes = new[] { 4, 1 });
            Rejects(data => data.SegmentVertices[2] = data.SegmentVertices[0]);
            Rejects(data => data.SegmentVertices[1] = 5);
            Rejects(data => Array.Copy(data.SegmentVertices, 0, data.SegmentVertices, 3, 2));
            Rejects(data =>
            {
                data.EdgeVertices = data.EdgeVertices.Concat(new[] { 0, 5 }).ToArray();
                data.SmoothEdges = data.SmoothEdges.Append(false).ToArray();
            });

            void Rejects(Action<ElementData> spoil)
            {
                var (data, count) = (_element.Save(), _model.Elements.Count);
                spoil(data);
                Assert.That(() => _model.CreateElement(data), Throws.InstanceOf<ArgumentException>());
                Assert.That(_model.Elements, Has.Count.EqualTo(count));
            }
        }

        private MeshBuffer Write()
        {
            var buffer = new MeshBuffer();
            _element.WriteTo(buffer);
            return buffer;
        }

        private static string Flatten(ElementData data) => string.Join("|",
            string.Join(",", data.Positions), string.Join(",", data.EdgeVertices), string.Join(",", data.SmoothEdges),
            string.Join(",", data.SegmentSizes), string.Join(",", data.SegmentVertices),
            string.Join(",", data.FaceVertices), string.Join(",", data.FaceUVs), string.Join(",", data.Materials));

        private static string Flatten(Element element) => string.Join("|", element.Polys.Select(poly => string.Join(";",
            string.Join(",", poly.Vertices.Select(vertex => vertex.Position)),
            string.Join(",", poly.Edges.Select(edge => (edge.From.Index, edge.To.Index, edge.IsSmooth))),
            string.Join(",", poly.Segments.Select(segment => string.Join("-", segment.Vertices.Select(v => v.Index)))),
            string.Join(",", poly.Faces.Select(face => string.Join("-", face.Vertices.Select(v => v.Index))
                + string.Join("-", face.Edges.Select(edge => edge.Index))
                + string.Join("-", face.UVs) + face.Material)))));

        private static (float Area, float Volume) Measure(MeshBuffer buffer)
        {
            var (area, volume) = (0f, 0f);

            foreach (var indices in buffer.Indices.Values)
            {
                for (int i = 0; i < indices.Count; i += 3)
                {
                    var (a, b, c) = (buffer.Positions[indices[i]], buffer.Positions[indices[i + 1]],
                        buffer.Positions[indices[i + 2]]);
                    area += Vector3.Cross(b - a, c - a).Length() / 2f;
                    volume += Vector3.Dot(a, Vector3.Cross(b, c)) / 6f;
                }
            }

            return (area, volume);
        }
    }
}
