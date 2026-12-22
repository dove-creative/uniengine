using System.Numerics;

namespace BlackThunder.GeoSystem.World
{
    public record HandleData : GeoData
    {
        public override GeoEntity Entity => GeoEntity.Handle;
        public Vector2? PlanarPosition { get; init; }
        public Vector3? SolidPosition { get; init; }
    }
}
