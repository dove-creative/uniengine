using BlackThunder.UniEngine.SpatialSystem.Unity;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SelectionSystem.Unity
{
    internal static class UnitySelectionProjection
    {
        public static bool Overlaps(U.Camera camera, N.Vector2 start, N.Vector2 end, U.Bounds bounds)
        {
            UnityScreenProjection.RequireCamera(camera);
            var viewport = camera.pixelRect;
            var xMin = U.Mathf.Max(viewport.xMin, U.Mathf.Min(start.X, end.X));
            var xMax = U.Mathf.Min(viewport.xMax, U.Mathf.Max(start.X, end.X));
            var yMin = U.Mathf.Max(viewport.yMin, U.Mathf.Min(start.Y, end.Y));
            var yMax = U.Mathf.Min(viewport.yMax, U.Mathf.Max(start.Y, end.Y));
            if (xMin > xMax || yMin > yMax) return false;

            var points = new U.Vector3[8];
            var depths = new float[8];
            var minimum = bounds.min;
            var maximum = bounds.max;
            var near = camera.nearClipPlane;
            var far = camera.farClipPlane;
            var projectedMin = new U.Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var projectedMax = new U.Vector2(float.NegativeInfinity, float.NegativeInfinity);
            var any = false;

            void Include(U.Vector3 point)
            {
                var projected = camera.WorldToScreenPoint(point);
                if (float.IsNaN(projected.x) || float.IsInfinity(projected.x) ||
                    float.IsNaN(projected.y) || float.IsInfinity(projected.y)) return;
                any = true;
                projectedMin = U.Vector2.Min(projectedMin, projected);
                projectedMax = U.Vector2.Max(projectedMax, projected);
            }

            for (var i = 0; i < 8; i++)
            {
                points[i] = new U.Vector3((i & 1) == 0 ? minimum.x : maximum.x,
                    (i & 2) == 0 ? minimum.y : maximum.y, (i & 4) == 0 ? minimum.z : maximum.z);
                depths[i] = camera.WorldToScreenPoint(points[i]).z;
                if (depths[i] >= near && depths[i] <= far) Include(points[i]);
            }

            // Clip every box edge to the depth interval before perspective projection.
            for (var i = 0; i < 8; i++)
                for (var bit = 1; bit <= 4; bit <<= 1)
                {
                    if ((i & bit) != 0) continue;
                    var j = i | bit;
                    var delta = depths[j] - depths[i];
                    if (delta == 0f) continue;
                    var nearT = (near - depths[i]) / delta;
                    var farT = (far - depths[i]) / delta;
                    if (nearT >= 0f && nearT <= 1f) Include(U.Vector3.LerpUnclamped(points[i], points[j], nearT));
                    if (farT >= 0f && farT <= 1f) Include(U.Vector3.LerpUnclamped(points[i], points[j], farT));
                }
            return any && projectedMax.x >= xMin && projectedMin.x <= xMax
                && projectedMax.y >= yMin && projectedMin.y <= yMax;
        }
    }
}
