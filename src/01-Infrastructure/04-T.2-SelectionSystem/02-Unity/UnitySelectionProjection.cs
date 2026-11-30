#if UNITY_2022_3_OR_NEWER
using System;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SelectionSystem.Unity
{
    internal static class UnitySelectionProjection
    {
        public static void RequireCamera(U.Camera camera)
        {
            if (!camera) throw new ObjectDisposedException(nameof(camera));
        }

        public static object Identity(U.Camera camera)
        {
            RequireCamera(camera);
            return (camera.GetInstanceID(), camera.worldToCameraMatrix, camera.projectionMatrix,
                camera.pixelRect, camera.nearClipPlane, camera.farClipPlane);
        }

        public static bool Ray(U.Camera camera, N.Vector2 point, out U.Ray ray, out float distance)
        {
            RequireCamera(camera);
            ray = camera.ScreenPointToRay(new U.Vector3(point.X, point.Y, 0f));
            var forward = camera.transform.forward;
            var depth = U.Vector3.Dot(ray.origin - camera.transform.position, forward);
            var step = U.Vector3.Dot(ray.direction, forward);
            distance = step > 0f ? (camera.farClipPlane - depth) / step : 0f;
            return distance > 0f && camera.pixelRect.Contains(new U.Vector2(point.X, point.Y));
        }

        public static bool Overlaps(U.Camera camera, N.Vector2 start, N.Vector2 end, U.Bounds bounds)
        {
            RequireCamera(camera);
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
#endif
