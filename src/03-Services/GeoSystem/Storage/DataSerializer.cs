using System;
using System.Collections.Generic;
using System.Text.Json;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Serializes a value that GeoSystem has itself in the data of an entity. The data tells its references.
    /// </summary>
    internal class DataSerializer<TData, TValue> : IGeoComponentSerializer where TData : GeoData
    {
        // Front
        public string Name { get; }

        // Internal
        public delegate bool Getter(TData data, out TValue value);

        private readonly Getter _get;
        private readonly Func<TData, TValue, TData> _set;
        private readonly Action<Utf8JsonWriter, TValue> _write;
        private readonly Func<JsonElement, TValue> _read;


        // Content
        public DataSerializer(
            string name,
            Getter get,
            Func<TData, TValue, TData> set,
            Action<Utf8JsonWriter, TValue> write,
            Func<JsonElement, TValue> read) =>
            (Name, _get, _set, _write, _read) = (name, get, set, write, read);

        /// <summary>
        /// Serializes a value that the data always has.
        /// </summary>
        public DataSerializer(
            string name,
            Func<TData, TValue> get,
            Func<TData, TValue, TData> set,
            Action<Utf8JsonWriter, TValue> write,
            Func<JsonElement, TValue> read)
            : this(name, (TData data, out TValue value) =>
            {
                value = get(data);
                return true;
            }, set, write, read)
        { }

        public bool Has(IGeoEcsWorld world, ulong id) => world.TryGet<TData>(id, out var data) && _get(data, out _);

        public void Write(IGeoEcsWorld world, ulong id, Utf8JsonWriter writer)
        {
            if (world.TryGet<TData>(id, out var data) && _get(data, out var value)) _write(writer, value);
        }

        public void Read(IGeoEcsWorld world, ulong id, JsonElement value)
        {
            if (!world.TryGet<TData>(id, out var data)) throw new JsonException($"An entity here has no {Name}.");
            world.Set(id, _set(data, _read(value)));
        }

        public void CollectReferences(IGeoEcsWorld world, ulong id, ICollection<ulong> references) { }
    }
}
