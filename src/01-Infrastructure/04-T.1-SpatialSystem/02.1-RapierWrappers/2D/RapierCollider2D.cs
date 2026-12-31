using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using R2 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier2DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // One native collider without a parent body, with the values the adapter exposes and its relations.
    internal sealed class RapierCollider2D
    {
        public enum Shape
        {
            Box,
            Circle,
            Capsule,
        }

        // Front
        public Shape Kind { get; }
        public R2.ColliderHandle Native { get; private set; }
        public ColliderObject2DRapier ColliderObject { get; set; }
        public bool IsReleased { get; private set; }
        public Transform2D Pose { get; private set; }
        public bool Enabled { get; private set; } = true;
        public bool IsTrigger { get; private set; }
        public Vector2 Size => _size;
        public Vector2 Offset => _offset;
        public float Radius => _radius;
        public CapsuleDirection2D Direction => _direction;

        // The filter the engine applies to this collider.
        public R2.InteractionGroups Groups { get; private set; } = Filter(uint.MaxValue, uint.MaxValue);

        // The relations reported as started, by the other collider and kind, with their IDs.
        public Dictionary<(RapierCollider2D Other, bool Trigger), long> Relations { get; } = new();

        // Internal
        private Action _changed;
        private Vector2 _size;
        private Vector2 _offset;
        private float _radius;
        private CapsuleDirection2D _direction;
        private Vector2 _position;
        private float _angle;


        // Content
        public RapierCollider2D(Shape kind, Transform2D pose, Vector2 size = default, float radius = 0f,
            CapsuleDirection2D direction = CapsuleDirection2D.Vertical)
        {
            Kind = kind;
            Pose = pose;
            _size = size;
            _radius = radius;
            _direction = direction;
            (_position, _angle) = Frame(pose, _offset);
        }

        // The native pose places the shape center; the domain pose stays the owner's pose.
        public R2.Pose NativePose => new(_position, _angle);
        // The native pose after turning around the domain pose by the angle in radians.
        public R2.Pose Turned(float angle)
        {
            var turned = _angle + angle;
            return new R2.Pose(Pose.Position + Rotate(_offset, turned), turned);
        }

        public Vector2 ToWorld(Vector2 local) => _position + Rotate(local, _angle);

        // Moves the surface outward by the growth, or inward by a negative one.
        public IntPtr CreateShape(float growth = 0f) => Kind switch
        {
            Shape.Box when growth > 0f => R2.RoundCuboid(_size * 0.5f, growth),
            Shape.Box => R2.Cuboid(_size * 0.5f + new Vector2(growth)),
            Shape.Circle => R2.Ball(_radius + growth),
            _ => Capsule(Vector2.Zero, _size + new Vector2(growth * 2f), _direction),
        };

        // Limits a margin so that a small shape keeps at least half of its thickness.
        public float Shrinkable(float margin) => MathF.Min(margin, Kind switch
        {
            Shape.Box => MathF.Min(_size.X, _size.Y) * 0.25f,
            Shape.Circle => _radius * 0.5f,
            _ => (_direction == CapsuleDirection2D.Vertical ? _size.X : _size.Y) * 0.25f,
        });

        // The distance from the pose that no point of the shape exceeds.
        public float Reach => _offset.Length() + (Kind == Shape.Circle ? _radius : _size.Length() * 0.5f);

        // Matches a capsule of the given full size: the shorter side is the diameter along the axis.
        public static IntPtr Capsule(Vector2 center, Vector2 size, CapsuleDirection2D direction)
        {
            var vertical = direction == CapsuleDirection2D.Vertical;
            var radius = (vertical ? size.X : size.Y) * 0.5f;
            var half = Math.Max(0f, (vertical ? size.Y : size.X) * 0.5f - radius);
            var axis = vertical ? Vector2.UnitY : Vector2.UnitX;
            return R2.Capsule(center - axis * half, center + axis * half, radius);
        }

        public static float Radians(float degrees) => degrees * (MathF.PI / 180f);

        public void Attach(R2.ColliderHandle native, Action changed)
        {
            Native = native;
            _changed = changed;
        }

        public R2.ColliderHandle Release()
        {
            IsReleased = true;
            return Native;
        }

        public void SetPose(Transform2D value)
        {
            var (position, angle) = Frame(value, _offset);
            R2.Check(R2.r2Collider_SetPosition(Native, new R2.Pose(position, angle)));
            Pose = value;
            (_position, _angle) = (position, angle);
            _changed();
        }

        public void SetEnabled(bool value)
        {
            R2.Check(R2.r2Collider_SetEnabled(Native, value ? RapierInterop.True : RapierInterop.False));
            Enabled = value;
            _changed();
        }

        public void SetTrigger(bool value)
        {
            R2.Check(R2.r2Collider_SetSensor(Native, value ? RapierInterop.True : RapierInterop.False));
            IsTrigger = value;
            _changed();
        }

        // Memberships carry Layers and the filter carries Masks; mode 0 requires both directions.
        public void SetFilter(uint layers, uint masks)
        {
            var groups = Filter(layers, masks);
            R2.Check(R2.r2Collider_SetCollisionGroups(Native, groups));
            Groups = groups;
            _changed();
        }

        private static R2.InteractionGroups Filter(uint layers, uint masks) =>
            new() { Memberships = layers, Filter = masks, TestMode = 0 };

        public void SetSize(Vector2 value) => Reshape(() => _size = value);
        public void SetOffset(Vector2 value) => Reshape(() => _offset = value);
        public void SetRadius(float value) => Reshape(() => _radius = value);
        public void SetDirection(CapsuleDirection2D value) => Reshape(() => _direction = value);

        public void StartRelation(RapierCollider2D other, bool trigger, long id)
        {
            Relations.Add((other, trigger), id);
            other.Relations.Add((this, trigger), id);
        }

        public void EndRelation(RapierCollider2D other, bool trigger)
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
            var saved = (_size, _offset, _radius, _direction);
            change();

            try
            {
                var shape = CreateShape();

                try
                {
                    var (position, angle) = Frame(Pose, _offset);
                    _changed();
                    R2.Check(R2.r2Collider_SetShape(Native, shape));
                    R2.Check(R2.r2Collider_SetPosition(Native, new R2.Pose(position, angle)));
                    (_position, _angle) = (position, angle);
                }
                finally { R2.r2FreeSharedShape(shape); }
            }
            catch
            {
                (_size, _offset, _radius, _direction) = saved;
                throw;
            }
        }

        private static Vector2 Rotate(Vector2 value, float angle)
        {
            var (sin, cos) = (MathF.Sin(angle), MathF.Cos(angle));
            return new Vector2(value.X * cos - value.Y * sin, value.X * sin + value.Y * cos);
        }

        private static (Vector2 Position, float Angle) Frame(Transform2D pose, Vector2 offset)
        {
            var angle = Radians(pose.Rotation);
            return (pose.Position + Rotate(offset, angle), angle);
        }
    }
}
