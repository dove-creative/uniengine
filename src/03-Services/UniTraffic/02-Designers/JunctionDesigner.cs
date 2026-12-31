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
        // Those that lie there, from any of them counterclockwise.
        public IReadOnlyList<AvenueDesigner> Avenues { get; private set; } = Array.Empty<AvenueDesigner>();

        // Between two neighboring Avenues, from the left side of one to the right side of the next.
        public class Corner
        {
            // The outer line, or nothing beside lanes that go on.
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
        private int? _version;
        private AvenueShape[] _shapes = Array.Empty<AvenueShape>();
        private JunctionArm[] _arms = Array.Empty<JunctionArm>();
        // How far behind the Junction two lines that part can still be near to each other.
        private const float GoreReach = 40f;

        // The Avenues that are one road farther away, from its right side to its left side.
        private class Group
        {
            public JunctionArm Root;
            public List<JunctionArm> Arms;
        }


        // Content --------------------
        // Construction
        public JunctionDesigner(Junction junction) => Junction = junction;

        // Avenues without a designer or without a shape are left out. Returns whether there is another Design.
        public bool Draw(Func<Avenue, AvenueDesigner> find)
        {
            var ends = Junction.Ends.Select(end => (End: end, Designer: find(end.Avenue)))
                .Where(each => each.Designer?.Shape != null).ToArray();
            var shapes = ends.Select(each => each.Designer.Shape).ToArray();
            if (_version == Junction.Version && shapes.SequenceEqual(_shapes)) return false;
            (_version, _shapes) = (Junction.Version, shapes);

            var groups = FindGroups(ends.Select(each => JunctionArm.Create(each.End, each.Designer.Shape))
                .Where(arm => arm != null).ToArray());
            var arms = _arms = groups.SelectMany(group => group.Arms).ToArray();
            Avenues = arms.Select(arm => find(arm.Avenue)).Distinct().ToArray();
            Design = arms.Length < 2 ? null : CreateDesign(groups, arms);

            return true;
        }

        private Design CreateDesign(List<Group> groups, JunctionArm[] arms)
        {
            var sketch = new DesignSketch();
            // Lanes of an Avenue that goes on beside them, which paints its lines there itself.
            var isBeside = arms.Any(arm => arm.End.Opening is { Side: null });
            var corners = arms.Select((arm, i) =>
            {
                var next = arms[(i + 1) % arms.Length];
                return CreateCorner(arm, next, groups.Any(group =>
                    group.Arms.Contains(arm) && group.Arms.IndexOf(next) == group.Arms.IndexOf(arm) + 1));
            }).ToArray();

            // Around the ground counterclockwise. In front of each Avenue the outline is straight. The outer line lies
            // on the pavement with its whole width, like those of the Avenues.
            DesignSketch.Enclose(sketch.Areas, corners.Select(corner => (corner.Outer == null
                ? DesignPath.Create(corner.Edge)
                : sketch.AddLine(RoadMaterial.White, DesignPath.Create(corner.Outer), -DesignLine.DefaultWidth / 2f,
                    isOuter: true), true)).ToArray());
            sketch.Pavement.AddRange(sketch.Areas);
            DesignSketch.Enclose(
                sketch.Pavement, corners.Select(corner => (DesignPath.Create(corner.Edge), true)).ToArray());
            foreach (var arm in arms)
                sketch.AddSeam(
                    arm.Edge.Left, arm.Edge.Right, arm.Avenue.Spine.GetDirection(arm.End.Along));

            var roads = groups.Count(group => !group.Arms.All(IsBranch));
            if (roads > 2)
                foreach (var arm in arms.Where(arm => !GoesThrough(arm) && !IsBranch(arm)))
                    arm.DrawStops(sketch, StopWidth);
            DrawGuides(sketch, arms);
            if (!isBeside) DrawThrough(sketch, arms);
            if (roads == 1 && !isBeside) DrawBranches(sketch, arms);
            DrawGores(sketch, arms, corners);
            if (Junction.HasBox) sketch.AddLine(RoadMaterial.White, CenterBox.Create(corners));

            return new Design(sketch);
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

            // Through another Junction, beside the lanes that go on.
            foreach (var place in avenue.Spine.Nodes
                .Where(node => avenue.Spine.GetPlace(node).Along == (arm.IsStart ? length : 0f))
                .SelectMany(node => Lane.FindAt(node).Where(lane => lane.Junction != null)
                    .Select(lane => lane.Start == node ? lane.End : lane.Start)))
            {
                var neighbor = Lane.FindAt(place).FirstOrDefault(lane => lane.Avenue != null && lane.Avenue != avenue);
                var root = Array.Find(arms, other => other != arm && other.Avenue == neighbor?.Avenue);
                if (root == null) continue;
                var (along, side) = root.Avenue.Spine.GetPlace(place);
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

        private bool IsBranch(JunctionArm arm) => Junction.Branches.Contains(arm.End);

        // Corners --------------------
        private Corner CreateCorner(JunctionArm arm, JunctionArm next, bool isBetweenBranches)
        {
            if (arm.End.Opening is { } opening && opening == next.End.Opening)
                return new Corner { Edge = GetInside(arm, next) };

            // A hatching between both that is still there comes up to the Junction.
            var (one, other) = (arm.Outer.Left, next.Outer.Right);
            if (isBetweenBranches && Vector2.Distance(one, other) <= GetWidth(arm, next) * Gore.WidthInLanes)
                return new Corner
                {
                    Edge = new[] { one + arm.Way * DesignSketch.Overlap, other + next.Way * DesignSketch.Overlap },
                    IsBetweenBranches = true,
                };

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

        // Along the lanes that go on beside an Opening.
        private static Vector2[] GetInside(JunctionArm arm, JunctionArm next)
        {
            var spine = arm.Avenue.Spine;
            var side = arm.InnerSide;
            var count = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(next.End.Along - arm.End.Along) / LaneWay.HingeGap));
            return Enumerable.Range(0, count + 1).Select(i => spine.GetPosition(
                (arm.End.Along + (next.End.Along - arm.End.Along) * i / count, side))).ToArray();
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

        // Gores --------------------
        // Between lanes that leave an Avenue, or come to it, and those that go on, and between two branches.
        private void DrawGores(DesignSketch sketch, JunctionArm[] arms, Corner[] corners)
        {
            for (int i = 0; i < arms.Length; i++)
            {
                var (arm, next, corner) = (arms[i], arms[(i + 1) % arms.Length], corners[i]);
                if (corner.Outer == null) continue;
                // The corner leads from the first one to the next one.
                if (IsAlone(arm, isLeft: true)) DrawGore(arm, corner.Outer.Concat(next.GetSide(false, GoreReach)), true);
                else if (IsAlone(next, isLeft: false))
                    DrawGore(next, corner.Outer.Reverse().Concat(arm.GetSide(true, GoreReach)), false);
                else if (IsBranch(arm) && IsBranch(next) && FindFork(arm, next) is { } fork)
                    Gore.Draw(sketch, fork.Left, fork.Right, fork.IsSameWay, GetWidth(arm, next), corner.Outer);
            }

            // Whether the lanes at an Opening end there, and others go on on this side of them.
            static bool IsAlone(JunctionArm arm, bool isLeft) => arm.End.Opening is { Side: not null } opening
                && opening.IsRight == (isLeft == arm.IsStart);

            void DrawGore(JunctionArm arm, IEnumerable<Vector2> way, bool isLeft)
            {
                if (arm.FindBeside() is not { } beside) return;
                var (own, rest) = (way.ToArray(), arm.GetRest(beside.Side, GoreReach).ToArray());
                var isSameWay = arm.Avenue.GetDirection(
                    arm.End.Inbound.Concat(arm.End.Outbound).First()) == beside.Lane.Direction;
                // On the way into the Junction the left side is the right one.
                var (left, right) = isLeft ? (own, rest) : (rest, own);
                Gore.Draw(sketch, left, right, isSameWay, GetWidth(arm, arm));
            }

        }

        private static float GetWidth(JunctionArm one, JunctionArm other) =>
            one.Avenue.Lanes.Concat(other.Avenue.Lanes).Min(lane => lane.Width);

        // The lines between two branches that lie beside each other, from where the road ends that has both.
        private (Vector2[] Left, Vector2[] Right, bool IsSameWay)? FindFork(JunctionArm arm, JunctionArm next)
        {
            var (one, other) = (Find(arm, true), Find(next, false));
            if (one is not { } own || other is not { } beside || own.Root != beside.Root
                || Vector2.Distance(own.Way[0], beside.Way[0]) > DesignPath.MinGap * 10f) return null;
            return (beside.Way, own.Way, own.IsLeaving == beside.IsLeaving);

            (JunctionArm Root, Vector2[] Way, bool IsLeaving)? Find(JunctionArm branch, bool isLeft)
            {
                var outer = isLeft ? branch.Outer.Left : branch.Outer.Right;
                foreach (var lane in Junction.Lanes)
                {
                    var (from, to) = (FindArm(lane.Start), FindArm(lane.End));
                    if (from == null || to == null || from != branch && to != branch) continue;
                    var isLeaving = to == branch;
                    var root = isLeaving ? from : to;
                    if (IsBranch(root)) continue;
                    var inbound = lane.Previous.First(other => other.Avenue != null);
                    var outbound = lane.Next.First(other => other.Avenue != null);
                    // On the left of a branch lies the left side of a lane that leaves, and the right one of the others.
                    var (start, end) = isLeft == isLeaving
                        ? (from.GetLeft(inbound), to.GetLeft(outbound)) : (from.GetRight(inbound), to.GetRight(outbound));
                    if (!isLeaving) (start, end) = (end, start);
                    if (Vector2.Distance(end, outer) > DesignPath.MinGap * 10f) continue;
                    return (root, CreateCurve(root, start, branch, end)
                        .Concat(branch.GetSide(isLeft, GoreReach)).ToArray(), isLeaving);
                }

                return null;
            }

            JunctionArm FindArm(Node node) => JunctionDesigner.Find(new[] { arm, next }.Concat(_arms).ToArray(), node);
        }

        // Lines --------------------
        // From the left side of the lane that comes in to the one of the lane that leaves.
        private void DrawGuides(DesignSketch sketch, JunctionArm[] arms)
        {
            foreach (var guide in Junction.Guides)
            {
                var (from, to) = (Find(arms, guide.Start), Find(arms, guide.End));
                if (from == null || to == null) continue;
                var (inbound, outbound) = (
                    guide.Previous.First(lane => lane.Avenue != null), guide.Next.First(lane => lane.Avenue != null));
                sketch.AddLine(RoadMaterial.WhiteGuide,
                    DesignPath.Create(CreateCurve(from, from.GetLeft(inbound), to, to.GetLeft(outbound))));
            }
        }

        // Every line between two lanes goes on into the line of the same kind at the same place, counted from the right
        // side in each direction. The center line lies on the left of all lanes, however many there are.
        private void DrawThrough(DesignSketch sketch, JunctionArm[] arms)
        {
            if (Junction.Through is not { } ends) return;
            var one = Array.Find(arms, arm => arm.End == ends.From);
            var other = Array.Find(arms, arm => arm.End == ends.To);
            if (one == null || other == null) return;
            var centers = new HashSet<(Vector2, Vector2)>();

            foreach (var (from, to) in new[] { (one, other), (other, one) })
            {
                var (inbound, outbound) = (from.End.Inbound, to.End.Outbound);
                var pairs = inbound.Zip(outbound, (lane, next) => (lane, next));
                if (inbound.Count > 0 && outbound.Count > 0 && inbound.Count != outbound.Count
                    && from.GetLeftLine(inbound.Last()) == RoadMaterial.Yellow)
                    pairs = pairs.Append((inbound.Last(), outbound.Last()));

                foreach (var (lane, next) in pairs)
                {
                    var (start, end) = (from.GetLeft(lane), to.GetLeft(next));
                    if (from.GetLeftLine(lane) is not { } line || line != to.GetLeftLine(next)) continue;
                    // The center line is on the left in both directions.
                    if (centers.Contains((end, start))) continue;

                    centers.Add((start, end));
                    sketch.AddLine(line, DesignPath.Create(CreateCurve(from, start, to, end)));
                }
            }
        }

        // Where a road ends in branches, the lines on both sides of their lanes go on into them. Between two branches
        // the line parts, and each of them has it up to where its own outer line begins.
        private void DrawBranches(DesignSketch sketch, JunctionArm[] arms)
        {
            var starts = new HashSet<(Vector2, JunctionArm)>();

            foreach (var lane in Junction.Lanes)
            {
                var (from, to) = (Find(arms, lane.Start), Find(arms, lane.End));
                if (from == null || to == null || IsBranch(from) == IsBranch(to)) continue;
                var inbound = lane.Previous.First(other => other.Avenue != null);
                var outbound = lane.Next.First(other => other.Avenue != null);
                var isLeaving = IsBranch(to);
                var branch = isLeaving ? to : from;

                foreach (var (line, start, end) in new[]
                {
                    (isLeaving ? from.GetLeftLine(inbound) : to.GetLeftLine(outbound),
                        from.GetLeft(inbound), to.GetLeft(outbound)),
                    (isLeaving ? from.GetRightLine(inbound) : to.GetRightLine(outbound),
                        from.GetRight(inbound), to.GetRight(outbound)),
                })
                {
                    if (line is not { } material || !starts.Add((isLeaving ? start : end, branch))) continue;
                    sketch.AddLine(material, DesignPath.Create(CreateCurve(from, start, to, end)));
                }
            }
        }
    }
}
