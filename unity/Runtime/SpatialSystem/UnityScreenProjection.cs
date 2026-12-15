using System;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    internal static class UnityScreenProjection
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

        public static ScreenRayProjection? Project(U.Camera camera, N.Vector2 point)
        {
            RequireCamera(camera);
            if (!camera.pixelRect.Contains(new U.Vector2(point.X, point.Y))) return null;
            var ray = camera.ScreenPointToRay(new U.Vector3(point.X, point.Y, 0f));
            var forward = camera.transform.forward;
            var depth = U.Vector3.Dot(ray.origin - camera.transform.position, forward);
            var step = U.Vector3.Dot(ray.direction, forward);
            var distance = step > 0f ? (camera.farClipPlane - depth) / step : 0f;
            if (distance <= 0f) return null;
            return new ScreenRayProjection(new N.Vector3(ray.origin.x, ray.origin.y, ray.origin.z),
                new N.Vector3(ray.direction.x, ray.direction.y, ray.direction.z), distance, Identity(camera));
        }
    }
}
