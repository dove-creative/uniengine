using System;
using System.Collections.Generic;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Finds the terminal Segments that a Route leads along, through other Routes and clips.
    /// </summary>
    public static class TracerSpans
    {
        // Content
        public static TracerSpan[] Create(IGeoEcsWorld world, ulong route) =>
            Create(id => world.TryGet<SegmentData>(id, out var segment) ? segment : null, route);

        internal static TracerSpan[] Create(Func<ulong, SegmentData> find, ulong route)
        {
            var spans = new List<TracerSpan>();
            if (find(route) is { } source) Add(find, route, 0d, source.Length, true, 0d, source.Length, spans);
            return spans.ToArray();
        }

        // Clip limits are expressed in the source's From-based coordinates. It is what TerminalPath does for the
        // objects of the domain.
        private static void Add(
            Func<ulong, SegmentData> find,
            ulong id,
            double low,
            double high,
            bool forward,
            double start,
            double end,
            List<TracerSpan> spans)
        {
            var segment = find(id);
            if (segment == null || segment.Length <= 0f) return;
            if (segment.Views is not { } views)
            {
                spans.Add(new TracerSpan(id, new RouteSpan(
                    start, end, forward ? low : high, forward ? high : low, forward)));
                return;
            }

            // Public Length is a float; a full view must still reach the exact endpoint of its final child.
            double sum = 0d;
            foreach (var view in views) sum += GetLength(find, view);
            if (low == segment.Length) low = sum;
            if (high == segment.Length) high = sum;

            double boundary = forward ? 0d : sum;
            for (int i = 0; i < views.Count; i++)
            {
                var view = views[forward ? i : views.Count - 1 - i];
                var length = GetLength(find, view);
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
                var spanStart = first == high - low ? end : Math.Min(start + first, end);
                var spanEnd = last == high - low ? end : Math.Min(start + last, end);
                var isForward = forward == view.IsForward;

                if (view.IsClip)
                    AddClip(find, view, length, sourceLow, sourceHigh, isForward, spanStart, spanEnd, spans);
                else Add(find, view.Source, sourceLow, sourceHigh, isForward, spanStart, spanEnd, spans);
            }
        }

        private static void AddClip(
            Func<ulong, SegmentData> find,
            ViewData clip,
            float length,
            double low,
            double high,
            bool forward,
            double start,
            double end,
            List<TracerSpan> spans)
        {
            var source = find(clip.Source).Length;
            var origin = Math.Clamp(clip.From.ToDistance(source), 0f, source);
            var destination = Math.Clamp(clip.To.ToDistance(source), 0f, source);
            var isClipForward = origin < destination;

            Add(find, clip.Source, Map(isClipForward ? low : high), Map(isClipForward ? high : low),
                forward == isClipForward, start, end, spans);

            double Map(double distance) => distance == length ? destination
                : Math.Clamp(origin + (isClipForward ? distance : -distance), 0d, source);
        }

        /// <summary>
        /// The length of a step of a Route. A clip that does not lie on its Segment has none.
        /// </summary>
        internal static float GetLength(Func<ulong, SegmentData> find, ViewData view)
        {
            var source = find(view.Source);
            if (source == null) return 0f;
            if (!view.IsClip) return source.Length;
            if (!view.From.TryGetDistance(source.Length, UniMath.Epsilon, out var from)
                || !view.To.TryGetDistance(source.Length, UniMath.Epsilon, out var to)) return 0f;

            var length = Math.Abs(to - from);
            return length <= UniMath.Epsilon ? 0f : length;
        }
    }
}
