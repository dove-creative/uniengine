using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionSpace3D : CollisionSpace<Vector3>
    {
        // Front
        public new ICollisionAgency3D Agency => (ICollisionAgency3D)base.Agency;


        // Content --------------------
        // Construction
        protected override void ValidateAgency(ICollisionAgency<Vector3> agency)
        {
            if (!(agency is ICollisionAgency3D))
                throw new ArgumentException("A 3D space requires a 3D agency.", nameof(agency));
        }

        // Colliders
        public BoxCollider3D CreateBoxCollider(object subject, Vector3 size, Transform3D? pose = null,
            ColliderCallbacks<Vector3> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Size(size, nameof(size));
            var handle = new BoxCollider3D(this, subject, callbacks, layers, masks);
            handle.Reserve(actualPose, size);
            return CreateCollider(handle, box => box.Create(Agency.Bindings.World));
        }

        public SphereCollider3D CreateSphereCollider(object subject, float radius, Transform3D? pose = null,
            ColliderCallbacks<Vector3> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Nonnegative(radius, nameof(radius));
            var handle = new SphereCollider3D(this, subject, callbacks, layers, masks);
            handle.Reserve(actualPose, radius);
            return CreateCollider(handle, sphere => sphere.Create(Agency.Bindings.World));
        }

        public CapsuleCollider3D CreateCapsuleCollider(object subject, float radius, float height,
            CapsuleDirection3D direction = CapsuleDirection3D.Y, Transform3D? pose = null,
            ColliderCallbacks<Vector3> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Nonnegative(radius, nameof(radius));
            SpatialValidation.Nonnegative(height, nameof(height));
            SpatialValidation.EnumValue(direction, nameof(direction));
            var handle = new CapsuleCollider3D(this, subject, callbacks, layers, masks);
            handle.Reserve(actualPose, radius, height, direction);
            return CreateCollider(handle, capsule => capsule.Create(Agency.Bindings.World));
        }

        protected Transform3D CreationPose(Transform3D? pose)
        {
            ThrowIfInvalid();
            var actualPose = pose ?? new Transform3D(Vector3.Zero, Quaternion.Identity);
            SpatialValidation.Pose(actualPose, nameof(pose));
            return actualPose;
        }

        protected override ColliderHandle<Vector3> CreateWall() =>
            new BoxCollider3D(this, this, null, uint.MaxValue, uint.MaxValue);

        protected override ColliderHandle<Vector3> CreateHandle(ColliderBindings bindings, object subject,
            ColliderCallbacks<Vector3> callbacks, uint layers, uint masks) =>
            bindings switch
            {
                BoxColliderBindings3D _ => new BoxCollider3D(this, subject, callbacks, layers, masks),
                SphereColliderBindings3D _ => new SphereCollider3D(this, subject, callbacks, layers, masks),
                CapsuleColliderBindings3D _ => new CapsuleCollider3D(this, subject, callbacks, layers, masks),
                _ => new ColliderHandle3D(this, subject, callbacks, layers, masks),
            };

        // Query
        public IReadOnlyList<ColliderHandle<Vector3>> OverlapBox(Transform3D pose, Vector3 size,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Pose(pose, nameof(pose));
            SpatialValidation.Size(size, nameof(size));
            if (Agency == null) return NoColliders;
            return CopyColliders(Agency.Bindings.OverlapBox(pose, size, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle<Vector3>> OverlapSphere(Vector3 center, float radius,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(center, nameof(center));
            SpatialValidation.Nonnegative(radius, nameof(radius));
            if (Agency == null) return NoColliders;
            return CopyColliders(Agency.Bindings.OverlapSphere(center, radius, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle<Vector3>> OverlapCapsule(
            Vector3 firstCenter, Vector3 secondCenter, float radius, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(firstCenter, nameof(firstCenter));
            SpatialValidation.Vector(secondCenter, nameof(secondCenter));
            SpatialValidation.Nonnegative(radius, nameof(radius));
            if (Agency == null) return NoColliders;
            return CopyColliders(Agency.Bindings.OverlapCapsule(
                firstCenter,
                secondCenter,
                radius,
                filter ?? SpatialQueryFilter.Default), filter ?? SpatialQueryFilter.Default);
        }


    }
}
