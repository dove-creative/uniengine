using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniTraffic
{
    // Designs a Junction. Its lanes tell which Avenues lie there. Outer lines and painted ones go on from the end of
    // one Avenue into the end of another along smooth curves.
    internal class JunctionDesigner
    {
        // Front --------------------
        public Junction Junction { get; }
        public Design Design { get; private set; }

        // Between two neighboring Avenues, from the left side of one to the right side of the next.
        public class Corner
        {
            // The outer line, or nothing between Avenues that have not split yet.
            public IReadOnlyList<Vector2> Outer;
            // Where the pavement ends.
            public IReadOnlyList<Vector2> Edge;
            // Where both outer lines would meet if they went straight on.
            public Vector2? Meeting;
            // Whether both belong to one road that has split before the Junction.
            public bool IsBetweenBranches;
        }

        // Internal --------------------
        // How many times as far as the ends of the Avenues.
        private const float FarAway = 10f;
        private const float StopWidth = 0.6f;
        private const float MinGap = 0.0001f;
        private int? _version;
        private Design[] _avenues = Array.Empty<Design>();

        // The Avenues that are one road farther away, from its right side to its left side.
        private class Group
        {
            public JunctionArm Root;
            public List<JunctionArm> Arms;
        }


        // Content --------------------
        // Construction
        public JunctionDesigner(Junction junction) => Junction = junction;

        // Avenues without a designer or without a shape are left out.
        public void Draw(Func<Avenue, AvenueDesigner> find)
        {
            var ends = Junction.Ends.Select(end => (End: end, Designer: find(end.Avenue)))
                .Where(each => each.Designer?.Shape != null).ToArray();
            var avenues = ends.Select(each => each.Designer.Design).ToArray();
            if (_version == Junction.Version && avenues.SequenceEqual(_avenues)) return;
            (_version, _avenues) = (Junction.Version, avenues);

            var groups = FindGroups(ends.Select(each => JunctionArm.Create(each.End, each.Designer.Shape))
                .Where(arm => arm != null).ToArray());
            var arms = groups.SelectMany(group => group.Arms).ToArray();

            if (arms.Length < 2)
            {
                Design = null;
                return;
            }

            var corners = arms.Select((arm, i) =>
            {
                var next = arms[(i + 1) % arms.Length];
                return CreateCorner(arm, next, groups.Any(group =>
                    group.Arms.Contains(arm) && group.Arms.IndexOf(next) == group.Arms.IndexOf(arm) + 1));
            }).ToArray();
            var lines = corners.Where(corner => corner.Outer != null)
                // It lies on the pavement with its whole width, like the outer lines of the Avenues.
                .Select(corner => DesignLine.Create(RoadMaterial.White, corner.Outer, -DesignLine.DefaultWidth / 2f))
                .Concat(groups.Count > 2
                    ? arms.Where(arm => !GoesThrough(arm)).SelectMany(arm => arm.CreateStops(StopWidth))
                    : Array.Empty<DesignLine>())
                .Concat(CreateGuides(arms)).Concat(CreateThrough(arms));
            var box = Junction.HasBox ? CenterBox.Create(corners) : null;
            Design = new Design(
                new[] { DesignFace.CreatePavement(CreateBorder(arms, corners)) },
                box == null ? lines : lines.Append(box));
        }

        // Arms --------------------
        // By the places where the Avenues come from, far away. One can reach further in than its neighbors, so the
        // ends themselves do not always lie around the middle.
        private static List<Group> FindGroups(JunctionArm[] arms)
        {
            if (arms.Length == 0) return new List<Group>();

            var middle = arms.Aggregate(Vector2.Zero, (sum, arm) => sum + arm.Middle) / arms.Length;
            var reach = Math.Max(1f, arms.Max(arm => Vector2.Distance(middle, arm.Middle))) * FarAway;
            var branches = arms.Select(arm => (Arm: arm, Fork: FindFork(arm, arms)))
                .Where(each => each.Fork != null).ToDictionary(each => each.Arm, each => each.Fork.Value);

            return arms.Where(arm => !branches.ContainsKey(arm)).OrderBy(arm =>
            {
                var angle = arm.End.Angle * MathF.PI / 180f;
                return UniMath.Rotation(
                    middle, arm.Middle + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach);
            }).Select(arm => new Group { Root = arm, Arms = Spread(arm).ToList() }).ToList();

            // Whatever left an Avenue first lies farther outside.
            IEnumerable<JunctionArm> Spread(JunctionArm root)
            {
                var own = branches.Where(each => each.Value.Root == root)
                    .OrderByDescending(each => each.Value.Distance).ToArray();
                return own.Where(each => !each.Value.IsLeft).SelectMany(each => Spread(each.Key))
                    .Append(root)
                    .Concat(own.Where(each => each.Value.IsLeft).Reverse().SelectMany(each => Spread(each.Key)));
            }
        }

        // Where an Avenue has left another one that also comes to the Junction: how far away, and on which side.
        private static (JunctionArm Root, float Distance, bool IsLeft)? FindFork(JunctionArm arm, JunctionArm[] arms)
        {
            var (avenue, length) = (arm.Avenue, arm.Avenue.Spine.Length);

            foreach (var node in avenue.Spine.Nodes
                .Where(node => avenue.Spine.GetPlace(node).Along == (arm.IsStart ? length : 0f)))
            {
                var neighbor = Lane.FindAt(node).FirstOrDefault(lane => lane.Avenue != null && lane.Avenue != avenue);
                var root = Array.Find(arms, other => other != arm && other.Avenue == neighbor?.Avenue);
                if (root == null) continue;
                var (along, side) = root.Avenue.Spine.GetPlace(node);
                if (along == 0f || along == root.Avenue.Spine.Length) continue;

                var beside = root.Avenue.Lanes.Select(root.Avenue.GetWay)
                    .Where(way => way.From.Along < along && along < way.To.Along)
                    .Select(way => way.GetSide(along)).ToArray();
                var isLeft = beside.Length > 0 && side < beside[0];
                return (root, root.IsStart ? along : root.Avenue.Spine.Length - along, isLeft == root.IsStart);
            }

            return null;
        }

        private static JunctionArm Find(JunctionArm[] arms, Node node) =>
            Array.Find(arms, arm => arm.Avenue.Spine.Has(node)
                && arm.Avenue.Spine.GetPlace(node).Along == arm.End.Along);

        private bool GoesThrough(JunctionArm arm) =>
            Junction.Through is { } ends && (arm.End == ends.From || arm.End == ends.To);

        // Corners --------------------
        private static Corner CreateCorner(JunctionArm arm, JunctionArm next, bool isBetweenBranches)
        {
            if (FindHatching(arm, next) is { } way)
                return new Corner { Edge = way, IsBetweenBranches = isBetweenBranches };

            using var shaper = Junction.CreateShaper(arm.End, next.End);
            var outer = CreateCurve(shaper, arm.Outer.Left, next.Outer.Right);
            var hasShoulder = arm.Edge.Left != arm.Outer.Left || next.Edge.Right != next.Outer.Right;

            return new Corner
            {
                Outer = outer,
                Edge = hasShoulder ? CreateCurve(shaper, arm.Edge.Left, next.Edge.Right) : outer,
                Meeting = shaper.TryGetCorner(arm.Outer.Left, next.Outer.Right, out var meeting) ? meeting : null,
                IsBetweenBranches = isBetweenBranches,
            };
        }

        // What lies between two Avenues can still belong to the pavement at the Junction. Then it ends straight, and
        // one of both can go on farther.
        private static Vector2[] FindHatching(JunctionArm arm, JunctionArm next)
        {
            var (one, other) = (arm.Outlines.Left, next.Outlines.Right);
            var contact = one.GetContact(arm.IsStart);
            if (contact?.GetOther(one) != other) contact = other.GetContact(next.IsStart);
            if (contact == null || contact.HasShoulders || contact.GetOther(one) != other) return null;

            var way = contact.GetWay(one);
            var (foot, beside) = arm.IsStart ? way[0] : way[way.Count - 1];
            return GetRest(one, arm.IsStart, foot.Way).Concat(GetRest(other, next.IsStart, beside.Way).Reverse())
                .ToArray();

            // From the end of an Avenue to the hatching.
            static IEnumerable<Vector2> GetRest(Outline outline, bool isStart, float way) => isStart
                ? outline.GetStops(0f, way).Select(stop => stop.Position)
                : outline.GetStops(way, outline.Length).Select(stop => stop.Position).Reverse();
        }

        // Around the pavement, counterclockwise.
        private static List<Vector2> CreateBorder(JunctionArm[] arms, Corner[] corners)
        {
            var border = new List<Vector2>();

            for (int i = 0; i < arms.Length; i++)
                foreach (var place in corners[i].Edge.Prepend(arms[i].Edge.Left).Prepend(arms[i].Edge.Right))
                    if (border.Count == 0 || Vector2.Distance(border[border.Count - 1], place) > MinGap)
                        border.Add(place);
            if (Vector2.Distance(border[0], border[border.Count - 1]) <= MinGap) border.RemoveAt(border.Count - 1);

            return border;
        }

        // Curves --------------------
        private static Vector2[] CreateCurve(JunctionArm from, Vector2 start, JunctionArm to, Vector2 end)
        {
            using var shaper = Junction.CreateShaper(from.End, to.End);
            return CreateCurve(shaper, start, end);
        }

        // Without a curve it goes straight.
        private static Vector2[] CreateCurve(JoinShaper shaper, Vector2 start, Vector2 end)
        {
            var positions = new List<Vector2>();
            var values = new Dictionary<string, float> { [ShaperValues.TargetSegmentLength] = LaneWay.HingeGap };
            return shaper.TryShape(start, end, values, Array.Empty<Vector2>(), positions)
                ? positions.ToArray()
                : new[] { start, end };
        }

        // Lines --------------------
        // From the left side of the lane that comes in to the one of the lane that leaves.
        private IEnumerable<DesignLine> CreateGuides(JunctionArm[] arms)
        {
            foreach (var guide in Junction.Guides)
            {
                var (from, to) = (Find(arms, guide.Start), Find(arms, guide.End));
                if (from == null || to == null) continue;
                var (inbound, outbound) = (
                    guide.Previous.First(lane => lane.Avenue != null), guide.Next.First(lane => lane.Avenue != null));
                yield return DesignLine.Create(RoadMaterial.WhiteGuide,
                    CreateCurve(from, from.GetLeft(inbound), to, to.GetLeft(outbound)));
            }
        }

        // Every line between two lanes goes on into the line of the same kind at the same place, counted from the right
        // side in each direction.
        private IEnumerable<DesignLine> CreateThrough(JunctionArm[] arms)
        {
            if (Junction.Through is not { } ends) yield break;
            var one = Array.Find(arms, arm => arm.End == ends.From);
            var other = Array.Find(arms, arm => arm.End == ends.To);
            if (one == null || other == null) yield break;
            var centers = new HashSet<(Vector2, Vector2)>();

            foreach (var (from, to) in new[] { (one, other), (other, one) })
                foreach (var (lane, next) in from.End.Inbound.Zip(to.End.Outbound, (lane, next) => (lane, next)))
                {
                    var (start, end) = (from.GetLeft(lane), to.GetLeft(next));
                    if (from.GetLeftLine(lane) is not { } line || line != to.GetLeftLine(next)) continue;
                    // The center line is on the left in both directions.
                    if (centers.Contains((end, start))) continue;

                    centers.Add((start, end));
                    yield return DesignLine.Create(line, CreateCurve(from, start, to, end));
                }
        }
    }
}
