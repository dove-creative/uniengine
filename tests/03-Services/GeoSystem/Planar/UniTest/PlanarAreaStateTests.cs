using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.AreaFixture;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemPlanar")]
    [Category("PlanarArea")]
    public class PlanarAreaStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomAreas(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Bar", "Bow", "Any", "Beside", "Again", "Remove" },
                history => new Run().Verify(history)), seed);

        // Areas come and go. At any place the mesh has one triangle when some of them goes around it and otherwise
        // none, and beside each edge it is known whether it is free.
        private class Run
        {
            private const int MaxAreas = 9;
            private const float Reach = 20f;
            private readonly List<Vector2[]> _outlines = new();
            private Random _random = new(0);


            public override string ToString() =>
                string.Join("; ", _outlines.Select(outline => string.Join(" ", outline)));

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                    Change(history[step]);
                }

                var areas = _outlines.Select(CreateArea).ToArray();
                CheckGround(areas);
                CheckEdges(areas);
            }

            // Changes --------------------
            private float Pick(float from, float to) => from + (to - from) * _random.NextSingle();
            private Vector2 PickPlace() => new(Pick(-Reach, Reach), Pick(-Reach, Reach));

            private void Change(string action)
            {
                if (action == "Remove" || _outlines.Count == MaxAreas)
                {
                    if (_outlines.Count > 0) _outlines.RemoveAt(_random.Next(_outlines.Count));
                    return;
                }

                var other = _outlines.Count == 0 ? null : _outlines[_random.Next(_outlines.Count)];
                Add(action switch
                {
                    "Bow" => CreateBar(PickPlace(), PickPlace(), Pick(-0.4f, 0.4f), _random.Next(2, 25)),
                    // Only a few corners, which do not cross each other.
                    "Any" => CreateStar(PickPlace(), _random.Next(3, 9)),
                    // From a part of a side to somewhere else, so that both have it in common.
                    "Beside" when other != null => CreateBeside(other),
                    // The same one, moved by next to nothing.
                    "Again" when other != null => other
                        .Select(corner => corner + new Vector2(Pick(-1e-4f, 1e-4f), Pick(-1e-4f, 1e-4f))).ToArray(),
                    _ => CreateBar(PickPlace(), PickPlace(), 0f, 1),
                });
            }

            private void Add(Vector2[] outline)
            {
                var area = outline.Select((corner, i) =>
                {
                    var next = outline[(i + 1) % outline.Length];
                    return (double)corner.X * next.Y - (double)corner.Y * next.X;
                }).Sum();
                if (Math.Abs(area) < 0.5d) return;
                _outlines.Add(area < 0d ? outline.Reverse().ToArray() : outline);
            }

            private Vector2[] CreateBar(Vector2 from, Vector2 to, float bend, int parts)
            {
                var (way, width) = (to - from, Pick(0.3f, 4f));
                var corner = (from + to) / 2f + new Vector2(-way.Y, way.X) * bend;
                var middle = Enumerable.Range(0, parts + 1).Select(i => i / (float)parts).Select(rate =>
                    Vector2.Lerp(Vector2.Lerp(from, corner, rate), Vector2.Lerp(corner, to, rate), rate)).ToArray();
                var sides = middle.Select((place, i) =>
                {
                    var along = Vector2.Normalize(
                        middle[Math.Min(i + 1, parts)] - middle[Math.Max(i - 1, 0)]);
                    return new Vector2(along.Y, -along.X) * width / 2f;
                }).ToArray();
                return middle.Zip(sides, (place, side) => place + side)
                    .Concat(middle.Zip(sides, (place, side) => place - side).Reverse()).ToArray();
            }

            private Vector2[] CreateStar(Vector2 middle, int corners) => Enumerable.Range(0, corners).Select(i =>
            {
                var (sine, cosine) = MathF.SinCos((i + Pick(0f, 0.8f)) * MathF.PI * 2f / corners);
                return middle + new Vector2(cosine, sine) * Pick(1f, 9f);
            }).ToArray();

            private Vector2[] CreateBeside(Vector2[] other)
            {
                var side = _random.Next(other.Length);
                var (from, to) = (other[side], other[(side + 1) % other.Length]);
                var (start, end) = _random.Next(2) == 0 ? (0f, 1f) : (Pick(0f, 0.4f), Pick(0.6f, 1f));
                return new[] { Vector2.Lerp(to, from, start), Vector2.Lerp(to, from, end), PickPlace() };
            }

            // Checks --------------------
            // In squares of any size, whose border does not lie on a side.
            private void CheckGround(Area[] areas)
            {
                var size = _random.Next(3) switch { 0 => 9.13f, 1 => 21.7f, _ => 100f };
                var count = (int)MathF.Ceiling(Reach * 2f / size) + 1;
                var last = new Dictionary<(int, int), AreaMesh>();

                for (int x = -count; x < count; x++)
                    for (int y = -count; y < count; y++)
                    {
                        var (min, max) = (new Vector2(x, y) * size, new Vector2(x + 1, y + 1) * size);
                        if (!areas.Any(area => area.Min.X < max.X && area.Min.Y < max.Y
                            && area.Max.X > min.X && area.Max.Y > min.Y)) continue;
                        var mesh = last[(x, y)] = Area.Unite(areas, min, max);
                        CheckMesh(mesh);

                        for (int i = 0; i < 25; i++)
                        {
                            var place = min + new Vector2(_random.NextSingle(), _random.NextSingle()) * size;
                            if (_outlines.Min(outline => GetDistance(outline, place)) < 0.005f
                                || mesh.Triangles.Any(each => GetDistance(mesh.GetCorners(each), place) < 1e-4f))
                                continue;
                            Assert.That(mesh.CountTriangles(place), Is.EqualTo(IsThere(place) ? 1 : 0),
                                () => $"{place} in {min}..{max}: {this}");
                        }

                        CompareWith(x - 1, y, position => position.X == min.X);
                        CompareWith(x, y - 1, position => position.Y == min.Y);

                        // Something as small as a step of the grid can be lost next to a corner.
                        void CompareWith(int left, int bottom, Func<Vector2, bool> isOnBorder)
                        {
                            if (!last.TryGetValue((left, bottom), out var other)) return;
                            var (own, others) = (FindParts(mesh), FindParts(other));
                            Assert.That(own.Length, Is.EqualTo(others.Length), () => $"{min}..{max}: {this}");
                            foreach (var (one, part) in own.Zip(others))
                                Assert.That(Math.Max(Vector2.Distance(one.From, part.From),
                                    Vector2.Distance(one.To, part.To)), Is.LessThan(0.001f), () => $"{one} {part}");

                            (Vector2 From, Vector2 To)[] FindParts(AreaMesh each) => each.FindCovered(isOnBorder)
                                .Where(part => Vector2.Distance(part.From, part.To) > 0.005f).ToArray();
                        }
                    }
            }

            private bool IsThere(Vector2 place) => _outlines.Any(outline => CountTurns(outline, place) > 0);

            private void CheckEdges(Area[] areas)
            {
                foreach (var (area, own) in areas.Zip(_outlines))
                {
                    var others = _outlines.Where(outline => outline != own).ToArray();
                    foreach (var side in area.Outline.GroupJoin(
                        area.FindFreeEdges(areas), segment => segment, edge => edge.Segment, (segment, free) =>
                            (Segment: segment, Free: free.ToArray())))
                        for (int i = 0; i < 3; i++)
                        {
                            var distance = side.Segment.Length * _random.NextSingle();
                            // Near to another side it is not clear, and very short parts are left out.
                            var answers = new[] { distance - 0.03f, distance, distance + 0.03f }
                                .Select(each => IsCovered(side.Segment, each, others)).Distinct().ToArray();
                            if (answers.Length > 1 || answers[0] == null) continue;

                            Assert.That(side.Free.Any(edge => edge.From <= distance && distance <= edge.To),
                                Is.EqualTo(answers[0] == false),
                                () => $"{distance} of {string.Join(" ", own)}: {this}");
                        }
                }
            }

            // Whether the ground right beside a side is there. Null where that is not clear.
            private static bool? IsCovered(
                IReadOnlySegment<Vector2, float> segment, float distance, IReadOnlyList<Vector2[]> others)
            {
                distance = Math.Clamp(distance, 0f, segment.Length);
                Assert.That(segment.TryGetPosition(new Location(distance), out var place));
                var way = Vector2.Normalize(segment.Hinges[1].Position - segment.Hinges[0].Position);
                var beside = place + new Vector2(way.Y, -way.X) * 0.02f;
                if (others.Any(outline => GetDistance(outline, beside) < 0.005f)) return null;
                return others.Any(outline => CountTurns(outline, beside) > 0);
            }
        }
    }
}
