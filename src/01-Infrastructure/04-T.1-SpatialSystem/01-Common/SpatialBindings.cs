using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public readonly struct SpatialRaycastHit<TPosition>
    {
        public ColliderHandle<TPosition> Collider { get; }
        public TPosition Point { get; }
        public TPosition Normal { get; }
        public float Distance { get; }


        public SpatialRaycastHit(ColliderHandle<TPosition> collider, TPosition point, TPosition normal, float distance)
        {
            Collider = collider ?? throw new ArgumentNullException(nameof(collider));
            SpatialVector<TPosition>.Validate(point, nameof(point));
            SpatialVector<TPosition>.Validate(normal, nameof(normal));
            SpatialValidation.Nonnegative(distance, nameof(distance));
            Point = point;
            Normal = normal;
            Distance = distance;
        }
    }

    internal readonly struct CollisionPair<TPosition>
    {
        public ColliderHandle<TPosition> First { get; }
        public ColliderHandle<TPosition> Second { get; }


        public CollisionPair(ColliderHandle<TPosition> first, ColliderHandle<TPosition> second)
        {
            First = first ?? throw new ArgumentNullException(nameof(first));
            Second = second ?? throw new ArgumentNullException(nameof(second));

            if (ReferenceEquals(first, second)) throw new ArgumentException("A pair must contain two colliders.");
        }

        public ColliderHandle<TPosition> Other(ColliderHandle<TPosition> collider)
        {
            if (ReferenceEquals(collider, First)) return Second;
            if (ReferenceEquals(collider, Second)) return First;

            throw new ArgumentException("The collider is not part of this pair.", nameof(collider));
        }
    }

    internal readonly struct CollisionNotification<TPosition>
    {
        public CollisionPair<TPosition> Pair { get; }
        public bool IsTrigger { get; }
        public CollisionPhase Phase { get; }
        public bool IsEntering => Phase == CollisionPhase.Enter;
        public IReadOnlyList<ContactPoint<TPosition>> ContactPoints { get; }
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
        public CollisionNotification(
            CollisionPair<TPosition> pair, bool isTrigger, CollisionPhase phase, long relationshipId,
            IReadOnlyList<ContactPoint<TPosition>> contactPoints = null)
        {
            if (pair.First == null || pair.Second == null)
                throw new ArgumentException("A pair is required.", nameof(pair));
            if (relationshipId <= 0) throw new ArgumentOutOfRangeException(nameof(relationshipId));

            Pair = pair;
            IsTrigger = isTrigger;
            Phase = phase;
            ContactPoints = contactPoints ?? Array.Empty<ContactPoint<TPosition>>();
            RelationshipId = relationshipId;
            _firstActiveRevision = pair.First.ActiveRevision;
            _secondActiveRevision = pair.Second.ActiveRevision;
            _firstTriggerRevision = pair.First.TriggerRevision;
            _secondTriggerRevision = pair.Second.TriggerRevision;
        }
    }
}
