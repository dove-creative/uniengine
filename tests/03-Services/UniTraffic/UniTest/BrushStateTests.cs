using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.BrushHand;
using static BlackThunder.UniEngine.Tests.TrafficFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class BrushStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomStrokes(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Draw", "Draw on", "Join", "Divide", "Divide on", "Lift", "Template", "Move", "Erase" },
                history => new Run(seed).Verify(history)), seed);

        // Roads between points, in a list that is kept by the test alone. It says which point is taken, how much each
        // road gives to a Junction, and which lanes go on into each other.
        private class Run
        {
            // Internal --------------------
            private const int MaxRoads = 14;
            private static readonly Template[] _templates =
            {
                TwoWay, Wide, OneWay,
                new(0f, new LaneData(-1.5f, B, W), new LaneData(1.5f, F, W), new LaneData(4.5f, F, W)),
            };
            private readonly int _seed;
            private readonly BrushHand _hand = new(TwoWay);
            private readonly List<Record> _records = new();
            private Spot _anchor;
            private Random _random = new(0);

            private class Spot
            {
                public Node Node;
                public Vector2 Position;
            }

            private class Record
            {
                public Avenue Road;
                public Spot From;
                public Spot To;
                public Template Template;
                public Vector2 Way => To.Position - From.Position;

                public bool Has(Spot spot) => From == spot || To == spot;
                public Vector2 GetNearest(Vector2 place) => From.Position + Way
                    * Math.Clamp(Vector2.Dot(place - From.Position, Way) / Way.LengthSquared(), 0f, 1f);
            }

            // A road as someone sees it who stands at a point and looks along it.
            private class End
            {
                public Record Record;
                public Vector2 Way;
                // The sides of the lanes to the right, and whether vehicles drive away on them.
                public (float Side, bool IsLeaving, float Width)[] Lanes;
                public float Left => Lanes.Max(lane => lane.Width / 2f - lane.Side) + Record.Template.Shoulder;
                public float Right => Lanes.Max(lane => lane.Width / 2f + lane.Side) + Record.Template.Shoulder;
                public double Angle => Math.Atan2(Way.Y, Way.X) * 180d / Math.PI;
                public AvenueEnd Avenue(Spot spot) =>
                    Record.Road.GetEnd(Record.From == spot ? SpineSide.Start : SpineSide.End);

                public End(Record record, Spot spot)
                {
                    var sign = record.From == spot ? 1f : -1f;
                    (Record, Way) = (record, Vector2.Normalize(record.Way) * sign);
                    Lanes = record.Template.Lanes.Select(lane =>
                        (lane.DeltaPosition * sign, (lane.Direction == F) == (sign > 0f), lane.Width)).ToArray();
                }
            }

            private class Meeting
            {
                public End[] Ends;
                public double[] Cuts;
                public bool IsDirect;
                public bool IsNarrow;
                public bool LeadsOn = true;
                public double Remainder;
            }


            // Content --------------------
            public Run(int seed) => _seed = seed;

            // The runner gives each longer history again, so that only the last step has to be checked.
            public void Verify(string[] history)
            {
                var changed = Array.Empty<Spot>();
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(_seed * 104729 + step * 7919 + history[step].Sum(letter => letter));
                    changed = Change(history[step]);
                }

                CheckRoads();
                var checkedJunctions = 0;
                foreach (var spot in _records.SelectMany(record => new[] { record.From, record.To }).Distinct())
                    if (CheckPoint(spot) != null) checkedJunctions++;
                Assert.That(_hand.Junctions.Length, Is.EqualTo(checkedJunctions));

                // Two roads that only cross each other are none of its business.
                foreach (var spot in changed.Where(spot => FindAt(_records, spot).Any()))
                {
                    var junction = FindJunction(spot);
                    var roads = FindAt(_records, spot).Where(record => !Meet(_records, spot).IsNarrow
                        || junction?.Ends.Any(end => end.Avenue == record.Road) == true)
                        .Select(record => record.Road).ToArray();
                    if (roads.Length > 0) CheckGround(roads,
                        junction == null ? Array.Empty<Junction>() : new[] { junction });
                }
            }

            // Changes --------------------
            // Returns the points at which something may have changed.
            private Spot[] Change(string action)
            {
                var nothing = Array.Empty<Spot>();
                var spots = _records.SelectMany(record => new[] { record.From, record.To }).Distinct().ToArray();
                var spot = spots.Length == 0 ? null : spots[_random.Next(spots.Length)];
                var record = _records.Count == 0 ? null : _records[_random.Next(_records.Count)];

                if (action.StartsWith("Draw")) return Click(null, null, PickPlace(action == "Draw on"));
                if (action == "Join") return spot == null ? nothing : Click(spot, null, spot.Position);
                if (action.StartsWith("Divide"))
                    return record == null ? nothing : Click(null, record, PickPlace(record, action == "Divide on"));
                if (action == "Move") return spot == null ? nothing : Move(spot);
                if (action == "Erase") return record == null ? nothing : Erase(record);

                if (action == "Template") _hand.Brush.Template = _templates[_random.Next(_templates.Length)];
                else if (action == "Lift")
                {
                    _hand.Lift();
                    _anchor = null;
                }

                return nothing;
            }

            private float Pick(float from, float to) => from + (to - from) * _random.NextSingle();

            // Mostly ahead of the road that ends at the last point.
            private Vector2 PickPlace(bool isAhead)
            {
                if (_anchor == null) return new Vector2(Pick(-100f, 100f), Pick(-100f, 100f));
                var before = FindAt(_records, _anchor).FirstOrDefault();
                var way = !isAhead || before == null ? Vector2.UnitX : before.Way * (before.To == _anchor ? 1f : -1f);
                var turn = isAhead && before != null ? Pick(-2.7f, 2.7f) : Pick(-MathF.PI, MathF.PI);
                if (isAhead && _random.Next(4) == 0) turn = Pick(-0.15f, 0.15f);
                var length = _random.Next(8) == 0 ? Pick(0.05f, 2f) : Pick(10f, 60f);

                return _anchor.Position + Vector2.Transform(
                    Vector2.Normalize(way) * length, Matrix3x2.CreateRotation(turn));
            }

            // Beside a road, and mostly near to the last point.
            private Vector2 PickPlace(Record record, bool isNear)
            {
                var place = isNear && _anchor != null && !record.Has(_anchor)
                    ? record.GetNearest(_anchor.Position) : record.From.Position + record.Way * Pick(0f, 1f);
                return place + GetRight(record.Way) * Pick(-3f, 3f);
            }

            private Spot[] Click(Spot spot, Record on, Vector2 place)
            {
                // The end of a road is the point there.
                var end = on == null ? null : new[] { on.From, on.To }
                    .FirstOrDefault(each => Vector2.Distance(each.Position, on.GetNearest(place)) <= 0.001f);
                if (end != null) return Click(end, null, end.Position);

                var target = spot ?? new Spot { Position = on?.GetNearest(place) ?? place };
                var added = new Record { From = _anchor, To = target, Template = _hand.Brush.Template };
                var after = _records.ToList();
                if (on != null) Divide(after, on, target);
                if (_anchor != null) after.Add(added);
                // The first point only counts when it splits a road.
                var canDraw = _anchor == null
                    ? on == null ? true : Fits(after, target)
                    : target == _anchor || !new[] { _anchor, target }.All(each => Meet(after, each).LeadsOn) ? false
                    : Fits(after, _anchor, target);
                var isDone = spot != null ? _hand.Click(spot.Node)
                    : on != null ? _hand.Click(on.Road, place.X, place.Y) : _hand.Click(place.X, place.Y);

                Assert.That(isDone, Is.EqualTo(canDraw ?? _hand.CanDraw));
                Assert.That(_hand.CanDraw, Is.EqualTo(isDone));
                if (!isDone) return Array.Empty<Spot>();
                target.Node ??= _hand.Points[^1];
                CheckNear(target.Node.Position, target.Position);
                target.Position = target.Node.Position;
                var drawn = _hand.Roads.Count;
                if (_anchor != null) added.Road = _hand.Roads[--drawn];
                // The list had copies of the divided ones.
                if (on != null) Divide(_records, on, target).Road = _hand.Roads[--drawn];
                if (_anchor != null) _records.Add(added);
                _anchor = target;
                var ends = _records.Where(record => record.Has(added.To) || record.Has(added.From))
                    .SelectMany(record => new[] { record.From, record.To }).ToArray();
                var erased = _records.Count > MaxRoads ? Erase(_records[0]) : Array.Empty<Spot>();
                return ends.Concat(erased).Distinct().ToArray();
            }

            // Both halves are of the same kind. The first one stays the same road.
            private Record Divide(List<Record> records, Record record, Spot spot)
            {
                var rest = new Record { From = spot, To = record.To, Template = record.Template };
                if (records == _records) record.To = spot;
                else records[records.IndexOf(record)] =
                    new Record { From = record.From, To = spot, Template = record.Template };
                records.Add(rest);
                return rest;
            }

            private Spot[] Move(Spot spot)
            {
                var (before, place) = (spot.Position, spot.Position + new Vector2(Pick(-12f, 12f), Pick(-12f, 12f)));
                var isDone = _hand.Brush.Editor.TryMove(spot.Node, place);
                Assert.That(spot.Node.Position, Is.EqualTo(isDone ? place : before));

                spot.Position = place;
                var spots = FindAt(_records, spot).SelectMany(record => new[] { record.From, record.To })
                    .Distinct().ToArray();
                Assert.That(isDone, Is.EqualTo(Fits(_records, spots) ?? isDone));
                if (!isDone) spot.Position = before;

                return isDone ? spots : Array.Empty<Spot>();
            }

            private Spot[] Erase(Record record)
            {
                _records.Remove(record);
                _hand.Erase(record.Road);
                return new[] { record.From, record.To };
            }

            // Rules --------------------
            private static Record[] FindAt(List<Record> records, Spot spot) =>
                records.Where(record => record.Has(spot)).ToArray();

            // Whether all roads at some points are long enough. Null where some lie so near to each other that it depends
            // on where they part.
            private static bool? Fits(List<Record> records, params Spot[] spots)
            {
                var others = records.Where(record => spots.Any(record.Has)).ToArray();
                if (others.SelectMany(record => new[] { record.From, record.To })
                    .Any(spot => Meet(records, spot).IsNarrow)) return null;
                return others.All(record =>
                {
                    var meetings = new[] { Meet(records, record.From), Meet(records, record.To) };
                    return record.Way.Length() - meetings.Sum(meeting =>
                            meeting.Cuts[Array.FindIndex(meeting.Ends, end => end.Record == record)])
                        >= Math.Max(1d, meetings.Max(meeting => meeting.Remainder));
                });
            }

            private static Meeting Meet(List<Record> records, Spot spot)
            {
                var ends = FindAt(records, spot).Select(record => new End(record, spot)).ToArray();
                var meeting = new Meeting { Ends = ends, Cuts = new double[ends.Length] };
                if (ends.Length < 2) return meeting;

                meeting.LeadsOn = ends.All(end => ends.Any(other => other != end
                    && (end.Lanes.Any(lane => lane.IsLeaving) && other.Lanes.Any(lane => !lane.IsLeaving)
                        || end.Lanes.Any(lane => !lane.IsLeaving) && other.Lanes.Any(lane => lane.IsLeaving))));
                Array.Fill(meeting.Cuts, 1d);
                var order = Enumerable.Range(0, ends.Length).OrderBy(i => ends[i].Angle).ToArray();
                var angles = order.Select((_, i) => (order[i], order[(i + 1) % order.Length]))
                    .Select(pair => (Own: pair.Item1, Next: pair.Item2,
                        Angle: (ends[pair.Item2].Angle - ends[pair.Item1].Angle + 720d) % 360d)).ToArray();
                meeting.IsNarrow = angles.Any(each => Math.Min(each.Angle, 360d - each.Angle) < 30.06d);

                if (ends.Length == 2)
                {
                    var turn = Math.Abs(180d - angles[0].Angle);
                    if (turn < 5d && FindCommon(ends[0], ends[1]) > 0)
                    {
                        meeting.IsDirect = true;
                        meeting.Remainder = 4d * Math.Sin(turn * Math.PI / 180d)
                            * ends.Max(end => Math.Max(end.Left, end.Right));
                        Array.Clear(meeting.Cuts);
                        return meeting;
                    }
                }

                foreach (var (own, next, angle) in angles)
                {
                    var (ownCut, nextCut) = FindCorner(ends[own], ends[next], angle);
                    meeting.Cuts[own] = Math.Max(meeting.Cuts[own], ownCut);
                    meeting.Cuts[next] = Math.Max(meeting.Cuts[next], nextCut);
                }

                return meeting;
            }

            // The left edge of one road meets the right edge of the next one, and from there on the corner is round.
            private static (double, double) FindCorner(End own, End next, double angle)
            {
                var (one, other) = ((double)own.Left, (double)next.Right);
                var step = 1.5d * Math.Abs(one - other);
                var straight = step * Math.Max(0d, -Math.Cos(angle * Math.PI / 180d));
                if (angle >= 180d) return (straight, straight);

                var half = Math.Tan(angle * Math.PI / 360d);
                var round = 5d * Math.Min(1d, 1d / half);
                var most = Math.Max(one, other) / half + step;
                // Both edges as a place and a direction.
                var (x, y) = (-own.Way.Y * one - next.Way.Y * other, own.Way.X * one + next.Way.X * other);
                var cross = (double)own.Way.X * next.Way.Y - (double)own.Way.Y * next.Way.X;
                var ownWay = (next.Way.X * y - next.Way.Y * x) / cross;
                var nextWay = (own.Way.X * y - own.Way.Y * x) / cross;

                return (Math.Max(straight, Math.Min(ownWay, most) + round),
                    Math.Max(straight, Math.Min(nextWay, most) + round));
            }

            private static int FindCommon(End one, End other) => one.Lanes.Count(lane => other.Lanes.Any(each =>
                each.Side == -lane.Side && each.IsLeaving != lane.IsLeaving && each.Width == lane.Width));

            // Checks --------------------
            private void CheckRoads()
            {
                Assert.That(_hand.Roads, Is.EquivalentTo(_records.Select(record => record.Road)));
                Assert.That(_hand.Brush.Creator.AnchorNode, Is.SameAs(_anchor?.Node));

                foreach (var record in _records)
                {
                    var road = record.Road;
                    Assert.That((GetLine(road).From, GetLine(road).To),
                        Is.EqualTo((record.From.Node, record.To.Node)));
                    Assert.That(road.Shoulder, Is.EqualTo(record.Template.Shoulder));
                    Assert.That(road.Lanes.Select(lane => (road.GetWay(lane).From, road.GetWay(lane).To,
                            road.GetDirection(lane), lane.Width)),
                        Is.EqualTo(record.Template.Lanes.Select(lane => (new SpinePoint(0f, lane.DeltaPosition),
                            new SpinePoint(road.Spine.Length, lane.DeltaPosition), lane.Direction, lane.Width))));
                    foreach (var lane in road.Lanes)
                        Assert.That((lane.Path.Hinges[0].Position, lane.Path.Hinges[^1].Position),
                            Is.EqualTo((lane.Start.Position, lane.End.Position)));
                }
            }

            private Junction FindJunction(Spot spot) => _hand.Junctions.SingleOrDefault(junction =>
                junction.Ends.Any(end => FindAt(_records, spot).Any(record =>
                    end == new End(record, spot).Avenue(spot))));

            // Returns the Junction there.
            private Junction CheckPoint(Spot spot)
            {
                var meeting = Meet(_records, spot);
                var junction = FindJunction(spot);
                if (meeting.IsNarrow)
                {
                    // Nobody turns back, and a road that does not go on ends at the point.
                    foreach (var end in meeting.Ends.Where(end => junction?.Ends.Contains(end.Avenue(spot)) != true))
                    {
                        var (start, last) = GetCuts(end.Record.Road);
                        Assert.That(end.Record.From == spot ? start : last, Is.EqualTo(0f).Within(0.01f));
                    }
                    foreach (var lane in junction?.Lanes ?? Array.Empty<Lane>())
                    {
                        var (from, to) = (Find(lane.Previous[0].Avenue), Find(lane.Next[0].Avenue));
                        Assert.That(Vector2.Dot(from.Way, to.Way), Is.LessThan(0.87f));
                    }
                    return junction;

                    End Find(Avenue road) => meeting.Ends.Single(end => end.Record.Road == road);
                }

                foreach (var (end, cut) in meeting.Ends.Zip(meeting.Cuts))
                {
                    var road = end.Record.Road;
                    var (start, last) = GetCuts(road);
                    var found = end.Record.From == spot ? start : last;
                    // Where a road was erased, the other ones can be too short for the whole corner.
                    if (found < cut - 0.01d) Assert.That(found < 0.01f || road.Spine.Length < 1.01f, Is.True);
                    else Assert.That(found, Is.EqualTo(cut).Within(0.01d));
                }

                if (meeting.Ends.Length < 2 || meeting.IsDirect)
                {
                    Assert.That(junction, Is.Null);
                    var roads = meeting.Ends.Select(end => end.Record.Road).ToArray();
                    var links = roads.SelectMany(road => road.Lanes).Sum(lane =>
                        lane.Next.Count(next => next.Avenue != lane.Avenue && roads.Contains(next.Avenue)));
                    Assert.That(links,
                        Is.EqualTo(meeting.IsDirect ? FindCommon(meeting.Ends[0], meeting.Ends[1]) : 0));
                    return null;
                }

                // As if the lanes were connected now for the first time.
                var ends = meeting.Ends.Select(end => end.Avenue(spot)).ToArray();
                var fresh = new Junction();
                if (ends.Length == 2) fresh.Through = (ends[0], ends[1]);
                fresh.ConnectLanes(ends);
                Assert.That(junction?.Lanes.Select(lane => (lane.Start, lane.End)) ?? Array.Empty<(Node, Node)>(),
                    Is.EquivalentTo(fresh.Lanes.Select(lane => (lane.Start, lane.End))));
                fresh.Dispose();

                // Around a bend each lane goes on into the one at the same place, counted from the right.
                if (ends.Length == 2)
                    foreach (var (from, to) in new[] { (ends[0], ends[1]), (ends[1], ends[0]) })
                        for (int i = 0; i < from.Inbound.Count && to.Outbound.Count > 0; i++)
                            Assert.That(FindNext(from.Inbound[i]),
                                Is.EqualTo(new[] { to.Outbound[Math.Min(i, to.Outbound.Count - 1)] }));
                return junction;
            }
        }
    }
}
