using System;
using System.Collections.Generic;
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
            Assert.That(volume, Is.EqualTo(1f).Within(1e-5f), "every Poly faces outward");
        }

        [Test]
        public void ASmoothCubeSharesItsCorners()
        {
            CreateCube(_element);
            _element.Smooth(89f);
            Assert.That(Write().Positions, Has.Count.EqualTo(24));

            // A side that is cut in two may not pull the corners more than a whole one.
            var side = _element.Polys[0];
            side.Split(side.Vertices[0], side.Vertices[2]);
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
            var edge = _element.Polys[0].Edges[0];
            edge.IsSmooth = true;
            var buffer = Write();
            var blended = Vector3.Normalize(edge.Polys[0].Normal + edge.Polys[1].Normal);

            Assert.That(buffer.Positions, Has.Count.EqualTo(22));
            for (int i = 0; i < buffer.Positions.Count; i++)
            {
                var isOnEdge = buffer.Positions[i] == edge.From.Position || buffer.Positions[i] == edge.To.Position;
                var isBlended = Vector3.Distance(buffer.Normals[i], blended) < 1e-5f;
                Assert.That(isBlended, Is.EqualTo(isOnEdge && !IsThirdSide(buffer.Normals[i])));
            }

            bool IsThirdSide(Vector3 normal) =>
                _element.Polys.Any(poly => !edge.Polys.Contains(poly) && poly.Normal == normal);
        }

        // Corners
        [Test]
        public void CornersAreSharedOnlyWhenTheyLookTheSame()
        {
            CreateGrid(_element, 2, 1);
            Assert.That(Write().Positions, Has.Count.EqualTo(6), "flat neighbors share their corners");

            var poly = _element.Polys[0];
            poly.SetUV(poly.Vertices[2], Vector2.One);
            var buffer = Write();
            Assert.That(buffer.Positions, Has.Count.EqualTo(7));
            Assert.That(buffer.UVs.Count(uv => uv == Vector2.One), Is.EqualTo(1));
            Assert.That(() => poly.SetUV(_element.Polys[1].Vertices[2], Vector2.One), Throws.ArgumentException);
            Assert.That(() => poly.SetUV(poly.Vertices[0], new Vector2(float.NaN, 0f)),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void AModelAddsItsElementsToWhatTheBufferHolds()
        {
            CreateGrid(_element, 2, 1);
            _element.Polys[1].Material = 4;
            CreateCube(_model.CreateElement());
            var buffer = new MeshBuffer();
            Assert.That(_model.TryWriteTo(buffer) && _element.TryWriteTo(buffer), Is.True);

            Assert.That(buffer.Positions, Has.Count.EqualTo(6 + 24 + 6));
            Assert.That(buffer.Indices.Keys, Is.EqualTo(new[] { 0, 4 }));
            Assert.That((buffer.Indices[0].Count, buffer.Indices[4].Count), Is.EqualTo((6 + 36 + 6, 12)));
            Assert.That(Measure(buffer).Area, Is.EqualTo(2f + 6f + 2f).Within(1e-5f));

            buffer.Clear();
            Assert.That((buffer.Positions.Count, buffer.Normals.Count, buffer.UVs.Count, buffer.Indices.Count),
                Is.EqualTo((0, 0, 0, 0)));
            Assert.That(() => _model.TryWriteTo(null), Throws.ArgumentNullException);
        }

        // Faces
        [Test]
        public void AConcavePolyIsCoveredExactly()
        {
            var poly = _element.CreatePoly(
                new Vector3(0f, 0f, 0f), new Vector3(0f, 2f, 0f), new Vector3(1f, 2f, 0f),
                new Vector3(1f, 1f, 0f), new Vector3(2f, 1f, 0f), new Vector3(2f, 0f, 0f));
            poly.Edges[0].Split();
            var faces = new List<Face>();

            Assert.That(poly.TryGetFaces(faces), Is.True);
            Assert.That(faces, Has.Count.EqualTo(5));
            Assert.That(Measure(Write()).Area, Is.EqualTo(3f).Within(1e-5f));
        }

        [Test]
        public void AnOutlineThatGoesAroundTwiceIsCrossedToo()
        {
            var star = _element.CreatePoly(Enumerable.Range(0, 5).Select(i =>
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * i * 2f / 5f);
                return new Vector3(sin, cos, 0f);
            }).ToArray());

            Assert.That(star.TryGetFaces(new List<Face>()), Is.False);
            Assert.That(_element.TryWriteTo(new MeshBuffer()), Is.False);
        }

        [Test]
        public void ACrossedPolyLeavesTheBufferAsItWas()
        {
            CreateGrid(_element, 1, 1);
            var crossed = _element.CreatePoly(
                new Vector3(5f, 0f, 0f), new Vector3(8f, 2f, 0f), new Vector3(8f, 0f, 0f), new Vector3(5f, 1f, 0f));
            var buffer = new MeshBuffer();
            Assert.That(_element.TryWriteTo(buffer), Is.False);
            Assert.That(buffer.Positions.Count + buffer.Indices.Count, Is.Zero);

            crossed.Vertices[1].Position = new Vector3(5f, 2f, 0f);
            crossed.Vertices[3].Position = new Vector3(6f, -1f, 0f);
            Assert.That(_element.TryWriteTo(buffer), Is.True);
        }

        // UV
        [Test]
        public void ATextureLiesUprightOnEverySideOfACube()
        {
            CreateCube(_element);
            _element.ProjectUV(2f);

            foreach (var poly in _element.Polys)
            {
                // As seen from its front: right is up x forward, and a floor or a ceiling has +Z as its up.
                var up = MathF.Abs(poly.Normal.Y) > 0.5f ? Vector3.UnitZ : Vector3.UnitY;
                var right = Vector3.Cross(up, -poly.Normal);

                for (int i = 0; i < 4; i++)
                {
                    var position = poly.Vertices[i].Position;
                    var expected = new Vector2(Vector3.Dot(position, right), Vector3.Dot(position, up)) / 2f;
                    Assert.That(Vector2.Distance(poly.UVs[i], expected), Is.LessThan(1e-6f), $"{poly.Normal}");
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
            _element.Polys[1].Dispose();
            GetEdge(grid[0, 0], grid[1, 0]).Split(0.3f);
            _element.Polys[2].Material = 5;
            _element.ProjectUV(1.5f);
            GetEdge(grid[0, 1], grid[1, 1]).IsSmooth = true;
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
            Assert.That(Flatten(restored), Is.EqualTo(Flatten(_element)));
            Assert.That(Flatten(restored.Save()), Is.EqualTo(Flatten(_element.Save())));

            // It can be edited again like the first one.
            var changes = Record(restored.Polys[0]);
            restored.Polys[0].Edges[0].Split();
            restored.Vertices[0].Move(Vector3.UnitX);
            Assert.That(changes, Is.Not.Empty);
            AssertSound(restored);
        }

        [Test]
        public void BrokenDataIsRejected()
        {
            CreateGrid(_element, 2, 1);
            Assert.That(_model.CreateElement(new ElementData()).Vertices, Is.Empty);
            Assert.That(() => _model.CreateElement(null), Throws.ArgumentNullException);

            Rejects(data => data.Positions = null);
            Rejects(data => data.Positions[0] = new Vector3(float.NaN));
            Rejects(data => data.PolyUVs[0] = new Vector2(float.NaN));
            Rejects(data => data.SmoothEdges = new bool[3]);
            Rejects(data => data.Materials = new int[1]);
            Rejects(data => data.Materials[0] = -1);
            Rejects(data => data.PolySizes = new[] { 2, 6 });
            Rejects(data => data.PolySizes = new[] { 4, 5 });
            Rejects(data => data.PolyUVs = new Vector2[7]);
            Rejects(data => data.PolyVertices[0] = 6);
            Rejects(data => data.EdgeVertices[0] = -1);
            Rejects(data => data.PolyVertices[0] = data.PolyVertices[1]);
            Rejects(data => data.EdgeVertices[0] = data.EdgeVertices[1]);
            Rejects(data => Array.Copy(data.EdgeVertices, 2, data.EdgeVertices, 0, 2));
            Rejects(data => Array.Copy(data.PolyVertices, 0, data.PolyVertices, 4, 4));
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
            Assert.That(_element.TryWriteTo(buffer), Is.True);
            return buffer;
        }

        private static string Flatten(ElementData data) => string.Join("|",
            string.Join(",", data.Positions), string.Join(",", data.EdgeVertices), string.Join(",", data.SmoothEdges),
            string.Join(",", data.PolySizes), string.Join(",", data.PolyVertices), string.Join(",", data.PolyUVs),
            string.Join(",", data.Materials));

        private static string Flatten(Element element) => string.Join("|",
            string.Join(",", element.Vertices.Select(vertex => vertex.Position)),
            string.Join(",", element.Edges.Select(edge => (edge.From.Index, edge.To.Index, edge.IsSmooth))),
            string.Join(",", element.Polys.Select(poly => string.Join("-", poly.Vertices.Select(v => v.Index))
                + string.Join("-", poly.Edges.Select(edge => edge.Index))
                + string.Join("-", poly.UVs) + poly.Material)));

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
