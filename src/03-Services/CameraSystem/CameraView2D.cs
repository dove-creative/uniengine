using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    // An orthographic view whose screen axes follow the world X and Y axes.
    public class CameraView2D : CameraView<Vector2>, IEquatable<CameraView2D>
    {
        // Front
        // World length from the bottom to the top of the viewport.
        public float Height { get; }
        public override Vector2 VisibleSize => new(Height * Viewport.Size.X / Viewport.Size.Y, Height);

        // Internal
        internal override float ZoomLength => Height;


        // Content
        public CameraView2D(Vector2 center, float height, Viewport viewport) : base(center, viewport)
        {
            SpatialValidation.Positive(height, nameof(height));
            Height = height;
            SpatialValidation.Vector(VisibleSize, nameof(height));
        }

        // The view is the identity of the projection, so selectors restart cycling only when the view changes.
        public override ScreenProjection<Vector2>? Project(Vector2 screenPosition) =>
            Viewport.Contains(screenPosition) ? ScreenProjection.Point(ToWorld(screenPosition), this) : null;

        // Also works outside the viewport, where a drag may continue.
        internal Vector2 ToWorld(Vector2 screenPosition) =>
            Center + (screenPosition - Viewport.Center) * (Height / Viewport.Size.Y);

        internal override CameraView<Vector2> WithCenter(Vector2 center) => new CameraView2D(center, Height, Viewport);
        internal override CameraView<Vector2> WithViewport(Viewport viewport) =>
            new CameraView2D(Center, Height, viewport);
        internal override CameraView<Vector2> WithZoomLength(float length) =>
            new CameraView2D(Center, length, Viewport);
        internal override float ToZoomLength(float visibleHeight) => visibleHeight;

        public bool Equals(CameraView2D other) =>
            other != null && Center == other.Center && Height == other.Height && Viewport.Equals(other.Viewport);
        public override bool Equals(object obj) => Equals(obj as CameraView2D);
        public override int GetHashCode() => HashCode.Combine(Center, Height, Viewport);
    }
}
