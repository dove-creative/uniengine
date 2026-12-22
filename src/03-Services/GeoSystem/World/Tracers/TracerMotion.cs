using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Moves a planar Tracer of an ECS World by the same rules as the Tracer of the domain. It has nothing but values
    /// and calls nothing but the network, so that Burst can compile it for the Unity agency.
    /// </summary>
    public struct TracerMotion
    {
        // Front --------------------
        // Place
        public ulong Route { get; private set; }
        /// <summary>
        /// The Segment of a Tracer that is on no Route.
        /// </summary>
        public ulong Segment { get; private set; }
        public Location Location { get; private set; }
        public LocationBasis LocationBasis { get; private set; }
        public TracerState State =>
            Route != 0 ? TracerState.Tracking : Segment != 0 ? TracerState.Rolling : TracerState.Derailed;

        // Place on the ground
        /// <summary>
        /// The Segment under the Tracer, on a Route or not. It is known after Refresh or Move.
        /// </summary>
        public ulong TerminalSegment { get; private set; }
        public Location TerminalLocation { get; private set; }
        /// <summary>
        /// The number of the span of the Route that the Tracer is on.
        /// </summary>
        public int SpanIndex { get; private set; }

        // Wheel
        public MoveFailureOption MoveFailureOption { get; set; }
        /// <summary>
        /// How many of the reserved routes the last Move used up.
        /// </summary>
        public int UsedReservations { get; private set; }

        // Pose
        public bool HasPose { get; private set; }
        public Vector2 Position { get; private set; }
        public float Rotation { get; private set; }

        // Internal
        private struct Spans<TNetwork> : IRouteSpans where TNetwork : struct, ITracerNetwork
        {
            public int Count { get; }
            public RouteSpan this[int index] => _network.GetSpan(_route, index).Span;
            private TNetwork _network;
            private readonly ulong _route;


            public Spans(TNetwork network, ulong route, int count) =>
                (_network, _route, Count) = (network, route, count);
        }


        // Content --------------------
        // Placement
        /// <summary>
        /// Takes the tracer up where the world has it. The place counts only once Refresh found it.
        /// </summary>
        public TracerMotion(ulong route, ulong segment, Location location, LocationBasis basis) : this()
        {
            (Route, Segment, Location, LocationBasis) = (route, segment, location, basis);
            SpanIndex = -1;
        }

        public void SetPose(Vector2 position, float rotation) =>
            (Position, Rotation, HasPose) = (position, rotation, true);

        /// <summary>
        /// Finds the place in the network and the pose there. When there is no such place, the tracer derails and
        /// keeps the pose that it had.
        /// </summary>
        public bool Refresh<TNetwork>(ref TNetwork network) where TNetwork : struct, ITracerNetwork
        {
            if (!TryLocate(ref network))
            {
                Derail();
                return false;
            }

            KeepPose(ref network);
            return true;
        }

        private bool TryLocate<TNetwork>(ref TNetwork network) where TNetwork : struct, ITracerNetwork
        {
            if (Route == 0)
            {
                SetTerminal(Segment, Location);
                return Segment != 0 && network.TryGetSegment(Segment, out var segment)
                    && HasPosition(segment, Location, segment.Epsilon);
            }

            if (!network.TryGetRoute(Route, out var route)
                || !TryResolve(ref network, route, Location, out var index, out var terminal, out var local))
                return false;

            // The place on the Segment is a distance, so the one on the Route that follows from it is one as well.
            if (LocationBasis == LocationBasis.Segment && Location.Kind == LocationKind.Rate)
                Location = new Location(
                    (float)GetDirectedDistance(Location, route.Length), isForward: Location.IsForward);
            SpanIndex = index;
            SetTerminal(terminal, local);
            return HasPosition(ref network, terminal, local, route.Epsilon);
        }

        private void SetTerminal(ulong segment, Location location) =>
            (TerminalSegment, TerminalLocation) = (segment, location);

        private bool TryResolve<TNetwork>(
            ref TNetwork network,
            TracerRoute route,
            Location location,
            out int index,
            out ulong segment,
            out Location local)
            where TNetwork : struct, ITracerNetwork
        {
            (segment, local) = (0, default);
            var spans = new Spans<TNetwork>(network, Route, route.SpanCount);
            if (!RouteSpan.TryFind(
                ref spans, location, route.Length, route.Epsilon, SpanIndex, out index, out var distance)) return false;

            var span = network.GetSpan(Route, index);
            if (!network.TryGetSegment(span.Segment, out var source)) return false;

            (segment, local) = (span.Segment, span.Span.ToTerminal(distance, location.IsForward, source.Length));
            return true;
        }

        private void Derail() =>
            (Route, Segment, Location, LocationBasis, TerminalSegment, TerminalLocation) = (
                0, 0, default, LocationBasis.Route, 0, default);

        // A tracer that keeps its place on the Segment rolls on there.
        private void LeaveRoute<TNetwork>(ref TNetwork network) where TNetwork : struct, ITracerNetwork
        {
            KeepPose(ref network);
            if (LocationBasis == LocationBasis.Route) Derail();
            else (Route, Segment, Location) = (0, TerminalSegment, TerminalLocation);
        }

        // Movement --------------------
        /// <summary>
        /// Moves the tracer forward. It is true as long as the tracer moved or could have, and the way that is left
        /// lies behind the end of the Route or of the last Segment.
        /// </summary>
        public bool Move<TNetwork>(
            ref TNetwork network, float distance, ReadOnlySpan<int> reservedRoutes, out float remaining)
            where TNetwork : struct, ITracerNetwork
        {
            UsedReservations = 0;
            remaining = distance;
            if (!TryLocate(ref network))
            {
                Derail();
                return false;
            }

            if (State == TracerState.Tracking && distance > 0f)
            {
                AdvanceOnRoute(ref network, distance, out var advanced);
                remaining = (float)(distance - advanced);
            }

            if (State == TracerState.Derailed) return false;
            var canMove = State == TracerState.Tracking || MoveFailureOption != MoveFailureOption.TrackingFailure;
            if (State == TracerState.Rolling && canMove) Roll(ref network, reservedRoutes, ref remaining);

            KeepPose(ref network);
            return canMove;
        }

        private void AdvanceOnRoute<TNetwork>(ref TNetwork network, double requested, out double advanced)
            where TNetwork : struct, ITracerNetwork
        {
            advanced = 0d;
            network.TryGetRoute(Route, out var route);
            var traveled = GetDirectedDistance(Location, route.Length);
            var step = Math.Min(requested, route.Length - traveled);
            if (step == 0d) return;

            var target = AtDistance(Location, traveled + step, route.Length);
            if (!TryResolve(ref network, route, target, out var last, out _, out var destination))
            {
                LeaveRoute(ref network);
                return;
            }

            var forward = target.IsForward;
            var direction = last >= SpanIndex ? 1 : -1;
            for (var i = SpanIndex; ; i += direction)
            {
                var span = network.GetSpan(Route, i);
                var boundary = forward ? span.Span.End : span.Span.Start;
                if (!network.TryGetSegment(span.Segment, out var segment))
                {
                    LeaveRoute(ref network);
                    return;
                }

                var local = i == last ? destination : span.Span.ToTerminal(boundary, forward, segment.Length);
                if (!HasPosition(segment, local, route.Epsilon))
                {
                    LeaveRoute(ref network);
                    return;
                }

                SetTerminal(span.Segment, local);
                SpanIndex = i;
                if (i == last)
                {
                    Location = target;
                    advanced = step;
                    return;
                }

                var directedBoundary = Math.Clamp(
                    forward ? boundary : route.Length - boundary, traveled, traveled + step);
                Location = AtDistance(target, directedBoundary, route.Length);
                advanced = directedBoundary - traveled;
            }
        }

        private void Roll<TNetwork>(ref TNetwork network, ReadOnlySpan<int> reservedRoutes, ref float remaining)
            where TNetwork : struct, ITracerNetwork
        {
            double requested = remaining, traveled = 0d;
            // The exit that every later one is compared with. It moves on after twice as many exits each time, so that
            // a lap is found without a list of all exits.
            var (markSegment, markForward, markReservations, markTraveled) = (0UL, false, 0, 0d);
            var (steps, stepsToMark) = (0, 1);

            while (requested > traveled)
            {
                network.TryGetSegment(Segment, out var edge);
                var distance = GetDirectedDistance(Location, edge.Length);
                var available = edge.Length - distance;
                var pending = requested - traveled;
                SetRollingPlace(Segment, AtDistance(Location, distance + Math.Min(pending, available), edge.Length));
                if (pending <= available)
                {
                    remaining = 0f;
                    return;
                }

                traveled += available;
                if (markSegment == Segment && markForward == Location.IsForward
                    && markReservations == UsedReservations)
                {
                    // Identical exit and reservations imply the same lap. Keep an exact final lap for endpoint
                    // ownership.
                    var lap = traveled - markTraveled;
                    if (lap <= 0d) break;
                    var tail = (requested % lap - traveled % lap) % lap;
                    if (tail < 0d) tail += lap;
                    if (tail == 0d)
                    {
                        remaining = 0f;
                        return;
                    }

                    (requested, traveled) = (tail, 0d);
                    (markSegment, steps, stepsToMark) = (0, 0, 1);
                }
                else if (++steps == stepsToMark)
                {
                    (markSegment, markForward, markReservations, markTraveled) = (
                        Segment, Location.IsForward, UsedReservations, traveled);
                    (steps, stepsToMark) = (0, stepsToMark * 2);
                }

                if (!TryExit(ref network, edge, reservedRoutes)) break;
            }

            remaining = (float)(requested - traveled);
        }

        private void SetRollingPlace(ulong segment, Location location) =>
            (Segment, Location, TerminalSegment, TerminalLocation) = (segment, location, segment, location);

        // Goes on into the Segment that a reservation tells, or else into the one that turns the least.
        private bool TryExit<TNetwork>(ref TNetwork network, TracerSegment incoming, ReadOnlySpan<int> reservedRoutes)
            where TNetwork : struct, ITracerNetwork
        {
            var node = Location.IsForward ? incoming.To : incoming.From;
            if (node == 0) return false;

            var count = 0;
            var nodeSegments = network.GetSegmentCount(node);
            for (int i = 0; i < nodeSegments; i++)
                if (TryEnter(ref network, node, i, out _, out _, out _)) count++;
            if (count == 0) return false;

            var isReserved = count > 1 && UsedReservations < reservedRoutes.Length;
            var chosen = isReserved ? reservedRoutes[UsedReservations] : -1;
            if ((uint)chosen >= (uint)count)
            {
                chosen = 0;
                var arrival = 0f;
                if (count > 1 && TryGetPose(ref network, Segment, incoming,
                    new Location(incoming.Length, isForward: Location.IsForward), incoming.Epsilon, out _, out arrival))
                    chosen = FindLeastTurn(ref network, node, nodeSegments, arrival);
            }

            for (int i = 0; i < nodeSegments; i++)
            {
                if (!TryEnter(ref network, node, i, out var next, out _, out var forward) || chosen-- > 0) continue;

                SetRollingPlace(next, new Location(0f, isForward: forward));
                if (isReserved) UsedReservations++;
                return true;
            }

            return false;
        }

        private int FindLeastTurn<TNetwork>(ref TNetwork network, ulong node, int nodeSegments, float arrival)
            where TNetwork : struct, ITracerNetwork
        {
            var (best, chosen, candidate) = (double.PositiveInfinity, 0, -1);

            for (int i = 0; i < nodeSegments; i++)
            {
                if (!TryEnter(ref network, node, i, out var id, out var segment, out var forward)) continue;
                candidate++;
                if (!TryGetPose(ref network, id, segment, new Location(0f, isForward: forward), segment.Epsilon,
                    out _, out var departure)) continue;

                var turn = (double)departure - arrival;
                var angle = Math.Abs(turn - 360d * Math.Floor(turn / 360d + 0.5d));
                if ((float)angle < (float)best) (best, chosen) = (angle, candidate);
            }

            return chosen;
        }

        // Whether the tracer can go from a Node into its Segment at an index. The one that it comes from is not one.
        private bool TryEnter<TNetwork>(
            ref TNetwork network, ulong node, int index, out ulong id, out TracerSegment segment, out bool forward)
            where TNetwork : struct, ITracerNetwork
        {
            id = network.GetSegment(node, index);
            (segment, forward) = (default, false);
            if (id == Segment || !network.TryGetSegment(id, out segment)) return false;
            if (segment.Length <= 0f || segment.From == 0 || segment.To == 0) return false;

            forward = segment.From == node;
            var direction = forward ? TraversalOptions.Forward : TraversalOptions.Backward;
            return (segment.TraversalOptions & direction) != 0
                && HasPosition(segment, new Location(0f, isForward: forward), segment.Epsilon);
        }

        // Pose --------------------
        private void KeepPose<TNetwork>(ref TNetwork network) where TNetwork : struct, ITracerNetwork
        {
            if (TerminalSegment == 0 || !network.TryGetSegment(TerminalSegment, out var segment)) return;

            var epsilon = Route != 0 && network.TryGetRoute(Route, out var route) ? route.Epsilon : segment.Epsilon;
            if (TryGetPose(ref network, TerminalSegment, segment, TerminalLocation, epsilon,
                out var position, out var rotation))
                SetPose(position, rotation);
        }

        private bool HasPosition<TNetwork>(ref TNetwork network, ulong id, Location location, float epsilon)
            where TNetwork : struct, ITracerNetwork =>
            network.TryGetSegment(id, out var segment) && HasPosition(segment, location, epsilon);

        private bool HasPosition(TracerSegment segment, Location location, float epsilon) =>
            segment.HasShape && segment.Length > epsilon
            && location.TryGetDistance(segment.Length, epsilon, out _);

        private bool TryGetPose<TNetwork>(
            ref TNetwork network,
            ulong id,
            TracerSegment segment,
            Location location,
            float epsilon,
            out Vector2 position,
            out float rotation)
            where TNetwork : struct, ITracerNetwork
        {
            (position, rotation) = (default, 0f);
            if (!segment.HasShape || segment.Length <= epsilon
                || !location.TryGetDistance(segment.Length, epsilon, out var distance)) return false;

            var turn = location.IsForward ? 0f : 180f;
            if (segment.HingeCount == 0)
            {
                position = UniMath.Lerp(segment.Start, segment.End, (double)distance / segment.Length);
                rotation = UniMath.Rotation(segment.Start, segment.End) + turn;
                return true;
            }

            int low = 0, high = segment.HingeCount - 1;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                var end = network.GetHinge(id, middle + 1).Distance;
                if (distance > end || (location.IsForward && distance == end)) low = middle + 1;
                else high = middle;
            }

            var index = Math.Min(low, segment.HingeCount - 2);
            var (from, to) = (network.GetHinge(id, index), network.GetHinge(id, index + 1));
            var rate = ((double)distance - from.Distance) / ((double)to.Distance - from.Distance);
            position = UniMath.Lerp(from.Position, to.Position, rate);
            rotation = from.Rotation + turn;
            return true;
        }

        // Distances
        private static double GetDirectedDistance(Location location, float length)
        {
            var distance = location.Kind == LocationKind.Rate
                ? (double)location.Value * length : location.Value;
            return Math.Clamp(distance, 0d, length);
        }

        private static Location AtDistance(Location location, double distance, float length) => new(
            (float)(location.Kind == LocationKind.Rate ? distance / length : distance),
            location.Kind, location.IsForward);
    }
}
