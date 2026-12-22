using System;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.RouteSystem
{
    public readonly struct SegmentView : ISegmentView
    {
        public IReadOnlySegment Source { get; }
        public bool IsForward { get; }


        public SegmentView(IReadOnlySegment source, bool isForward = true)
        {
            Source = source ?? throw new ArgumentNullException(nameof(source));
            IsForward = isForward;
        }

        public SegmentView(IReadOnlySegment source, INode from)
            : this(source, source?.IsFromNode(from) ?? throw new ArgumentNullException(nameof(source))) { }
    }
}
