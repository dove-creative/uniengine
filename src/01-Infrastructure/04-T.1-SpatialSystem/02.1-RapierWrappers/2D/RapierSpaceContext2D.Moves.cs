using System;
using System.Collections.Generic;
using System.Numerics;
using R2 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier2DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Checks moves with a shape shrunk by the contact margin and brings the result back to the real surface.
    internal sealed partial class RapierSpaceContext2D
    {
        // Internal
        // How many margins a check looks past the requested move, to see what the real shape reaches first.
        private const float LookAhead = 4f;
        private const float GrazingSpeed = 1e-3f;
        private const int GrazingRetries = 4;
        private const float FullTurn = MathF.PI * 2f;
        // The engine misses colliders that a longer turn passes through.
        private const float TurnStep = MathF.PI / 12f;
        private const float FirstTurnBack = MathF.PI / 180f;
        private const int TurnRefinements = 20;


        // Content --------------------
        // Construction
        private CollisionMoveBindings2D CreateMoveBindings() => new(
            Refresh,
            (collider, translation, margin) => CastMove(Require(collider), translation, margin),
            (collider, degrees, margin) => CastRotate(Require(collider), degrees, margin),
            (collider, distance, filter) => OverlapCollider(Require(collider), distance));

        private RapierCollider2D Require(IColliderObject<Vector2> value)
        {
            RequireValid();
            if (value is ColliderObject2DRapier collider && ReferenceEquals(collider.Agency, Agency))
                return collider.Source;

            throw new ArgumentException("The collider object belongs to another agency.", nameof(value));
        }

        // Moves
        private AgencyMoveHit2D? CastMove(RapierCollider2D collider, Vector2 translation, float margin)
        {
            Detect();
            // The squared length of a tiny move would vanish, so the move is scaled up before it is measured.
            var scale = MathF.Max(MathF.Abs(translation.X), MathF.Abs(translation.Y));
            var scaled = translation / scale;
            var length = scale * scaled.Length();
            var direction = Vector2.Normalize(scaled);
            margin = collider.Shrinkable(margin);
            var query = Blockers(collider);
            var options = new R2.ShapeCastOptions
            {
                MaxTimeOfImpact = length + margin * LookAhead,
                ComputeImpactGeometryOnPenetration = RapierInterop.True,
            };
            var shape = collider.CreateShape(-margin);

            try
            {
                var velocity = direction;
                for (var retry = 0; ; retry++)
                {
                    var result = R2.r2TryCastShape(_world, in query, collider.NativePose, new R2.Vector(velocity),
                        shape, options);
                    R2.CheckLast();
                    if (result.Found == RapierInterop.False) return null;

                    // Only the part of the move that goes into the surface closes the margin.
                    var hit = result.Hit;
                    var normal = hit.Normal1.Common;
                    var speed = -Vector2.Dot(normal, direction);
                    if (speed < GrazingSpeed && retry < GrazingRetries)
                    {
                        // Rounding made a move along a surface look blocked; look for what lies beyond it.
                        velocity = Vector2.Normalize(velocity + normal * (GrazingSpeed * 2f));
                        continue;
                    }

                    var distance = hit.TimeOfImpact - margin / MathF.Max(speed, GrazingSpeed);
                    return Blocked(hit, distance / length);
                }
            }
            finally { R2.r2FreeSharedShape(shape); }
        }

        private AgencyMoveHit2D? CastRotate(RapierCollider2D collider, float degrees, float margin)
        {
            Detect();

            var total = MathF.Abs(RapierCollider2D.Radians(degrees));
            // The smallest degrees vanish in radians and turn nothing.
            if (total == 0f) return null;

            var sign = MathF.Sign(degrees);
            margin = collider.Shrinkable(margin);
            var query = Blockers(collider);
            // Nothing new lies past a full turn.
            var end = MathF.Min(total + margin * LookAhead / collider.Reach, FullTurn);
            var motion = new R2.NonlinearRigidMotion
            {
                Start = collider.NativePose,
                LocalCenter = new R2.Vector(collider.NativePivot),
                AngularVelocity = sign,
            };
            var shrunk = collider.CreateShape(-margin);

            try
            {
                for (var start = 0f; start < end; start += TurnStep)
                {
                    var result = R2.r2TryCastShapeNonlinear(_world, in query, in motion, shrunk, start,
                        MathF.Min(start + TurnStep, end), RapierInterop.False);
                    R2.CheckLast();
                    if (result.Found == RapierInterop.True)
                        return Blocked(result.Hit, TurnBack(collider, query, result.Hit, sign) / total);
                }

                return null;
            }
            finally { R2.r2FreeSharedShape(shrunk); }
        }

        // The shrunk shape turns too far. The gap does not close evenly in a turn, so the last angle at which the
        // real shape is clear of the blocking collider is searched for instead of being calculated.
        private float TurnBack(RapierCollider2D collider, R2.QueryOptions query, R2.ShapeCastHit hit, float sign)
        {
            var shape = collider.CreateShape();

            try
            {
                bool Touches(float angle)
                {
                    var found = Intersect(collider.Turned(angle * sign), shape, query);
                    return Array.Exists(found, handle => handle.Key == hit.Collider.Key);
                }

                var touching = hit.TimeOfImpact;
                if (!Touches(touching)) return touching;

                var clear = touching;
                for (var step = FirstTurnBack; ; step *= 2f)
                {
                    clear = MathF.Max(0f, touching - step);
                    if (!Touches(clear)) break;
                    if (clear == 0f) return 0f;
                }

                for (var index = 0; index < TurnRefinements; index++)
                {
                    var middle = (clear + touching) * 0.5f;
                    if (Touches(middle)) touching = middle;
                    else clear = middle;
                }

                return clear;
            }
            finally { R2.r2FreeSharedShape(shape); }
        }

        private AgencyMoveHit2D? Blocked(R2.ShapeCastHit hit, float fraction)
        {
            // The look-ahead also finds colliders that the requested move does not reach.
            if (fraction >= 1f || !_colliders.TryGetValue(hit.Collider.Key, out var blocker)) return null;
            return new AgencyMoveHit2D(blocker.ColliderObject, MathF.Max(fraction, 0f), hit.Witness1.Common,
                hit.Normal1.Common);
        }

        // Excludes the collider itself and the others of its body.
        private static R2.QueryOptions Others(RapierCollider2D collider)
        {
            var options = R2.DefaultQuery;
            options.Filter.ExcludeCollider = collider.Native;
            if (collider.Body != null) options.Filter.ExcludeRigidBody = collider.Body.Observed;
            return options;
        }

        // Excludes triggers as well, and applies the filters of both sides.
        private static R2.QueryOptions Blockers(RapierCollider2D collider)
        {
            var options = Others(collider);
            options.Filter.Flags = RapierInterop.ExcludeSensors;
            options.Filter.UseGroups = RapierInterop.True;
            options.Filter.Groups = collider.Groups;
            return options;
        }

        // Overlap
        private IReadOnlyList<IColliderObject<Vector2>> OverlapCollider(RapierCollider2D collider, float distance)
        {
            Detect();
            var options = Others(collider);
            var shape = collider.CreateShape(distance);

            try { return Convert(Intersect(collider.NativePose, shape, options)); }
            finally { R2.r2FreeSharedShape(shape); }
        }

        private R2.ColliderHandle[] Intersect(R2.Pose pose, IntPtr shape, R2.QueryOptions options) =>
            R2.Collect<R2.ColliderHandle>((buffer, capacity) => (int)R2.r2IntersectShape(
                _world, in options, pose, shape, buffer, (UIntPtr)capacity));

        // Detection
        // Lets the queries see the current poses. The collector keeps the events for the next update; without it
        // the engine would drop them and the contacts would never be reported.
        private void Detect()
        {
            if (!_changed) return;

            R2.Check(R2.r2DetectCollisions(_world, IntPtr.Zero, _events));
            _changed = false;
            _reshaped.Clear();
        }
    }
}
