using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using R2 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier2DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Rigidbodies and physics steps, for the agency that advances time. The engine cannot observe a world between its
    // steps without damaging what the next step relies on, so physics runs in a world of its own. The world that every
    // agency has follows it, and queries, move checks and contacts keep working on that one alone.
    internal sealed partial class RapierSpaceContext2D
    {
        // Internal
        private IntPtr _physicalWorld;
        private bool Physical => _physicalWorld != IntPtr.Zero;
        private readonly HashSet<RapierBody2D> _bodies = new();
        private readonly Dictionary<(uint Index, uint Generation), RapierCollider2D> _physicalColliders = new();


        // Content --------------------
        // Construction
        public PhysicalAgencyBindings2D CreatePhysicsBindings() => new(
            new SpatialProperty<Vector2>(ReadGravity, WriteGravity), CreateBody,
            colliderObject =>
            {
                var collider = Require(colliderObject);
                return new SpatialProperty<float>(() => collider.Friction, collider.SetFriction);
            });

        private Vector2 ReadGravity()
        {
            RequireValid();
            var gravity = R2.r2Gravity(_physicalWorld);
            R2.CheckLast();
            return gravity.Common;
        }

        private void WriteGravity(Vector2 value)
        {
            if (value == ReadGravity()) return;
            R2.Check(R2.r2SetGravity(_physicalWorld, new R2.Vector(value)));
            foreach (var body in _bodies) body.WakeUp();
        }

        // Bodies
        private IRigidbodyObject2D CreateBody(Transform2D pose, BodyType2D bodyType)
        {
            RequireValid();
            var body = new RapierBody2D(_physicalWorld, _world, pose, bodyType, Changed);
            _bodies.Add(body);
            Changed(body);

            try { return new RigidbodyObject2DRapier((IPhysicalAgency2D)Agency, BodyBindings(body)); }
            catch
            {
                ReleaseBody(body);
                throw;
            }
        }

        private RigidbodyBindings2D BodyBindings(RapierBody2D body) => new(
            () => !_released && !body.IsReleased,
            new SpatialProperty<Transform2D>(() => body.Pose, body.SetPose),
            new SpatialProperty<BodyType2D>(() => body.BodyType, body.SetBodyType),
            new SpatialProperty<bool>(() => body.Enabled, body.SetEnabled),
            new SpatialProperty<float>(() => body.Mass, body.SetMass),
            new SpatialProperty<float>(() => body.GravityScale, body.SetGravityScale),
            new SpatialProperty<bool>(() => body.FreezeRotation, body.SetFreezeRotation),
            new SpatialProperty<bool>(() => body.ContinuousDetection, body.SetContinuousDetection),
            new SpatialProperty<Vector2>(() => body.LinearVelocity, body.SetLinearVelocity),
            new SpatialProperty<float>(() => body.AngularVelocity, body.SetAngularVelocity),
            body.AddForce,
            body.WakeUp,
            size => Create(new RapierCollider2D(RapierCollider2D.Shape.Box, body, size)),
            radius => Create(new RapierCollider2D(RapierCollider2D.Shape.Circle, body, radius: radius)),
            (size, direction) => Create(new RapierCollider2D(RapierCollider2D.Shape.Capsule, body, size,
                direction: direction)),
            (translation, margin) => CastBody(body, collider => CastMove(collider, translation, margin)),
            (degrees, margin) => CastBody(body, collider => CastRotate(collider, degrees, margin)),
            () => ReleaseBody(body),
            parts => Create(new RapierCollider2D(body, parts)));

        private void ReleaseBody(RapierBody2D body)
        {
            if (body.IsReleased) return;
            foreach (var collider in body.Colliders.ToArray()) collider.ColliderObject.Dispose();
            _bodies.Remove(body);
            _changed = true;
            if (_released) body.Abandon();
            else body.Release();
        }

        // Finds the collider of the body that is blocked first; triggers move freely with it.
        private static AgencyMoveHit2D? CastBody(RapierBody2D body, Func<RapierCollider2D, AgencyMoveHit2D?> cast)
        {
            AgencyMoveHit2D? first = null;
            foreach (var collider in body.Colliders)
            {
                if (!collider.Active || collider.IsTrigger) continue;

                var hit = cast(collider);
                if (hit.HasValue && (!first.HasValue || hit.Value.Fraction < first.Value.Fraction)) first = hit;
            }

            return first;
        }

        // Step
        private void Changed(RapierBody2D body)
        {
            _changed = true;
            body.WakeUp();
        }

        // Puts a collider into the physical world. A new shape replaces the whole collider there, because the engine
        // would keep the contact points of the previous one.
        private void InsertPhysical(RapierCollider2D collider)
        {
            // The engine takes the thickness of a body from its colliders as they are inserted, not from their later
            // shapes. With the default shape, small bodies would pass through still walls before they count as fast.
            var desc = R2.r2BallColliderDesc(collider.Thickness);
            var native = collider.Body == null
                ? R2.r2InsertColliderWithoutParent(_physicalWorld, in desc)
                : R2.r2InsertCollider(collider.Body.Native, in desc);
            R2.CheckLast();

            try { collider.AttachPhysical(native); }
            catch
            {
                R2.r2RemoveCollider(native, RapierInterop.True);
                throw;
            }

            _physicalColliders.Add(native.Key, collider);
        }

        private void ReplacePhysical(RapierCollider2D collider)
        {
            if (!Physical) return;
            RemovePhysical(collider);
            InsertPhysical(collider);
            collider.Body?.UpdateMass();
        }

        private void RemovePhysical(RapierCollider2D collider)
        {
            if (!(collider.DetachPhysical() is R2.ColliderHandle native)) return;
            _physicalColliders.Remove(native.Key);
            R2.Check(R2.r2RemoveCollider(native, RapierInterop.True));
        }

        // The engine stops and disables a body whose motion became infinite; here it stays in use where it stopped.
        private void Recover()
        {
            var lost = R2.Collect<R2.RigidBodyHandle>((buffer, capacity) =>
                (int)R2.r2QuarantinedRigidBodies(_physicalWorld, buffer, (UIntPtr)capacity));
            if (lost.Length == 0) return;

            foreach (var body in _bodies)
            {
                if (body.Enabled && Array.Exists(lost, handle => handle.Index == body.Native.Index)) body.Recover();
            }
        }

        private void Step(float deltaTime)
        {
            R2.Check(R2.r2SetTimeStep(_physicalWorld, deltaTime));
            StepPhysics();
            Recover();
            foreach (var body in _bodies) body.Observe();
        }
    }
}
