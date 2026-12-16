using System;
using System.Numerics;
using System.Runtime.InteropServices;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    // Two ways to control one view of the city: flying over the ground, or turning freely around its buildings.
    internal class CityDemoScene : DemoScene<Vector3>
    {
        // Front
        public FlyCameraSystem Fly { get; private set; }
        public FreeCameraSystem Free { get; private set; }
        public bool IsFree { get; private set; }
        public override CameraSystem<Vector3> Camera => Current;
        public CameraView3D View => Current.View;
        public bool IsOrthographic => View.Projection.IsOrthographic;
        public bool IsRotating { get; private set; }

        // Internal
        protected override bool HoldsAnchor => IsDragging || IsRotating;
        private CameraSystem3D Current => IsFree ? Free : Fly;
        private CollisionAgency3D _agency;
        private Vector3? _pivot;
        private Vector2 _pointer;
        private const float WorldHeight = 30f;
        private const float FieldOfView = 45f;
        private const float DegreesPerPixel = 0.3f;
        private const float TurnSpeed = 90f;        // Degrees per second


        // Content --------------------
        // Construction
        public CityDemoScene() => Create();

        public override void Reset()
        {
            Dispose();
            Create();
            NotifyChanged();
        }

        public override void Dispose()
        {
            base.Dispose();
            _agency?.Dispose();
        }

        private void Create()
        {
            var space = new CollisionSpace3D();
            Open(space, 120f);

            // Without the physics engine the cameras hold points of the ground or of their own depth instead.
            _agency = OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64
                ? new CollisionAgency3DRapier() : null;
            if (_agency != null) AddColliders(space);

            var view = CreateView(Vector3.Zero, 30f, 35f, 70f, false);
            Fly = new FlyCameraSystem(view, space);
            Free = new FreeCameraSystem(view, space);
            Camera.SetVisibleHeightLimits(10f, 200f);
            IsRotating = false;
        }

        private void AddColliders(CollisionSpace3D space)
        {
            space.Connect(_agency);
            var ground = new Vector3(CityMap.GroundLength, 1f, CityMap.GroundLength);
            space.CreateBoxCollider("Ground", ground, ToPose(new Vector3(0f, -0.5f, 0f)));
            foreach (var lot in CityMap.Lots) space.CreateBoxCollider(lot, lot.Size3D, ToPose(lot.Center3D));

            // Nothing moves here, so one update is enough for the queries to find everything.
            space.Update(0.02f);

            static Transform3D ToPose(Vector3 position) => new(position, Quaternion.Identity);
        }

        // Reaches below the ground too, where the center of the free camera goes when it turns around a building.
        protected override SpatialBounds<Vector3> CreateWorld(float length)
        {
            var corner = new Vector3(length / 2f, WorldHeight, length / 2f);
            return new SpatialBounds<Vector3>(-corner, corner);
        }

        // Cameras
        // The picture stays the same, unless it looks too far up for the fly camera to take it over.
        public void SetFree(bool isFree)
        {
            if (isFree == IsFree) return;

            Release();
            var previous = Current;
            IsFree = isFree;
            Current.SetVisibleHeightLimits(previous.MinVisibleHeight, previous.MaxVisibleHeight);
            Current.SetView(previous.View);
            NotifyChanged();
        }

        // Things at the depth of the center keep their size on the screen.
        public void SetOrthographic(bool isOrthographic)
        {
            Current.SetView(CreateView(View.Center, View.Yaw, View.Pitch, VisibleSize.Y, isOrthographic));
            NotifyChanged();
        }

        private CameraView3D CreateView(Vector3 center, float yaw, float pitch, float height, bool isOrthographic)
        {
            var viewport = new Viewport(Vector2.Zero, Screen);

            // The distance changes nothing in the picture, but it has to leave the whole city in front of the camera.
            if (isOrthographic)
                return new CameraView3D(
                    center, yaw, pitch, 1500f, CameraProjection.Orthographic(height), viewport, 1f, 3000f);

            var distance = height / (2f * MathF.Tan(FieldOfView * MathF.PI / 360f));
            return new CameraView3D(
                center, yaw, pitch, distance, CameraProjection.Perspective(FieldOfView), viewport, 0.5f, 1000f);
        }

        // Frame
        protected override void TurnCamera(float seconds) => Current.Rotate(Turn * TurnSpeed * seconds, 0f);

        // Where a point of the world appears, or null behind the camera.
        public Vector2? ToScreen(Vector3 point)
        {
            var offset = point - View.Position;
            var depth = Vector3.Dot(offset, View.Direction);
            if (depth < View.NearDepth) return null;

            var height = IsOrthographic ? VisibleSize.Y : VisibleSize.Y * depth / View.Distance;
            return View.Viewport.Center
                + new Vector2(Vector3.Dot(offset, View.Right), Vector3.Dot(offset, View.Up)) * (Screen.Y / height);
        }

        // Pointer
        public override void Press(Vector2 position, bool isSecondary)
        {
            if (!isSecondary)
            {
                base.Press(position, false);
                return;
            }

            // The free camera keeps turning around the point it started at, whatever comes under the pointer later.
            _pivot = IsFree ? FindPoint(position) : null;
            _pointer = position;
            IsRotating = true;
            ShowAnchor(_pivot ?? View.Center);
        }

        public override void MovePointer(Vector2 position)
        {
            if (!IsRotating)
            {
                base.MovePointer(position);
                return;
            }

            // The near side of the city follows the pointer.
            var angle = (position - _pointer) * DegreesPerPixel;
            _pointer = position;
            if (_pivot is { } pivot) Free.Rotate(angle.X, -angle.Y, pivot);
            else Current.Rotate(angle.X, -angle.Y);

            ShowAnchor(_pivot ?? View.Center);
        }

        public override void Release()
        {
            base.Release();
            IsRotating = false;
            _pivot = null;
        }

        protected override Vector3? FindPoint(Vector2 position)
        {
            if (!(View.Project(position) is { } ray)) return null;

            return Space.Raycast(ray.Origin, ray.Direction, out var hit, ray.MaxDistance, Current.AnchorFilter)
                ? hit.Point : null;
        }

        // Settings
        public override void ShowWorld()
        {
            // High enough for the corners of the world to stay on the screen while it turns.
            var height = WorldLength * 1.5f * MathF.Max(1f, Screen.Y / Screen.X);
            Current.SetView(CreateView(Vector3.Zero, View.Yaw, 50f, height, IsOrthographic));
            NotifyChanged();
        }
    }
}
