using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using R2 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier2DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Owns one native world and converts its collision events and queries for the agency.
    internal sealed partial class RapierSpaceContext2D
    {
        // Front
        public CollisionAgency2D Agency { get; private set; }

        // Internal
        private IntPtr _world;
        private IntPtr _events;
        private bool _released;
        // Whether the world changed after the engine last observed it.
        private bool _changed;
        // Colliders that got a new shape after the last observation.
        private readonly HashSet<RapierCollider2D> _reshaped = new();
        private long _nextRelationship;
        private Action<AgencyCollisionNotification<Vector2>> _publish;
        private readonly Dictionary<(uint Index, uint Generation), RapierCollider2D> _colliders = new();


        // Content
        public RapierSpaceContext2D(bool physical = false)
        {
            R2.EnsureAbi();
            _world = R2.r2NewWorld();
            R2.CheckLast();
            _events = R2.r2NewEventCollector();

            try
            {
                R2.CheckLast();
                if (!physical) return;
                _physicalWorld = R2.r2NewWorld();
                R2.CheckLast();
            }
            catch
            {
                if (_events != IntPtr.Zero) R2.r2FreeEventCollector(_events);
                R2.r2FreeWorld(_world);
                throw;
            }
        }

        public void Attach(CollisionAgency2D agency) => Agency = agency;
        public bool IsValid() => !_released;

        public CollisionAgencyBindings2D CreateBindings() => new(
            IsValid, RaycastAll, OverlapPoint, OverlapBox, OverlapCircle, OverlapCapsule,
            callback => { _publish = callback; return () => _publish = null; },
            new CollisionAgencyWorldBindings2D(Update, CreateBox, CreateCircle, CreateCapsule,
                (pose, cellSize, cells) => Create(new RapierCollider2D(pose, cellSize, cells)),
                (pose, parts) => Create(new RapierCollider2D(pose, parts))),
            Release, CreateMoveBindings());

        public ColliderBindings2D ColliderBindings(RapierCollider2D collider)
        {
            var pose = new SpatialProperty<Transform2D>(() => collider.Pose, collider.SetPose);
            var enabled = new SpatialProperty<bool>(() => collider.Enabled, collider.SetEnabled);
            var trigger = new SpatialProperty<bool>(() => collider.IsTrigger, collider.SetTrigger);
            var size = new SpatialProperty<Vector2>(() => collider.Size, collider.SetSize);
            var offset = new SpatialProperty<Vector2>(() => collider.Offset, collider.SetOffset);
            bool IsValid() => !_released && !collider.IsReleased;
            bool IsActive() => collider.Active;
            void Release() => ReleaseCollider(collider);

            switch (collider.Kind)
            {
                case RapierCollider2D.Shape.Box:
                    return new BoxColliderBindings2D(size, offset, pose, enabled, trigger, IsValid, collider.SetFilter,
                        Release, IsActive);
                case RapierCollider2D.Shape.Circle:
                    return new CircleColliderBindings2D(
                        new SpatialProperty<float>(() => collider.Radius, collider.SetRadius), offset, pose, enabled,
                        trigger, IsValid, collider.SetFilter, Release, IsActive);
                case RapierCollider2D.Shape.Tiles:
                    return new TileColliderBindings2D(collider.CellSize,
                        new SpatialProperty<IReadOnlyList<Vector2Int>>(() => collider.Cells, collider.SetCells), pose,
                        enabled, trigger, IsValid, collider.SetFilter, Release, IsActive);
                case RapierCollider2D.Shape.Composite:
                    return new CompositeColliderBindings2D(
                        new SpatialProperty<IReadOnlyList<CompositePart2D>>(() => collider.Parts, collider.SetParts),
                        pose, enabled, trigger, IsValid, collider.SetFilter, Release, IsActive);
                default:
                    return new CapsuleColliderBindings2D(size, offset,
                        new SpatialProperty<CapsuleDirection2D>(() => collider.Direction, collider.SetDirection), pose,
                        enabled, trigger, IsValid, collider.SetFilter, Release, IsActive);
            }
        }

        private IColliderObject2D CreateBox(Transform2D pose, Vector2 size) =>
            Create(new RapierCollider2D(RapierCollider2D.Shape.Box, pose, size));

        private IColliderObject2D CreateCircle(Transform2D pose, float radius) =>
            Create(new RapierCollider2D(RapierCollider2D.Shape.Circle, pose, radius: radius));

        private IColliderObject2D CreateCapsule(Transform2D pose, Vector2 size, CapsuleDirection2D direction) =>
            Create(new RapierCollider2D(RapierCollider2D.Shape.Capsule, pose, size, direction: direction));

        private IColliderObject2D Create(RapierCollider2D collider)
        {
            RequireValid();
            var shape = collider.CreateShape();
            R2.ColliderHandle native;

            try
            {
                var desc = R2.r2DefaultColliderDesc();
                native = collider.Body == null
                    ? R2.r2InsertColliderWithoutParent(_world, in desc)
                    : R2.r2InsertCollider(collider.Body.Observed, in desc);
                R2.CheckLast();

                try
                {
                    R2.Check(R2.r2Collider_SetShape(native, shape));
                    if (collider.Body == null) R2.Check(R2.r2Collider_SetPosition(native, collider.NativePose));
                    R2.Check(R2.r2Collider_SetActiveCollisionTypes(native, RapierInterop.AllCollisionTypes));
                    R2.Check(R2.r2Collider_SetActiveEvents(native, RapierInterop.CollisionEvents));
                    if (Physical) InsertPhysical(collider);
                }
                catch
                {
                    R2.r2RemoveCollider(native, RapierInterop.False);
                    throw;
                }
            }
            finally { R2.r2FreeSharedShape(shape); }

            collider.Attach(native, () => _changed = true, () => Reshaping(collider), () => ReplacePhysical(collider));
            _changed = true;
            _colliders.Add(native.Key, collider);
            if (collider.IsTiles) _tiles.Add(collider);
            if (!collider.HasShape) collider.ApplyEmptiness();

            if (collider.Body != null)
            {
                collider.Body.Colliders.Add(collider);
                collider.Body.UpdateMass();
                Changed(collider.Body);
            }

            try { return new ColliderObject2DRapier(this, collider); }
            catch
            {
                ReleaseCollider(collider);
                throw;
            }
        }

        private void ReleaseCollider(RapierCollider2D collider)
        {
            if (collider.IsReleased) return;
            _changed = true;
            collider.EndRelations();
            _colliders.Remove(collider.Native.Key);
            _reshaped.Remove(collider);
            _tiles.Remove(collider);
            var native = collider.Release();
            collider.Body?.Colliders.Remove(collider);
            if (_released) return;
            R2.Check(R2.r2RemoveCollider(native, RapierInterop.False));
            RemovePhysical(collider);
            collider.Body?.UpdateMass();
        }

        private void Release()
        {
            if (_released) return;
            _released = true;
            _publish = null;
            foreach (var collider in _colliders.Values) collider.Release();
            _colliders.Clear();
            _tiles.Clear();
            foreach (var body in _bodies) body.Abandon();
            _bodies.Clear();
            var events = _events;
            var world = _world;
            var physicalWorld = _physicalWorld;
            _events = IntPtr.Zero;
            _world = IntPtr.Zero;
            _physicalWorld = IntPtr.Zero;

            try { R2.Check(R2.r2FreeEventCollector(events)); }
            finally
            {
                try { R2.Check(R2.r2FreeWorld(world)); }
                finally { if (physicalWorld != IntPtr.Zero) R2.Check(R2.r2FreeWorld(physicalWorld)); }
            }
        }

        private void RequireValid()
        {
            if (_released) throw new ObjectDisposedException(Agency.GetType().Name);
        }

        private bool Reshaping(RapierCollider2D collider)
        {
            if (_reshaped.Contains(collider)) return false;

            // Two half turns would cancel out for a touching pair, so the engine has to see the first one before.
            foreach (var (other, _) in collider.Relations.Keys)
            {
                if (!_reshaped.Contains(other)) continue;
                Detect();
                break;
            }

            return _reshaped.Add(collider);
        }

        // Without physics an update only refreshes contacts and queries, so the step length is unused.
        private void Update(float deltaTime)
        {
            RequireValid();
            if (Physical) Step(deltaTime);
            Refresh();
        }

        private void Refresh()
        {
            RequireValid();
            _changed = true;
            Detect();
            Publish();
        }

        private void Publish()
        {
            var events = R2.Collect<R2.CollisionEvent>((buffer, capacity) =>
                (int)R2.r2EventCollector_CollisionEvents(_events, buffer, (UIntPtr)capacity));
            R2.Check(R2.r2EventCollector_Clear(_events));
            var firstStarted = _nextRelationship + 1;

            foreach (var value in events)
            {
                if (!_colliders.TryGetValue(value.Collider1.Key, out var first)
                    || !_colliders.TryGetValue(value.Collider2.Key, out var second)) continue;
                var trigger = (value.Flags & RapierInterop.SensorEvent) != 0;
                if (value.Started == RapierInterop.False) Report(first, second, trigger, CollisionPhase.Exit);
                else Report(first, second, trigger, CollisionPhase.Enter, trigger ? null : Points(first, second));
            }

            // Relations started by this update already carry their points.
            foreach (var first in _colliders.Values)
            {
                foreach (var relation in first.Relations)
                {
                    var (second, trigger) = relation.Key;
                    if (trigger || relation.Value >= firstStarted || first.Native.Index > second.Native.Index)
                        continue;
                    Report(first, second, false, CollisionPhase.Stay, Points(first, second));
                }
            }
        }

        private void Report(RapierCollider2D first, RapierCollider2D second, bool trigger, CollisionPhase phase,
            IReadOnlyList<ContactPoint<Vector2>> points = null)
        {
            if (!first.Relations.TryGetValue((second, trigger), out var relationship))
            {
                if (phase != CollisionPhase.Enter) return;
                relationship = ++_nextRelationship;
                first.StartRelation(second, trigger, relationship);
            }
            if (phase == CollisionPhase.Exit) first.EndRelation(second, trigger);
            _publish?.Invoke(new AgencyCollisionNotification<Vector2>(
                first.ColliderObject, second.ColliderObject, trigger, phase, relationship, points));
        }

        // Rapier reports points in the narrow-phase pair order and normals from its first to its second
        // collider; the notification takes the midpoint of both witnesses and a normal toward First.
        private IReadOnlyList<ContactPoint<Vector2>> Points(RapierCollider2D first, RapierCollider2D second)
        {
            var pair = R2.r2TryContactPair(first.Native, second.Native);
            R2.CheckLast();
            if (pair.Found == RapierInterop.False) return Array.Empty<ContactPoint<Vector2>>();
            var swapped = pair.Pair.Collider1.Key != first.Native.Key;
            var (owner1, owner2) = swapped ? (second, first) : (first, second);
            var native = R2.Collect<R2.ContactPoint>((buffer, capacity) =>
                (int)R2.r2ContactPoints(first.Native, second.Native, buffer, (UIntPtr)capacity));
            // The engine measures the points of terrain from somewhere inside it, so only the other side is usable.
            if (owner1.IsTiles && owner2.IsTiles) return Array.Empty<ContactPoint<Vector2>>();
            var points = new List<ContactPoint<Vector2>>(native.Length);
            var inner = new List<ContactPoint<Vector2>>();

            foreach (var point in native)
            {
                var normal = point.Normal.Common;
                var depth = normal * point.Distance;
                var on1 = owner1.IsTiles
                    ? owner2.NativeToWorld(point.LocalPoint2.Common) - depth
                    : owner1.NativeToWorld(point.LocalPoint1.Common);
                var on2 = owner2.IsTiles ? on1 + depth : owner2.NativeToWorld(point.LocalPoint2.Common);
                var list = OnSeam(owner1, on1, normal) || OnSeam(owner2, on2, -normal) ? inner : points;
                list.Add(new ContactPoint<Vector2>((on1 + on2) * 0.5f, swapped ? normal : -normal, point.Distance));
            }

            if (points.Count == 0) points = inner;
            if (first.IsComposite || second.IsComposite) RemoveRepeated(points);
            return points.AsReadOnly();
        }

        private RapierCollider2D Find(R2.ColliderHandle native) =>
            _colliders.TryGetValue(native.Key, out var collider) && collider.Active ? collider : null;

        private IReadOnlyList<AgencyRaycastHit<Vector2>> RaycastAll(
            Vector2 origin, Vector2 direction, float distance, SpatialQueryFilter filter)
        {
            RequireValid();
            var length = RapierInterop.Finite(distance);
            var hits = R2.Collect<R2.RayHit>((buffer, capacity) => (int)R2.r2IntersectRay(_world, IntPtr.Zero,
                new R2.Vector(origin), new R2.Vector(direction), length, RapierInterop.True, buffer,
                (UIntPtr)capacity));
            var result = new List<AgencyRaycastHit<Vector2>>(hits.Length);

            foreach (var hit in hits)
            {
                if (Find(hit.Collider) is { } collider)
                    result.Add(new AgencyRaycastHit<Vector2>(collider.ColliderObject,
                        origin + direction * hit.TimeOfImpact, hit.Normal.Common, hit.TimeOfImpact));
            }

            return result;
        }

        private IReadOnlyList<IColliderObject<Vector2>> OverlapPoint(Vector2 point, SpatialQueryFilter filter)
        {
            RequireValid();
            return Convert(R2.Collect<R2.ColliderHandle>((buffer, capacity) => (int)R2.r2IntersectPoint(
                _world, IntPtr.Zero, new R2.Vector(point), buffer, (UIntPtr)capacity)));
        }

        private IReadOnlyList<IColliderObject<Vector2>> OverlapBox(
            Transform2D pose, Vector2 size, SpatialQueryFilter filter) =>
            Overlap(new R2.Pose(pose.Position, RapierCollider2D.Radians(pose.Rotation)), R2.Cuboid(size * 0.5f));

        private IReadOnlyList<IColliderObject<Vector2>> OverlapCircle(
            Vector2 center, float radius, SpatialQueryFilter filter) =>
            Overlap(new R2.Pose(center, 0f), R2.Ball(radius));

        private IReadOnlyList<IColliderObject<Vector2>> OverlapCapsule(
            Transform2D pose, Vector2 size, CapsuleDirection2D direction, SpatialQueryFilter filter) =>
            Overlap(new R2.Pose(pose.Position, RapierCollider2D.Radians(pose.Rotation)),
                RapierCollider2D.Capsule(Vector2.Zero, size, direction));

        private IReadOnlyList<IColliderObject<Vector2>> Overlap(R2.Pose pose, IntPtr shape)
        {
            try
            {
                RequireValid();
                return Convert(R2.Collect<R2.ColliderHandle>((buffer, capacity) =>
                    (int)R2.r2IntersectShape(_world, IntPtr.Zero, pose, shape, buffer, (UIntPtr)capacity)));
            }
            finally { R2.r2FreeSharedShape(shape); }
        }

        private IReadOnlyList<IColliderObject<Vector2>> Convert(R2.ColliderHandle[] handles)
        {
            var result = new List<IColliderObject<Vector2>>(handles.Length);

            foreach (var handle in handles)
            {
                if (Find(handle) is { } collider) result.Add(collider.ColliderObject);
            }

            return result;
        }
    }
}
