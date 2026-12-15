using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface ICollisionAgency3D : ICollisionAgency<Vector3>
    {
        new CollisionAgencyBindings3D Bindings { get; }
    }

    public class CollisionAgency3D : CollisionAgency<Vector3>, ICollisionAgency3D
    {
        public new CollisionAgencyBindings3D Bindings => (CollisionAgencyBindings3D)base.Bindings;


        public CollisionAgency3D(
            CollisionAgencyBindings3D bindings, SpatialSimulationMode simulationMode = SpatialSimulationMode.Manual)
            : base(bindings, simulationMode) { }
    }
}
