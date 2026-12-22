using System.Collections.Generic;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.GeoSystem.RouteSystem
{
    public interface ISegmentView
    {
        IReadOnlySegment Source { get; }
        bool IsForward { get; }
    }

    /// <summary>
    /// The way over other segments. To connect its ends means to look for a way between them.
    /// </summary>
    public interface IRoute : IReadOnlySegment, INavSegment
    {
        new INode From { get; }
        new INode To { get; }
        new IEnumerable<INode> Nodes { get; }
        IReadOnlyNode IReadOnlySegment.From => From;
        IReadOnlyNode IReadOnlySegment.To => To;
        IEnumerable<IReadOnlyNode> IReadOnlySegment.Nodes => Nodes;
        INavNode INavSegment.From => From;
        INavNode INavSegment.To => To;
        IEnumerable<INavNode> INavSegment.Nodes => Nodes;

        IReadOnlyList<ISegmentView> Views { get; }
        bool TryGetTerminalSegment(Location location, out IReadOnlySegment segment, out Location terminalLocation,
            float? epsilon = null) =>
            TryGetTerminalSegment(location, -1, out segment, out terminalLocation, out _, epsilon);
        bool TryGetTerminalSegment(Location location, int hintIndex, out IReadOnlySegment segment,
            out Location terminalLocation, out int index, float? epsilon = null) =>
            TerminalPath.For(this).TryResolve(
                location, hintIndex, out segment, out terminalLocation, out index, epsilon);
        bool TryConnectNode(ConnectionSide side, INavNode node);
        void Append(ISegmentView view, bool toTail = true);
        void Remove(IReadOnlySegment segment);
        void Clear();
    }

    public interface IClip : IReadOnlySegment
    {
        new ISegmentPin From { get; }
        new ISegmentPin To { get; }
        IReadOnlySegment SegmentSource { get; }
        bool IsForward { get; }
        bool IsValid { get; }
        void Clear();
    }
}
