using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;

namespace BlackThunder.UniEngine.Samples.SpatialSystem
{
    public enum ProbeShape { Box, Circle, Capsule }

    // The domain object passed to the space as a subject; contacts and queries lead back to it.
    public class DemoShape
    {
        public string Name { get; }
        public ColliderHandle2D Handle { get; internal set; }


        public DemoShape(string name) => Name = name;
        public override string ToString() => Name;
    }

    // This scenario owns the world and has no UI framework dependency.
    public class SpatialDemoScene : IDisposable
    {
        public const uint ProbeLayer = 1U << 0;
        public const uint ObstacleLayer = 1U << 1;
        public const uint ZoneLayer = 1U << 2;
        public const string SightName = "sight";

        // Front --------------------
        // World
        public IReadOnlyList<DemoShape> Shapes { get; private set; } = Array.Empty<DemoShape>();
        public SpatialBounds<Vector2> Area { get; } = new(new Vector2(-8f, -5f), new Vector2(8f, 5f));
        public SpatialBoundsMode BoundsMode => _space.BoundsMode;

        // Probe
        public DemoShape Probe { get; private set; }
        public ProbeShape ProbeShape { get; private set; }
        public uint ProbeMasks => Probe.Handle.Masks;
        public IReadOnlyList<CollisionInfo<Vector2>> Collisions => Probe.Handle.Collisions;

        // Queries
        public Ray<Vector2> Sight { get; private set; }
        public float SenseRadius { get; private set; }
        public IReadOnlyList<ColliderHandle<Vector2>> Sensed { get; private set; } =
            Array.Empty<ColliderHandle<Vector2>>();

        // Property
        public IReadOnlyList<string> Events { get; }
        public int StayCount { get; private set; }
        public bool IsDisposed { get; private set; }
        public event Action Changed;

        // Internal
        private CollisionAgency2DRapier _agency;
        private CollisionSpace2D _space;
        private readonly List<string> _events = new();
        private int _eventNumber;

        // Queries start inside the probe, so they look only for the other layers.
        private static readonly SpatialQueryFilter _surroundings = new(ObstacleLayer | ZoneLayer);


        // Content --------------------
        // Construction
        public SpatialDemoScene()
        {
            Events = _events.AsReadOnly();
            Reset();
        }

        // A space connects only once, so starting over takes a new agency and a new space.
        public void Reset()
        {
            ThrowIfDisposed();
            ReleaseWorld();

            _agency = new CollisionAgency2DRapier();
            _space = new CollisionSpace2D();
            _space.Connect(_agency);
            _space.SetBounds(Area);

            Probe = new DemoShape("Probe");
            var box = new DemoShape("Box");
            var circle = new DemoShape("Circle");
            var capsule = new DemoShape("Capsule");
            var zone = new DemoShape("Zone");

            // Other shapes meet only the probe. Both sides have to allow a pair, so the probe can still refuse them.
            box.Handle = _space.CreateBoxCollider(
                box, new Vector2(2.4f, 1.2f), Pose(0.5f, 2.6f, 25f), layers: ObstacleLayer, masks: ProbeLayer);
            circle.Handle = _space.CreateCircleCollider(
                circle, 0.9f, Pose(4.8f, 0f), layers: ObstacleLayer, masks: ProbeLayer);
            capsule.Handle = _space.CreateCapsuleCollider(
                capsule,
                new Vector2(3f, 1f),
                CapsuleDirection2D.Horizontal,
                Pose(0.5f, -2.8f, -15f),
                layers: ObstacleLayer,
                masks: ProbeLayer);
            zone.Handle = _space.CreateBoxCollider(
                zone, new Vector2(2.6f, 3f), Pose(-5.6f, -2.8f), layers: ZoneLayer, masks: ProbeLayer);
            zone.Handle.IsTrigger = true;

            ProbeShape = ProbeShape.Box;
            Probe.Handle = CreateProbe(ProbeShape, Pose(-3.5f, 0f), ObstacleLayer | ZoneLayer);
            Shapes = Array.AsReadOnly(new[] { Probe, box, circle, capsule, zone });

            Sight = new Ray<Vector2>(_space.QueryManager, SightName, Vector2.Zero, Vector2.UnitX, 12f, _surroundings);
            SenseRadius = 2.5f;

            _events.Clear();
            _eventNumber = 0;
            StayCount = 0;
            Record("새 월드 연결");

            // Rapier finds new shapes from the first update on.
            Advance(0.016f);
        }

