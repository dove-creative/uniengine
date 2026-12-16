using System.Numerics;

namespace BlackThunder.UniEngine.Simplex
{
    /// <summary>
    /// Where a ray meets the triangle of an item.
    /// </summary>
    public readonly struct SimplexHit3D<T>
    {
        // Front
        public T Item { get; }
        public Vector3 Point { get; }
        /// <summary>
        /// The direction of the side the ray came from.
        /// </summary>
        public Vector3 Normal { get; }
        public float Distance { get; }


        // Content
        public SimplexHit3D(T item, Vector3 point, Vector3 normal, float distance) =>
            (Item, Point, Normal, Distance) = (item, point, normal, distance);
    }
}
