using System;
using System.Collections.Generic;

namespace BlackThunder.GeoSystem.Geometry
{
    /// <summary>
    /// A place of a segment where its way can turn, or one of its ends. Between two of them the segment is straight.
    /// </summary>
    public readonly struct Hinge<TPosition, TRotation> : IEquatable<Hinge<TPosition, TRotation>>
    {
        // Front
        public TPosition Position { get; }
        /// <summary>
        /// The way to the next hinge. The last one has the way that leads to it.
        /// </summary>
        public TRotation Rotation { get; }
        /// <summary>
        /// The way along the segment from its start.
        /// </summary>
        public float Distance { get; }


        // Content
        public Hinge(TPosition position, TRotation rotation, float distance) =>
            (Position, Rotation, Distance) = (position, rotation, distance);

        public bool Equals(Hinge<TPosition, TRotation> other) =>
            EqualityComparer<TPosition>.Default.Equals(Position, other.Position)
            && EqualityComparer<TRotation>.Default.Equals(Rotation, other.Rotation)
            && Distance.Equals(other.Distance);
        public override bool Equals(object obj) => obj is Hinge<TPosition, TRotation> other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Position, Rotation, Distance);
    }
}
