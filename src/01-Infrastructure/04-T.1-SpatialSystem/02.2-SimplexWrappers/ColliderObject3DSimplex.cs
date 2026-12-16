using BlackThunder.UniEngine.Simplex;

namespace BlackThunder.UniEngine.SpatialSystem.Simplex
{
    public class ColliderObject3DSimplex : ColliderObject3D
    {
        // Front
        /// <summary>
        /// Queries follow a change right away, contacts at the next update of the space.
        /// </summary>
        public Simplex3D Shape
        {
            get => _collider.Shape;
            set
            {
                ThrowIfInvalid();
                _context.SetShape(_collider, value);
            }
        }

        // Internal
        private readonly SimplexSpaceContext3D _context;
        private readonly SimplexCollider3D _collider;


        // Content
        internal ColliderObject3DSimplex(SimplexSpaceContext3D context, SimplexCollider3D collider)
            : base(context.Agency, context.CreateColliderBindings(collider))
        {
            (_context, _collider) = (context, collider);
            collider.ColliderObject = this;
        }
    }
}
