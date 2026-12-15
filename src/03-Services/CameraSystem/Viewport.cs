using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    // Pixels of the screen a camera draws to, measured from the lower left corner of the whole screen.
    public readonly struct Viewport : IEquatable<Viewport>
    {
        public Vector2 Position { get; }
        public Vector2 Size { get; }
        public Vector2 Center => Position + Size * 0.5f;


        public Viewport(Vector2 position, Vector2 size)
        {
            SpatialValidation.Vector(position, nameof(position));
            SpatialValidation.Positive(size.X, nameof(size));
            SpatialValidation.Positive(size.Y, nameof(size));
            Position = position;
            Size = size;
        }

        // The upper edges belong to the neighboring viewport of a split screen.
        public bool Contains(Vector2 screenPosition)
        {
            var offset = screenPosition - Position;
            return offset.X >= 0f && offset.Y >= 0f && offset.X < Size.X && offset.Y < Size.Y;
        }

        public bool Equals(Viewport other) => Position == other.Position && Size == other.Size;
        public override bool Equals(object obj) => obj is Viewport other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Position, Size);
    }
}
