using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    // Adds rotation and anchors on colliders to the shared controls.
    public abstract class CameraSystem3D : CameraSystem<Vector3>
    {
        // Front
        public new CameraView3D View => (CameraView3D)base.View;

        // Chooses the colliders a drag or a zoom can hold.
        public SpatialQueryFilter AnchorFilter { get; set; } = SpatialQueryFilter.Default;


        // Content
        protected CameraSystem3D(CameraView3D view, CollisionSpace<Vector3> space) : base(view, space) { }

        public (Vector3 Origin, Vector3 Direction, float MaxDistance)? Project(Vector2 screenPosition) =>
            View.Project(screenPosition);

        // Turns around the center by degrees: to the right by the yaw and down by the pitch.
        public void Rotate(float yaw, float pitch) => RotateAround(View.Center, yaw, pitch);

        protected void RotateAround(Vector3 pivot, float yaw, float pitch)
        {
            SpatialValidation.Vector(pivot, nameof(pivot));
            SpatialValidation.Finite(yaw, nameof(yaw));
            SpatialValidation.Finite(pitch, nameof(pitch));
            ThrowIfSpaceDisposed();

            // The center keeps its place relative to the pivot as seen from the camera, by the angle really turned.
            var turned = View.With(yaw: View.Yaw + yaw, pitch: LimitPitch(View.Pitch + pitch));
            var offset = View.Center - pivot;
            SetView(turned.With(center: pivot
                + turned.Right * Vector3.Dot(offset, View.Right)
                + turned.Up * Vector3.Dot(offset, View.Up)
                + turned.Direction * Vector3.Dot(offset, View.Direction)));
        }

        protected abstract float LimitPitch(float pitch);

        // Stops before the camera enters what it holds: perspective comes closer to the anchor with every zoom. Nearer
        // than the near depth, the anchor would also be cut from the view. A camera that is already closer stays.
        protected override float LimitFactor(Vector3 anchor, float factor)
        {
            if (factor <= 1f || View.Projection.IsOrthographic) return factor;

            var closest = MathF.Max(View.ToZoomLength(MinVisibleHeight), View.NearDepth);
            var depth = Vector3.Dot(anchor - View.Position, View.Direction);
            return Math.Clamp(depth / closest, 1f, factor);
        }

        protected override Vector3? FindAnchor(Vector2 screenPosition)
        {
            if (Space == null || !(View.Project(screenPosition) is { } ray)) return null;

            return Space.Raycast(ray.Origin, ray.Direction, out var hit, ray.MaxDistance, AnchorFilter)
                ? hit.Point : null;
        }
    }
}
