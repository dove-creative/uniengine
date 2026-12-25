using System.Numerics;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A place on a line. It stays the same object however the line moves.
    /// </summary>
    public abstract class Point
    {
        // Front --------------------
        // Place
        public Line Line { get; }
        public Vector3 Position => _place.Position;
        /// <summary>
        /// Where the line goes on to from here. On a corner, or a bend of a curve, it is halfway between both legs.
        /// </summary>
        public Vector3 Direction => _place.Direction;
        /// <summary>
        /// The way along the line from its start.
        /// </summary>
        public float Distance => _place.Distance;
        /// <summary>
        /// Whether the line changes its direction at a Node here. The bends of a curve are no corners.
        /// </summary>
        public bool IsCorner => _place.IsCorner;

        // State
        public abstract PointOrigin Origin { get; }
        /// <summary>
        /// Whether the point is one of those that the line has now. A point that lies outside of the line or on
        /// another one comes back as soon as it has a place of its own. Until then it keeps its last one.
        /// </summary>
        public bool IsActive { get; private set; }
        public bool IsDisposed { get; private set; }

        // Internal
        internal Place Place => _place;
        private Place _place;


        // Content
        private protected Point(Line line) => Line = line;

        // How far along the path the point wants to be. NaN when it has no place there.
        internal abstract float GetDistance(LinePath path);

        // Returns whether anything is different from before.
        internal bool MoveTo(Place place)
        {
            if (IsActive && _place.Equals(place)) return false;

            (IsActive, _place) = (true, place);
            return true;
        }

        internal void Leave() => IsActive = false;

        internal virtual void Release() => (IsActive, IsDisposed) = (false, true);

        public override string ToString() => $"{Distance}: {Position}{(IsCorner ? ", corner" : "")}";
    }

    public enum PointOrigin
    {
        /// <summary>
        /// Somebody added the point.
        /// </summary>
        Added,
        /// <summary>
        /// The line put the point to one of its ends.
        /// </summary>
        End,
        /// <summary>
        /// The line put the point to one of its corners.
        /// </summary>
        Corner,
    }
}
