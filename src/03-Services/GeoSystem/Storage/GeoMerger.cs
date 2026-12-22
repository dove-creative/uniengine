using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Brings the entities of a file into a world. One that the world has already has to have the same inputs, and
    /// groups become the union of both.
    /// </summary>
    internal class GeoMerger
    {
        // Internal
        private readonly GeoSaveSystem _system;
        private readonly GeoFile _file;
        private IGeoEcsWorld World => _system.World;


        // Content --------------------
        // Construction
        public GeoMerger(GeoSaveSystem system, GeoFile file) => (_system, _file) = (system, file);

        /// <summary>
        /// The changes to the world. Nothing is written yet.
        /// </summary>
        public GeoBatch Merge()
        {
            var batch = new GeoBatch(World);
            ValidateEntries();

            foreach (var (id, data) in _file.Entities.Entities)
            {
                if (!World.TryGet<GeoData>(id, out var current))
                {
                    batch.Set(id, data);
                    foreach (var serializer in GetFormat(data).Own)
                        if (_file.Values[id].TryGetValue(serializer.Name, out var value))
                            batch.AddExtra(world => serializer.Read(world, id, value));
                }
                else if (data is GroupData group && current is GroupData currentGroup)
                    batch.Set(id, Merge(currentGroup, group));
                else
                {
                    if (!GetInputs(current).Equals(GetInputs(data)) || !HasEqualExtras(id, data))
                        throw new JsonException($"The world has the entity {id} with other inputs.");
                    if (data is NodeData node) batch.Set(id, Merge((NodeData)current, node));
                }
            }

            ValidateGroups(batch);
            return batch;
        }

        // Members and connections --------------------
        private GroupData Merge(GroupData current, GroupData added) => current with
        {
            Nodes = Merge(current.Nodes, added.Nodes),
            Segments = Merge(current.Segments, added.Segments),
            Paths = Merge(current.Paths, added.Paths),
            ChildGroups = Merge(current.ChildGroups, added.ChildGroups),
            Handles = Merge(current.Handles, added.Handles),
            Shapers = Merge(current.Shapers, added.Shapers),
            Holds = Merge(current.Holds, added.Holds),
            Routes = Merge(current.Routes, added.Routes),
            Tracers = Merge(current.Tracers, added.Tracers),
        };

        // The order follows from the members alone, so that it does not matter which file comes first.
        private GeoList<(ulong Id, int Index)> Merge(
            GeoList<(ulong Id, int Index)> current, GeoList<(ulong Id, int Index)> added)
        {
            var known = current.Select(member => member.Id).ToHashSet();
            var isComplete = added.All(member => known.Contains(member.Id));
            return isComplete ? current : current.Concat(added.Where(member => !known.Contains(member.Id)))
                .OrderBy(member => member.Index).ThenBy(member => member.Id).ToArray();
        }

        // Neither side has a group in itself, but both together can.
        private void ValidateGroups(GeoBatch batch)
        {
            var isDone = new Dictionary<ulong, bool>();
            foreach (var (id, data) in _file.Entities.Entities)
                if (data is GroupData) Visit(id);

            void Visit(ulong id)
            {
                if (!isDone.TryAdd(id, false))
                {
                    if (!isDone[id]) throw new JsonException($"The group {id} would get into itself.");
                    return;
                }

                foreach (var (child, _) in batch.Find<GroupData>(id)?.ChildGroups ?? default) Visit(child);
                isDone[id] = true;
            }
        }

        private NodeData Merge(NodeData current, NodeData added)
        {
            var segments = current.Segments.Union(added.Segments).ToArray();
            return segments.Length == current.Segments.Count ? current : current with { Segments = segments };
        }

        // Inputs --------------------
        // Values that follow from others can differ, because they are as old as their file.
        private GeoData GetInputs(GeoData data) => data switch
        {
            NodeData { Pin: { } pin } hold when !pin.Equals(default) =>
                hold with { Segments = default, PlanarPosition = null, SolidPosition = null },
            NodeData node => node with { Segments = default },
            // Only a Segment without a shape has a Length that somebody chose.
            SegmentData { Epsilon: not null } segment => segment with { Length = 0f, Hinges = null },
            TracerData tracer when tracer.Route != 0 || tracer.Segment != 0 => tracer with { Transform = null },
            _ => data,
        };

        private bool HasEqualExtras(ulong id, GeoData data) => GetFormat(data).Own.All(serializer =>
        {
            var hasExtra = serializer.Has(World, id);
            return hasExtra == serializer.Has(_file.Entities, id)
                && (!hasExtra || Write(World).SequenceEqual(Write(_file.Entities)));

            byte[] Write(IGeoEcsWorld world)
            {
                var buffer = new ArrayBufferWriter<byte>();
                using (var writer = new Utf8JsonWriter(buffer)) serializer.Write(world, id, writer);
                return buffer.WrittenSpan.ToArray();
            }
        });

        // A Segment that both have has to have the same entry, or none in either of them.
        private void ValidateEntries()
        {
            var shared = _file.Entities.Entities
                .Where(each => each.Value is SegmentData && World.TryGetKind(each.Key, out _, out _))
                .Select(each => each.Key).ToHashSet();
            var entries = new List<ulong>();
            World.CollectReferrers(shared, GeoReferences.EntrySegments, entries);

            var added = _file.Entities.Entities
                .Where(each => each.Value is ShaperEntryData entry && shared.Contains(entry.Segment))
                .Select(each => each.Key);
            if (!entries.ToHashSet().SetEquals(added))
                throw new JsonException("The world has a Segment of the file with another Shaper.");
        }

        private GeoKindFormat GetFormat(GeoData data)
        {
            _system.TryGetFormat(data.Kind, out var format);
            return format;
        }
    }
}
