using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // Why roads cannot be as they are: how they go on into each other at a point, or how one of them is by itself.
    internal enum BrushFault
    {
        None,
        // One is shorter than its corners need.
        Short,
        // One turns more than its lanes can.
        Tight,
        // Two of them are too near to each other.
        Narrow,
        // One branches off with a lane that the other road does not have there.
        Unmatched,
        // One branches off across other lanes.
        Crossing,
        // One branches off where others cross each other.
        Crowded,
    }

    // How the roads at a point go on into each other: two that lie in one line right on, and all others through a
    // Junction, for which each road gives a bit of its end.
    internal class BrushJoin
    {
        // Front
        public bool HasJunction { get; }
        // How much of each road is left out, in the order of the roads.
        public IReadOnlyList<float> Cuts { get; }
        // How long each road has to be apart from that.
        public float Remainder { get; }
        // Whether vehicles can go on between each road and another one.
        public bool LeadsOn { get; }

        // Internal --------------------
        // The cosine of the angle between two roads that are too near to each other, which is 30 degrees, and of a turn
        // from which a road is bent, which is 5 degrees.
        private const float NarrowCosine = 0.8655f;
        private const float BentCosine = 0.9961947f;
        // The same as the first one for a road that branches off and one that it goes beside, which is 15 degrees.
        private const float NarrowBranchCosine = 0.96594f;
        // Of the edge of the pavement around a corner.
        private const float Radius = 5f;
        // Where an edge moves over to another side, so many times as long, like the end of a lane. Both roads give half
        // of it.
        private const float LengthOfShift = 3f;
        // The lanes of a Junction have a length.
        private const float MinCut = 1f;
        // Without a Junction the later road lies beside its own Spine again after so many times as far as it is pushed
        // along it.
        private const float LengthOfTurn = 4f;


        // Content --------------------
        private BrushJoin(
            bool hasJunction,
            IReadOnlyList<float> cuts,
            float remainder = 0f,
            bool leadsOn = true)
        {
            (HasJunction, Cuts, Remainder, LeadsOn) = (hasJunction, cuts, remainder, leadsOn);
        }

        // Each road has the number of the one that it branches off, or -1. Null when they cannot meet like this.
        public static BrushJoin Find(IReadOnlyList<BrushArm> arms, IReadOnlyList<int> sources)
        {
            if (arms.Count < 2) return new BrushJoin(false, new float[arms.Count]);

            if (arms.Count == 2)
            {
                var (one, other) = (Vector2.Normalize(arms[0].Way), Vector2.Normalize(arms[1].Way));
                if (-Vector2.Dot(one, other) > BentCosine && arms[0].FindPairs(arms[1]).Any())
                    return new BrushJoin(false, new float[2], MathF.Abs(GetCross(one, other)) * LengthOfTurn
                        * Math.Max(arms[0].Reach, arms[1].Reach));
            }

            return Cross(arms, sources);
        }

        public static BrushFault FindFault(IReadOnlyList<BrushArm> arms, IReadOnlyList<int> sources)
        {
            var branches = Enumerable.Range(0, arms.Count).Where(i => sources[i] >= 0).ToArray();
            if (branches.Length > 0 && arms.Count - branches.Length > 2) return BrushFault.Crowded;
            if (branches.Any(i => arms[i].FindPairs(arms[sources[i]]).Count() < arms[i].Tracks.Count))
                return BrushFault.Unmatched;
            if (Find(arms, sources) == null) return BrushFault.Narrow;
            return branches.Length > 0 && HasCrossing(arms, sources) ? BrushFault.Crossing : BrushFault.None;
        }

        // Whether two roads that lead in these directions, both of length 1, are too near to each other.
        public static bool IsNarrow(Vector2 one, Vector2 other) => Vector2.Dot(one, other) > NarrowCosine;

        // Counterclockwise. Between each road and the next one lies a corner.
        private static int[] Sort(IReadOnlyList<BrushArm> arms) => Enumerable.Range(0, arms.Count)
            .OrderBy(i => MathF.Atan2(arms[i].Way.Y, arms[i].Way.X)).ToArray();

        // Junctions --------------------
        private static BrushJoin Cross(IReadOnlyList<BrushArm> arms, IReadOnlyList<int> sources)
        {
            // From the point, and not from where a road starts that branches off.
            var cuts = arms.Select(arm => MinCut + arm.Lead).ToArray();
            var order = Sort(arms);

            for (int i = 0; i < order.Length; i++)
            {
                var (own, next) = (order[i], order[(i + 1) % order.Length]);
                var (one, other) = (Vector2.Normalize(arms[own].Way), Vector2.Normalize(arms[next].Way));
                var (sine, cosine) = (GetCross(one, other), Vector2.Dot(one, other));
                var isBeside = (sources[own] >= 0 || sources[next] >= 0)
                    && sources[own] != next && sources[next] != own;
                if (cosine > (isBeside ? NarrowBranchCosine : NarrowCosine)) return null;

                var (ownCut, nextCut) = GetCorner(-arms[own].Left, arms[next].Right, sine, cosine);
                cuts[own] = Math.Max(cuts[own], ownCut);
                cuts[next] = Math.Max(cuts[next], nextCut);
            }

            var leadsOn = order.All(i =>
                order.Any(j => j != i && (arms[i].LeadsTo(arms[j]) || arms[j].LeadsTo(arms[i]))));
            return new BrushJoin(true, cuts.Select((cut, i) => cut - arms[i].Lead).ToArray(), leadsOn: leadsOn);
        }

        // How far from the point the corner between two roads begins on both, when their edges lie so far from it.
        // Behind the place where both edges meet they go on around it.
        private static (float Own, float Next) GetCorner(float own, float next, float sine, float cosine)
        {
            // As far as they lie in one line, the edge only moves over.
            var shift = MathF.Abs(own - next) * LengthOfShift / 2f;
            var straight = shift * Math.Max(0f, -cosine);
            // On the outside of a bend.
            if (sine <= 0f) return (straight, straight);

            // The cotangent of half the angle. The second form is exact for roads that nearly lie in one line, where
            // the first one divides two rounding errors.
            var spread = cosine > 0f ? (1f + cosine) / sine : sine / (1f - cosine);
            var round = Radius * Math.Min(1f, spread);
            var longest = Math.Max(own, next) * spread + shift;
            return (Get(own, next), Get(next, own));

            float Get(float edge, float other) => Math.Max(straight,
                Math.Min(longest, (other - edge) / sine + edge * spread) + round);
        }

        private static float GetCross(Vector2 one, Vector2 other) => one.X * other.Y - one.Y * other.X;

        // Branches --------------------
        // Around the point, two ways cross each other when each of them has one of its ends between both ends of the
        // other. Ways that begin in the same lane only part. The lanes of a road go on side by side, so its outermost
        // ones stand for all of them, and only those on the same side of two roads are compared. The inner lanes of a
        // branch may lead over an outer one that also goes on ahead. Where the outer ones do not belong to the branch,
        // they lead into it as well.
        private static bool HasCrossing(IReadOnlyList<BrushArm> arms, IReadOnlyList<int> sources)
        {
            var places = Sort(arms).SelectMany(arm => arms[arm].Tracks.OrderByDescending(track => track.Side)
                .Select(track => (Arm: arm, track.Side))).ToList();
            var ways = new List<(int From, int To, bool IsRight)>();
            var roads = Enumerable.Range(0, arms.Count)
                .Where(i => sources[i] < 0 && arms[i].Tracks.Count > 0).ToArray();
            if (roads.Length == 2) Add(roads[0], roads[1]);
            for (int i = 0; i < arms.Count; i++)
                if (sources[i] >= 0) Add(sources[i], i);

            return ways.Where((way, i) => ways.Skip(i + 1).Any(other => Cross(way, other))).Any();

            // The right lanes of the first road, for those who drive to the point on it, lie on the left of its arm,
            // and on the right of all arms that go on from there.
            void Add(int source, int next)
            {
                var own = sources[next] < 0 ? GetSides(source)
                    : arms[next].FindPairs(arms[source]).Concat(roads.Length == 2
                        ? arms[next].FindOuterPairs(arms[source]) : Array.Empty<(BrushArm.Track, BrushArm.Track)>())
                        .Select(pair => pair.Item2.Side).ToArray();
                var others = GetSides(next);
                ways.Add((GetPlace(source, own.Min()), GetPlace(next, others.Max()), source == roads[0]));
                ways.Add((GetPlace(source, own.Max()), GetPlace(next, others.Min()), source != roads[0]));
            }

            float[] GetSides(int arm) => arms[arm].Tracks.Select(track => track.Side).ToArray();
            int GetPlace(int arm, float side) => places.IndexOf((arm, side));

            static bool Cross((int From, int To, bool IsRight) one, (int From, int To, bool IsRight) other)
            {
                var (low, high) = (Math.Min(one.From, one.To), Math.Max(one.From, one.To));
                return one.IsRight == other.IsRight
                    && new[] { other.From, other.To }.All(place => place != low && place != high)
                    && (low < other.From && other.From < high) != (low < other.To && other.To < high);
            }
        }
    }
}
