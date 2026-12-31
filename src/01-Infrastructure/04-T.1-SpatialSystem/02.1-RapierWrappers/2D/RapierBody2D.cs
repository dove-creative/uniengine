using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using R2 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier2DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // One rigidbody with the values the adapter exposes. It moves in the physical world, and its twin in the observed
    // world carries the colliders that queries and contacts see. Writes that change nothing are skipped, so that
    // repeating a setting every frame does not keep a resting body awake.
    internal sealed class RapierBody2D
    {
        // Front
        public R2.RigidBodyHandle Native { get; }
        public R2.RigidBodyHandle Observed { get; }
        public List<RapierCollider2D> Colliders { get; } = new();
        public bool IsReleased { get; private set; }
        public Transform2D Pose { get; private set; }
        public BodyType2D BodyType { get; private set; }
        public bool Enabled { get; private set; } = true;
        public float Mass { get; private set; } = 1f;
        public float GravityScale { get; private set; } = 1f;
        public bool FreezeRotation { get; private set; }
        public bool ContinuousDetection { get; private set; }
        public Vector2 LinearVelocity => Read(R2.r2RigidBody_Linvel(Native)).Common;
        public float AngularVelocity => Degrees(Read(R2.r2RigidBody_Angvel(Native)));

        // Internal
        private readonly Action<RapierBody2D> _changed;
        private R2.Pose _nativePose;
        private bool _forced;


        // Content --------------------
        // Construction
        public RapierBody2D(IntPtr physicalWorld, IntPtr observedWorld, Transform2D pose, BodyType2D bodyType,
            Action<RapierBody2D> changed)
        {
            _changed = changed;
            var desc = R2.r2DynamicRigidBodyDesc();
            Native = Read(R2.r2InsertRigidBody(physicalWorld, in desc));

            try
            {
                Observed = Read(R2.r2InsertRigidBody(observedWorld, in desc));
                R2.Check(R2.r2RigidBody_SetBodyType(Native, NativeType(bodyType), RapierInterop.True));
                BodyType = bodyType;
                WritePose(pose);
                UpdateMass();
            }
            catch
            {
                R2.r2RemoveRigidBody(Native, RapierInterop.True);
                if (Observed.World != IntPtr.Zero) R2.r2RemoveRigidBody(Observed, RapierInterop.True);
                throw;
            }
        }

        public void Release()
        {
            IsReleased = true;
            R2.Check(R2.r2RemoveRigidBody(Observed, RapierInterop.True));
            R2.Check(R2.r2RemoveRigidBody(Native, RapierInterop.True));
        }

        // The worlds were freed together with this body.
        public void Abandon() => IsReleased = true;

        private static uint NativeType(BodyType2D value) => value switch
        {
            BodyType2D.Dynamic => RapierInterop.DynamicBody,
            BodyType2D.Kinematic => RapierInterop.KinematicBody,
            _ => RapierInterop.FixedBody,
        };

        private static T Read<T>(T value) { R2.CheckLast(); return value; }
        private static float Degrees(float radians) => radians * (180f / MathF.PI);

        // Settings
        public void SetPose(Transform2D value)
        {
            if (value == Pose) return;
            WritePose(value);
            _changed(this);
        }

        private void WritePose(Transform2D value)
        {
            var native = new R2.Pose(value.Position, RapierCollider2D.Radians(value.Rotation));
            R2.Check(R2.r2RigidBody_SetPosition(Native, native, RapierInterop.True));
            Pose = value;
            _nativePose = Read(R2.r2RigidBody_Position(Native));
            R2.Check(R2.r2RigidBody_SetPosition(Observed, _nativePose, RapierInterop.True));
        }

        public void SetBodyType(BodyType2D value)
        {
            if (value == BodyType) return;
            R2.Check(R2.r2RigidBody_SetBodyType(Native, NativeType(value), RapierInterop.True));
            BodyType = value;
            UpdateMass();
            _changed(this);
        }

        public void SetEnabled(bool value)
        {
            if (value == Enabled) return;
            var native = value ? RapierInterop.True : RapierInterop.False;
            R2.Check(R2.r2RigidBody_SetEnabled(Observed, native));
            R2.Check(R2.r2RigidBody_SetEnabled(Native, native));
            Enabled = value;
            _changed(this);
        }

        public void SetMass(float value)
        {
            if (value == Mass) return;
            var previous = Mass;
            Mass = value;

            try { UpdateMass(); }
            catch
            {
                Mass = previous;
                throw;
            }

            _changed(this);
        }

        public void SetGravityScale(float value)
        {
            if (value == GravityScale) return;
            R2.Check(R2.r2RigidBody_SetGravityScale(Native, value, RapierInterop.True));
            GravityScale = value;
            WakeUp();
            _changed(this);
        }

        public void SetFreezeRotation(bool value)
        {
            if (value == FreezeRotation) return;
            R2.Check(R2.r2RigidBody_SetRotationsLocked(Native, value ? RapierInterop.True : RapierInterop.False,
                RapierInterop.True));
            FreezeRotation = value;
            UpdateMass();
            _changed(this);
        }

        public void SetContinuousDetection(bool value)
        {
            if (value == ContinuousDetection) return;
            R2.Check(R2.r2RigidBody_SetCcdEnabled(Native, value ? RapierInterop.True : RapierInterop.False));
            ContinuousDetection = value;
            _changed(this);
        }

        public void SetLinearVelocity(Vector2 value)
        {
            if (value == LinearVelocity) return;
            R2.Check(R2.r2RigidBody_SetLinvel(Native, new R2.Vector(value), RapierInterop.True));
            _changed(this);
        }

        public void SetAngularVelocity(float value)
        {
            var radians = RapierCollider2D.Radians(value);
            if (radians == Read(R2.r2RigidBody_Angvel(Native))) return;
            R2.Check(R2.r2RigidBody_SetAngvel(Native, radians, RapierInterop.True));
            _changed(this);
        }

        // The colliders weigh nothing, so the body has exactly its own mass. The center and the resistance to turning
        // come from their shapes as if the mass were spread evenly over them. Only forces need them, and a body that
        // ignores forces turns around its own position.
        public void UpdateMass()
        {
            double area = 0d, inertia = 0d, x = 0d, y = 0d;
            foreach (var collider in Colliders)
            {
                var part = collider.MassProperties;
                double partX = part.Center.X + collider.Offset.X, partY = part.Center.Y + collider.Offset.Y;
                area += part.Mass;
                x += part.Mass * partX;
                y += part.Mass * partY;
                inertia += part.Inertia + part.Mass * (partX * partX + partY * partY);
            }

            var properties = new R2.MassProperties { Mass = Mass };
            if (area > 0d && BodyType == BodyType2D.Dynamic)
            {
                (x, y) = (x / area, y / area);
                properties.Center = new R2.Vector(new Vector2((float)x, (float)y));
                properties.Inertia = (float)Math.Min(float.MaxValue,
                    Math.Max(0d, inertia / area - x * x - y * y) * Mass);
            }

            R2.Check(R2.r2RigidBody_SetAdditionalMassProperties(Native, properties, RapierInterop.True));

            // Without this an impulse before the next step would still see the previous mass.
            R2.Check(R2.r2RigidBody_RecomputeMassPropertiesFromColliders(Native));
        }

        // Motion
        public void AddForce(Vector2 value, ForceMode2D mode)
        {
            if (BodyType != BodyType2D.Dynamic || value == Vector2.Zero) return;
            if (mode == ForceMode2D.Impulse)
            {
                R2.Check(R2.r2RigidBody_ApplyImpulse(Native, new R2.Vector(value), RapierInterop.True));
                var velocity = LinearVelocity;
                var limited = new Vector2(Limit(velocity.X), Limit(velocity.Y));
                if (limited != velocity)
                    R2.Check(R2.r2RigidBody_SetLinvel(Native, new R2.Vector(limited), RapierInterop.True));
            }
            else
            {
                R2.Check(R2.r2RigidBody_AddForce(Native, new R2.Vector(value), RapierInterop.True));
                _forced = true;
            }

            _changed(this);
        }

        private static float Limit(float value) => MathF.Max(-float.MaxValue, MathF.Min(float.MaxValue, value));

        public void Recover() =>
            R2.Check(R2.r2RigidBody_SetEnabled(Native, RapierInterop.True));

        public void WakeUp()
        {
            if (CanMove) R2.Check(R2.r2RigidBody_WakeUp(Native, RapierInterop.True));
        }

        private bool CanMove => Enabled && BodyType != BodyType2D.Static;
        public bool IsSleeping => Read(R2.r2RigidBody_IsSleeping(Native)) != RapierInterop.False;

        // Takes over the result of a step. Values the step left alone keep exactly what was written.
        public void Observe()
        {
            if (_forced)
            {
                _forced = false;
                R2.Check(R2.r2RigidBody_ResetForces(Native, RapierInterop.False));
            }

            if (!CanMove) return;
            var native = Read(R2.r2RigidBody_Position(Native));
            var moved = native.Translation.X != _nativePose.Translation.X
                || native.Translation.Y != _nativePose.Translation.Y;
            var turned = native.Angle != _nativePose.Angle;
            if (!moved && !turned) return;

            // The native angle wraps around; the domain angle goes on counting.
            var angle = turned ? MathF.IEEERemainder(native.Angle - _nativePose.Angle, MathF.PI * 2f) : 0f;
            Pose = new Transform2D(moved ? native.Translation.Common : Pose.Position, Pose.Rotation + Degrees(angle));
            _nativePose = native;
            R2.Check(R2.r2RigidBody_SetPosition(Observed, native, RapierInterop.True));
        }
    }
}
