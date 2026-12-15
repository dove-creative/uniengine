using System;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    // Two cameras over one world: a map to control and a minimap that shows all of it.
    internal class CameraDemoScene : IDisposable
    {
        // Front --------------------
        // Cameras
        public MapCameraSystem Map { get; private set; }
        public MapCameraSystem Minimap { get; private set; }

        // World
        public SpatialBounds<Vector2> World { get; private set; }
        public bool HasBounds => _space.HasBounds;

        // The point of the world the last drag or zoom held, shown for a moment afterwards.
        public Vector2? Anchor { get; private set; }
        public bool IsDragging { get; private set; }

        // Control
        // Held movement keys: right and up are positive.
        public Vector2 Direction { get; set; }
        public event Action Changed;

        // Internal
        private CollisionSpace2D _space;
        private Vector2 _screen = new(900f, 600f);
        private float _anchorTime;
        private const float MoveSpeed = 0.8f;       // Screen heights per second
        private const float ZoomStep = 1.2f;        // Factor of one wheel notch
        private const float AnchorSeconds = 0.8f;
        private const float MinimapLength = 180f;   // Pixels
        private const float MinimapMargin = 16f;


        // Content --------------------
        // Construction
        public CameraDemoScene() => Create();

        public void Reset()
        {
            _space.Dispose();
            Create();
            Changed?.Invoke();
        }

        public void Dispose() => _space.Dispose();

        private void Create()
        {
            // Without an agency the space needs no physics engine and only provides its bounds.
            _space = new CollisionSpace2D();
            World = CreateWorld(120f);
            _space.SetBounds(World);

            var (map, minimap) = CreateViewports();
            Map = new MapCameraSystem(new CameraView2D(Vector2.Zero, 60f, map), _space);
            Map.SetVisibleHeightLimits(10f, 150f);
            Minimap = new MapCameraSystem(new CameraView2D(Vector2.Zero, World.Size.Y, minimap), _space);
            Anchor = null;
            IsDragging = false;
            Direction = Vector2.Zero;
        }

        private static SpatialBounds<Vector2> CreateWorld(float length) =>
            new(new Vector2(-length / 2f), new Vector2(length / 2f));

        // Frame
        public void Advance(float seconds)
        {
            var (map, minimap, anchor) = (Map.View, Minimap.View, Anchor);

            // Seen from farther away, the same key crosses more of the world.
            if (Direction != Vector2.Zero)
                Map.Move(Vector2.Normalize(Direction) * (Map.VisibleSize.Y * MoveSpeed * seconds));

            // Bounds that changed since the last frame reach both cameras here.
            Map.Update();
            Minimap.Update();

            _anchorTime -= seconds;
            if (!IsDragging && _anchorTime <= 0f) Anchor = null;
            if (!Map.View.Equals(map) || !Minimap.View.Equals(minimap) || Anchor != anchor) Changed?.Invoke();
        }

        // Screen
        public void Resize(Vector2 screen)
        {
            _screen = screen;
            var (map, minimap) = CreateViewports();
            Map.SetViewport(map);
            Minimap.SetViewport(minimap);
            Changed?.Invoke();
        }

        public bool IsOnMinimap(Vector2 position) => Minimap.View.Viewport.Contains(position);

        private (Viewport Map, Viewport Minimap) CreateViewports()
        {
            var position = new Vector2(_screen.X - MinimapLength - MinimapMargin, MinimapMargin);
            return (new Viewport(Vector2.Zero, _screen), new Viewport(position, new Vector2(MinimapLength)));
        }

        // Controls
        public void BeginDrag(Vector2 position)
        {
            Map.BeginDrag(position);
            IsDragging = true;
            ShowAnchor(position);
        }

        public void Drag(Vector2 position)
        {
            Map.Drag(position);
            Changed?.Invoke();
        }

        public void EndDrag()
        {
            Map.EndDrag();
            IsDragging = false;
            _anchorTime = AnchorSeconds;
        }

        public void Zoom(float notches, Vector2 position)
        {
            // A drag goes on holding its own point.
            if (!IsDragging) ShowAnchor(position);
            Map.Zoom(MathF.Pow(ZoomStep, notches), position);
            Changed?.Invoke();
        }

        // Moves the map to the place under a position of the minimap, which may be dragged past its edge.
        public void LookAtMinimap(Vector2 position)
        {
            var viewport = Minimap.View.Viewport;
            var last = viewport.Position + viewport.Size - Vector2.One;
            if (!(Minimap.Project(Vector2.Clamp(position, viewport.Position, last)) is { } point)) return;

            Map.SetView(new CameraView2D(point.Origin, Map.View.Height, Map.View.Viewport));
            Changed?.Invoke();
        }

        public void ShowWorld()
        {
            var aspect = _screen.X / _screen.Y;
            var height = MathF.Max(World.Size.Y, World.Size.X / aspect) * 1.1f;
            Map.SetView(new CameraView2D(World.Center, height, Map.View.Viewport));
            Changed?.Invoke();
        }

        private void ShowAnchor(Vector2 position)
        {
            Anchor = Map.Project(position)?.Origin;
            _anchorTime = AnchorSeconds;
            Changed?.Invoke();
        }

        // Settings
        // The limits push each other, since a minimum above the maximum is refused.
        public void SetMinHeight(float value) => SetHeightLimits(value, MathF.Max(value, Map.MaxVisibleHeight));
        public void SetMaxHeight(float value) => SetHeightLimits(MathF.Min(value, Map.MinVisibleHeight), value);

        private void SetHeightLimits(float min, float max)
        {
            Map.SetVisibleHeightLimits(min, max);
            Changed?.Invoke();
        }

        // Only the space changes; the map follows at the next frame without being controlled.
        public void SetWorldLength(float length)
        {
            World = CreateWorld(length);
            if (HasBounds) _space.SetBounds(World);
            Minimap.SetView(new CameraView2D(World.Center, length, Minimap.View.Viewport));
            Changed?.Invoke();
        }

        public void SetBoundsEnabled(bool enabled)
        {
            if (enabled) _space.SetBounds(World);
            else _space.ClearBounds();
            Changed?.Invoke();
        }
    }
}
