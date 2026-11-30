using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderComponent2D : IColliderComponent<Vector2>
    {
        new ICollisionAgency2D Agency { get; }
        new ColliderBindings2D Bindings { get; }
    }

    public class ColliderComponent2D : ColliderComponent<Vector2>, IColliderComponent2D
    {
        public new ICollisionAgency2D Agency => (ICollisionAgency2D)base.Agency;
        public new ColliderBindings2D Bindings => (ColliderBindings2D)base.Bindings;


        public ColliderComponent2D(ICollisionAgency2D agency, ColliderBindings2D bindings)
            : base(agency, bindings) { }

        public override ColliderHandle<Vector2> CreateHandle(
            CollisionSpace<Vector2> space, object subject, ColliderCallbacks<Vector2> callbacks, uint layers,
                uint masks) =>
            new ColliderHandle2D(space, this, subject, callbacks, layers, masks);
    }
}
