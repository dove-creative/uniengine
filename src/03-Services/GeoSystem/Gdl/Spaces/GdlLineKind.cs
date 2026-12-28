using System;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.Gdl
{
    /// <summary>
    /// A kind of line that a domain adds to GDL, as in DEFINE road a FROM p, q WITH two. Every other sentence treats it
    /// like a line, and it can be curved like one. Both parts of one that is split are of the same kind and have the
    /// same value.
    /// </summary>
    public abstract class GdlLineKind<TPosition>
    {
        // Front
        /// <summary>
        /// The word behind DEFINE, in small letters. Its first one begins the names that lines get by themselves.
        /// </summary>
        public string Name { get; }
        /// <summary>
        /// What stands behind WITH.
        /// </summary>
        public GdlValueKind ValueKind { get; }


        // Content
        protected GdlLineKind(string name, GdlValueKind valueKind) =>
            (Name, ValueKind) = (
                name ?? throw new ArgumentNullException(nameof(name)),
                valueKind ?? throw new ArgumentNullException(nameof(valueKind)));

        /// <summary>
        /// Returns false when no such line can be made there, and the sentence fails.
        /// </summary>
        public abstract bool TryCreateLine(
            INode<TPosition> from, INode<TPosition> to, object value, out IReadOnlySegment<TPosition> line);

        public abstract bool Includes(IReadOnlySegment<TPosition> line);

        /// <summary>
        /// What another line has to be made with to be like this one, which is of the kind. The second part of a line
        /// that is split is made with it. APPLY gives a line another one.
        /// </summary>
        public abstract object GetValue(IReadOnlySegment<TPosition> line);

        /// <summary>
        /// Comes when a line of the kind has got a second part, which was made with the same value.
        /// </summary>
        public virtual void Split(IReadOnlySegment<TPosition> front, IReadOnlySegment<TPosition> back) { }

        /// <summary>
        /// Comes when APPLY has made a line with another value, before the first one goes. The new one lies between the
        /// same points and takes its place in everything that the domain remembers of it.
        /// </summary>
        public virtual void Replace(IReadOnlySegment<TPosition> line, IReadOnlySegment<TPosition> made) { }

        /// <summary>
        /// Finds where a line gets a new point when the one at an end of it is dropped alone. The place lies on the
        /// line, and a curve keeps its shape up to there. Returns false when it stays without a point there, like an
        /// ordinary line.
        /// </summary>
        public virtual bool TryFindEnd(
            IReadOnlySegment<TPosition> line, INode<TPosition> dropped, out TPosition place)
        {
            place = default;
            return false;
        }
    }
}
