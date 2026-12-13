namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    public class CollisionSpace3DRapier : CollisionSpace3D
    {
        public new CollisionAgency3DRapier Agency => (CollisionAgency3DRapier)base.Agency;


        public CollisionSpace3DRapier() : this(new CollisionAgency3DRapier()) { }
        public CollisionSpace3DRapier(CollisionAgency3DRapier agency) : base(agency) { }
    }
}
