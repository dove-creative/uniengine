using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Serializes the position of a Node or a Handle. A user Kind can have one of either dimension, which its Z tells.
    /// </summary>
    internal class PositionSerializer : IGeoComponentSerializer
    {
        // Front
        public string Name => "Position";
        public static readonly IGeoComponentSerializer Planar = new PositionSerializer(false);
        public static readonly IGeoComponentSerializer Solid = new PositionSerializer(true);
        public static readonly IGeoComponentSerializer Any = new PositionSerializer(null);

        // Internal
        private readonly bool? _isSolid;


        // Content
        private PositionSerializer(bool? isSolid) => _isSolid = isSolid;

        public bool Has(IGeoEcsWorld world, ulong id) => Get(world, id) is not (null, null);

        public void Write(IGeoEcsWorld world, ulong id, Utf8JsonWriter writer)
        {
            var (planar, solid) = Get(world, id);
            if (planar.HasValue) GeoJson.Write(writer, planar.Value);
            else if (solid.HasValue) GeoJson.Write(writer, solid.Value);
        }

        private (Vector2? Planar, Vector3? Solid) Get(IGeoEcsWorld world, ulong id)
        {
            if (!world.TryGet<GeoData>(id, out var data)) return default;
            return data switch
            {
                NodeData node => (node.PlanarPosition, node.SolidPosition),
                HandleData handle => (handle.PlanarPosition, handle.SolidPosition),
                _ => default,
            };
        }

        public void Read(IGeoEcsWorld world, ulong id, JsonElement value)
        {
            var isSolid = _isSolid ?? GeoJson.ReadObject(value).ContainsKey(nameof(Vector3.Z));
            var planar = isSolid ? (Vector2?)null : GeoJson.Read<Vector2>(value);
            var solid = isSolid ? GeoJson.Read<Vector3>(value) : (Vector3?)null;

            if (world.TryGet<NodeData>(id, out var node))
                world.Set(id, node with { PlanarPosition = planar, SolidPosition = solid });
            else if (world.TryGet<HandleData>(id, out var handle))
                world.Set(id, handle with { PlanarPosition = planar, SolidPosition = solid });
        }

        public void CollectReferences(IGeoEcsWorld world, ulong id, ICollection<ulong> references) { }
    }
}
