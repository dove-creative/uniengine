using System;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.RouteSystem
{
    /// <summary>
    /// The spans of a Route from its start, one for each piece of a terminal segment that it leads along.
    /// </summary>
    public interface IRouteSpans
    {
        int Count { get; }
        RouteSpan this[int index] { get; }
    }

    /// <summary>
    /// A piece of a terminal segment that a Route leads along. Start and End lie along the Route, and SegmentStart and
    /// SegmentEnd are the same places along the segment, counted from its From. It has nothing but numbers, so that the
    /// tracers of every world share it.
    /// </summary>
    public readonly struct RouteSpan
    {
        // Front
        public double Start { get; }
        public double End { get; }
        public double SegmentStart { get; }
        public double SegmentEnd { get; }
        public bool IsForward { get; }


        // Content
        public RouteSpan(double start, double end, double segmentStart, double segmentEnd, bool isForward) =>
            (Start, End, SegmentStart, SegmentEnd, IsForward) = (start, end, segmentStart, segmentEnd, isForward);

        public Location ToTerminal(double routeDistance, bool forward, float segmentLength)
        {
            var offset = routeDistance - Start;
            var absolute = routeDistance <= Start ? SegmentStart : routeDistance >= End ? SegmentEnd
                : Math.Clamp(SegmentStart + (IsForward ? offset : -offset),
                    Math.Min(SegmentStart, SegmentEnd), Math.Max(SegmentStart, SegmentEnd));
            var direction = forward == IsForward;
            return new Location((float)(direction ? absolute : segmentLength - absolute), isForward: direction);
        }

        public bool TryToRoute(
            Location location, float segmentLength, float routeLength, float epsilon, out Location routeLocation)
        {
            routeLocation = default;
            if (!location.TryGetDistance(segmentLength, epsilon, out var absolute)) return false;
            var offset = IsForward ? absolute - SegmentStart : SegmentStart - absolute;
            var distance = absolute == SegmentEnd ? End : Start + offset;
            if (distance < Start - epsilon || distance > End + epsilon) return false;
            distance = Math.Clamp(distance, Start, End);
            var forward = location.IsForward == IsForward;
            routeLocation = new Location((float)(forward ? distance : routeLength - distance), isForward: forward);
            return true;
        }

        /// <summary>
        /// Finds the span at a place along the Route. At a boundary it is the one that the direction of the place
        /// reaches first. A hint only saves time.
        /// </summary>
        public static bool TryFind<TSpans>(
            ref TSpans spans,
            Location location,
            float routeLength,
            float epsilon,
            int hint,
            out int index,
            out float distance)
            where TSpans : struct, IRouteSpans
        {
            index = -1;
            distance = 0f;
            var count = spans.Count;
            if (routeLength <= epsilon || !location.TryGetDistance(routeLength, epsilon, out distance)
                || count == 0) return false;

            // Both search paths use the same directional tie-break at a shared boundary.
            var forward = location.IsForward;
            var split = forward ? hint : (long)hint + 1;
            if ((uint)hint >= (uint)count
                || (split > 0 && !IsBefore(spans[(int)split - 1], distance, forward, epsilon))
                || (split < count && IsBefore(spans[(int)split], distance, forward, epsilon)))
            {
                int low = 0, high = count;
                while (low < high)
                {
                    var middle = low + (high - low) / 2;
                    if (IsBefore(spans[middle], distance, forward, epsilon)) low = middle + 1;
                    else high = middle;
                }
                split = low;
            }

            var selected = (int)(forward ? split : split - 1);
            if ((uint)selected >= (uint)count) return false;
            var span = spans[selected];
            if (distance < span.Start - epsilon || distance > span.End + epsilon) return false;

            index = selected;
            return true;
        }

        private static bool IsBefore(in RouteSpan span, float distance, bool forward, float epsilon) =>
            forward ? span.End + epsilon < distance : span.Start - epsilon <= distance;
    }
}
