using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class CollisionAgencyBindings2D : CollisionAgencyBindings<Vector2>
    {
        public CollisionAgencyWorldBindings2D World { get; }
        public Func<Vector2, SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector2>>> OverlapPoint { get; }
        public Func<Transform2D, Vector2, SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector2>>> OverlapBox { get; }
        public Func<Vector2, float, SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector2>>> OverlapCircle { get; }
        public Func<
            Transform2D,
            Vector2,
            CapsuleDirection2D,
            SpatialQueryFilter,
            IReadOnlyList<IColliderObject<Vector2>>> OverlapCapsule { get; }


        public CollisionAgencyBindings2D(
            Func<bool> isValid,
            Func<Vector2, Vector2, float, SpatialQueryFilter, IReadOnlyList<AgencyRaycastHit<Vector2>>> raycastAll,
            Func<Vector2, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector2>>> overlapPoint,
            Func<Transform2D, Vector2, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector2>>> overlapBox,
            Func<Vector2, float, SpatialQueryFilter, IReadOnlyList<IColliderObject<Vector2>>> overlapCircle,
            Func<
                Transform2D,
                Vector2,
                CapsuleDirection2D,
                SpatialQueryFilter,
                IReadOnlyList<IColliderObject<Vector2>>> overlapCapsule,
            Func<Action<AgencyCollisionNotification<Vector2>>, Action> subscribe,
            CollisionAgencyWorldBindings2D world,
            Action release = null)
            : base(isValid, raycastAll, subscribe, SpatialValidation.Required(world, nameof(world)).Update, release)
        {
            World = SpatialValidation.Required(world, nameof(world));
            OverlapPoint = SpatialValidation.Required(overlapPoint, nameof(overlapPoint));
            OverlapBox = SpatialValidation.Required(overlapBox, nameof(overlapBox));
            OverlapCircle = SpatialValidation.Required(overlapCircle, nameof(overlapCircle));
            OverlapCapsule = SpatialValidation.Required(overlapCapsule, nameof(overlapCapsule));
        }

        internal override IReadOnlyList<AgencyRaycastHit<Vector2>> QueryScreen(
            ScreenProjection<Vector2> projection, SpatialQueryFilter filter)
        {
            var point = projection.Origin;
            var found = OverlapPoint(point, filter)
                ?? throw new InvalidOperationException("The agency returned no overlap collection.");
            var hits = new List<AgencyRaycastHit<Vector2>>(found.Count);
            foreach (var collider in found)
                hits.Add(new AgencyRaycastHit<Vector2>(collider, point, Vector2.Zero, 0f));

            return hits;
        }

        internal override IColliderObject<Vector2> CreateBoundaryBox(Vector2 center, Vector2 size) =>
            World.CreateBox(new Transform2D(center, 0f), size);
    }
}
