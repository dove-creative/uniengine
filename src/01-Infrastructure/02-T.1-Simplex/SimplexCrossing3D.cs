using System.Numerics;

namespace BlackThunder.UniEngine.Simplex
{
    /// <summary>
    /// Where a first triangle passes through a second one.
    /// </summary>
    public readonly struct SimplexCrossing3D
    {
        // Front
        /// <summary>
        /// One end of the line both triangles have in common.
        /// </summary>
        public Vector3 From { get; }
        public Vector3 To { get; }
        /// <summary>
        /// The way out: the first triangle no longer passes through when it moves by Depth in this direction.
        /// It is the shortest of those at a right angle to one of both triangles.
        /// </summary>
        public Vector3 Normal { get; }
        public float Depth { get; }


        // Content
        public SimplexCrossing3D(Vector3 from, Vector3 to, Vector3 normal, float depth) =>
            (From, To, Normal, Depth) = (from, to, normal, depth);
    }

    /// <summary>
    /// Two items of a world whose triangles pass through each other.
    /// </summary>
    public readonly struct SimplexPair3D<T>
    {
        // Front
        public T First { get; }
        public T Second { get; }
        public SimplexCrossing3D Crossing { get; }


        // Content
        public SimplexPair3D(T first, T second, SimplexCrossing3D crossing) =>
            (First, Second, Crossing) = (first, second, crossing);
    }
}
