using BlackThunder.UniEngine.Simplex;

namespace BlackThunder.UniEngine.SpatialSystem.Simplex
{
    // The settings of one shape in the Simplex world, which only knows where shapes are.
    internal class SimplexCollider3D
    {
        // Front
        public ColliderObject3DSimplex ColliderObject { get; set; }
        public Simplex3D Shape { get; set; }
        public bool IsEnabled { get; set; } = true;
        public bool IsTrigger { get; set; }
        public bool IsReleased { get; set; }

        // Internal
        private uint _layers = uint.MaxValue;
        private uint _masks = uint.MaxValue;


        // Content
        public void SetFilter(uint layers, uint masks) => (_layers, _masks) = (layers, masks);

        public bool CanMeet(SimplexCollider3D other) => IsEnabled && other.IsEnabled
            && SpatialFilter.Allows(_layers, _masks, other._layers, other._masks);
    }
}
