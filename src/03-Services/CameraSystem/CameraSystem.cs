using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    public abstract class CameraSystem<TPosition> : ICameraSystem where TPosition : struct
    {
        // Front
        public CameraView<TPosition> View { get; private set; }
        public Vector2 VisibleSize => View.VisibleSize;

        // Null means no world bounds and no colliders to hold.
        public CollisionSpace<TPosition> Space { get; }

        // Internal
        private TPosition? _dragAnchor;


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

        // Can be given to a Pointer, so that focus and selection use the view being controlled.
        public ScreenProjection<TPosition>? Project(Vector2 screenPosition) => View.Project(screenPosition);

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
            _dragAnchor = View.Viewport.Contains(screenPosition) ? FindAnchor(screenPosition) : null;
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
            SetView(Magnify(anchor ?? View.Center, factor));
        }

        // Rules of each camera
        protected abstract TPosition GetMovement(Vector2 amount);
        protected abstract TPosition? FindAnchor(Vector2 screenPosition);

        // Finds where the screen position meets the plane the camera moves along, through the anchor.
        protected abstract TPosition? FindDragPoint(TPosition anchor, Vector2 screenPosition);

        // Limits the factor itself, so that the center stays still once the limit is reached.
        protected abstract CameraView<TPosition> Magnify(TPosition anchor, float factor);

        // Applies the control limits first and the world bounds last.
        protected abstract CameraView<TPosition> Limit(CameraView<TPosition> view);

        private void MoveCenter(Vector3 offset) =>
            SetView(View.WithCenter(SpatialVector<TPosition>.FromVector3(
                SpatialVector<TPosition>.ToVector3(View.Center) + offset)));

        protected void ThrowIfSpaceDisposed()
        {
            if (Space != null && !Space.IsValid) throw new ObjectDisposedException(nameof(Space));
        }
    }
}
