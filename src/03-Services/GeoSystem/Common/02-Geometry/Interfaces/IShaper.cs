using System.Collections.Generic;

namespace BlackThunder.GeoSystem.Geometry
{
    /// <summary>
    /// Decides the shape of a PolySegment. A shaper that is an IEventSubject tells its PolySegments with
    /// GeoEvents.Shape that they have to be shaped again.
    /// </summary>
    public interface IShaper<TPosition>
    {
        /// <summary>
        /// Whether the shaper decides where the PolySegment starts and ends. Its Nodes are then put on the first and
        /// the last position. Otherwise the positions have to start and end at the given ones.
        /// </summary>
        bool MovesEnds => false;

        // Append an ordered position sequence including both endpoints; false means no usable shape.
        bool TryShape(
            TPosition from,
            TPosition to,
            IReadOnlyDictionary<string, float> values,
            IReadOnlyList<TPosition> handles,
            ICollection<TPosition> positions);
    }
}
