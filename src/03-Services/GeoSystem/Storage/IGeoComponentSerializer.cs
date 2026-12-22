using System.Collections.Generic;
using System.Text.Json;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Reads and writes one component of an entity as JSON. It goes through the ECS World, so that it is the same for
    /// every engine.
    /// </summary>
    public interface IGeoComponentSerializer
    {
        /// <summary>
        /// The JSON property of the component.
        /// </summary>
        string Name { get; }

        bool Has(IGeoEcsWorld world, ulong id);
        /// <summary>
        /// Writes the value of the property. References stay ids.
        /// </summary>
        void Write(IGeoEcsWorld world, ulong id, Utf8JsonWriter writer);
        /// <summary>
        /// Puts the value into the entity, which exists already. A JsonException tells of a broken value.
        /// </summary>
        void Read(IGeoEcsWorld world, ulong id, JsonElement value);
        /// <summary>
        /// Tells the entities that the component points to, so that they are saved with it.
        /// </summary>
        void CollectReferences(IGeoEcsWorld world, ulong id, ICollection<ulong> references);
    }
}
