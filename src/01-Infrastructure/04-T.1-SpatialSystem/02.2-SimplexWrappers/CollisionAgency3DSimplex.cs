using BlackThunder.UniEngine.Simplex;

namespace BlackThunder.UniEngine.SpatialSystem.Simplex
{
    /// <summary>
    /// A manual agency over its own Simplex world. It searches points, line segments, and triangles, and creates no
    /// boxes, spheres, or capsules.
    /// </summary>
    public class CollisionAgency3DSimplex : CollisionAgency3D
    {
        // Internal
        private readonly SimplexSpaceContext3D _context;


        // Content
        public CollisionAgency3DSimplex() : this(new SimplexSpaceContext3D()) { }

        private CollisionAgency3DSimplex(SimplexSpaceContext3D context) : base(context.CreateBindings())
        {
            _context = context;
            context.Attach(this);
        }

        /// <summary>
        /// Creates a collider object, which stays with the caller. Connect it through BindCollider of the space.
        /// </summary>
        public ColliderObject3DSimplex CreateSimplexCollider(Simplex3D shape)
        {
            ThrowIfInvalid();
            return _context.Create(shape);
        }
    }
}
