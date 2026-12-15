using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    // Moves and magnifies an XY plane laid out like a map, keeping the whole screen inside the world bounds.
    public class MapCameraSystem : CameraSystem<Vector2>
    {
        // Front
        public new CameraView2D View => (CameraView2D)base.View;
        public float MinHeight { get; private set; } = float.Epsilon;
        public float MaxHeight { get; private set; } = float.MaxValue;


        // Content
        public MapCameraSystem(CameraView2D view, CollisionSpace<Vector2> space = null) : base(view, space) =>
            SetView(view);

        // Limits the world length shown from the bottom to the top of the screen.
        public void SetHeightLimits(float min, float max)
        {
            SpatialValidation.Positive(min, nameof(min));
            SpatialValidation.Positive(max, nameof(max));
            if (min > max) throw new ArgumentException("The minimum height exceeds the maximum.", nameof(min));
            ThrowIfSpaceDisposed();

            (MinHeight, MaxHeight) = (min, max);
            Update();
        }

        protected override Vector2 GetMovement(Vector2 amount) => amount;

        // A 2D screen position always means one point of the plane, whether or not a collider is there.
        protected override Vector2? FindAnchor(Vector2 screenPosition) => View.ToWorld(screenPosition);
        protected override Vector2? FindDragPoint(Vector2 anchor, Vector2 screenPosition) =>
            View.ToWorld(screenPosition);

        protected override CameraView<Vector2> Magnify(Vector2 anchor, float factor)
        {
            var height = LimitHeight(View.Height / factor);
            var center = View.Center + (anchor - View.Center) * (1f - height / View.Height);
            return new CameraView2D(center, height, View.Viewport);
        }

        protected override CameraView<Vector2> Limit(CameraView<Vector2> view)
        {
            var source = (CameraView2D)view;
            var limited = new CameraView2D(source.Center, LimitHeight(source.Height), source.Viewport);
            return Space?.Bounds is { } bounds ? limited.WithCenter(LimitCenter(limited, bounds)) : limited;
        }

        private float LimitHeight(float height) => Math.Clamp(height, MinHeight, MaxHeight);

        private Vector2 LimitCenter(CameraView2D view, SpatialBounds<Vector2> bounds)
        {
            var half = view.VisibleSize * 0.5f;
            var min = bounds.Min + half;
            var max = bounds.Max - half;
            return new Vector2(
                LimitAxis(view.Center.X, min.X, max.X, bounds.Center.X),
                LimitAxis(view.Center.Y, min.Y, max.Y, bounds.Center.Y));

            // A screen longer than the world cannot fit, so it stays in the middle.
            float LimitAxis(float value, float lower, float upper, float middle) =>
                lower > upper ? middle : Math.Clamp(value, lower, upper);
        }
    }
}
