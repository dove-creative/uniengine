using System;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.GeoSystem.RouteSystem.Planar
{
    public readonly struct SegmentView : ISegmentView
    {
        public IReadOnlySegment Source { get; }
        public bool IsForward { get; }
        Geometry.IReadOnlySegment ISegmentView.Source => Source;


        public SegmentView(IReadOnlySegment source, bool isForward = true)
        {
            Source = source ?? throw new ArgumentNullException(nameof(source));
            IsForward = isForward;
        }

        public SegmentView(IReadOnlySegment source, INode from)
            : this(source, source?.IsFromNode(from) ?? throw new ArgumentNullException(nameof(source))) { }
    }
}
