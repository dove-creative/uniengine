using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.Simplex;

namespace BlackThunder.UniEngine.SpatialSystem.Simplex
{
    // Owns one Simplex world and turns its results into those of the agency.
    internal class SimplexSpaceContext3D
    {
        // Front
        public CollisionAgency3DSimplex Agency { get; private set; }

        // Internal
        private readonly SimplexWorld3D<SimplexCollider3D> _world = new();
        private Dictionary<(SimplexCollider3D First, SimplexCollider3D Second, bool IsTrigger), long>
            _relations = new();
        private Action<AgencyCollisionNotification<Vector3>> _publish;
        private long _nextRelationship;
        private bool _isReleased;


        // Content --------------------
        // Construction
        public void Attach(CollisionAgency3DSimplex agency) => Agency = agency;

        public CollisionAgencyBindings3D CreateBindings() => new(
            () => !_isReleased, RaycastAll,
            (point, _) => Convert(_world.OverlapSphere(point, UniMath.Epsilon)),
            (pose, size, _) => Convert(_world.OverlapBox(pose.Position, pose.Rotation, size)),
            (center, radius, _) => Convert(_world.OverlapSphere(center, radius)),
            (first, second, radius, _) => Convert(_world.OverlapCapsule(first, second, radius)),
            callback => { _publish = callback; return () => _publish = null; },
            new CollisionAgencyWorldBindings3D(_ => Update(),
                (_, _) => throw CreateUnsupported(), (_, _) => throw CreateUnsupported(),
                (_, _, _, _) => throw CreateUnsupported()),
            () => (_isReleased, _publish) = (true, null));

        private static NotSupportedException CreateUnsupported() =>
            new("The Simplex world holds points, line segments, and triangles only.");

        // Colliders
        public ColliderObject3DSimplex Create(Simplex3D shape)
        {
            var collider = new SimplexCollider3D();
            var colliderObject = new ColliderObject3DSimplex(this, collider);
            SetShape(collider, shape);
            return colliderObject;
        }

        public ColliderBindings3D CreateColliderBindings(SimplexCollider3D collider) => new(
            new SpatialProperty<Transform3D>(
                () => new Transform3D(collider.Shape.A, Quaternion.Identity), _ => throw CreateFixed()),
            new SpatialProperty<bool>(() => collider.IsEnabled, value => collider.IsEnabled = value),
            new SpatialProperty<bool>(() => collider.IsTrigger, value => collider.IsTrigger = value),
            () => !collider.IsReleased, collider.SetFilter, () => Release(collider));

        // An engine error leaves the collider connected, unlike any other failure to write.
        private static SpatialEngineException CreateFixed()
        {
            const string message = "The corners decide where a Simplex collider is. Set the Shape of its object.";
            return new SpatialEngineException(message, new NotSupportedException(message));
        }

        public void SetShape(SimplexCollider3D collider, Simplex3D shape)
        {
            collider.Shape = shape;
            _world.Set(collider, shape);
        }

        private void Release(SimplexCollider3D collider)
        {
            collider.IsReleased = true;
            _world.Remove(collider);
        }

        // Update
        // Compares what crosses now with what did before. The space drops what it hears of released colliders.
        private void Update()
        {
            var ended = _relations;
            var crossings = _world.FindCrossings((first, second) => first.CanMeet(second));
            _relations = new Dictionary<(SimplexCollider3D, SimplexCollider3D, bool), long>(crossings.Count);
            var notifications = new List<AgencyCollisionNotification<Vector3>>();

            foreach (var pair in crossings)
            {
                var key = (pair.First, pair.Second, pair.First.IsTrigger || pair.Second.IsTrigger);
                var isStarted = !ended.Remove(key, out var relationship);
                if (isStarted) relationship = ++_nextRelationship;
                _relations.Add(key, relationship);
                notifications.Add(CreateNotification(key, isStarted ? CollisionPhase.Enter : CollisionPhase.Stay,
                    relationship, GetPoints(pair.Crossing)));
            }

            foreach (var (key, relationship) in ended)
                _publish?.Invoke(CreateNotification(key, CollisionPhase.Exit, relationship, null));

            foreach (var notification in notifications) _publish?.Invoke(notification);

            // Both ends of the line the two triangles have in common.
            static ContactPoint<Vector3>[] GetPoints(SimplexCrossing3D crossing) => new[]
            {
                new ContactPoint<Vector3>(crossing.From, crossing.Normal, -crossing.Depth),
                new ContactPoint<Vector3>(crossing.To, crossing.Normal, -crossing.Depth),
            };

            static AgencyCollisionNotification<Vector3> CreateNotification(
                (SimplexCollider3D First, SimplexCollider3D Second, bool IsTrigger) key, CollisionPhase phase,
                long relationship, IReadOnlyList<ContactPoint<Vector3>> points) => new(
                key.First.ColliderObject, key.Second.ColliderObject, key.IsTrigger, phase, relationship, points);
        }

        // Query
        private IReadOnlyList<AgencyRaycastHit<Vector3>> RaycastAll(
            Vector3 origin, Vector3 direction, float distance, SpatialQueryFilter filter) =>
            _world.Raycast(origin, direction, distance)
                .Where(hit => hit.Item.IsEnabled)
                .Select(hit => new AgencyRaycastHit<Vector3>(
                    hit.Item.ColliderObject, hit.Point, hit.Normal, hit.Distance))
                .ToArray();

        private static IReadOnlyList<IColliderObject3D> Convert(IReadOnlyList<SimplexCollider3D> colliders) =>
            colliders.Where(collider => collider.IsEnabled).Select(collider => collider.ColliderObject).ToArray();
    }
}
