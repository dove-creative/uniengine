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


        // Content --------------------
        // Construction
        protected override void ValidateAgency(ICollisionAgency<Vector2> agency)
        {
            if (!(agency is ICollisionAgency2D))
                throw new ArgumentException("A 2D space requires a 2D agency.", nameof(agency));
        }

        // Colliders
        public BoxCollider2D CreateBoxCollider(object subject, Vector2 size, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Size(size, nameof(size));
            var handle = new BoxCollider2D(this, subject, callbacks, layers, masks);
            handle.Reserve(actualPose, size);
            return CreateCollider(handle, box => box.Create(Agency.Bindings.World));
        }

        public CircleCollider2D CreateCircleCollider(object subject, float radius, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Nonnegative(radius, nameof(radius));
            var handle = new CircleCollider2D(this, subject, callbacks, layers, masks);
            handle.Reserve(actualPose, radius);
            return CreateCollider(handle, circle => circle.Create(Agency.Bindings.World));
        }

        public CapsuleCollider2D CreateCapsuleCollider(object subject, Vector2 size,
            CapsuleDirection2D direction = CapsuleDirection2D.Vertical, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Size(size, nameof(size));
            SpatialValidation.EnumValue(direction, nameof(direction));
            var handle = new CapsuleCollider2D(this, subject, callbacks, layers, masks);
            handle.Reserve(actualPose, size, direction);
            return CreateCollider(handle, capsule => capsule.Create(Agency.Bindings.World));
        }

        protected Transform2D CreationPose(Transform2D? pose)
        {
            ThrowIfInvalid();
            var actualPose = pose ?? new Transform2D(Vector2.Zero, 0f);
            SpatialValidation.Pose(actualPose, nameof(pose));
            return actualPose;
        }

        protected override ColliderHandle<Vector2> CreateWall() =>
            new BoxCollider2D(this, this, null, uint.MaxValue, uint.MaxValue);

        protected override ColliderHandle<Vector2> CreateHandle(ColliderBindings bindings, object subject,
            ColliderCallbacks<Vector2> callbacks, uint layers, uint masks) =>
            bindings switch
            {
                BoxColliderBindings2D _ => new BoxCollider2D(this, subject, callbacks, layers, masks),
                CircleColliderBindings2D _ => new CircleCollider2D(this, subject, callbacks, layers, masks),
                CapsuleColliderBindings2D _ => new CapsuleCollider2D(this, subject, callbacks, layers, masks),
                _ => new ColliderHandle2D(this, subject, callbacks, layers, masks),
            };

        // Query
        public IReadOnlyList<ColliderHandle<Vector2>> OverlapPoint(Vector2 point, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(point, nameof(point));
            if (Agency == null) return NoColliders;
            return CopyColliders(Agency.Bindings.OverlapPoint(point, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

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


    }
}
