using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Track = BlackThunder.UniTraffic.BrushArm.Track;

namespace BlackThunder.UniTraffic
{
    // How roads come to some lanes of another one somewhere between both of its ends. Only those lanes give a part to
    // the Junction, together with all others up to the side to which the roads lead. So vehicles of all of them can go
    // there, and the rest of the road goes on beside it.
    internal class BrushBeside
    {
        // Front --------------------
        public BrushFault Fault { get; private set; }
        // How much of each road is left out, in the order of the roads.
        public float[] Cuts { get; }
        // Whether vehicles can go on between each road and the other one. Otherwise it only lies there.
        public bool[] AreIn { get; }
        // The part of the lanes, along the line of their road.
        public float From { get; private set; }
        public float To { get; private set; }
        public bool IsRight { get; private set; }
        // Those lanes, from the left to the right.
        public IReadOnlyList<Track> Lanes { get; private set; } = Array.Empty<Track>();
        // Which lanes go on into each other, with the number of the road.
        public IReadOnlyList<(int Road, Track Own, Track Other)> Links => _links;

        // Internal --------------------
        // The Junction begins so far before the place where the roads start, and ends so far behind it, at least.
        private const float MinReach = 1f;
        private const float SideTolerance = 0.001f;
        private readonly List<(int Road, Track Own, Track Other)> _links = new();

        // One of the roads that come there.
        private class Comer
        {
            public int Index;
            public BrushArm Arm;
            // Ahead along the other road, or back.
            public bool IsAhead;
            public bool IsRight;
            public (Track Own, Track Other)[] Pairs;
            public Track[] Outer;
            // Where its edges come out of the other road, ahead and behind.
            public (float Own, float Other) Front;
            public (float Own, float Other) Back;
        }


        // Content --------------------
        // The arm is seen from the start of the road with the lanes, and the room is what other Junctions leave there.
        public BrushBeside(BrushArm source, float along, IReadOnlyList<(BrushArm Arm, float Side)> roads,
            (float From, float To) room)
        {
            (Cuts, AreIn) = (new float[roads.Count], new bool[roads.Count]);
            var comers = roads.Select((road, i) => Look(source, along, road.Arm, road.Side, i))
                .Where(comer => comer != null).ToList();
            if (Fault != BrushFault.None || comers.Count == 0) return;

            // From behind to ahead. All of them lead to the same side.
            comers = comers.OrderBy(comer => comer.Front.Other + comer.Back.Other).ToList();
            IsRight = comers[0].IsRight;
            // Those that go on from what lies before the place would cross the others.
            var isCrossed = comers.Where((comer, i) => comer.IsAhead && comers.Take(i).Any(other => !other.IsAhead)).Any();
            if (isCrossed || comers.Any(comer => comer.IsRight != IsRight))
            {
                Fault = BrushFault.Crossing;
                return;
            }

            From = Math.Min(comers.Min(comer => comer.Back.Other), along - MinReach);
            To = Math.Max(comers.Max(comer => comer.Front.Other), along + MinReach);
            for (int i = 0; i < comers.Count; i++)
            {
                var (own, before) = (comers[i], i == 0 ? null : comers[i - 1]);
                Cuts[own.Index] = Math.Max(Cuts[own.Index], Math.Max(own.Front.Own, own.Back.Own));
                if (before == null) continue;
                // Seen from the place, the next one counterclockwise is the one ahead on the right side.
                var corner = IsRight ? BrushJoin.FindCorner(before.Arm, own.Arm, true)
                    : BrushJoin.FindCorner(own.Arm, before.Arm, true);
                if (corner is not { } cuts)
                {
                    Fault = BrushFault.NoRoom;
                    return;
                }
                var (beforeCut, ownCut) = IsRight ? cuts : (cuts.Next, cuts.Own);
                Cuts[before.Index] = Math.Max(Cuts[before.Index], beforeCut);
                Cuts[own.Index] = Math.Max(Cuts[own.Index], ownCut);
            }

            if (From < room.From || To > room.To)
            {
                // Nearly along the road it only gets out far away.
                var isFlat = comers.All(comer => IsFlat(source.Rail, along, comer.Arm));
                if (!isFlat) Fault = BrushFault.NoRoom;
                Array.Clear(Cuts, 0, Cuts.Length);
                return;
            }

            foreach (var comer in comers)
            {
                AreIn[comer.Index] = true;
                _links.AddRange(comer.Pairs.Select(pair => (comer.Index, pair.Own, pair.Other)));
                var nearest = comer.Pairs.OrderBy(pair => IsRight ? -pair.Other.Side : pair.Other.Side).First().Own;
                _links.AddRange(comer.Outer.Select(track => (comer.Index, nearest, track)));
            }

            var inner = comers.SelectMany(comer => comer.Pairs).Select(pair => pair.Other.Side);
            var last = IsRight ? inner.Min() : inner.Max();
            Lanes = source.Tracks.Where(track => IsRight ? track.Side >= last : track.Side <= last)
                .OrderBy(track => track.Side).ToArray();
        }

