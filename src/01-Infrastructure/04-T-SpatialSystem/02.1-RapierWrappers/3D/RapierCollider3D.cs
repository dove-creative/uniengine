using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using R3 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier3DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // One native collider without a parent body, with the values the adapter exposes and its relations.
    internal sealed class RapierCollider3D
    {
        public enum Shape
        {
            Box,
            Sphere,
            Capsule,
        }

        // Front
        public Shape Kind { get; }
        public R3.ColliderHandle Native { get; private set; }
        public ColliderObject3DRapier ColliderObject { get; set; }
        public bool IsReleased { get; private set; }
        public Transform3D Pose { get; private set; }
        public bool Enabled { get; private set; } = true;
        public bool IsTrigger { get; private set; }
        public Vector3 Size => _size;
        public Vector3 Center => _center;
        public float Radius => _radius;
        public float Height => _height;
        public CapsuleDirection3D Direction => _direction;

        // The relations reported as started, by the other collider and kind, with their IDs.
        public Dictionary<(RapierCollider3D Other, bool Trigger), long> Relations { get; } = new();

        // Internal
        private Vector3 _size;
        private Vector3 _center;
        private float _radius;
        private float _height;
        private CapsuleDirection3D _direction;
        private Vector3 _position;
        private Quaternion _rotation;


        // Content
        public RapierCollider3D(Shape kind, Transform3D pose, Vector3 size = default, float radius = 0f,
            float height = 0f, CapsuleDirection3D direction = CapsuleDirection3D.Y)
        {
            Kind = kind;
            Pose = pose;
            _size = size;
            _radius = radius;
            _height = height;
            _direction = direction;
            (_position, _rotation) = Frame(pose, _center);
        }

        // The native pose places the shape center; the domain pose stays the owner's pose.
        public R3.Pose NativePose => new(_position, _rotation);
        public Vector3 ToWorld(Vector3 local) => _position + Vector3.Transform(local, _rotation);

        public IntPtr CreateShape()
        {
            switch (Kind)
            {
                case Shape.Box: return R3.Cuboid(_size * 0.5f);
                case Shape.Sphere: return R3.Ball(_radius);
                default:
                    var axis = _direction == CapsuleDirection3D.X ? Vector3.UnitX
                        : _direction == CapsuleDirection3D.Y ? Vector3.UnitY : Vector3.UnitZ;
                    var half = Math.Max(0f, _height * 0.5f - _radius);
                    return R3.Capsule(-axis * half, axis * half, _radius);
            }
        }

        public void Attach(R3.ColliderHandle native) => Native = native;

        public R3.ColliderHandle Release()
        {
            IsReleased = true;
            return Native;
        }

        public void SetPose(Transform3D value)
        {
            var (position, rotation) = Frame(value, _center);
            R3.Check(R3.r3Collider_SetPosition(Native, new R3.Pose(position, rotation)));
            Pose = value;
            (_position, _rotation) = (position, rotation);
        }

        public void SetEnabled(bool value)
        {
            R3.Check(R3.r3Collider_SetEnabled(Native, value ? RapierInterop.True : RapierInterop.False));
            Enabled = value;
        }

        public void SetTrigger(bool value)
        {
            R3.Check(R3.r3Collider_SetSensor(Native, value ? RapierInterop.True : RapierInterop.False));
            IsTrigger = value;
        }

        // Memberships carry Layers and the filter carries Masks; mode 0 requires both directions.
        public void SetFilter(uint layers, uint masks) => R3.Check(R3.r3Collider_SetCollisionGroups(Native,
            new R3.InteractionGroups { Memberships = layers, Filter = masks, TestMode = 0 }));

        public void SetSize(Vector3 value) => Reshape(() => _size = value);
        public void SetCenter(Vector3 value) => Reshape(() => _center = value);
        public void SetRadius(float value) => Reshape(() => _radius = value);
        public void SetHeight(float value) => Reshape(() => _height = value);
        public void SetDirection(CapsuleDirection3D value) => Reshape(() => _direction = value);

        public void StartRelation(RapierCollider3D other, bool trigger, long id)
        {
            Relations.Add((other, trigger), id);
            other.Relations.Add((this, trigger), id);
        }

        public void EndRelation(RapierCollider3D other, bool trigger)
        {
            Relations.Remove((other, trigger));
            other.Relations.Remove((this, trigger));
        }

        public void EndRelations()
        {
            foreach (var (other, trigger) in Relations.Keys) other.Relations.Remove((this, trigger));
            Relations.Clear();
        }

        private void Reshape(Action change)
        {
            var saved = (_size, _center, _radius, _height, _direction);
            change();

            try
            {
                var shape = CreateShape();

                try
                {
                    var (position, rotation) = Frame(Pose, _center);
                    R3.Check(R3.r3Collider_SetShape(Native, shape));
                    R3.Check(R3.r3Collider_SetPosition(Native, new R3.Pose(position, rotation)));
                    (_position, _rotation) = (position, rotation);
                }
                finally { R3.r3FreeSharedShape(shape); }
            }
            catch
            {
                (_size, _center, _radius, _height, _direction) = saved;
                throw;
            }
        }

        private static (Vector3 Position, Quaternion Rotation) Frame(Transform3D pose, Vector3 center)
        {
            var rotation = Quaternion.Normalize(pose.Rotation);
            return (pose.Position + Vector3.Transform(center, rotation), rotation);
        }
    }
}
