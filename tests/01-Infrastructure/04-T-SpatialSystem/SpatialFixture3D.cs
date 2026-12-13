using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Tests
{
    internal class SpatialFixture3D : IDisposable
    {
        internal class Cell<T>
        {
            public T Value;
            public SpatialProperty<T> Property => new(() => Value, value => Value = value);
            public Cell(T value) => Value = value;
        }

        internal class ColliderState
        {
            public bool Alive = true;
            public int Releases;
            public bool Active = true;
            public Func<bool> Check;
            public Action Prepare;
            public Cell<Transform3D> Pose = new(new(Vector3.Zero, Quaternion.Identity));
            public Cell<bool> Enabled = new(true);
            public Cell<bool> Trigger = new(false);
            public Cell<uint> Layers = new(1U);
            public Cell<uint> Masks = new(uint.MaxValue);
        }

        public bool Alive = true;
        public int Releases;
        public int Disconnects;
        public CollisionAgency3D Agency;
        public CollisionSpace3D Space;
        public ColliderHandle3D First;
        public ColliderHandle3D Second;
        public ColliderState FirstState = new();
        public ColliderState SecondState = new();
        public List<SpatialRaycastHit<Vector3>> Hits = new();
        public List<ColliderHandle3D> Overlaps = new();
        public Action<CollisionNotification<Vector3>> Notify;
        public Vector3 LastDirection;
        public SpatialQueryFilter LastFilter;
        public int QueryCount;
        public int UpdateCount;
        public float ElapsedTime;
        public Action<float> OnUpdate;
        private long _nextRelationship;
        private readonly Dictionary<bool, long> _nativeRelationships = new();
        private readonly Dictionary<bool, long> _lastRelationships = new();


        public SpatialFixture3D()
        {
            Agency = new CollisionAgency3D(new CollisionAgencyBindings3D(
                () => Alive,
                (origin, direction, distance, filter) =>
                {
                    QueryCount++;
                    LastDirection = direction;
                    LastFilter = filter;
                    return Hits.ConvertAll(hit => new AgencyRaycastHit<Vector3>(
                        hit.Collider.ColliderObject, hit.Point, hit.Normal, hit.Distance));
                },
                (pose, size, filter) => Capture(filter),
                (center, radius, filter) => Capture(filter),
                (first, second, radius, filter) => Capture(filter),
                notify =>
                {
                    Notify = value => notify(value.Pair.First == null || value.Pair.Second == null ? default :
                        new AgencyCollisionNotification<Vector3>(value.Pair.First.ColliderObject,
                            value.Pair.Second.ColliderObject,
                            value.IsTrigger, value.Phase, value.RelationshipId, value.ContactPoints));
                    return () => Disconnects++;
                },
                new CollisionAgencyWorldBindings3D(
                    deltaTime => { UpdateCount++; ElapsedTime += deltaTime; OnUpdate?.Invoke(deltaTime); },
                    CreateBox, CreateSphere, CreateCapsule),
                () => Releases++));
            Space = new CollisionSpace3D(Agency);
            First = Create(Bindings(FirstState));
            Second = Create(Bindings(SecondState));
        }

        public ColliderBindings3D Bindings(ColliderState state) => new(
            state.Pose.Property, state.Enabled.Property, state.Trigger.Property,
            () => state.Check?.Invoke() ?? state.Alive,
            (layers, masks) => { state.Layers.Value = layers; state.Masks.Value = masks; }, () => state.Releases++,
                () => state.Active,
            () =>
            {
                state.Prepare?.Invoke();
                if (!state.Enabled.Value || !state.Active) _nativeRelationships.Clear();
                else _nativeRelationships.Remove(!(FirstState.Trigger.Value || SecondState.Trigger.Value));
            });

        private ColliderBindings3D CreatedBindings(Transform3D pose)
        {
            var state = new ColliderState();
            state.Pose.Value = pose;
            return new ColliderBindings3D(
                state.Pose.Property, state.Enabled.Property, state.Trigger.Property,
                () => state.Alive, (layers, masks) => { state.Layers.Value = layers; state.Masks.Value = masks; },
                () => state.Releases++);
        }

        private IColliderObject3D CreateBox(Transform3D pose, Vector3 size) => new ShapeColliderObject(
            Agency, CreatedBindings(pose), (space, colliderObject, subject, callbacks, layers, masks) =>
                new BoxCollider3D(space, colliderObject, new Cell<Vector3>(size).Property,
                    new Cell<Vector3>(Vector3.Zero).Property, subject, callbacks, layers, masks));
        private IColliderObject3D CreateSphere(Transform3D pose, float radius) => new ShapeColliderObject(
            Agency, CreatedBindings(pose), (space, colliderObject, subject, callbacks, layers, masks) =>
                new SphereCollider3D(space, colliderObject, new Cell<float>(radius).Property,
                    new Cell<Vector3>(Vector3.Zero).Property, subject, callbacks, layers, masks));
        private IColliderObject3D CreateCapsule(Transform3D pose, float radius, float height,
            CapsuleDirection3D direction) => new ShapeColliderObject(
            Agency, CreatedBindings(pose), (space, colliderObject, subject, callbacks, layers, masks) =>
                new CapsuleCollider3D(space, colliderObject, new Cell<float>(radius).Property,
                    new Cell<float>(height).Property, new Cell<Vector3>(Vector3.Zero).Property,
                    new Cell<CapsuleDirection3D>(direction).Property, subject, callbacks, layers, masks));

        public ColliderHandle3D Create(ColliderBindings3D bindings) =>
            SpatialTestEvents3D.Bind(Space, new ColliderObject3D(Agency, bindings), new object());

        private sealed class ShapeColliderObject : ColliderObject3D
        {
            private readonly Func<CollisionSpace<Vector3>, IColliderObject3D, object, ColliderCallbacks<Vector3>,
                uint, uint,
                ColliderHandle3D> _create;
            public ShapeColliderObject(CollisionAgency3D agency, ColliderBindings3D bindings,
                Func<CollisionSpace<Vector3>, IColliderObject3D, object, ColliderCallbacks<Vector3>, uint, uint,
                    ColliderHandle3D> create) : base(agency, bindings) => _create = create;
            public override ColliderHandle3D CreateHandle(CollisionSpace<Vector3> space, object subject,
                ColliderCallbacks<Vector3> callbacks, uint layers, uint masks) =>
                _create(space, this, subject, callbacks, layers, masks);
        }

        private IReadOnlyList<IColliderObject<Vector3>> Capture(SpatialQueryFilter filter)
        {
            QueryCount++;
            LastFilter = filter;
            return Overlaps.ConvertAll(handle => handle.ColliderObject);
        }

        public void Send(bool entering, bool trigger = false, bool reverse = false)
        {
            if (entering && !_nativeRelationships.ContainsKey(trigger))
            {
                _nativeRelationships[trigger] = ++_nextRelationship;
                _lastRelationships[trigger] = _nextRelationship;
            }
            if (!_lastRelationships.TryGetValue(trigger, out var id)) id = ++_nextRelationship;
            if (!entering) _nativeRelationships.Remove(trigger);
            Notify(new CollisionNotification<Vector3>(
                reverse ? new CollisionPair<Vector3>(
                    Second,
                    First) : new CollisionPair<Vector3>(First, Second), trigger,
                        entering ? CollisionPhase.Enter : CollisionPhase.Exit, id));
        }

        public void Dispose() => Space.Dispose();
    }
}