        // Whether both have a part of the same lane, and nothing is left between them.
        public bool IsCrowded(BrushBeside other) =>
            From < other.To + BrushPlan.MinLength && other.From < To + BrushPlan.MinLength
            && Lanes.Any(lane => other.Lanes.Any(each => each.Side == lane.Side));

        // Null for a road that only lies there, or with a fault.
        private Comer Look(BrushArm source, float along, BrushArm arm, float side, int index)
        {
            var (way, own) = (source.Rail.GetWay(along), Vector2.Normalize(arm.Way));
            var isAhead = Vector2.Dot(way, own) >= 0f;
            var pairs = FindPairs(isAhead);
            // It can have been turned since it was drawn.
            if (pairs == null && (pairs = FindPairs(!isAhead)) != null) isAhead = !isAhead;
            if (pairs == null)
            {
                Fault = BrushFault.Unmatched;
                return null;
            }

            // Nobody turns back.
            if (BrushJoin.IsNarrow(own, isAhead ? -way : way)) return null;
            var isFlat = IsFlat(source.Rail, along, arm);
            if (arm.Rail.FindSide(source.Rail, side, pairs.Min(pair => pair.Other.Width) / 2f) is not { } isRight)
                return Leave();

            var last = isRight ? pairs.Max(pair => pair.Other.Side) : pairs.Min(pair => pair.Other.Side);
            var direction = pairs.First(pair => pair.Other.Side == last).Other.IsLeaving;
            var outer = source.Tracks.Where(track => isRight ? track.Side > last : track.Side < last).ToArray();
            if (outer.Any(track => track.IsLeaving != direction))
            {
                Fault = BrushFault.Crossing;
                return null;
            }

            // On the right side, the left edge of the road lies ahead.
            var edge = isRight ? source.Right : source.Left;
            var (front, back) = isRight ? (arm.Left, arm.Right) : (arm.Right, arm.Left);
            if (FindCorner(front - arm.Beside, true) is not { } ahead || FindCorner(back - arm.Beside, false) is not { } behind)
                return Leave();
            if (isFlat && Math.Max(ahead.Own, behind.Own) > arm.Rail.Length - 2f * BrushPlan.MinLength) return null;

            return new Comer
            {
                Index = index, Arm = arm, IsAhead = isAhead, IsRight = isRight, Pairs = pairs, Outer = outer,
                Front = ahead, Back = behind,
            };

            Comer Leave()
            {
                if (!isFlat) Fault = BrushFault.NoRoom;
                return null;
            }

            // Of the other road, seen from its start. Its lanes that lead back are those that come here from ahead.
            (Track Own, Track Other)[] FindPairs(bool isAhead)
            {
                var found = arm.Tracks.Select(track => (Own: track, Other: source.Tracks.FirstOrDefault(other =>
                    other.Width == track.Width && other.IsLeaving == (track.IsLeaving == isAhead)
                    && MathF.Abs(other.Side - side - (isAhead ? track.Side : -track.Side)) < SideTolerance))).ToArray();
                return found.Length > 0 && found.All(pair => pair.Other.Width > 0f) ? found : null;
            }

            // Behind the place where both edges meet the corner goes on around it, as between any two roads.
            (float Own, float Other)? FindCorner(float beside, bool isFront)
            {
                if (arm.Rail.FindParting(beside, source.Rail, edge, isRight, BrushJoin.Radius) is not { } place)
                    return null;
                var cosine = Vector2.Dot(arm.Rail.GetWay(place.Along), source.Rail.GetWay(place.Other))
                    * (isFront ? 1f : -1f);
                var round = BrushJoin.GetRound(cosine);
                return (Math.Max(place.Along + round, BrushJoin.MinCut), place.Other + (isFront ? round : -round));
            }
        }

        private static bool IsFlat(BrushRail source, float along, BrushArm arm)
        {
            var (way, own) = (source.GetWay(along), Vector2.Normalize(arm.Way));
            return BrushJoin.IsNarrow(own, way) || BrushJoin.IsNarrow(own, -way);
        }
    }
}