        private ColliderHandle2D CreateProbe(ProbeShape shape, Transform2D pose, uint masks)
        {
            var callbacks = new ColliderCallbacks<Vector2>(
                collisionEnter: info => Record($"접촉 시작  ·  {Describe(info.Subject)}"),
                collisionStay: _ => StayCount++,
                collisionExit: info => Record($"접촉 종료  ·  {Describe(info.Subject)}"),
                triggerEnter: info => Record($"영역 진입  ·  {Describe(info.Subject)}"),
                triggerExit: info => Record($"영역 이탈  ·  {Describe(info.Subject)}"));

            return shape switch
            {
                ProbeShape.Box => _space.CreateBoxCollider(
                    Probe, new Vector2(1.6f, 1f), pose, callbacks, ProbeLayer, masks),
                ProbeShape.Circle => _space.CreateCircleCollider(Probe, 0.7f, pose, callbacks, ProbeLayer, masks),
                ProbeShape.Capsule => _space.CreateCapsuleCollider(
                    Probe, new Vector2(1.8f, 0.8f), CapsuleDirection2D.Horizontal, pose, callbacks, ProbeLayer, masks),
                _ => throw new ArgumentOutOfRangeException(nameof(shape)),
            };
        }

        // World
        public void SetBoundsMode(SpatialBoundsMode mode)
        {
            ThrowIfDisposed();
            if (mode == _space.BoundsMode) return;

            if (mode == SpatialBoundsMode.None) _space.ClearBounds();
            else _space.SetBounds(Area, mode);

            foreach (var shape in Shapes) MoveShape(shape, shape.Handle.Pose.Position);
            Record($"월드 범위  ·  {mode}");
        }

        // Applies settings and contacts first, then refreshes the queries from the new poses.
        public void Advance(float seconds)
        {
            ThrowIfDisposed();
            _space.Update(seconds);

            var pose = Probe.Handle.Pose;
            var radians = pose.Rotation * MathF.PI / 180f;
            Sight.Origin = pose.Position;
            Sight.Direction = new Vector2(MathF.Cos(radians), MathF.Sin(radians));
            _space.QueryManager.Update();
            Sensed = _space.OverlapCircle(pose.Position, SenseRadius, _surroundings);

            Changed?.Invoke();
        }

        // Shapes
        public DemoShape FindShape(Vector2 point)
        {
            ThrowIfDisposed();
            var found = _space.OverlapPoint(point);
            return Shapes.FirstOrDefault(shape => found.Contains(shape.Handle));
        }

        // Bounds describe a range; keeping a center inside it is up to the application.
        public void MoveShape(DemoShape shape, Vector2 position)
        {
            ThrowIfDisposed();
            if (_space.Bounds is { } bounds) position = bounds.Clamp(position);
            shape.Handle.Pose = new Transform2D(position, shape.Handle.Pose.Rotation);
        }

        // Probe
        public void RotateProbe(float degrees)
        {
            ThrowIfDisposed();
            Probe.Handle.Pose = new Transform2D(Probe.Handle.Pose.Position, degrees);
        }

        // A handle keeps its shape for life, so another shape takes a new handle for the same subject.
        public void SetProbeShape(ProbeShape shape)
        {
            ThrowIfDisposed();
            if (shape == ProbeShape) return;

            var previous = Probe.Handle;
            Probe.Handle = CreateProbe(shape, previous.Pose, previous.Masks);
            ProbeShape = shape;
            previous.Dispose();
            Record($"핸들 교체  ·  {shape}");
        }

        public void SetProbeMask(uint layer, bool allowed)
        {
            ThrowIfDisposed();
            var masks = Probe.Handle.Masks;
            Probe.Handle.Masks = allowed ? masks | layer : masks & ~layer;
        }

        // Queries
        public void SetSightDistance(float distance)
        {
            ThrowIfDisposed();
            Sight.MaxDistance = distance;
        }

        public void SetSenseRadius(float radius)
        {
            ThrowIfDisposed();
            if (!(radius > 0f) || float.IsInfinity(radius)) throw new ArgumentOutOfRangeException(nameof(radius));
            SenseRadius = radius;
        }

        // Regular
        // Walls of physical bounds have the space itself as their subject.
        public string Describe(object subject) => ReferenceEquals(subject, _space) ? "범위의 벽" : subject.ToString();

        private Transform2D Pose(float x, float y, float degrees = 0f) => new(new Vector2(x, y), degrees);

        private void Record(string text)
        {
            _events.Insert(0, $"{++_eventNumber:000}  {text}");
            if (_events.Count > 12) _events.RemoveAt(_events.Count - 1);
        }

        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(SpatialDemoScene));
        }

        // The space releases its handles and queries, the agency its native world; neither releases the other.
        private void ReleaseWorld()
        {
            _space?.Dispose();
            _agency?.Dispose();
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            Changed = null;
            ReleaseWorld();
        }
    }
}
