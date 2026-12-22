using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.RoadMeshFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class RoadMeshStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomRoads(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => new[] { "Cover", "Insert", "Drop", "Turn" }, history =>
            {
                using var run = new Run(seed);
                run.Verify(history);
            }), seed);

        // However a road was edited and wherever its baseline went, the meshes lie where the table says.
        private class Run : IDisposable
        {
            private const float Width = 3f;
            private const LaneDirection F = LaneDirection.Forward;
            private const LaneDirection B = LaneDirection.Backward;
            private readonly Model _model = new();
            private readonly Road _road;
            private readonly Segment _baseline;
            private Random _random = new(0);


            // A straight baseline, one that bends to the left, and one that bends to the right.
            public Run(int seed)
            {
                var (pivot, lanes) = seed switch
                {
                    0 => (new Pivot(2), new[] { B, B, F, F }),
                    1 => (new Pivot(0), new[] { F, F, F }),
                    _ => (new Pivot(1, 0.5f), new[] { B, F, F }),
                };

                var bend = seed switch { 0 => 0f, 1 => 20f, _ => -20f };
                _baseline = new Segment(
                    new Node(), new Node(new Vector2(80f, 0f)), new QuadraticBezierShaper().CreateEntry());
                _baseline.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.5f;
                _baseline.ShaperEntry.Handles.Add(new ControlHandle(new Vector2(40f, bend)));
                _road = new Road(_baseline.Length, Width, pivot, lanes);
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                    if (history[step] == "Turn") Turn();
                    else Edit(history[step]);
                }

                using var mesh = new RoadMesh(_model, _road, _baseline);
                Check(mesh);

                // It follows the baseline to another place.
                using (mesh.Structure.Edit()) Turn();
                Check(mesh);
            }

            // Most edits find no room on a road that is full already, and it stays as it is.
            private void Edit(string action)
            {
                var row = _road.Rows[_random.Next(_road.Rows.Count)];
                var cells = row.Cells.Where(cell => cell.Slant == null).ToArray();
                var cell = cells[_random.Next(cells.Length)];
                var transition = 4f + 5f * _random.NextSingle();
                var from = cell.From + (cell.To - cell.From) * _random.NextSingle();
                var to = from + 2f * transition + 30f * _random.NextSingle();
                var (start, end) = (PickCap(), PickCap());

                try
                {
                    if (action == "Cover") _road.Cover(row.Index, from, to, transition, start, end);
                    else if (action == "Insert") _road.Insert(row.Index, from, to, transition, start, end);
                    else _road.Drop(row.Index, from, transition, start);
                }
                catch (InvalidOperationException) { }
            }

            private Cap PickCap() => _random.Next(2) == 0 ? Cap.Smooth : Cap.Linear;

            // Turns and moves the whole baseline, which keeps its length.
            private void Turn()
            {
                var (sine, cosine) = MathF.SinCos(_random.NextSingle() * MathF.PI * 2f);
                var (from, to) = ((Node)_baseline.From, (Node)_baseline.To);
                var center = from.Position;
                var shift = new Vector2(_random.NextSingle(), _random.NextSingle()) * 10f;
                var handle = _baseline.ShaperEntry.Handles[0];
                (to.Position, handle.Position) = (Move(to.Position), Move(handle.Position));
                from.Position = Move(center);

                Vector2 Move(Vector2 position)
                {
                    var way = position - center;
                    return shift + new Vector2(way.X * cosine - way.Y * sine, way.X * sine + way.Y * cosine);
                }
            }

            private void Check(RoadMesh mesh)
            {
                // Around a cut the lines have corners, and their ends are as wide as they are.
                var cuts = _road.Borders.SelectMany(border => new[] { border.From, border.To }).ToHashSet();
                var distances = Enumerable.Range(0, 12).Select(_ => _random.NextSingle() * _road.Length)
                    .Where(distance => cuts.All(cut => Math.Abs(cut - distance) > 0.3f)).ToArray();
                CheckLikeTable(mesh, GetPlace, distances);
                CheckSeenFromAbove(mesh);
                Assert.That(mesh.Structure.Model.Elements, Is.EquivalentTo(GetElements(mesh)));
            }

            private Vector2 GetPlace(float distance, float side)
            {
                Assert.That(_baseline.TryGetTransform(new Location(distance), out Transform2D place));
                var (sine, cosine) = MathF.SinCos(place.Rotation * MathF.PI / 180f);
                return place.Position + new Vector2(sine, -cosine) * side;
            }

            public void Dispose()
            {
                _model.Dispose();
                _baseline.Dispose();
            }
        }
    }
}
