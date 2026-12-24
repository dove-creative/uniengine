using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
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
        // Whether two roads turn farther than one can be drawn, and whether vehicles can go on between each road and
        // another one. After a third road was taken away, two can be left that would not have been drawn like that.
        public bool IsSharp { get; }
        public bool LeadsOn { get; }

        // Internal --------------------
        // The cosine of the angle between two roads that are too near to each other, which is 30 degrees, of the one
        // between two roads that turn at a right angle, and of a turn from which a road is bent, which is 5 degrees.
        private const float NarrowCosine = 0.8655f;
        private const float RightCosine = 0.0001f;
        private const float BentCosine = 0.9961947f;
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
            bool isSharp = false,
            bool leadsOn = true)
        {
            (HasJunction, Cuts, Remainder) = (hasJunction, cuts, remainder);
            (IsSharp, LeadsOn) = (isSharp, leadsOn);
        }

        // Null when two roads lie too near to each other.
        public static BrushJoin Find(IReadOnlyList<BrushArm> arms)
        {
            if (arms.Count < 2) return new BrushJoin(false, new float[arms.Count]);

            if (arms.Count == 2)
            {
                var (one, other) = (Vector2.Normalize(arms[0].Way), Vector2.Normalize(arms[1].Way));
                if (-Vector2.Dot(one, other) > BentCosine && arms[0].FindPairs(arms[1]).Any())
                    return new BrushJoin(false, new float[2], MathF.Abs(GetCross(one, other)) * LengthOfTurn
                        * Math.Max(arms[0].Reach, arms[1].Reach));
            }

            return Cross(arms);
        }

        private static BrushJoin Cross(IReadOnlyList<BrushArm> arms)
        {
            var cuts = Enumerable.Repeat(MinCut, arms.Count).ToArray();
            // Counterclockwise. Between each road and the next one lies a corner.
            var order = Enumerable.Range(0, arms.Count)
                .OrderBy(i => MathF.Atan2(arms[i].Way.Y, arms[i].Way.X)).ToArray();
            var widest = 1f;

            for (int i = 0; i < order.Length; i++)
            {
                var (own, next) = (order[i], order[(i + 1) % order.Length]);
                var (one, other) = (Vector2.Normalize(arms[own].Way), Vector2.Normalize(arms[next].Way));
                var (sine, cosine) = (GetCross(one, other), Vector2.Dot(one, other));
                if (cosine > NarrowCosine) return null;

                widest = Math.Min(widest, cosine);
                var (ownCut, nextCut) = GetCorner(-arms[own].Left, arms[next].Right, sine, cosine);
                cuts[own] = Math.Max(cuts[own], ownCut);
                cuts[next] = Math.Max(cuts[next], nextCut);
            }

            var leadsOn = order.All(i =>
                order.Any(j => j != i && (arms[i].LeadsTo(arms[j]) || arms[j].LeadsTo(arms[i]))));
            return new BrushJoin(
                true, cuts, isSharp: arms.Count == 2 && widest > RightCosine, leadsOn: leadsOn);
        }

        // How far from the point the corner between two roads begins on both, when their edges lie so far from the
        // Spines. Behind the place where both edges meet they go on around it.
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
    }
}
