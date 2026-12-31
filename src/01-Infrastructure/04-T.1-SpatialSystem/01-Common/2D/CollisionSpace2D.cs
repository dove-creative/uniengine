using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionSpace2D : CollisionSpace<Vector2>
    {
        // Front
        public new ICollisionAgency2D Agency => (ICollisionAgency2D)base.Agency;

        // How much a checked shape is shrunk, so that the surfaces it already touches do not block the move.
        public float ContactMargin
        {
            get { ThrowIfInvalid(); return _contactMargin; }
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Nonnegative(value, nameof(value));
                _contactMargin = value;
            }
        }

        // Internal
        private float _contactMargin = 0.005f;


        // Content --------------------
        // Construction
        protected override void ValidateAgency(ICollisionAgency<Vector2> agency)
        {
            if (!(agency is ICollisionAgency2D))
                throw new ArgumentException("A 2D space requires a 2D agency.", nameof(agency));
        }

        // Colliders
        public BoxCollider2D CreateBoxCollider(object subject, Vector2 size, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue) =>
            CreateBoxCollider(null, subject, size, pose, callbacks, layers, masks);

        internal BoxCollider2D CreateBoxCollider(RigidbodyHandle2D body, object subject, Vector2 size,
            Transform2D? pose, ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Size(size, nameof(size));
            var handle = new BoxCollider2D(this, subject, callbacks, layers, masks);
            handle.AttachedRigidbody = body;
            handle.Reserve(actualPose, size);
            body?.Add(handle);
            return CreateCollider(handle, box => box.Create(Agency.Bindings.World));
        }

        public CircleCollider2D CreateCircleCollider(object subject, float radius, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue) =>
            CreateCircleCollider(null, subject, radius, pose, callbacks, layers, masks);

        internal CircleCollider2D CreateCircleCollider(RigidbodyHandle2D body, object subject, float radius,
            Transform2D? pose, ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Nonnegative(radius, nameof(radius));
            var handle = new CircleCollider2D(this, subject, callbacks, layers, masks);
            handle.AttachedRigidbody = body;
            handle.Reserve(actualPose, radius);
            body?.Add(handle);
            return CreateCollider(handle, circle => circle.Create(Agency.Bindings.World));
        }

        public CapsuleCollider2D CreateCapsuleCollider(object subject, Vector2 size,
            CapsuleDirection2D direction = CapsuleDirection2D.Vertical, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue) =>
            CreateCapsuleCollider(null, subject, size, direction, pose, callbacks, layers, masks);

        internal CapsuleCollider2D CreateCapsuleCollider(RigidbodyHandle2D body, object subject, Vector2 size,
            CapsuleDirection2D direction, Transform2D? pose,
            ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Size(size, nameof(size));
            SpatialValidation.EnumValue(direction, nameof(direction));
            var handle = new CapsuleCollider2D(this, subject, callbacks, layers, masks);
            handle.AttachedRigidbody = body;
            handle.Reserve(actualPose, size, direction);
            body?.Add(handle);
            return CreateCollider(handle, capsule => capsule.Create(Agency.Bindings.World));
        }

        // Creates still terrain from cells of a grid. Repeated cells count once, and no cells at all are allowed.
        public TileCollider2D CreateTileCollider(object subject, Vector2 cellSize, IEnumerable<Vector2Int> cells,
            Transform2D? pose = null, ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U,
            uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Positive(cellSize.X, nameof(cellSize));
            SpatialValidation.Positive(cellSize.Y, nameof(cellSize));
            var distinct = TileCollider2D.Distinct(cells, nameof(cells));
            if (Agency != null) TileCollider2D.RequireSupport(Agency.Bindings.World);
            var handle = new TileCollider2D(this, subject, callbacks, layers, masks);
            handle.Reserve(actualPose, cellSize, distinct);
            return CreateCollider(handle, tiles => tiles.Create(Agency.Bindings.World));
        }

        // Creates one collider from several shapes. No parts at all are allowed.
        public CompositeCollider2D CreateCompositeCollider(object subject, IEnumerable<CompositePart2D> parts,
            Transform2D? pose = null, ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U,
            uint masks = uint.MaxValue) =>
            CreateCompositeCollider(null, subject, parts, pose, callbacks, layers, masks);

        internal CompositeCollider2D CreateCompositeCollider(RigidbodyHandle2D body, object subject,
            IEnumerable<CompositePart2D> parts, Transform2D? pose, ColliderCallbacks<Vector2> callbacks, uint layers,
            uint masks)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            var copy = CompositeCollider2D.Copy(parts, nameof(parts));
            if (Agency != null) CompositeCollider2D.RequireSupport(Agency.Bindings.World);
            var handle = new CompositeCollider2D(this, subject, callbacks, layers, masks);
            handle.AttachedRigidbody = body;
            handle.Reserve(actualPose, copy);
            body?.Add(handle);
            return CreateCollider(handle, composite => composite.Create(Agency.Bindings.World));
        }

        protected Transform2D CreationPose(Transform2D? pose)
        {
            ThrowIfInvalid();
            var actualPose = pose ?? new Transform2D(Vector2.Zero, 0f);
            SpatialValidation.Pose(actualPose, nameof(pose));
            return actualPose;
        }

        protected override ColliderHandle<Vector2> CreateWall() =>
            new BoxCollider2D(this, this);

        protected override ColliderHandle<Vector2> CreateHandle(ColliderBindings bindings, object subject,
            ColliderCallbacks<Vector2> callbacks, uint? layers, uint masks) =>
            bindings switch
            {
                BoxColliderBindings2D _ => new BoxCollider2D(this, subject, callbacks, layers, masks),
                CircleColliderBindings2D _ => new CircleCollider2D(this, subject, callbacks, layers, masks),
                CapsuleColliderBindings2D _ => new CapsuleCollider2D(this, subject, callbacks, layers, masks),
                TileColliderBindings2D _ => new TileCollider2D(this, subject, callbacks, layers, masks),
                CompositeColliderBindings2D _ => new CompositeCollider2D(this, subject, callbacks, layers, masks),
                _ => new ColliderHandle2D(this, subject, callbacks, layers, masks),
            };

        // Query
        public IReadOnlyList<ColliderHandle<Vector2>> OverlapBox(Transform2D pose, Vector2 size,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Pose(pose, nameof(pose));
            SpatialValidation.Size(size, nameof(size));
            if (Agency == null) return NoColliders;
            return CopyColliders(Agency.Bindings.OverlapBox(pose, size, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle<Vector2>> OverlapCircle(Vector2 center, float radius,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(center, nameof(center));
            SpatialValidation.Nonnegative(radius, nameof(radius));
            if (Agency == null) return NoColliders;
            return CopyColliders(Agency.Bindings.OverlapCircle(center, radius, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle<Vector2>> OverlapCapsule(
            Transform2D pose, Vector2 size, CapsuleDirection2D direction, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Pose(pose, nameof(pose));
            SpatialValidation.Size(size, nameof(size));
            SpatialValidation.EnumValue(direction, nameof(direction));
            if (Agency == null) return NoColliders;
            return CopyColliders(Agency.Bindings.OverlapCapsule(pose, size, direction,
                filter ?? SpatialQueryFilter.Default), filter ?? SpatialQueryFilter.Default);
        }

        // Finds the other colliders within the distance from the surface of the collider.
        public IReadOnlyList<ColliderHandle<Vector2>> OverlapCollider(ColliderHandle2D collider, float distance = 0f,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Required(collider, nameof(collider));
            SpatialValidation.Nonnegative(distance, nameof(distance));
            if (!ReferenceEquals(collider.Space, this))
                throw new ArgumentException("The collider belongs to another space.", nameof(collider));

            var moves = PrepareMoves(collider);
            if (moves == null) return NoColliders;

            var query = filter ?? SpatialQueryFilter.Default;
            return CopyColliders(moves.OverlapCollider(collider.ColliderObject, distance, query), query);
        }

        // Move
        internal MoveResult2D CastMove(ColliderHandle2D collider, Vector2 translation)
        {
            var moves = PrepareMoves(collider);
            if (moves == null || translation == Vector2.Zero) return MoveResult2D.Free;
            return Resolve(moves.CastMove(collider.ColliderObject, translation, _contactMargin));
        }

        internal MoveResult2D CastRotate(ColliderHandle2D collider, float degrees)
        {
            var moves = PrepareMoves(collider);
            if (moves == null || degrees == 0f) return MoveResult2D.Free;
            return Resolve(moves.CastRotate(collider.ColliderObject, degrees, _contactMargin));
        }

        // Returns null for a collider that is not connected, which takes no part in queries.
        private CollisionMoveBindings2D PrepareMoves(ColliderHandle2D collider)
        {
            if (!collider.IsValid) throw new ObjectDisposedException(nameof(collider));
            if (collider is TileCollider2D)
                throw new NotSupportedException("A tile collider only blocks others; its own moves are not checked.");
            if (Agency == null) return null;

            var moves = RequireMoves();
            ApplyInitialFilters();
            return collider.IsConnected ? moves : null;
        }

        private CollisionMoveBindings2D RequireMoves() => Agency.Bindings.Moves
            ?? throw new NotSupportedException("The connected engine does not support move checks.");

        private protected MoveResult2D Resolve(AgencyMoveHit2D? hit) =>
            hit is AgencyMoveHit2D value && value.Fraction < 1f
                ? new MoveResult2D(value.Fraction, FindCollider(value.Collider), value.Point, value.Normal)
                : MoveResult2D.Free;

        // Update
        // Applies settings and poses and delivers notifications as Update does, without advancing time.
        public void Refresh()
        {
            ThrowIfInvalid();
            Process(Agency == null ? null : RequireMoves().Refresh);
        }
    }
}
