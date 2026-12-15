using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    // An immutable value of what a camera sees; every control makes a new one.
    public abstract class CameraView<TPosition> where TPosition : struct
    {
        // Front
        // World position at the middle of the viewport.
        public TPosition Center { get; }
        public Viewport Viewport { get; }
        public abstract Vector2 VisibleSize { get; }

        // Internal
        // What a zoom divides: the visible height, or in perspective the distance that decides it.
        internal abstract float ZoomLength { get; }


        // Content
        internal CameraView(TPosition center, Viewport viewport)
        {
            SpatialVector<TPosition>.Validate(center, nameof(center));
            if (viewport.Equals(default)) throw new ArgumentException("A view needs a viewport.", nameof(viewport));
            Center = center;
            Viewport = viewport;
        }

        // Returns null outside the viewport.
        public abstract ScreenProjection<TPosition>? Project(Vector2 screenPosition);

        internal abstract CameraView<TPosition> WithCenter(TPosition center);
        internal abstract CameraView<TPosition> WithViewport(Viewport viewport);
        internal abstract CameraView<TPosition> WithZoomLength(float length);
        internal abstract float ToZoomLength(float visibleHeight);
    }
}
