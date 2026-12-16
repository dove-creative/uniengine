using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    public abstract class CameraSystem<TPosition> : ICameraSystem where TPosition : struct
    {
        // Front
        public CameraView<TPosition> View { get; private set; }
        public Vector2 VisibleSize => View.VisibleSize;
        public float MinVisibleHeight { get; private set; } = SmallestHeight;
        public float MaxVisibleHeight { get; private set; } = float.MaxValue;

        // Null means no world bounds and no colliders to hold.
        public CollisionSpace<TPosition> Space { get; }

        // Internal
        private TPosition? _dragAnchor;

        // Not a real limit, but keeps a distance or a ratio from rounding to zero.
        private const float SmallestHeight = 1e-30f;


        // Content --------------------
        // Construction
        // A derived constructor calls SetView once its own limits are ready.
        protected CameraSystem(CameraView<TPosition> view, CollisionSpace<TPosition> space)
        {
            View = SpatialValidation.Required(view, nameof(view));
            Space = space;
        }

        // View
        public void SetView(CameraView<TPosition> view)
        {
            SpatialValidation.Required(view, nameof(view));
            ThrowIfSpaceDisposed();
            View = Limit(view);
        }

        public void SetViewport(Viewport viewport) => SetView(View.WithViewport(viewport));
        public void Update() => SetView(View);

        // Limits the world length shown from the bottom to the top of the screen. A perspective view shows less of what
        // is nearer than its center, so a zoom keeps the minimum at its anchor too.
        public void SetVisibleHeightLimits(float min, float max)
        {
            SpatialValidation.Positive(min, nameof(min));
            SpatialValidation.Positive(max, nameof(max));
            if (min > max) throw new ArgumentException("The minimum height exceeds the maximum.", nameof(min));
            ThrowIfSpaceDisposed();

            (MinVisibleHeight, MaxVisibleHeight) = (min, max);
            Update();
        }

        // Controls
        public void Move(Vector2 amount)
        {
            SpatialValidation.Vector(amount, nameof(amount));
            MoveCenter(SpatialVector<TPosition>.ToVector3(GetMovement(amount)));
        }

        public void BeginDrag(Vector2 screenPosition)
        {
            SpatialValidation.Vector(screenPosition, nameof(screenPosition));
            ThrowIfSpaceDisposed();
            _dragAnchor = View.Viewport.Contains(screenPosition) ? FindDragAnchor(screenPosition) : null;
        }

        public void Drag(Vector2 screenPosition)
        {
            SpatialValidation.Vector(screenPosition, nameof(screenPosition));
            ThrowIfSpaceDisposed();
            if (!(_dragAnchor is { } anchor) || !(FindDragPoint(anchor, screenPosition) is { } point)) return;

            MoveCenter(SpatialVector<TPosition>.ToVector3(anchor) - SpatialVector<TPosition>.ToVector3(point));
        }

        public void EndDrag() => _dragAnchor = null;

        public void Zoom(float factor, Vector2? screenPosition = null)
        {
            SpatialValidation.Positive(factor, nameof(factor));
            if (screenPosition.HasValue) SpatialValidation.Vector(screenPosition.Value, nameof(screenPosition));
            ThrowIfSpaceDisposed();

            TPosition? anchor = null;
            if (screenPosition is { } position && View.Viewport.Contains(position)) anchor = FindAnchor(position);
            var target = anchor ?? View.Center;
            SetView(Magnify(target, LimitFactor(target, factor)));
        }

        // Rules of each camera
        protected abstract TPosition GetMovement(Vector2 amount);

        // Null lets a zoom keep the center, and a drag not begin.
        protected abstract TPosition? FindAnchor(Vector2 screenPosition);
        protected virtual TPosition? FindDragAnchor(Vector2 screenPosition) => FindAnchor(screenPosition);

        // Finds where the screen position meets the plane the camera moves along, through the anchor.
        protected abstract TPosition? FindDragPoint(TPosition anchor, Vector2 screenPosition);

        // Limits how far one zoom may go toward the anchor, besides the limits at the center.
        protected virtual float LimitFactor(TPosition anchor, float factor) => factor;

        protected virtual CameraView<TPosition> Magnify(TPosition anchor, float factor)
        {
            // Limits the length itself, so that the center stays still once the limit is reached.
            var length = LimitLength(View, View.ZoomLength / factor);
            var center = SpatialVector<TPosition>.ToVector3(View.Center);
            center += (SpatialVector<TPosition>.ToVector3(anchor) - center) * (1f - length / View.ZoomLength);
            return View.WithCenter(SpatialVector<TPosition>.FromVector3(center)).WithZoomLength(length);
        }

        // Applies the control limits first and the world bounds last.
        protected virtual CameraView<TPosition> Limit(CameraView<TPosition> view)
        {
            var length = LimitLength(view, view.ZoomLength);
            if (length != view.ZoomLength) view = view.WithZoomLength(length);
            if (!(Space?.Bounds is { } bounds)) return view;

            var center = LimitCenter(view, bounds);
            return EqualityComparer<TPosition>.Default.Equals(center, view.Center) ? view : view.WithCenter(center);
        }

        protected abstract TPosition LimitCenter(CameraView<TPosition> view, SpatialBounds<TPosition> bounds);

        protected float LimitLength(CameraView<TPosition> view, float length) => Math.Clamp(
            length, view.ToZoomLength(MinVisibleHeight), view.ToZoomLength(MaxVisibleHeight));

        private void MoveCenter(Vector3 offset) =>
            SetView(View.WithCenter(SpatialVector<TPosition>.FromVector3(
                SpatialVector<TPosition>.ToVector3(View.Center) + offset)));

        protected void ThrowIfSpaceDisposed()
        {
            if (Space != null && !Space.IsValid) throw new ObjectDisposedException(nameof(Space));
        }
    }
}
