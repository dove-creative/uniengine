using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TrafficFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class AvenueStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomEdits(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Add", "Add part", "Split", "Remove", "Move", "Leave", "Line", "Shoulder" },
                history => new Run(seed).Verify(history)), seed);

        // An Avenue with a list of its lanes that is kept by the test alone. Whatever has been edited, both have the
        // same lanes, and the ground looks like the list says.
        private class Run
        {
            // Lanes start and end before this place, or at the end of the line.
            private const float LastPlace = 50f;
            private const float End = float.PositiveInfinity;
            private const int MaxLanes = 9;
            private readonly Avenue _avenue;
            private readonly List<Record> _records = new();
            private readonly List<(Avenue Avenue, Node Node)> _ramps = new();
            private readonly DesignManager _designs = new();
            private readonly BuilderManager _builders;
            private Random _random = new(0);

            // In the order of the Spine.
            private class Record
            {
                public Lane Lane;
                public LaneDirection Direction;
                public float From;
                public float To;
                public float FromSide;
                public float ToSide;
                public float Width;

                public float GetSide(float along, float length) =>
                    ToSide + (FromSide - ToSide) * Fade(along, From, Math.Min(To, length));
            }

            private float Length => _avenue.Spine.Length;

            // For the message of a failure.
            public override string ToString() => string.Join("; ", _records.OrderBy(record => record.ToSide)
                .Select(record => $"{record.Direction} {record.From}..{record.To} at {record.FromSide}..{record.ToSide}"
                    + $" wide {record.Width}")
                .Concat(_ramps.Select(ramp => $"left at {_avenue.Spine.GetPlace(ramp.Node)}")));


            public Run(int seed)
            {
                var (from, to) = (new Vector2(-20f, -11f), new Vector2(41f, 7f));
                _avenue = new Avenue(seed == 0
                    ? CreateLine(from, to)
                    : CreateCurve(from, new Vector2(15f, seed == 1 ? -25f : 22f), to));
                _designs.Add(_avenue);
                _builders = new BuilderManager(new Model(), _designs, 13f);
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                    Change(history[step]);
                    CheckLanes();
                    // Several changes can come together, or only one.
                    if (step % 50 == 7 || step == history.Length - 2) _builders.Update();
                }

                _builders.Update();
                CheckGround();
                if (history.Length % 3 == 0) CheckLikeNew();
            }

            // Changes --------------------
            private void Change(string action)
            {
                var record = _records.Count == 0 ? null : _records[_random.Next(_records.Count)];

                if (action.StartsWith("Add")) Add(action == "Add part");
                else if (action == "Line") MoveLine();
                else if (action == "Shoulder") _avenue.Shoulder = _random.Next(3) * 0.6f;
                else if (record == null) return;
                else if (action == "Split") Split(record);
                else if (action == "Remove") Remove(record);
                else if (action == "Move") Move(record);
                else if (action == "Leave") Leave(record);
            }

            private float Pick(float from, float to) => from + (to - from) * _random.NextSingle();

            // Mostly beside another lane.
            private void Add(bool isPart)
            {
                if (_records.Count == MaxLanes) return;
                var width = _random.Next(4) == 0 ? 2.5f : W;
                var beside = _records.Count == 0 ? null : _records[_random.Next(_records.Count)];
                var side = beside == null || _random.Next(4) == 0
                    ? Pick(-9f, 9f)
                    : beside.ToSide + (beside.Width + width) / 2f * (_random.Next(2) * 2 - 1);
                var (from, to) = isPart
                    ? (_random.Next(3) == 0 ? 0f : Pick(1f, 30f), _random.Next(3) == 0 ? End : Pick(32f, LastPlace))
                    : (0f, End);
                // Where another one ends, a new one can start.
                if (isPart && _random.Next(3) == 0 && beside is { To: < 40f })
                    (from, side) = (beside.To, beside.ToSide);
                var added = new Record
                {
                    Direction = _random.Next(2) == 0 ? F : B,
                    From = from,
                    To = to,
                    FromSide = side,
                    ToSide = isPart && _random.Next(3) == 0 ? side + Pick(-4f, 4f) : side,
                    Width = width,
                };

                Try(added, null, () =>
                {
                    SpinePoint start = (added.From, added.FromSide), end = (Math.Min(added.To, Length), added.ToSide);
                    added.Lane = added.Direction == F
                        ? _avenue.AddLane(start, end, width) : _avenue.AddLane(end, start, width);
                    _records.Add(added);
                });
            }

            // Whether there is room for it, as far as that is clear.
            private void Try(Record changed, Record own, Action edit)
            {
                var gap = _records.Where(record => record != own).Select(record => GetGap(record, changed))
                    .DefaultIfEmpty(1f).Min();
                var blocked = _ramps.Any(ramp => IsBlocking(changed, ramp.Node));
                if (!blocked && _ramps.Any(ramp => IsInTheWay(changed, ramp.Node))) return;
                var before = _records.Count;

                if (gap >= -0.0005f && !blocked) edit();
                else if (gap < -0.002f || blocked) Assert.Throws<InvalidOperationException>(() => edit());
                Assert.That(_records.Count, Is.EqualTo(before).Or.EqualTo(before + 1));
            }

            private float GetGap(Record one, Record other)
            {
                var (from, to) = (Math.Max(one.From, other.From), Math.Min(Math.Min(one.To, other.To), Length));
                if (to <= from) return 1f;
                return Enumerable.Range(0, 200).Select(i => from + (to - from) * i / 199f).Min(along =>
                    MathF.Abs(one.GetSide(along, Length) - other.GetSide(along, Length)))
                    - (one.Width + other.Width) / 2f;
            }

            // A lane that leaves the Avenue has nothing on one of its sides.
            private bool IsBlocking(Record added, Node node)
            {
                var place = _avenue.Spine.GetPlace(node);
                var beside = _records.Append(added).Where(record =>
                    record.From < place.Along && place.Along < Math.Min(record.To, Length))
                    .Select(record => record.GetSide(place.Along, Length)).ToArray();
                return beside.Any(side => side < place.Side - 0.1f) && beside.Any(side => side > place.Side + 0.1f);
            }

            // A lane that lies where another one has left would have an Avenue across it.
            private bool IsInTheWay(Record added, Node node)
            {
                var place = _avenue.Spine.GetPlace(node);
                var isRight = _records.Where(record =>
                    record.From < place.Along && place.Along < Math.Min(record.To, Length))
                    .All(record => record.GetSide(place.Along, Length) < place.Side);
                var (from, to) = (Math.Max(added.From, place.Along), Math.Min(added.To, Length));
                return from < to && new[] { from, to }.Select(along => added.GetSide(along, Length) - place.Side)
                    .Any(side => (isRight ? side : -side) > -(added.Width + W) / 2f);
            }

            private void Split(Record record)
            {
                var place = Pick(2f, LastPlace);
                var isThere = place > record.From + 0.5f && place < Math.Min(record.To, Length) - 0.5f;

                if (!isThere)
                {
                    if (place < record.From || place > record.To)
                        Assert.Throws<ArgumentOutOfRangeException>(() => _avenue.Split(record.Lane, place));
                    return;
                }
                if (record.FromSide != record.ToSide)
                {
                    Assert.Throws<InvalidOperationException>(() => _avenue.Split(record.Lane, place));
                    return;
                }

                var rest = _avenue.Split(record.Lane, place);
                var other = new Record
                {
                    Direction = record.Direction, FromSide = record.FromSide, ToSide = record.ToSide,
                    Width = record.Width, From = place, To = record.To,
                };
                // The returned one lies ahead for its drivers.
                (record.To, other.Lane) = (place, rest);
                if (record.Direction == B) (record.Lane, other.Lane) = (rest, record.Lane);
                _records.Add(other);
            }

            private void Remove(Record record)
            {
                var nodes = new[] { record.Lane.Start, record.Lane.End };
                _avenue.RemoveLane(record.Lane);
                _records.Remove(record);

                // A ramp that only came from this lane stays, but it is an Avenue without a connection.
                foreach (var ramp in _ramps.Where(ramp => nodes.Contains(ramp.Node)).ToArray())
                {
                    ramp.Avenue.Dispose();
                    _ramps.Remove(ramp);
                }
            }

            // The place where a lane begins, along the Spine and to its side.
            private void Move(Record record)
            {
                if (record.From == 0f || _records.Any(other => other != record && other.To == record.From)) return;
                var node = record.Direction == F ? record.Lane.Start : record.Lane.End;
                if (Lane.FindAt(node).Count() > 1) return;

                var moved = new Record
                {
                    Lane = record.Lane, Direction = record.Direction, Width = record.Width,
                    From = Pick(1f, Math.Min(record.To, LastPlace) - 1.5f), To = record.To,
                    FromSide = _random.Next(2) == 0 ? record.ToSide : record.ToSide + Pick(-3f, 3f),
                    ToSide = record.ToSide,
                };
                Try(moved, record, () =>
                {
                    _avenue.MoveNode(node, (moved.From, moved.FromSide));
                    _records[_records.IndexOf(record)] = moved;
                });
            }

            // An outer lane goes on through a Junction in an Avenue of its own, away from this one.
            private void Leave(Record record)
            {
                if (record.To == End || _ramps.Count == 2) return;
                var node = record.Direction == F ? record.Lane.End : record.Lane.Start;
                var (along, side) = (record.To, record.ToSide);
                var beside = _records
                    .Where(other => other != record && other.From < along && along < Math.Min(other.To, Length))
                    .Select(other => other.GetSide(along, Length)).ToArray();
                var isRight = beside.All(other => other < side);
                if (Lane.FindAt(node).Count() > 1 || !isRight && beside.Any(other => other < side)) return;
                // Both do not lie on each other.
                if (_ramps.Any(ramp => _avenue.Spine.GetPlace(ramp.Node).Side > 0f == isRight)) return;
                if (_records.Any(other => other != record && other.From >= along - 0.1f && other.From < Length)) return;

                var way = _avenue.Spine.GetDirection(along);
                var away = GetRight(way) * (isRight ? 1f : -1f);
                var near = node.Position + way * 16f + away * 8f;
                var ramp = new Avenue(CreateLine(near, near + way * 6f + away * 17f), record.Width, record.Direction)
                {
                    Shoulder = _avenue.Shoulder,
                };
                _avenue.Open(SpineSide.End, record.Lane);
                var junction = new Junction();
                if (record.Direction == F) junction.AddLane(record.Lane, ramp.Lanes[0]);
                else junction.AddLane(ramp.Lanes[0], record.Lane);
                _ramps.Add((ramp, node));
                _designs.Add(ramp);
                _designs.Add(junction);
            }

            private void MoveLine()
            {
                var end = (Node)((Segment)_avenue.Spine.Line).To;
                end.Position = new Vector2(41f, 7f) + new Vector2(Pick(-3f, 3f), Pick(-3f, 3f));
            }

            // Checks --------------------
            private void CheckLanes()
            {
                Assert.That(_avenue.Lanes, Is.EquivalentTo(_records.Select(record => record.Lane)));
                Assert.That(_avenue.Spine.IsFit);

                foreach (var record in _records)
                {
                    var (from, to) = record.Direction == F
                        ? (record.Lane.Start, record.Lane.End) : (record.Lane.End, record.Lane.Start);
                    foreach (var (node, along, side) in new[]
                    {
                        (from, record.From, record.FromSide), (to, Math.Min(record.To, Length), record.ToSide),
                    })
                    {
                        var place = _avenue.Spine.GetPlace(node);
                        Assert.That((place.Along, place.Side), Is.EqualTo((along, side)));
                        CheckNear(node.Position, _avenue.Spine.GetPosition(place));
                    }

                    Assert.That((_avenue.GetDirection(record.Lane), record.Lane.Width),
                        Is.EqualTo((record.Direction, record.Width)));
                    CheckNear(record.Lane.Path.Hinges[0].Position, record.Lane.Start.Position);
                    CheckNear(record.Lane.Path.Hinges[^1].Position, record.Lane.End.Position);
                }

                foreach (var (ramp, node) in _ramps)
                    Assert.That((ramp.Lanes.Count, Lane.FindAt(node).Count()), Is.EqualTo((1, 2)));
            }

            private void CheckGround()
            {
                var tiles = _builders.Builders.SelectMany(builder => Tile.Create(builder.Element)).ToArray();
                CheckSeenFromAbove(tiles);
                if (_records.Count == 0)
                {
                    Assert.That(_designs.GetDesign(_avenue), Is.Null);
                    return;
                }

                CheckOutlines();
                CheckWithoutGaps(_designs);
                var widest = 3f * _records.Max(record => record.Width) + 0.1f;
                var ends = _records.SelectMany(record => new[] { record.From, record.To })
                    .Where(place => place > 0f && place < Length).ToArray();

                for (int i = 0; i < 10; i++)
                {
                    // Not on the line that closes a hatching at an end of the Avenue.
                    var along = Pick(0.3f, Length - 0.3f);
                    var gap = ends.Select(place => MathF.Abs(place - along)).DefaultIfEmpty(End).Min();
                    if (gap < 0.3f) continue;
                    var lanes = _records.Where(record => record.From < along && along < record.To)
                        .OrderBy(record => record.GetSide(along, Length)).ToArray();
                    var near = tiles.GetNear(
                        _avenue.Spine.GetPosition((along, -30f)), _avenue.Spine.GetPosition((along, 30f)));
                    CheckInside(near, along, lanes);
                    // Where nothing closes any more, it is clear what lies there.
                    if (gap > widest && _ramps.Count == 0)
                        CheckSection(near, Describe(lanes, along), _avenue.Shoulder,
                            side => _avenue.Spine.GetPosition((along, side)), $"{along} {this}");
                }

                // Vehicles go over from one Avenue to the other on pavement.
                foreach (var (ramp, _) in _ramps)
                    foreach (var hinge in ramp.Lanes[0].Path.Hinges.Skip(1).SkipLast(1))
                        Assert.That(
                            tiles.Look(hinge.Position), Does.Contain(RoadMaterial.Pavement), $"{hinge.Position}");
            }

            // The area does not jump: where one outline ends, the next one only starts after some way, or a lane has
            // left there.
            private void CheckOutlines()
            {
                var shape = new AvenueShape(_avenue);
                foreach (var isLeft in new[] { true, false })
                {
                    var ways = shape.Outlines.Where(outline => outline.IsLeft == isLeft)
                        .Select(outline => (From: outline.Stops[0].Place, To: outline.Stops[^1].Place)).ToArray();
                    foreach (var (before, after) in ways.Zip(ways.Skip(1)))
                        Assert.That(after.From.Along > before.To.Along + 0.001f || _ramps.Any(ramp => MathF.Abs(
                            _avenue.Spine.GetPlace(ramp.Node).Along - after.From.Along) < 0.02f),
                            () => $"{before.To} {after.From} {this}");
                }
            }

            // From the first lane to the last one there is pavement without a hole, and no hatching on a lane.
            private void CheckInside(Tile[] tiles, float along, Record[] lanes)
            {
                if (lanes.Length == 0) return;
                var (first, last) = (lanes[0], lanes[^1]);
                var (from, to) = (
                    first.GetSide(along, Length) - first.Width / 2f, last.GetSide(along, Length) + last.Width / 2f);
                for (float side = from + 0.05f; side < to; side += 0.45f)
                    Assert.That(tiles.Look(_avenue.Spine.GetPosition((along, side))),
                        Does.Contain(RoadMaterial.Pavement), () => $"{along}, {side} {this}");

                foreach (var lane in lanes)
                    foreach (var offset in new[] { -0.3f, 0f, 0.3f })
                    {
                        var side = lane.GetSide(along, Length);
                        Assert.That(tiles.Look(_avenue.Spine.GetPosition((along, side + offset * lane.Width))),
                            Is.EqualTo(new[] { RoadMaterial.Pavement }), () => $"{along}, {side} {this}");
                    }
            }

            private Section Describe(Record[] lanes, float along)
            {
                if (lanes.Length == 0) return new Section(0f);
                var parts = new List<(char, float)>();
                var place = lanes[0].GetSide(along, Length) - lanes[0].Width / 2f;
                var left = place;

                foreach (var lane in lanes)
                {
                    var side = lane.GetSide(along, Length) - lane.Width / 2f;
                    if (side - place > 0.001f) parts.Add(('#', side - place));
                    parts.Add((lane.Direction == F ? 'F' : 'B', lane.Width));
                    place = side + lane.Width;
                }

                return new Section(left, parts.ToArray());
            }

            // Only what has changed is built again, and it looks like everything was made now.
            private void CheckLikeNew()
            {
                var designs = new DesignManager();
                designs.Add(_avenue);
                foreach (var (ramp, node) in _ramps)
                {
                    designs.Add(ramp);
                    designs.Add(Lane.FindAt(node).Single(lane => lane.Junction != null).Junction);
                }
                using var other = new BuilderManager(new Model(), designs, _builders.Size);
                other.Update();

                var (own, others) = (Describe(_builders), Describe(other));
                Assert.That(own.Keys, Is.EquivalentTo(others.Keys));
                foreach (var region in own.Keys) Assert.That(own[region], Is.EqualTo(others[region]), $"{region}");

                static Dictionary<(float, float), string[]> Describe(BuilderManager manager) => manager.Builders
                    .ToDictionary(builder => (builder.Left, builder.Bottom),
                        builder => StructureFixture.Describe(builder.Element));
            }
        }
    }
}
