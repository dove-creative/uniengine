using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    // Looks at objects from any side, with its center anywhere in the world.
    public class FreeCameraSystem : CameraSystem3D
    {
        public FreeCameraSystem(CameraView3D view, CollisionSpace<Vector3> space = null) : base(view, space) =>
            SetView(view);

        // Turns around a world position, which stays in place on the screen.
        public void Rotate(float yaw, float pitch, Vector3 pivot) => RotateAround(pivot, yaw, pitch);

        // Looking straight up and down is allowed, turning over is not.
        protected override float LimitPitch(float pitch) => Math.Clamp(pitch, -90f, 90f);

        protected override Vector3 GetMovement(Vector2 amount) => View.ToWorld(amount);

        protected override Vector3? FindDragAnchor(Vector2 screenPosition) =>
            FindAnchor(screenPosition) ?? FindPoint(screenPosition, View.Distance);

        // Drags along the plane that faces the camera. Other controls may have left the anchor behind it.
        protected override Vector3? FindDragPoint(Vector3 anchor, Vector2 screenPosition)
        {
            var depth = Vector3.Dot(anchor - View.Position, View.Direction);
            return View.Projection.IsOrthographic || depth > 0f ? FindPoint(screenPosition, depth) : null;
        }

        private Vector3 FindPoint(Vector2 screenPosition, float depth)
        {
            var (origin, step) = View.ToRay(screenPosition);
            return origin + step * depth;
        }

        protected override Vector3 LimitCenter(CameraView<Vector3> view, SpatialBounds<Vector3> bounds) =>
            Vector3.Clamp(view.Center, bounds.Min, bounds.Max);
    }
}
