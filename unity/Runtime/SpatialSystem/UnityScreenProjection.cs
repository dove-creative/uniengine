using System;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    // Turns a screen position into what a Unity camera shows there, or null where it shows nothing.
    public static class UnityScreenProjection
    {
        public static ScreenProjection<N.Vector3>? Ray(U.Camera camera, N.Vector2 position) =>
            TryCast(camera, position, out var ray, out var distance)
                ? ScreenProjection.Ray(UnityBindingUtility.Common(ray.origin),
                    UnityBindingUtility.Common(ray.direction), distance, Identity(camera))
                : null;

        // A 2D space has no depth, so the camera ray only tells which point of the Z = 0 plane is on the screen.
        public static ScreenProjection<N.Vector2>? Point(U.Camera camera, N.Vector2 position)
        {
            if (!TryCast(camera, position, out var ray, out var distance) || ray.direction.z == 0f) return null;

            var crossing = -ray.origin.z / ray.direction.z;
            if (crossing < 0f || crossing > distance) return null;

            var point = ray.GetPoint(crossing);
            return ScreenProjection.Point(new N.Vector2(point.x, point.y), Identity(camera));
        }

        internal static void RequireCamera(U.Camera camera)
        {
            if (!camera) throw new ObjectDisposedException(nameof(camera));
        }

        internal static object Identity(U.Camera camera)
        {
            RequireCamera(camera);
            return (camera.GetInstanceID(), camera.worldToCameraMatrix, camera.projectionMatrix,
                camera.pixelRect, camera.nearClipPlane, camera.farClipPlane);
        }

        // Casts through the visible depth of the camera; fails outside its viewport.
        private static bool TryCast(U.Camera camera, N.Vector2 position, out U.Ray ray, out float distance)
        {
            RequireCamera(camera);
            ray = default;
            distance = 0f;
            if (!camera.pixelRect.Contains(new U.Vector2(position.X, position.Y))) return false;

            ray = camera.ScreenPointToRay(new U.Vector3(position.X, position.Y, 0f));
            var forward = camera.transform.forward;
            var depth = U.Vector3.Dot(ray.origin - camera.transform.position, forward);
            var step = U.Vector3.Dot(ray.direction, forward);
            distance = step > 0f ? (camera.farClipPlane - depth) / step : 0f;
            return distance > 0f;
        }
    }
}
