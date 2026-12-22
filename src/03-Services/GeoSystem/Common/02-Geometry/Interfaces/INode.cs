using System.Collections.Generic;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.GeoSystem.Geometry
{
    public interface IReadOnlyNode : IReadOnlyNavNode
    {
        new IEnumerable<IReadOnlySegment> Segments { get; }
        IEnumerable<IReadOnlyNavSegment> IReadOnlyNavNode.Segments => Segments;
    }

    public interface INode : IReadOnlyNode, INavNode
    {
        /// <summary>
        /// The segments that end at the node. As an INavNode it has them as INavSegments, which can be connected.
        /// </summary>
        new IEnumerable<IReadOnlySegment> Segments { get; }
    }

    public interface IReadOnlyNode<TPosition> : IReadOnlyNode, IPositioned<TPosition>
    {
        new IEnumerable<IReadOnlySegment<TPosition>> Segments { get; }
        IEnumerable<IReadOnlySegment> IReadOnlyNode.Segments => Segments;
    }

    public interface INode<TPosition> : IReadOnlyNode<TPosition>, INode
    {
        new IEnumerable<IReadOnlySegment<TPosition>> Segments { get; }
        IEnumerable<IReadOnlySegment> INode.Segments => Segments;
    }
}
