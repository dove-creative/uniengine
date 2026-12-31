using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // How far a checked move or turn can go before another collider blocks it.
    public readonly struct MoveResult2D
    {
        public static MoveResult2D Free => new(1f, null, Vector2.Zero, Vector2.Zero);

        // The part of the requested move or turn that is free, from 0 to 1.
        public float Fraction { get; }
        public bool IsBlocked => Fraction < 1f;

        // The blocking collider, a wall of the physical bounds included; null when nothing blocks.
        public ColliderHandle<Vector2> Collider { get; }
        public Vector2 Point { get; }

        // Points from the blocking collider toward the moving one.
        public Vector2 Normal { get; }


        public MoveResult2D(float fraction, ColliderHandle<Vector2> collider, Vector2 point, Vector2 normal)
        {
            Fraction = fraction;
            Collider = collider;
            Point = point;
            Normal = normal;
        }
    }
}
