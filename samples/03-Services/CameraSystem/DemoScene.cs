using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    // What the window needs from a scene, whatever its number of dimensions.
    internal interface IDemoScene : IDisposable
    {
        // State
        Vector2 VisibleSize { get; }
        float MinHeight { get; }
        float MaxHeight { get; }
        float WorldLength { get; }
        bool HasBounds { get; }
        event Action Changed;

        // Held keys: right, up, and a turn to the right are positive.
        Vector2 Direction { get; set; }
        float Turn { get; set; }

        // Frame
        void Advance(float seconds);
        void Resize(Vector2 screen);
        void Reset();

        // Pointer
        void Press(Vector2 position, bool isSecondary);
        void MovePointer(Vector2 position);
        void Release();
        void Zoom(float notches, Vector2 position);

        // Settings
        void ShowWorld();
        void SetMinHeight(float value);
        void SetMaxHeight(float value);
        void SetWorldLength(float length);
        void SetBoundsEnabled(bool enabled);
    }

    // Turns input into requests of the common camera contract, which are the same for a map and for a 3D view.
    internal abstract class DemoScene<TPosition> : IDemoScene where TPosition : struct
    {
        // Front --------------------
        // Camera
        public abstract CameraSystem<TPosition> Camera { get; }
        public Vector2 VisibleSize => Camera.VisibleSize;
        public float MinHeight => Camera.MinVisibleHeight;
        public float MaxHeight => Camera.MaxVisibleHeight;

        // World
        public SpatialBounds<TPosition> World { get; private set; }
        public float WorldLength { get; private set; }
        public bool HasBounds => Space.HasBounds;

        // The point of the world the last control held, shown for a moment afterwards.
        public TPosition? Anchor { get; private set; }
        public bool IsDragging { get; private set; }

        // Control
        public Vector2 Direction { get; set; }
        public float Turn { get; set; }
        public event Action Changed;

        // Internal
        protected CollisionSpace<TPosition> Space { get; private set; }
        protected Vector2 Screen { get; private set; } = new(900f, 600f);
        protected virtual bool HoldsAnchor => IsDragging;
        private float _anchorTime;
        private const float MoveSpeed = 0.8f;       // Screen heights per second
        private const float ZoomStep = 1.2f;        // Factor of one wheel notch
        private const float AnchorSeconds = 0.8f;


        // Content --------------------
        // Construction
        protected void Open(CollisionSpace<TPosition> space, float worldLength)
        {
            Space = space;
            WorldLength = worldLength;
            World = CreateWorld(worldLength);
            Space.SetBounds(World);
            Anchor = null;
            IsDragging = false;
            Direction = Vector2.Zero;
            Turn = 0f;
        }

        public abstract void Reset();
        public virtual void Dispose() => Space.Dispose();
        protected abstract SpatialBounds<TPosition> CreateWorld(float length);

        // Frame
        public void Advance(float seconds)
        {
            var (view, anchor) = (Camera.View, Anchor);

            // Seen from farther away, the same key crosses more of the world.
            if (Direction != Vector2.Zero)
                Camera.Move(Vector2.Normalize(Direction) * (VisibleSize.Y * MoveSpeed * seconds));

            if (Turn != 0f) TurnCamera(seconds);

            // Bounds that changed since the last frame reach the cameras here.
            UpdateCameras();

            _anchorTime -= seconds;
            if (!HoldsAnchor && _anchorTime <= 0f) Anchor = null;
            if (!Camera.View.Equals(view) || !EqualityComparer<TPosition?>.Default.Equals(Anchor, anchor))
                NotifyChanged();
        }

        // A map does not turn.
        protected virtual void TurnCamera(float seconds) { }
        protected virtual void UpdateCameras() => Camera.Update();

        public virtual void Resize(Vector2 screen)
        {
            Screen = screen;
            Camera.SetViewport(new Viewport(Vector2.Zero, screen));
            NotifyChanged();
        }

        // Pointer
        public virtual void Press(Vector2 position, bool isSecondary)
        {
            if (isSecondary) return;

            Camera.BeginDrag(position);
            IsDragging = true;
            ShowAnchor(FindPoint(position));
        }

        public virtual void MovePointer(Vector2 position)
        {
            if (!IsDragging) return;

            Camera.Drag(position);
            NotifyChanged();
        }

        public virtual void Release()
        {
            Camera.EndDrag();
            IsDragging = false;
            _anchorTime = AnchorSeconds;
        }

        public virtual void Zoom(float notches, Vector2 position)
        {
            // A drag goes on holding its own point.
            if (!HoldsAnchor) ShowAnchor(FindPoint(position));

            Camera.Zoom(MathF.Pow(ZoomStep, notches), position);
            NotifyChanged();
        }

        // Only marks what is under the pointer; the camera finds its anchor on its own.
        protected abstract TPosition? FindPoint(Vector2 position);

        protected void ShowAnchor(TPosition? point)
        {
            Anchor = point;
            _anchorTime = AnchorSeconds;
            NotifyChanged();
        }

        // Settings
        public abstract void ShowWorld();

        // The limits push each other, since a minimum above the maximum is refused.
        public void SetMinHeight(float value) => SetHeightLimits(value, MathF.Max(value, MaxHeight));
        public void SetMaxHeight(float value) => SetHeightLimits(MathF.Min(value, MinHeight), value);

        private void SetHeightLimits(float min, float max)
        {
            Camera.SetVisibleHeightLimits(min, max);
            NotifyChanged();
        }

        // Only the space changes; the camera follows at the next frame without being controlled.
        public virtual void SetWorldLength(float length)
        {
            WorldLength = length;
            World = CreateWorld(length);
            if (HasBounds) Space.SetBounds(World);

            NotifyChanged();
        }

        public void SetBoundsEnabled(bool enabled)
        {
            if (enabled) Space.SetBounds(World);
            else Space.ClearBounds();

            NotifyChanged();
        }

        protected void NotifyChanged() => Changed?.Invoke();
    }
}
