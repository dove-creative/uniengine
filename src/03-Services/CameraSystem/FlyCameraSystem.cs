using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    // Travels over the ground and looks down on it, with its center always at the height of the ground.
    public class FlyCameraSystem : CameraSystem3D
    {
        // Front
        public float GroundHeight { get; private set; }
        public float MinPitch { get; private set; } = 10f;
        public float MaxPitch { get; private set; } = 90f;


        // Content --------------------
        // Construction
        public FlyCameraSystem(CameraView3D view, CollisionSpace<Vector3> space = null, float groundHeight = 0f)
            : base(view, space)
        {
            SpatialValidation.Finite(groundHeight, nameof(groundHeight));
            GroundHeight = groundHeight;
            SetView(view);
        }

        // Settings
        // Raises the camera together with the ground.
        public void SetGroundHeight(float height)
        {
            SpatialValidation.Finite(height, nameof(height));
            ThrowIfSpaceDisposed();
            GroundHeight = height;
            SetView(View.With(center: AtGround(View.Center)));
        }

        // A minimum above zero keeps the middle of the screen on the ground.
        public void SetPitchLimits(float min, float max)
        {
            SpatialValidation.Positive(min, nameof(min));
            SpatialValidation.Positive(max, nameof(max));
            if (max > 90f) throw new ArgumentOutOfRangeException(nameof(max), "The pitch cannot exceed 90 degrees.");
            if (min > max) throw new ArgumentException("The minimum pitch exceeds the maximum.", nameof(min));
            ThrowIfSpaceDisposed();

            (MinPitch, MaxPitch) = (min, max);
            Update();
        }

        // Controls
        protected override float LimitPitch(float pitch) => Math.Clamp(pitch, MinPitch, MaxPitch);

        // Up on the screen is ahead over the ground, which the yaw still tells when looking straight down.
        protected override Vector3 GetMovement(Vector2 amount)
        {
            var right = View.Right;
            return right * amount.X + new Vector3(-right.Z, 0f, right.X) * amount.Y;
        }

        protected override Vector3? FindAnchor(Vector2 screenPosition) =>
            base.FindAnchor(screenPosition) ?? FindPoint(screenPosition, GroundHeight);

        protected override Vector3? FindDragPoint(Vector3 anchor, Vector2 screenPosition) =>
            FindPoint(screenPosition, anchor.Y);

        // Finds where the screen position meets a level. Perspective has a horizon and sees only so far. Orthographic
        // rays all look down, and reach back too, because the distance of the camera must not change the picture.
        private Vector3? FindPoint(Vector2 screenPosition, float height)
        {
            var (origin, step) = View.ToRay(screenPosition);
            var depth = (height - origin.Y) / step.Y;
            if (!View.Projection.IsOrthographic && !(depth > 0f && depth <= View.FarDepth)) return null;

            var point = origin + step * depth;
            point.Y = height;
            return point;
        }

        protected override CameraView<Vector3> Magnify(Vector3 anchor, float factor)
        {
            // Back on the ground, a perspective view is farther from its center by the part of the way to an anchor
            // above the ground. A zoom divides only the rest, so the limit has to be applied to the sum.
            var above = View.Projection.IsOrthographic ? 0f : (GroundHeight - anchor.Y) / View.Direction.Y;
            var rest = View.ZoomLength - above;
            var wanted = above + rest / factor;
            var length = LimitLength(View, wanted);
            var scale = length == wanted ? 1f / factor : (length - above) / rest;

            var center = View.Center + (anchor - View.Center) * (1f - scale);
            return View.WithCenter(FindGround(center, View.Direction, out _)).WithZoomLength(length);
        }

        // Limits
        protected override CameraView<Vector3> Limit(CameraView<Vector3> view)
        {
            var source = (CameraView3D)view;
            var pitch = LimitPitch(source.Pitch);
            if (pitch != source.Pitch) source = source.With(pitch: pitch);

            return base.Limit(PlaceOnGround(source));
        }

        // Keeps the picture: perspective keeps the camera in place, orthographic moves it along its direction.
        private CameraView3D PlaceOnGround(CameraView3D view)
        {
            if (view.Center.Y == GroundHeight) return view;

            var center = FindGround(view.Center, view.Direction, out var offset);
            if (view.Projection.IsOrthographic) return view.With(center: center);

            // A camera below the ground does not see it, so it is raised instead.
            return view.Distance + offset > 0f
                ? view.With(center: center, distance: view.Distance + offset)
                : view.With(center: AtGround(view.Center));
        }

        private Vector3 FindGround(Vector3 point, Vector3 direction, out float offset)
        {
            offset = (GroundHeight - point.Y) / direction.Y;
            return AtGround(point + direction * offset);
        }

        private Vector3 AtGround(Vector3 point) => new(point.X, GroundHeight, point.Z);

        protected override Vector3 LimitCenter(CameraView<Vector3> view, SpatialBounds<Vector3> bounds) =>
            AtGround(Vector3.Clamp(view.Center, bounds.Min, bounds.Max));
    }
}
