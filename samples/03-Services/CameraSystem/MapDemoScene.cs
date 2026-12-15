using System;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    // Two cameras over one world: a map to control and a minimap that shows all of it.
    internal class MapDemoScene : DemoScene<Vector2>
    {
        // Front
        public MapCameraSystem Map { get; private set; }
        public MapCameraSystem Minimap { get; private set; }
        public override CameraSystem<Vector2> Camera => Map;

        // Internal
        private bool _onMinimap;
        private const float MinimapLength = 180f;   // Pixels
        private const float MinimapMargin = 16f;


        // Content --------------------
        // Construction
        public MapDemoScene() => Create();

        public override void Reset()
        {
            Dispose();
            Create();
            NotifyChanged();
        }

        private void Create()
        {
            // Without an agency the space needs no physics engine and only provides its bounds.
            Open(new CollisionSpace2D(), 120f);
            Map = new MapCameraSystem(new CameraView2D(Vector2.Zero, 60f, new Viewport(Vector2.Zero, Screen)), Space);
            Map.SetVisibleHeightLimits(10f, 150f);
            Minimap = new MapCameraSystem(new CameraView2D(Vector2.Zero, WorldLength, CreateMinimapViewport()), Space);
            _onMinimap = false;
        }

        protected override SpatialBounds<Vector2> CreateWorld(float length) =>
            new(new Vector2(-length / 2f), new Vector2(length / 2f));

        // Frame
        protected override void UpdateCameras()
        {
            base.UpdateCameras();
            Minimap.Update();
        }

        public override void Resize(Vector2 screen)
        {
            base.Resize(screen);
            Minimap.SetViewport(CreateMinimapViewport());
        }

        private Viewport CreateMinimapViewport() =>
            new(new Vector2(Screen.X - MinimapLength - MinimapMargin, MinimapMargin), new Vector2(MinimapLength));

        // Pointer
        public override void Press(Vector2 position, bool isSecondary)
        {
            _onMinimap = !isSecondary && IsOnMinimap(position);
            if (_onMinimap) LookAtMinimap(position);
            else base.Press(position, isSecondary);
        }

        public override void MovePointer(Vector2 position)
        {
            if (_onMinimap) LookAtMinimap(position);
            else base.MovePointer(position);
        }

        public override void Release()
        {
            if (!_onMinimap) base.Release();

            _onMinimap = false;
        }

        public override void Zoom(float notches, Vector2 position)
        {
            if (!IsOnMinimap(position)) base.Zoom(notches, position);
        }

        // Every position of the screen is a point of the plane.
        protected override Vector2? FindPoint(Vector2 position) => Map.Project(position)?.Origin;

        private bool IsOnMinimap(Vector2 position) => Minimap.View.Viewport.Contains(position);

        // Moves the map to the place under a position of the minimap, which may be dragged past its edge.
        private void LookAtMinimap(Vector2 position)
        {
            var viewport = Minimap.View.Viewport;
            var last = viewport.Position + viewport.Size - Vector2.One;
            if (!(Minimap.Project(Vector2.Clamp(position, viewport.Position, last)) is { } point)) return;

            Map.SetView(new CameraView2D(point.Origin, Map.View.Height, Map.View.Viewport));
            NotifyChanged();
        }

        // Settings
        public override void ShowWorld()
        {
            var height = MathF.Max(WorldLength, WorldLength * Screen.Y / Screen.X) * 1.1f;
            Map.SetView(new CameraView2D(World.Center, height, Map.View.Viewport));
            NotifyChanged();
        }

        public override void SetWorldLength(float length)
        {
            Minimap.SetView(new CameraView2D(World.Center, length, Minimap.View.Viewport));
            base.SetWorldLength(length);
        }
    }
}
