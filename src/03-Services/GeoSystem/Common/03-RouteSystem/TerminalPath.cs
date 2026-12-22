using System;
using System.Collections.Generic;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.RouteSystem
{
    internal interface ITerminalTolerance
    {
        float Epsilon { get; }
    }

    internal class TerminalSpan
    {
        public IReadOnlySegment Segment { get; }
        public RouteSpan Span { get; }
        public double Start => Span.Start;
        public double End => Span.End;
        public double SegmentStart => Span.SegmentStart;
        public double SegmentEnd => Span.SegmentEnd;
        public bool IsForward => Span.IsForward;
        private readonly ISegmentView[] _views;


        public TerminalSpan(IReadOnlySegment segment, double start, double end, double segmentStart,
            double segmentEnd, bool isForward, List<ISegmentView> views)
        {
            Segment = segment;
            Span = new RouteSpan(start, end, segmentStart, segmentEnd, isForward);
            _views = views.ToArray();
        }

        public bool SameOccurrence(TerminalSpan other)
        {
            if (ReferenceEquals(this, other)) return true;
            if (!ReferenceEquals(Segment, other.Segment) || _views.Length != other._views.Length) return false;
            for (int i = 0; i < _views.Length; i++)
                if (!ReferenceEquals(_views[i], other._views[i])) return false;
            return true;
        }

        public Location ToTerminal(double routeDistance, bool forward) =>
            Span.ToTerminal(routeDistance, forward, Segment.Length);

        public bool TryToRoute(Location location, float epsilon, out Location routeLocation, float length) =>
            Span.TryToRoute(location, Segment.Length, length, epsilon, out routeLocation);
    }

    internal class TerminalPath
    {
        private readonly List<TerminalSpan> _spans = new();
        private readonly IReadOnlySegment _source;
        public TerminalSpan this[int index] => _spans[index];
        public float Epsilon => _source switch
        {
            Route route => route.TerminalEpsilon,
            ITerminalTolerance source => source.Epsilon,
            _ => UniMath.Epsilon
        };

        private readonly struct SpanList : IRouteSpans
        {
            public int Count => _spans.Count;
            public RouteSpan this[int index] => _spans[index].Span;
            private readonly List<TerminalSpan> _spans;


            public SpanList(List<TerminalSpan> spans) => _spans = spans;
        }


        public TerminalPath(IReadOnlySegment source)
        {
            _source = source;
            Add(source, 0, source.Length, true, 0, source.Length, new List<ISegmentView>());
        }

        public static TerminalPath For(IReadOnlySegment source)
        {
            if (source.IsDisposed) throw new ObjectDisposedException(nameof(source));
            return source is Route builtIn ? builtIn.TerminalPath : new TerminalPath(source);
        }

        // Clip limits are expressed in the source's From-based coordinates.
        private void Add(IReadOnlySegment segment, double low, double high, bool forward, double start,
            double end, List<ISegmentView> views)
        {
            if (segment.IsDisposed || segment.Length <= 0f) return;
            if (segment is IClip clip)
            {
                if (!clip.IsValid || clip.SegmentSource == null) return;
                var source = clip.SegmentSource;
                var origin = Math.Clamp(clip.From.Location.ToDistance(source.Length), 0f, source.Length);
                var destination = Math.Clamp(clip.To.Location.ToDistance(source.Length), 0f, source.Length);
                double Map(double distance) => distance == clip.Length ? destination
                    : Math.Clamp(origin + (clip.IsForward ? distance : -distance), 0, source.Length);
                Add(source, Map(clip.IsForward ? low : high), Map(clip.IsForward ? high : low),
                    forward == clip.IsForward, start, end, views);
                return;
            }

            if (segment is IRoute route)
            {
                // Public Length is a float; a full view must still reach the exact endpoint of its final child.
                double sum = 0;
                foreach (var view in route.Views) sum += view.Source.Length;
                if (low == route.Length) low = sum;
                if (high == route.Length) high = sum;
                double boundary = forward ? 0 : sum;
                for (int i = 0; i < route.Views.Count; i++)
                {
                    var view = route.Views[forward ? i : route.Views.Count - 1 - i];
                    var length = view.Source.Length;
                    var from = forward ? boundary : boundary - length;
                    boundary += forward ? length : -length;
                    var left = Math.Max(low, from);
                    var right = Math.Min(high, from + length);
                    if (right < left || length <= 0f) continue;
                    // A clipped join can select either adjacent segment at the exact endpoint.
                    var sourceLow = view.IsForward ? left - from : length - (right - from);
                    var sourceHigh = view.IsForward ? right - from : length - (left - from);
                    var first = forward ? left - low : high - right;
                    var last = forward ? right - low : high - left;
                    views.Add(view);
                    Add(view.Source, sourceLow, sourceHigh, forward == view.IsForward,
                        first == high - low ? end : Math.Min(start + first, end),
                        last == high - low ? end : Math.Min(start + last, end), views);
                    views.RemoveAt(views.Count - 1);
                }
                return;
            }

            _spans.Add(new TerminalSpan(
                segment, start, end, forward ? low : high, forward ? high : low, forward, views));
        }

        public bool TryGetLocation<TPosition>(
            TPosition position,
            float startDistance,
            float endDistance,
            out Location location,
            out double errorSquared,
            bool isForward,
            LocationKind kind,
            float? epsilon)
        {
            if (_source.IsDisposed) throw new ObjectDisposedException(nameof(_source));
            var tolerance = epsilon ?? Epsilon;
            var query = new LocationQuery(_source.Length, startDistance, endDistance,
                isForward, kind, tolerance);
            if (query.HasValidLength) FindLocation(ref query, position, tolerance);
            return query.TryGetResult(out location, out errorSquared);
        }

        public void FindLocation<TPosition>(ref LocationQuery query, TPosition position, float epsilon)
        {
            foreach (var span in _spans)
            {
                var low = Math.Max(query.MinDistance, span.Start);
                var high = Math.Min(query.MaxDistance, span.End);
                if (low > high) continue;

                double Map(double distance) => distance <= span.Start ? span.SegmentStart
                    : distance >= span.End ? span.SegmentEnd
                    : Math.Clamp(span.SegmentStart
                        + (span.IsForward ? distance - span.Start : span.Start - distance),
                        Math.Min(span.SegmentStart, span.SegmentEnd), Math.Max(span.SegmentStart, span.SegmentEnd));
                var start = (float)Map(query.SearchForward ? low : high);
                var end = (float)Map(query.SearchForward ? high : low);
                var segment = (IReadOnlySegment<TPosition>)span.Segment;
                if (!segment.TryGetLocation(position, start, end, out var local, out var error,
                    epsilon: epsilon)) continue;

                var absolute = local.ToDistance(segment.Length);
                var distance = absolute == span.SegmentStart ? span.Start
                    : absolute == span.SegmentEnd ? span.End
                    : span.Start + (span.IsForward ? absolute - span.SegmentStart : span.SegmentStart - absolute);
                // Float child coordinates can round slightly beyond their double parent interval.
                query.Consider(Math.Clamp(distance, low, high), error);
            }
        }

        public int FindOccurrence(TerminalSpan occurrence, int hint)
        {
            if ((uint)hint < (uint)_spans.Count && _spans[hint].SameOccurrence(occurrence)) return hint;
            return _spans.FindIndex(span => span.SameOccurrence(occurrence));
        }

        public bool TryResolve(Location location, int hint, out IReadOnlySegment segment,
            out Location terminalLocation, out int index, float? epsilon = null)
        {
            var tolerance = epsilon ?? Epsilon;
            Location.ValidateEpsilon(tolerance);
            segment = null;
            terminalLocation = default;
            index = -1;
            var spans = new SpanList(_spans);
            if (!RouteSpan.TryFind(ref spans, location, _source.Length, tolerance, hint, out index, out var distance))
                return false;

            var span = _spans[index];
            segment = span.Segment;
            terminalLocation = span.ToTerminal(distance, location.IsForward);
            return true;
        }
    }
}
