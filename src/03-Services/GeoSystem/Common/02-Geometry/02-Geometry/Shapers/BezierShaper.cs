using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    /// <summary>
    /// A Bezier curve between both ends, whose control points in between are the handles.
    /// </summary>
    // The interface is there once more, because the way to divide a shape replaces the one that it has.
    public abstract class BezierShaper : Shaper, IShaper<Vector2>
    {
        // Content
        protected override bool TryCreatePositions(
            Vector2 from,
            Vector2 to,
            IReadOnlyList<Vector2> handles,
            float targetLength,
            List<Vector2> positions) =>
            BezierSampling.TryCreate(GetControlPoints(from, handles, to), targetLength, positions);

        /// <inheritdoc />
        public bool TrySplit(
            Vector2 from,
            Vector2 to,
            IReadOnlyDictionary<string, float> values,
            IReadOnlyList<Vector2> handles,
            float distance,
            out Vector2 place,
            out IReadOnlyList<Vector2> frontHandles,
            out IReadOnlyList<Vector2> backHandles)
        {
            (place, frontHandles, backHandles) = (default, null, null);
            var points = GetControlPoints(from, handles, to);
            if (handles.Count != RequiredHandleCount || !points.All(UniMath.IsFinite)) return false;
            if (!BezierSampling.TrySplit(
                points, ShaperValues.GetTargetSegmentLength(values), distance, out var front, out var back))
            {
                return false;
            }

            place = back[0];
            frontHandles = front.Skip(1).Take(RequiredHandleCount).ToArray();
            backHandles = back.Skip(1).Take(RequiredHandleCount).ToArray();
            return true;
        }

        private static Vector2[] GetControlPoints(Vector2 from, IReadOnlyList<Vector2> handles, Vector2 to) =>
            handles.Prepend(from).Append(to).ToArray();
    }
}
