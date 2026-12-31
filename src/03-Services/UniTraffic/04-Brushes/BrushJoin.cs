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
        // One does not get away from the lanes that it comes to before something else is in its way.
        NoRoom,
        // One branches off with a lane that the other road does not have there.
        Unmatched,
        // One branches off across other lanes.
        Crossing,
        // One branches off where others cross each other.
        Crowded,
        // Two of them are one and the same way between two points.
        Double,
    }

    // How the roads at a point go on into each other: two that lie in one line right on, and all others through a
    // Junction, for which each road gives a bit of its end. One that nobody can turn to only ends there, and so does
    // one that lies on another road too far to part from it.
    internal class BrushJoin
    {
        // Front
        public bool HasJunction { get; }
        // How much of each road is left out, in the order of the roads.
        public IReadOnlyList<float> Cuts { get; }
        // How long each road has to be apart from that.
        public float Remainder { get; }
        // Whether vehicles can go on between each road and another one, as far as their lanes tell.
        public bool LeadsOn { get; }
        // Whether each road goes on into another one.
        public IReadOnlyList<bool> AreIn { get; }
        // Where the roads come to some lanes of another one, or null.
        public BrushBeside Beside { get; }

        // Internal --------------------
        // The cosine of the angle between two roads from which on nobody turns from one into the other, which is 30
        // degrees, and of a turn from which a road is bent, which is 5 degrees.
        private const float NarrowCosine = 0.8655f;
        private const float BentCosine = 0.9961947f;
        // From where on the corner is found along both roads for one that branches off and one that it goes beside, which
        // is 15 degrees. For others it is the first one.
        private const float NarrowBranchCosine = 0.96594f;
        // Of the edge of the pavement around a corner.
        public const float Radius = 5f;
        // Where an edge moves over to another side, so many times as long, like the end of a lane. Both roads give half
        // of it.
        private const float LengthOfShift = 3f;
        // The lanes of a Junction have a length.
        public const float MinCut = 1f;
        // Without a Junction the later road lies beside its own Spine again after so many times as far as it is pushed
        // along it.
        private const float LengthOfTurn = 4f;
        // How far two roads have to be apart to tell on which side of each other they lie.
        private const float PartingGap = 1f;


        // Content --------------------
        private BrushJoin(
            bool hasJunction,
            IReadOnlyList<float> cuts,
            float remainder = 0f,
            IReadOnlyList<bool> areIn = null)
        {
            (HasJunction, Cuts, Remainder, LeadsOn) = (hasJunction, cuts, remainder, true);
            AreIn = areIn ?? cuts.Select(_ => true).ToArray();
        }

        // Of some of the roads. The others only end there.
        private BrushJoin(BrushJoin join, IReadOnlyList<int> own, IReadOnlyList<BrushArm> arms)
        {
            var (cuts, areIn) = (new float[arms.Count], new bool[arms.Count]);
            for (int i = 0; i < own.Count; i++) (cuts[own[i]], areIn[own[i]]) = (join.Cuts[i], join.AreIn[i]);
            (HasJunction, Cuts, Remainder, AreIn) = (join.HasJunction, cuts, join.Remainder, areIn);
            LeadsOn = arms.Count < 2 || !HasJunction && own.Count == arms.Count && own.Count > 1 || arms.All(arm =>
                arms.Any(other => !ReferenceEquals(other.Rail, arm.Rail) && (arm.LeadsTo(other) || other.LeadsTo(arm))));
        }

        public BrushJoin(BrushBeside beside) => (Beside, HasJunction, Cuts, LeadsOn, AreIn) = (
            beside, beside.Lanes.Count > 0, beside.Cuts, true, beside.AreIn);

        // Each road has the number of the one that it branches off, or -1.
        public static BrushJoin Find(IReadOnlyList<BrushArm> arms, IReadOnlyList<int> sources)
        {
            var own = Enumerable.Range(0, arms.Count).ToList();
            while (true)
            {
                var (join, gone) = FindFor(own.Select(i => arms[i]).ToArray(),
                    own.Select(i => own.IndexOf(sources[i])).ToArray());
                if (join != null) return new BrushJoin(join, own, arms);
                own.RemoveAt(gone);
            }
        }

        // Without a join it says which of them does not belong to it.
        private static (BrushJoin Join, int Gone) FindFor(IReadOnlyList<BrushArm> arms, IReadOnlyList<int> sources)
        {
            if (arms.Count < 2) return (new BrushJoin(false, new float[arms.Count], areIn: new bool[arms.Count]), 0);

            if (arms.Count == 2)
            {
                var (one, other) = (Vector2.Normalize(arms[0].Way), Vector2.Normalize(arms[1].Way));
                if (-Vector2.Dot(one, other) > BentCosine && arms[0].FindPairs(arms[1]).Any())
                    return (new BrushJoin(false, new float[2], MathF.Abs(GetCross(one, other)) * LengthOfTurn
                        * Math.Max(arms[0].Reach, arms[1].Reach)), 0);
            }

            // The later one goes first.
            for (int i = arms.Count - 1; i >= 0; i--)
                if (arms.Where((arm, j) => j != i).All(arm => IsNarrow(arm, arms[i]))) return (null, i);

            return Cross(arms, sources);
        }

        public static BrushFault FindFault(IReadOnlyList<BrushArm> arms, IReadOnlyList<int> sources)
        {
            var areIn = Find(arms, sources).AreIn;
            var branches = Enumerable.Range(0, arms.Count).Where(i => sources[i] >= 0).ToArray();
            if (branches.Length > 0 && arms.Count - branches.Length > 2) return BrushFault.Crowded;
            if (branches.Any(i => arms[i].FindPairs(arms[sources[i]]).Count() < arms[i].Tracks.Count))
                return BrushFault.Unmatched;
            var own = Enumerable.Range(0, arms.Count).Where(i => areIn[i]).ToList();
            return branches.Any(i => areIn[i]) && HasCrossing(
                own.Select(i => arms[i]).ToArray(), own.Select(i => own.IndexOf(sources[i])).ToArray())
                ? BrushFault.Crossing : BrushFault.None;
        }

        // Whether nobody turns from one of two roads into the other, which lead in these directions of length 1.
        public static bool IsNarrow(Vector2 one, Vector2 other) => Vector2.Dot(one, other) > NarrowCosine;
        public static bool IsNarrow(BrushArm one, BrushArm other) =>
            IsNarrow(Vector2.Normalize(one.Way), Vector2.Normalize(other.Way));

        // Counterclockwise. Between each road and the next one lies a corner. Of two that lead nearly in one direction,
        // the way that they take from there tells more.
        private static int[] Sort(IReadOnlyList<BrushArm> arms)
        {
            var order = Enumerable.Range(0, arms.Count)
                .OrderBy(i => MathF.Atan2(arms[i].Way.Y, arms[i].Way.X)).ToArray();
            for (int i = 0; i < order.Length && order.Length > 2; i++)
            {
                var j = (i + 1) % order.Length;
                var (one, other) = (arms[order[i]], arms[order[j]]);
                if (!IsNarrow(one, other)) continue;
                if (other.Rail.FindSide(one.Rail, one.Rail.Measure(other.Rail.GetPlace(0f)).Side, PartingGap) == true)
                    (order[i], order[j]) = (order[j], order[i]);
            }

            return order;
        }

        // Junctions --------------------
        private static (BrushJoin Join, int Gone) Cross(IReadOnlyList<BrushArm> arms, IReadOnlyList<int> sources)
        {
            // From the point, and not from where a road starts that branches off.
            var cuts = arms.Select(arm => MinCut + arm.Lead).ToArray();
            var order = Sort(arms);

            for (int i = 0; i < order.Length; i++)
            {
                var (own, next) = (order[i], order[(i + 1) % order.Length]);
                var isBeside = (sources[own] >= 0 || sources[next] >= 0)
                    && sources[own] != next && sources[next] != own;
                if (FindCorner(arms[own], arms[next], isBeside) is not { } corner)
                    return (null, sources[own] >= 0 && sources[next] < 0 ? own
                        : sources[next] >= 0 && sources[own] < 0 ? next : Math.Max(own, next));

                var (ownCut, nextCut) = corner;
                cuts[own] = Math.Max(cuts[own], ownCut);
                cuts[next] = Math.Max(cuts[next], nextCut);
            }

            return (new BrushJoin(true, cuts.Select((cut, i) => cut - arms[i].Lead).ToArray()), 0);
        }

        // The same for two roads of which the next one lies counterclockwise from the other. Null when their edges do
        // not part before the middle of one of them.
        public static (float Own, float Next)? FindCorner(BrushArm own, BrushArm next, bool isBranch)
        {
            var (one, other) = (Vector2.Normalize(own.Way), Vector2.Normalize(next.Way));
            var (sine, cosine) = (GetCross(one, other), Vector2.Dot(one, other));
            if (cosine <= (isBranch ? NarrowBranchCosine : NarrowCosine))
                return GetCorner(-own.Left, next.Right, sine, cosine);

            if (next.Rail.FindParting(next.Right - next.Beside, own.Rail, own.Left - own.Beside, false, Radius)
                is not { } place) return null;
            var (ownCut, nextCut) = (place.Other + Radius, place.Along + Radius);
            return ownCut > own.Rail.Length / 2f || nextCut > next.Rail.Length / 2f ? null
                : (ownCut + own.Lead, nextCut + next.Lead);
        }

        // How far a corner goes on behind the place where both edges meet, by the cosine of the angle between them.
        public static float GetRound(float cosine) =>
            Radius * MathF.Min(1f, MathF.Sqrt(Math.Max(0f, 1f + cosine) / Math.Max(1f - cosine, 0.000001f)));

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
