using System;
using System.Numerics;
using System.Collections.Generic;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderBindings2D
    {
        public SpatialProperty<Transform2D> Pose { get; }
        public SpatialProperty<bool> Enabled { get; }
        public SpatialProperty<bool> IsTrigger { get; }
        public Action<uint, uint> SetFilter { get; }
        public Func<bool> IsValid { get; }
        public Action Release { get; }
        public Func<bool> IsActive { get; }
        public Action Prepare { get; }


        public ColliderBindings2D(
            SpatialProperty<Transform2D> pose,
            SpatialProperty<bool> enabled,
            SpatialProperty<bool> isTrigger,
            Func<bool> isValid,
            Action<uint, uint> setFilter,
            Action release = null,
            Func<bool> isActive = null,
            Action prepare = null)
        {
            Pose = SpatialValidation.Required(pose, nameof(pose));
            Enabled = SpatialValidation.Required(enabled, nameof(enabled));
            IsTrigger = SpatialValidation.Required(isTrigger, nameof(isTrigger));
            SetFilter = SpatialValidation.Required(setFilter, nameof(setFilter));
            IsValid = SpatialValidation.Required(isValid, nameof(isValid));
            Release = release;
            IsActive = isActive;
            Prepare = prepare;
        }
    }

    public readonly struct SpatialRaycastHit2D
    {
        public ColliderHandle2D Collider { get; }
        public Vector2 Point { get; }
        public Vector2 Normal { get; }
        public float Distance { get; }


        public SpatialRaycastHit2D(ColliderHandle2D collider, Vector2 point, Vector2 normal, float distance)
        {
            Collider = collider ?? throw new ArgumentNullException(nameof(collider));
            SpatialValidation.Vector(point, nameof(point));
            SpatialValidation.Vector(normal, nameof(normal));
            SpatialValidation.Nonnegative(distance, nameof(distance));
            Point = point;
            Normal = normal;
            Distance = distance;
        }
    }

    public readonly struct CollisionPair2D
    {
        public ColliderHandle2D First { get; }
        public ColliderHandle2D Second { get; }


        public CollisionPair2D(ColliderHandle2D first, ColliderHandle2D second)
        {
            First = first ?? throw new ArgumentNullException(nameof(first));
            Second = second ?? throw new ArgumentNullException(nameof(second));

            if (ReferenceEquals(first, second)) throw new ArgumentException("A pair must contain two colliders.");
        }

        public ColliderHandle2D Other(ColliderHandle2D collider)
        {
            if (ReferenceEquals(collider, First)) return Second;
            if (ReferenceEquals(collider, Second)) return First;

            throw new ArgumentException("The collider is not part of this pair.", nameof(collider));
        }
    }

    internal readonly struct CollisionNotification2D
    {
        public CollisionPair2D Pair { get; }
        public bool IsTrigger { get; }
        public CollisionPhase Phase { get; }
        public bool IsEntering => Phase == CollisionPhase.Enter;
        public IReadOnlyList<ContactPoint2D> ContactPoints { get; }
        public long RelationshipId { get; }

        // False once an applied setting has ended the relation, even if the setting has been restored since.
        internal bool Holds
        {
            get
            {
                var first = Pair.First;
                var second = Pair.Second;
                if (!first.Active || !second.Active || !first.Allows(second)) return false;
                if (first.ActiveRevision != _firstActiveRevision) return false;
                if (second.ActiveRevision != _secondActiveRevision) return false;

                var firstChanged = first.TriggerRevision != _firstTriggerRevision;
                var secondChanged = second.TriggerRevision != _secondTriggerRevision;
                var trigger = first.AppliedTrigger || second.AppliedTrigger;
                if (!IsTrigger) return !trigger && !firstChanged && !secondChanged;

                // With one change, only the unchanged collider can have kept the pair a trigger throughout.
                if (firstChanged != secondChanged) return (firstChanged ? second : first).AppliedTrigger;

                return trigger;
            }
        }
        private readonly long _firstActiveRevision;
        private readonly long _secondActiveRevision;
        private readonly long _firstTriggerRevision;
        private readonly long _secondTriggerRevision;


        // A backend gives each new relationship its own ID, reuses that ID for the exit,
        // and never announces the start of a relationship that has already ended.
        public CollisionNotification2D(
            CollisionPair2D pair, bool isTrigger, CollisionPhase phase, long relationshipId,
            IReadOnlyList<ContactPoint2D> contactPoints = null)
        {
            if (pair.First == null || pair.Second == null)
                throw new ArgumentException("A pair is required.", nameof(pair));
            if (relationshipId <= 0) throw new ArgumentOutOfRangeException(nameof(relationshipId));

            Pair = pair;
            IsTrigger = isTrigger;
            Phase = phase;
            ContactPoints = contactPoints ?? Array.Empty<ContactPoint2D>();
            RelationshipId = relationshipId;
            _firstActiveRevision = pair.First.ActiveRevision;
            _secondActiveRevision = pair.Second.ActiveRevision;
            _firstTriggerRevision = pair.First.TriggerRevision;
            _secondTriggerRevision = pair.Second.TriggerRevision;
        }
    }
}
