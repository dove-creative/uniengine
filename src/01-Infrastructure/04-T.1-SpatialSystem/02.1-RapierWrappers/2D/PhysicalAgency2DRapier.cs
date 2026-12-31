namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // A manual agency over its own Rapier world; Update advances physics by one step.
    public class PhysicalAgency2DRapier : PhysicalAgency2D
    {
        public PhysicalAgency2DRapier() : this(new RapierSpaceContext2D(true)) { }

        private PhysicalAgency2DRapier(RapierSpaceContext2D context)
            : base(context.CreateBindings(), context.CreatePhysicsBindings()) =>
            context.Attach(this);
    }

    public sealed class RigidbodyObject2DRapier : RigidbodyObject2D
    {
        internal RigidbodyObject2DRapier(IPhysicalAgency2D agency, RigidbodyBindings2D bindings)
            : base(agency, bindings) { }
    }
}
