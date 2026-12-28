using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TrafficFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    // Points at the ground, at a point or at a road that is there already, and draws with a Brush.
    internal class BrushHand
    {
        // Front --------------------
        public Brush Brush { get; }
        // The rest of a divided road comes behind all that were there, and before the new one.
        public List<Avenue> Roads { get; } = new();
        // In the order in which they were put.
        public List<Node> Points { get; } = new();
        // Those that the Brush has not disposed.
        public Junction[] Junctions => _junctions.Where(junction => !junction.IsDisposed).ToArray();
        // What the Brush said before the last click.
        public bool CanDraw { get; private set; }

        // Internal
        private readonly List<Junction> _junctions = new();
        private Detection<Vector2> _detection;

        // Templates
        public static readonly Template TwoWay = new(1f, new LaneData(-1.5f, B, W), new LaneData(1.5f, F, W));
        public static readonly Template Wide = new(1f,
            new LaneData(-4.5f, B, W), new LaneData(-1.5f, B, W), new LaneData(1.5f, F, W), new LaneData(4.5f, F, W));
        public static readonly Template OneWay = new(0.5f, new LaneData(0f, F, W));


        // Content --------------------
        public BrushHand(Template template)
        {
            Brush = new Brush(template, () => _detection);
            Brush.Editor.Drawn += Roads.Add;
            Brush.Editor.Erased += road => Roads.Remove(road);
            Brush.Editor.Joined += junction =>
            {
                Assert.That(junction.Ends.Select(end => end.Avenue), Is.SubsetOf(Roads));
                _junctions.Add(junction);
            };
            Brush.Creator.Created += creation =>
            {
                if (creation.IsNewNode) Points.Add((Node)creation.Node);
            };
            Brush.Creator.Begin();
        }

        // Drawing --------------------
        // The answer is known before the click. Only the first point is taken anyway, unless a road has to be split for
        // it.
        public bool Click(float x, float y) => Click(new Detection<Vector2>(new Vector2(x, y)));
        public bool Click(Node point) => Click(new Detection<Vector2>(point.Position, point));
        // The place can also lie beside the line of the road.
        public bool Click(Avenue road, float x, float y) =>
            Click(new Detection<Vector2>(new Vector2(x, y), segment: GetLine(road)));
        private bool Click(Detection<Vector2> detection)
        {
            _detection = detection;
            Brush.Creator.Update();
            // A road that branches off splits the other one, unless it does so at an end of it.
            var isPicked = Brush.Lanes != null;
            var isSplit = Brush.Lanes is { } lanes && lanes.Along != 0f && lanes.Along != lanes.Avenue.Spine.Length;
            var isFirst = Brush.Creator.AnchorNode == null && !isPicked;
            var (points, roads) = (Points.Count, Roads.Count);
            CanDraw = Brush.CanDraw;
            var isDone = Brush.Creator.TryConfirm(out var creation);

            var isOnRoad = detection.Segment != null;
            Assert.That(isDone, Is.EqualTo(isFirst && !isOnRoad || CanDraw));
            Assert.That(Points.Count - points, Is.EqualTo(isDone && creation.IsNewNode ? 1 : 0));
            Assert.That(Roads.Count - roads, Is.EqualTo(!isDone ? 0
                : (creation.Segment != null ? 1 : 0) + (isOnRoad && creation.IsNewNode ? 1 : 0) + (isSplit ? 1 : 0)));
            if (creation.Segment != null) Assert.That(GetLine(Roads[^1]), Is.SameAs(creation.Segment));

            return isDone;
        }

        // The next road branches off these lanes.
        public void Pick(Avenue road, float along, params Lane[] lanes) =>
            Brush.Lanes = new LanePick(road, along, lanes);
        public void Pick(Avenue road, float along, int lane) => Pick(road, along, road.Lanes[lane]);

        // The next point does not go on from the last one.
        public void Lift()
        {
            if (Brush.Creator.AnchorNode != null) Brush.Creator.Cancel();
        }

        // The points stay.
        public void Erase(Avenue road, bool keepsLine = false)
        {
            var line = GetLine(road);
            road.Dispose();
            if (!keepsLine) line.Dispose();
            Roads.Remove(road);
        }

        // Roads --------------------
        // From point to point.
        public static Segment GetLine(Avenue road) => (Segment)((Clip)road.Spine.Line).SegmentSource;

        // How much of the line is left out at both ends.
        public static (float Start, float End) GetCuts(Avenue road)
        {
            var line = GetLine(road);
            return (Vector2.Distance(line.From.Position, road.Spine.GetPosition((0f, 0f))),
                Vector2.Distance(line.To.Position, road.Spine.GetPosition((road.Spine.Length, 0f))));
        }

        // The lanes of other roads into which one goes on, right on or through a Junction.
        public static Lane[] FindNext(Lane lane) => lane.Next.SelectMany(next =>
            next.Junction != null ? next.Next.ToArray() : new[] { next }).ToArray();

        // Checks --------------------
        public void CheckGround() => CheckGround(Roads, Junctions);

        // Neither the lanes nor the edges of the pavement turn back anywhere, and the ground has no gap.
        public static void CheckGround(IReadOnlyCollection<Avenue> roads, params Junction[] junctions)
        {
            foreach (var road in roads)
            {
                var ways = road.Lanes.Select(road.GetWay).ToArray();
                var (left, right) = (
                    ways.Min(each => each.From.Side - each.Width / 2f) - road.Shoulder,
                    ways.Max(each => each.From.Side + each.Width / 2f) + road.Shoulder);

                foreach (var side in new[] { left, right }.Concat(ways.Select(each => each.From.Side)))
                {
                    var places = Enumerable.Range(0, 101)
                        .Select(i => road.Spine.GetPosition((road.Spine.Length * i / 100f, side))).ToArray();
                    // Ahead of each place, whichever way a curve goes there.
                    Assert.That(places.Skip(1).Select((place, i) => Vector2.Dot(place - places[i],
                        road.Spine.GetDirection(road.Spine.Length * (i + 0.5f) / 100f))), Is.All.GreaterThan(0f),
                        () => $"side {side} of {road.Spine.Length} m turns back");
                }
            }

            using var designs = new DesignManager();
            foreach (var road in roads) designs.Add(road);
            foreach (var junction in junctions) designs.Add(junction);
            designs.Update();
            CheckSeenFromAbove(designs.GetTiles());
            CheckWithoutGaps(designs);

            // The way of each vehicle lies on the pavement.
            var pavement = designs.Designs.SelectMany(design => design.Pavement).ToArray();
            foreach (var lane in roads.SelectMany(road => road.Lanes).Concat(junctions.SelectMany(each => each.Lanes)))
            {
                Assert.That(lane.Path.Length, Is.GreaterThan(0f));
                foreach (var hinge in lane.Path.Hinges.Skip(1).SkipLast(1))
                    Assert.That(pavement.Any(area => area.Contains(hinge.Position)), Is.True, $"{hinge.Position}");
            }
        }
    }
}
