using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface IColliderComponent3D : IColliderComponent<Vector3>
    {
        new ICollisionAgency3D Agency { get; }
        new ColliderBindings3D Bindings { get; }
    }

    public class ColliderComponent3D : ColliderComponent<Vector3>, IColliderComponent3D
    {
        public new ICollisionAgency3D Agency => (ICollisionAgency3D)base.Agency;
        public new ColliderBindings3D Bindings => (ColliderBindings3D)base.Bindings;


        public ColliderComponent3D(ICollisionAgency3D agency, ColliderBindings3D bindings)
            : base(agency, bindings) { }

        public override ColliderHandle<Vector3> CreateHandle(
            CollisionSpace<Vector3> space, object subject, ColliderCallbacks<Vector3> callbacks, uint layers,
                uint masks) =>
            new ColliderHandle3D(space, this, subject, callbacks, layers, masks);
    }
}
