using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionSpace2D : CollisionSpace<Vector2>
    {
        public new ICollisionAgency2D Agency => (ICollisionAgency2D)base.Agency;
        private CollisionAgencyBindings2D _bindings => Agency.Bindings;


        public CollisionSpace2D(ICollisionAgency2D agency) : base(agency) { }

        public BoxCollider2D CreateBoxCollider(object subject, Vector2 size, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Size(size, nameof(size));
            return BindCreated<BoxCollider2D>(_bindings.World.CreateBox(actualPose, size), subject, callbacks,
                layers, masks);
        }

        public CircleCollider2D CreateCircleCollider(object subject, float radius, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Nonnegative(radius, nameof(radius));
            return BindCreated<CircleCollider2D>(_bindings.World.CreateCircle(actualPose, radius), subject,
                callbacks, layers, masks);
        }

        protected Transform2D CreationPose(Transform2D? pose)
        {
            ThrowIfInvalid();
            var actualPose = pose ?? new Transform2D(Vector2.Zero, 0f);
            SpatialValidation.Pose(actualPose, nameof(pose));
            return actualPose;
        }

        public CapsuleCollider2D CreateCapsuleCollider(object subject, Vector2 size,
            CapsuleDirection2D direction = CapsuleDirection2D.Vertical, Transform2D? pose = null,
            ColliderCallbacks<Vector2> callbacks = null, uint layers = 1U, uint masks = uint.MaxValue)
        {
            SpatialValidation.Required(subject, nameof(subject));
            var actualPose = CreationPose(pose);
            SpatialValidation.Size(size, nameof(size));
            SpatialValidation.EnumValue(direction, nameof(direction));
            return BindCreated<CapsuleCollider2D>(_bindings.World.CreateCapsule(actualPose, size, direction),
                subject, callbacks, layers, masks);
        }


        public IReadOnlyList<ColliderHandle<Vector2>> OverlapBox(Transform2D pose, Vector2 size,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Pose(pose, nameof(pose));
            SpatialValidation.Size(size, nameof(size));
            return CopyColliders(_bindings.OverlapBox(pose, size, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle<Vector2>> OverlapCircle(Vector2 center, float radius,
            SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Vector(center, nameof(center));
            SpatialValidation.Nonnegative(radius, nameof(radius));
            return CopyColliders(_bindings.OverlapCircle(center, radius, filter ?? SpatialQueryFilter.Default),
                filter ?? SpatialQueryFilter.Default);
        }

        public IReadOnlyList<ColliderHandle<Vector2>> OverlapCapsule(
            Transform2D pose, Vector2 size, CapsuleDirection2D direction, SpatialQueryFilter? filter = null)
        {
            ThrowIfInvalid();
            SpatialValidation.Pose(pose, nameof(pose));
            SpatialValidation.Size(size, nameof(size));
            SpatialValidation.EnumValue(direction, nameof(direction));
            return CopyColliders(_bindings.OverlapCapsule(pose, size, direction,
                filter ?? SpatialQueryFilter.Default), filter ?? SpatialQueryFilter.Default);
        }


    }
}
