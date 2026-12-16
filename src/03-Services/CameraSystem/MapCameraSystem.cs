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


        // Content
        public MapCameraSystem(CameraView2D view, CollisionSpace<Vector2> space = null) : base(view, space) =>
            SetView(view);

        public Vector2? Project(Vector2 screenPosition) => View.Project(screenPosition);

        protected override Vector2 GetMovement(Vector2 amount) => amount;

        // A 2D screen position always means one point of the plane, whether or not a collider is there.
        protected override Vector2? FindAnchor(Vector2 screenPosition) => View.ToWorld(screenPosition);
        protected override Vector2? FindDragPoint(Vector2 anchor, Vector2 screenPosition) =>
            View.ToWorld(screenPosition);

        protected override Vector2 LimitCenter(CameraView<Vector2> view, SpatialBounds<Vector2> bounds)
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
