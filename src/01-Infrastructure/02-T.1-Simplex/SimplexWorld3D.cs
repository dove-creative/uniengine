using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.UniEngine.Simplex
{
    /// <summary>
    /// Finds points, line segments, and triangles by where they are. Every shape belongs to an item of the caller.
    /// Items are returned in the order in which they were first set.
    /// </summary>
    public class SimplexWorld3D<T>
    {
        // Front
        public int Count => _nodes.Count;

        // Internal
        private readonly Dictionary<T, SimplexTree3D<T>.Node> _nodes = new();
        private readonly SimplexTree3D<T> _tree = new();
        private long _nextOrder;


        // Content --------------------
        // Items
        /// <summary>
        /// Adds an item, or changes the shape of one that is there already.
        /// </summary>
        public void Set(T item, Simplex3D shape)
        {
            if (_nodes.TryGetValue(item, out var node)) _tree.Remove(node);
            else _nodes.Add(item, node = new SimplexTree3D<T>.Node { Item = item, Order = _nextOrder++ });

            (node.Shape, node.Bounds) = (shape, new SimplexBounds3D(shape));
            _tree.Add(node);
        }

        public bool Remove(T item)
        {
            if (!_nodes.Remove(item, out var node)) return false;

            _tree.Remove(node);
            return true;
        }

        // Overlap
        /// <summary>
        /// Finds every item that is no farther away from the center than the radius.
        /// </summary>
        public IReadOnlyList<T> OverlapSphere(Vector3 center, float radius) => OverlapCapsule(center, center, radius);

        /// <summary>
        /// Finds every item that is no farther away from the line segment than the radius.
        /// </summary>
        public IReadOnlyList<T> OverlapCapsule(Vector3 from, Vector3 to, float radius)
        {
            RequireFinite(from, nameof(from));
            RequireFinite(to, nameof(to));
            if (!(radius >= 0f) || float.IsInfinity(radius)) throw new ArgumentOutOfRangeException(nameof(radius));

            var bounds = new SimplexBounds3D(new Simplex3D(from, to)).Expand(radius);
            var limit = (double)radius * radius;

            return Collect(bounds.Overlaps, node => limit >= (from == to
                ? SimplexGeometry3D.GetDistanceSquared(node.Shape, from)
                : SimplexGeometry3D.GetDistanceSquared(node.Shape, from, to)));
        }

        /// <summary>
        /// Finds every item that reaches into a box of the given size, or touches it.
        /// </summary>
        public IReadOnlyList<T> OverlapBox(Vector3 center, Quaternion rotation, Vector3 size)
        {
            RequireFinite(center, nameof(center));
            RequireFinite(size, nameof(size));
            if (size.X < 0f || size.Y < 0f || size.Z < 0f) throw new ArgumentOutOfRangeException(nameof(size));
            var length = rotation.LengthSquared();
            if (!(length > 0f) || float.IsInfinity(length)) throw new ArgumentOutOfRangeException(nameof(rotation));

            rotation = Quaternion.Normalize(rotation);
            var half = (Double3)size * 0.5d;
            var bounds = new SimplexBounds3D(center, center).Expand(half.Length);

            return Collect(bounds.Overlaps, node =>
                SimplexGeometry3D.OverlapsBox(node.Shape, center, rotation, half));
        }

        private IReadOnlyList<T> Collect(
            Func<SimplexBounds3D, bool> isNear, Func<SimplexTree3D<T>.Node, bool> isFound) =>
            _tree.Find(isNear).Where(isFound).OrderBy(node => node.Order).Select(node => node.Item).ToArray();

        // Ray
        /// <summary>
        /// Finds every triangle a ray meets, from either side, the nearest first. Points and line segments have no
        /// area to be met.
        /// </summary>
        public IReadOnlyList<SimplexHit3D<T>> Raycast(
            Vector3 origin, Vector3 direction, float maxDistance = float.PositiveInfinity)
        {
            RequireFinite(origin, nameof(origin));
            RequireFinite(direction, nameof(direction));
            if (!(maxDistance >= 0f)) throw new ArgumentOutOfRangeException(nameof(maxDistance));
            var step = (Double3)direction;
            if (step.LengthSquared == 0d) throw new ArgumentOutOfRangeException(nameof(direction));

            step *= 1d / step.Length;
            var hits = new List<(long Order, SimplexHit3D<T> Hit)>();

            foreach (var node in _tree.Find(bounds => bounds.IsHit(origin, step, maxDistance)))
            {
                if (!SimplexGeometry3D.TryHit(node.Shape, origin, step, out var distance, out var normal)) continue;
                if (distance > maxDistance) continue;

                var point = (Vector3)(origin + step * distance);
                hits.Add((node.Order, new SimplexHit3D<T>(node.Item, point, (Vector3)normal, (float)distance)));
            }

            return hits.OrderBy(hit => hit.Hit.Distance).ThenBy(hit => hit.Order).Select(hit => hit.Hit).ToArray();
        }

        // Crossing
        /// <summary>
        /// Finds every two triangles that pass through each other, and leaves out those the filter rejects.
        /// See <see cref="Simplex3D.TryCross"/> for what counts as passing through.
        /// </summary>
        public IReadOnlyList<SimplexPair3D<T>> FindCrossings(Func<T, T, bool> filter = null)
        {
            var pairs = new List<SimplexPair3D<T>>();

            foreach (var node in _nodes.Values.Where(node => node.Shape.Count == 3).OrderBy(node => node.Order))
            {
                // Each of them finds the other, and only the earlier one goes on.
                var others = _tree.Find(node.Bounds.Overlaps)
                    .Where(other => other.Order > node.Order && other.Shape.Count == 3)
                    .Where(other => filter == null || filter(node.Item, other.Item))
                    .OrderBy(other => other.Order);

                foreach (var other in others)
                {
                    if (node.Shape.TryCross(other.Shape, out var crossing))
                        pairs.Add(new SimplexPair3D<T>(node.Item, other.Item, crossing));
                }
            }

            return pairs;
        }

        private static void RequireFinite(Vector3 value, string name)
        {
            if (!UniMath.IsFinite(value)) throw new ArgumentOutOfRangeException(name);
        }
    }
}
