using System;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.Gdl
{
    // A handle as a part of its line. When the line gets another shape, it is another object but still the same part.
    internal readonly struct GdlHandle<TPosition> : IEquatable<GdlHandle<TPosition>>
    {
        // Front
        public IReadOnlySegment<TPosition> Line { get; }

        // Internal
        private readonly int _index;


        // Content
        public GdlHandle(IReadOnlySegment<TPosition> line, int index) => (Line, _index) = (line, index);

        // Returns null when the line has no such handle.
        public ControlHandle<TPosition> Find() =>
            Line is IShapedSegment<TPosition> { ShaperEntry: { } entry } && _index < entry.Handles.Count
                ? entry.Handles[_index]
                : null;

        // The same part of another line that is there instead.
        public GdlHandle<TPosition> MoveTo(IReadOnlySegment<TPosition> line) => new(line, _index);

        public bool Equals(GdlHandle<TPosition> other) => ReferenceEquals(Line, other.Line) && _index == other._index;
        public override bool Equals(object obj) => obj is GdlHandle<TPosition> other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Line, _index);
    }
}
