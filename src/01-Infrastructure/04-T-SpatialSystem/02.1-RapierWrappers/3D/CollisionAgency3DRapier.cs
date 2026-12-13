namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // A manual agency over its own Rapier world; Update refreshes collision detection without physics.
    public class CollisionAgency3DRapier : CollisionAgency3D
    {
        public CollisionAgency3DRapier() : this(new RapierSpaceContext3D()) { }

        private CollisionAgency3DRapier(RapierSpaceContext3D context) : base(context.CreateBindings()) =>
            context.Attach(this);
    }
}
