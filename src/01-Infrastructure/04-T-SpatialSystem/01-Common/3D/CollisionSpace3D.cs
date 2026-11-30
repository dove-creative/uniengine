using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionSpace3D : CollisionSpace<Vector3>
    {
        public new ICollisionAgency3D Agency => (ICollisionAgency3D)base.Agency;
        private CollisionAgencyBindings3D _bindings => Agency.Bindings;


        public CollisionSpace3D(ICollisionAgency3D agency) : base(agency) { }

        public BoxCollider3D CreateBoxCollider(object subject, Vector3 size, Transform3D? pose = null,
            ColliderCallbacks<Vector3> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Size(size, nameof(size));
            return BindCreated<BoxCollider3D>(_bindings.World.CreateBox(actualPose, size), subject, callbacks,
                layers, masks);
        }

        public SphereCollider3D CreateSphereCollider(object subject, float radius, Transform3D? pose = null,
            ColliderCallbacks<Vector3> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Nonnegative(radius, nameof(radius));
            return BindCreated<SphereCollider3D>(_bindings.World.CreateSphere(actualPose, radius), subject,
                callbacks, layers, masks);
        }

        protected Transform3D CreationPose(Transform3D? pose)
        {
            ThrowIfInvalid();
            var actualPose = pose ?? new Transform3D(Vector3.Zero, Quaternion.Identity);
            SpatialValidation.Pose(actualPose, nameof(pose));
            return actualPose;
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
            return BindCreated<CapsuleCollider3D>(_bindings.World.CreateCapsule(actualPose, radius, height,
                direction), subject, callbacks, layers, masks);
        }


        public IReadOnlyList<ColliderHandle<Vector3>> OverlapBox(Transform3D pose, Vector3 size,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Pose(pose, nameof(pose));
            SpatialValidation.Size(size, nameof(size));
            return CopyColliders(_bindings.OverlapBox(pose, size, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle<Vector3>> OverlapSphere(Vector3 center, float radius,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(center, nameof(center));
            SpatialValidation.Nonnegative(radius, nameof(radius));
            return CopyColliders(_bindings.OverlapSphere(center, radius, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle<Vector3>> OverlapCapsule(
            Vector3 firstCenter, Vector3 secondCenter, float radius, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(firstCenter, nameof(firstCenter));
            SpatialValidation.Vector(secondCenter, nameof(secondCenter));
            SpatialValidation.Nonnegative(radius, nameof(radius));
            return CopyColliders(_bindings.OverlapCapsule(
                firstCenter,
                secondCenter,
                radius,
                filter ?? SpatialQueryFilter.Default), filter ?? SpatialQueryFilter.Default);
        }


    }
}
