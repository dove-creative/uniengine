namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    public class CollisionSpace2DRapier : CollisionSpace2D
    {
        public new CollisionAgency2DRapier Agency => (CollisionAgency2DRapier)base.Agency;


        public CollisionSpace2DRapier() : this(new CollisionAgency2DRapier()) { }
        public CollisionSpace2DRapier(CollisionAgency2DRapier agency) : base(agency) { }
    }
}
