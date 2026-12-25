using System.Collections.Generic;

namespace BlackThunder.GeoSystem.Geometry
{
    /// <summary>
    /// Decides the shape of the segments that have an entry of it. What the shaper itself has counts for all of them,
    /// and what an entry has for its segment alone. A shaper that is an IEventSubject tells its segments with
    /// GeoEvents.Shape that they have to be shaped again.
    /// </summary>
    public interface IShaper<TPosition>
    {
        /// <summary>
        /// Whether the shaper decides where its segments start and end. Their nodes are then put on the first and the
        /// last position. Otherwise the positions have to start and end at the given ones.
        /// </summary>
        bool MovesEnds => false;

        // Append an ordered position sequence including both endpoints; false means no usable shape.
        bool TryShape(
            TPosition from,
            TPosition to,
            IReadOnlyDictionary<string, float> values,
            IReadOnlyList<TPosition> handles,
            ICollection<TPosition> positions);

        /// <summary>
        /// Divides a shape at a distance from its start. With the handles that come out, the same shaper makes the two
        /// parts: one up to the place, and one from there on. False means that the shaper cannot do it.
        /// </summary>
        bool TrySplit(
            TPosition from,
            TPosition to,
            IReadOnlyDictionary<string, float> values,
            IReadOnlyList<TPosition> handles,
            float distance,
            out TPosition place,
            out IReadOnlyList<TPosition> frontHandles,
            out IReadOnlyList<TPosition> backHandles)
        {
            (place, frontHandles, backHandles) = (default, null, null);
            return false;
        }
    }
}
