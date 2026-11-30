using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public interface ICollisionAgency2D : ICollisionAgency<Vector2>
    {
        new CollisionAgencyBindings2D Bindings { get; }
    }

    public class CollisionAgency2D : CollisionAgency<Vector2>, ICollisionAgency2D
    {
        public new CollisionAgencyBindings2D Bindings => (CollisionAgencyBindings2D)base.Bindings;


        public CollisionAgency2D(
            CollisionAgencyBindings2D bindings, SpatialSimulationMode simulationMode = SpatialSimulationMode.Manual)
            : base(bindings, simulationMode) { }
    }
}
