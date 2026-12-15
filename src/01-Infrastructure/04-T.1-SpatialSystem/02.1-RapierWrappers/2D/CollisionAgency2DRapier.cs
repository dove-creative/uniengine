namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // A manual agency over its own Rapier world; Update refreshes collision detection without physics.
    public class CollisionAgency2DRapier : CollisionAgency2D
    {
        public CollisionAgency2DRapier() : this(new RapierSpaceContext2D()) { }

        private CollisionAgency2DRapier(RapierSpaceContext2D context) : base(context.CreateBindings()) =>
            context.Attach(this);
    }
}
