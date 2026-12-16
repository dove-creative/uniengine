using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using R3 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier3DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Owns one native world and converts its collision events and queries for the agency.
    internal sealed class RapierSpaceContext3D
    {
        // Front
        public CollisionAgency3DRapier Agency { get; private set; }

        // Internal
        private IntPtr _world;
        private IntPtr _events;
        private bool _released;
        private long _nextRelationship;
        private Action<AgencyCollisionNotification<Vector3>> _publish;
        private readonly Dictionary<(uint Index, uint Generation), RapierCollider3D> _colliders = new();


        // Content
        public RapierSpaceContext3D()
        {
            R3.EnsureAbi();
            _world = R3.r3NewWorld();
            R3.CheckLast();
            _events = R3.r3NewEventCollector();

            try { R3.CheckLast(); }
            catch
            {
                R3.r3FreeWorld(_world);
                throw;
            }
        }

        public void Attach(CollisionAgency3DRapier agency) => Agency = agency;
        public bool IsValid() => !_released;

        public CollisionAgencyBindings3D CreateBindings() => new(
            IsValid, RaycastAll, OverlapPoint, OverlapBox, OverlapSphere, OverlapCapsule,
            callback => { _publish = callback; return () => _publish = null; },
            new CollisionAgencyWorldBindings3D(Update, CreateBox, CreateSphere, CreateCapsule), Release);

        public ColliderBindings3D ColliderBindings(RapierCollider3D collider)
        {
            var pose = new SpatialProperty<Transform3D>(() => collider.Pose, collider.SetPose);
            var enabled = new SpatialProperty<bool>(() => collider.Enabled, collider.SetEnabled);
            var trigger = new SpatialProperty<bool>(() => collider.IsTrigger, collider.SetTrigger);
            var center = new SpatialProperty<Vector3>(() => collider.Center, collider.SetCenter);
            var radius = new SpatialProperty<float>(() => collider.Radius, collider.SetRadius);
            bool IsValid() => !_released && !collider.IsReleased;
            void Release() => ReleaseCollider(collider);

            switch (collider.Kind)
            {
                case RapierCollider3D.Shape.Box:
                    return new BoxColliderBindings3D(new SpatialProperty<Vector3>(() => collider.Size, collider.SetSize),
                        center, pose, enabled, trigger, IsValid, collider.SetFilter, Release);
                case RapierCollider3D.Shape.Sphere:
                    return new SphereColliderBindings3D(radius, center, pose, enabled, trigger, IsValid,
                        collider.SetFilter, Release);
                default:
                    return new CapsuleColliderBindings3D(radius,
                        new SpatialProperty<float>(() => collider.Height, collider.SetHeight), center,
                        new SpatialProperty<CapsuleDirection3D>(() => collider.Direction, collider.SetDirection), pose,
                        enabled, trigger, IsValid, collider.SetFilter, Release);
            }
        }

        private IColliderObject3D CreateBox(Transform3D pose, Vector3 size) =>
            Create(new RapierCollider3D(RapierCollider3D.Shape.Box, pose, size));

        private IColliderObject3D CreateSphere(Transform3D pose, float radius) =>
            Create(new RapierCollider3D(RapierCollider3D.Shape.Sphere, pose, radius: radius));

        private IColliderObject3D CreateCapsule(Transform3D pose, float radius, float height,
            CapsuleDirection3D direction) =>
            Create(new RapierCollider3D(RapierCollider3D.Shape.Capsule, pose, radius: radius, height: height,
                direction: direction));

        private IColliderObject3D Create(RapierCollider3D collider)
        {
            RequireValid();
            var shape = collider.CreateShape();
            R3.ColliderHandle native;

            try
            {
                var desc = R3.r3DefaultColliderDesc();
                native = R3.r3InsertColliderWithoutParent(_world, in desc);
                R3.CheckLast();

                try
                {
                    R3.Check(R3.r3Collider_SetShape(native, shape));
                    R3.Check(R3.r3Collider_SetPosition(native, collider.NativePose));
                    R3.Check(R3.r3Collider_SetActiveCollisionTypes(native, RapierInterop.AllCollisionTypes));
                    R3.Check(R3.r3Collider_SetActiveEvents(native, RapierInterop.CollisionEvents));
                }
                catch
                {
                    R3.r3RemoveCollider(native, RapierInterop.False);
                    throw;
                }
            }
            finally { R3.r3FreeSharedShape(shape); }

            collider.Attach(native);
            _colliders.Add(native.Key, collider);

            try { return new ColliderObject3DRapier(this, collider); }
            catch
            {
                ReleaseCollider(collider);
                throw;
            }
        }

        private void ReleaseCollider(RapierCollider3D collider)
        {
            if (collider.IsReleased) return;
            collider.EndRelations();
            _colliders.Remove(collider.Native.Key);
            var native = collider.Release();
            if (!_released) R3.Check(R3.r3RemoveCollider(native, RapierInterop.False));
        }

        private void Release()
        {
            if (_released) return;
            _released = true;
            _publish = null;
            foreach (var collider in _colliders.Values) collider.Release();
            _colliders.Clear();
            var events = _events;
            var world = _world;
            _events = IntPtr.Zero;
            _world = IntPtr.Zero;

            try { R3.Check(R3.r3FreeEventCollector(events)); }
            finally { R3.Check(R3.r3FreeWorld(world)); }
        }

        private void RequireValid()
        {
            if (_released) throw new ObjectDisposedException(nameof(CollisionAgency3DRapier));
        }

        // Detection refreshes contacts and queries without advancing time, so the step length is unused.
        private void Update(float deltaTime)
        {
            RequireValid();
            R3.Check(R3.r3DetectCollisions(_world, IntPtr.Zero, _events));
            var events = R3.Collect<R3.CollisionEvent>((buffer, capacity) =>
                (int)R3.r3EventCollector_CollisionEvents(_events, buffer, (UIntPtr)capacity));
            R3.Check(R3.r3EventCollector_Clear(_events));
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

        private void Report(RapierCollider3D first, RapierCollider3D second, bool trigger, CollisionPhase phase,
            IReadOnlyList<ContactPoint<Vector3>> points = null)
        {
            if (!first.Relations.TryGetValue((second, trigger), out var relationship))
            {
                if (phase != CollisionPhase.Enter) return;
                relationship = ++_nextRelationship;
                first.StartRelation(second, trigger, relationship);
            }
            if (phase == CollisionPhase.Exit) first.EndRelation(second, trigger);
            _publish?.Invoke(new AgencyCollisionNotification<Vector3>(
                first.ColliderObject, second.ColliderObject, trigger, phase, relationship, points));
        }

        // Rapier reports points in the narrow-phase pair order and normals from its first to its second
        // collider; the notification takes the midpoint of both witnesses and a normal toward First.
        private IReadOnlyList<ContactPoint<Vector3>> Points(RapierCollider3D first, RapierCollider3D second)
        {
            var pair = R3.r3TryContactPair(first.Native, second.Native);
            R3.CheckLast();
            if (pair.Found == RapierInterop.False) return Array.Empty<ContactPoint<Vector3>>();
            var swapped = pair.Pair.Collider1.Key != first.Native.Key;
            var (owner1, owner2) = swapped ? (second, first) : (first, second);
            var native = R3.Collect<R3.ContactPoint>((buffer, capacity) =>
                (int)R3.r3ContactPoints(first.Native, second.Native, buffer, (UIntPtr)capacity));
            var points = new List<ContactPoint<Vector3>>(native.Length);

            foreach (var point in native)
            {
                var position = (owner1.ToWorld(point.LocalPoint1.Common) + owner2.ToWorld(point.LocalPoint2.Common))
                    * 0.5f;
                var normal = point.Normal.Common;
                points.Add(new ContactPoint<Vector3>(position, swapped ? normal : -normal, point.Distance));
            }

            return points.AsReadOnly();
        }

        private RapierCollider3D Find(R3.ColliderHandle native) =>
            _colliders.TryGetValue(native.Key, out var collider) && collider.Enabled ? collider : null;

        private IReadOnlyList<AgencyRaycastHit<Vector3>> RaycastAll(
            Vector3 origin, Vector3 direction, float distance, SpatialQueryFilter filter)
        {
            RequireValid();
            var length = RapierInterop.Finite(distance);
            var hits = R3.Collect<R3.RayHit>((buffer, capacity) => (int)R3.r3IntersectRay(_world, IntPtr.Zero,
                new R3.Vector(origin), new R3.Vector(direction), length, RapierInterop.True, buffer,
                (UIntPtr)capacity));
            var result = new List<AgencyRaycastHit<Vector3>>(hits.Length);

            foreach (var hit in hits)
            {
                if (Find(hit.Collider) is { } collider)
                    result.Add(new AgencyRaycastHit<Vector3>(collider.ColliderObject,
                        origin + direction * hit.TimeOfImpact, hit.Normal.Common, hit.TimeOfImpact));
            }

            return result;
        }

        private IReadOnlyList<IColliderObject3D> OverlapPoint(Vector3 point, SpatialQueryFilter filter)
        {
            RequireValid();
            return Convert(R3.Collect<R3.ColliderHandle>((buffer, capacity) => (int)R3.r3IntersectPoint(
                _world, IntPtr.Zero, new R3.Vector(point), buffer, (UIntPtr)capacity)));
        }

        private IReadOnlyList<IColliderObject3D> OverlapBox(
            Transform3D pose, Vector3 size, SpatialQueryFilter filter) =>
            Overlap(new R3.Pose(pose.Position, Quaternion.Normalize(pose.Rotation)), R3.Cuboid(size * 0.5f));

        private IReadOnlyList<IColliderObject3D> OverlapSphere(
            Vector3 center, float radius, SpatialQueryFilter filter) =>
            Overlap(new R3.Pose(center, Quaternion.Identity), R3.Ball(radius));

        private IReadOnlyList<IColliderObject3D> OverlapCapsule(
            Vector3 firstCenter, Vector3 secondCenter, float radius, SpatialQueryFilter filter) =>
            Overlap(new R3.Pose(Vector3.Zero, Quaternion.Identity), R3.Capsule(firstCenter, secondCenter, radius));

        private IReadOnlyList<IColliderObject3D> Overlap(R3.Pose pose, IntPtr shape)
        {
            try
            {
                RequireValid();
                return Convert(R3.Collect<R3.ColliderHandle>((buffer, capacity) =>
                    (int)R3.r3IntersectShape(_world, IntPtr.Zero, pose, shape, buffer, (UIntPtr)capacity)));
            }
            finally { R3.r3FreeSharedShape(shape); }
        }

        private IReadOnlyList<IColliderObject3D> Convert(R3.ColliderHandle[] handles)
        {
            var result = new List<IColliderObject3D>(handles.Length);

            foreach (var handle in handles)
            {
                if (Find(handle) is { } collider) result.Add(collider.ColliderObject);
            }

            return result;
        }
    }
}
