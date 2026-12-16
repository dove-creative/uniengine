using System;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Simplex
{
    /// <summary>
    /// A point, a line segment, or a triangle, given by its one, two, or three corners.
    /// </summary>
    public readonly struct Simplex3D
    {
        // Front
        public int Count => _added + 1;
        public Vector3 A { get; }
        /// <summary>
        /// The second corner. The same as A for a point.
        /// </summary>
        public Vector3 B { get; }
        /// <summary>
        /// The third corner. The same as B for a point or a line segment.
        /// </summary>
        public Vector3 C { get; }

        // Internal
        private readonly int _added;


        // Content --------------------
        // Construction
        public Simplex3D(Vector3 a) : this(a, a, a, 0) { }
        public Simplex3D(Vector3 a, Vector3 b) : this(a, b, b, 1) { }
        public Simplex3D(Vector3 a, Vector3 b, Vector3 c) : this(a, b, c, 2) { }

        private Simplex3D(Vector3 a, Vector3 b, Vector3 c, int added)
        {
            if (!UniMath.IsFinite(a)) throw new ArgumentOutOfRangeException(nameof(a));
            if (!UniMath.IsFinite(b)) throw new ArgumentOutOfRangeException(nameof(b));
            if (!UniMath.IsFinite(c)) throw new ArgumentOutOfRangeException(nameof(c));

            (A, B, C) = (a, b, c);
            _added = added;
        }

        // Query
        public Vector3 GetNearest(Vector3 position) => (Vector3)SimplexGeometry3D.GetNearest(this, position);
        public float GetDistance(Vector3 position) =>
            (float)Math.Sqrt(SimplexGeometry3D.GetDistanceSquared(this, position));

        /// <summary>
        /// Finds the line along which two triangles pass through each other. Triangles that only touch, lie in one
        /// plane, or share a corner or a side without going further do not cross.
        /// </summary>
        public bool TryCross(Simplex3D other, out SimplexCrossing3D crossing) =>
            SimplexGeometry3D.TryCross(this, other, out crossing);

        public override string ToString() => Count == 1 ? $"({A})" : Count == 2 ? $"({A}, {B})" : $"({A}, {B}, {C})";
    }
}
