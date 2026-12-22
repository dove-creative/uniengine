using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// The entities that go into a file: the groups, their chosen members, and all that those need.
    /// </summary>
    internal class GeoSelection
    {
        // Internal
        private readonly GeoSaveSystem _system;
        private readonly GeoStagingWorld _entities;
        private IGeoEcsWorld World => _system.World;
        private readonly HashSet<ulong> _saved = new();


        // Content --------------------
        // Construction
        public GeoSelection(GeoSaveSystem system, GeoStagingWorld entities) =>
            (_system, _entities) = (system, entities);

        /// <summary>
        /// Puts the entities into the staging world as they are written. Their lists have only what is there as well.
        /// </summary>
        public void Add(ulong group, IEnumerable<ulong> members)
        {
            var groups = CollectGroups(group);
            var chosen = members == null ? null : Choose(groups, members);

            var pending = new HashSet<ulong>();
            foreach (var each in groups.Keys.ToArray())
            {
                if (chosen != null) groups[each] = Select(groups[each], chosen.Contains);
                pending.UnionWith(GetMembers(groups[each]).Except(groups.Keys));
            }

            AddEntries(pending, GeoReferences.EntryShapers);
            Follow(pending);
            Stage(groups);
        }

        // Groups
        private Dictionary<ulong, GroupData> CollectGroups(ulong root)
        {
            var groups = new Dictionary<ulong, GroupData>();
            Collect(root);
            return groups;

            void Collect(ulong id)
            {
                if (groups.ContainsKey(id)) return;
                if (!World.TryGet<GroupData>(id, out var data)) throw new ArgumentException($"There is no group {id}.");

                groups.Add(id, data);
                foreach (var (child, _) in data.ChildGroups) Collect(child);
            }
        }

        private HashSet<ulong> Choose(Dictionary<ulong, GroupData> groups, IEnumerable<ulong> members)
        {
            var all = groups.Values.SelectMany(GetMembers).ToHashSet();
            var chosen = new HashSet<ulong>();
            foreach (var id in members)
            {
                if (!all.Contains(id) && !groups.ContainsKey(id))
                    throw new ArgumentException($"The entity {id} is no member of the group.", nameof(members));

                if (!groups.ContainsKey(id)) chosen.Add(id);
                else chosen.UnionWith(CollectGroups(id).Values.SelectMany(GetMembers).Except(groups.Keys));
            }

            return chosen;
        }

        private static IEnumerable<ulong> GetMembers(GroupData group) =>
            group.Lists.SelectMany(list => list).Select(member => member.Id);

        // The groups in it stay all, so that files with different parts have the same groups.
        private static GroupData Select(GroupData group, Func<ulong, bool> isChosen) =>
            group.Select(list => list.Where(member => isChosen(member.Id)).ToArray())
                with { ChildGroups = group.ChildGroups };

        // Entities that others need --------------------
        private void Follow(HashSet<ulong> pending)
        {
            while (pending.Count > 0)
            {
                _saved.UnionWith(pending);
                var next = new HashSet<ulong>(pending.SelectMany(GetReferences));
                // The inputs of a Segment are in its entry.
                AddEntries(next, GeoReferences.EntrySegments, pending);
                next.Remove(0);
                next.ExceptWith(_saved);
                pending = next;
            }
        }

        private void AddEntries(HashSet<ulong> target, GeoReferences references, HashSet<ulong> owners = null)
        {
            var entries = new List<ulong>();
            World.CollectReferrers(owners ?? target, references, entries);
            target.UnionWith(entries);
        }

        private IEnumerable<ulong> GetReferences(ulong id)
        {
            var data = Find(id);
            var references = new List<ulong>(data.Sources);
            if (data is ShaperEntryData entry) references.Add(entry.Segment);
            foreach (var serializer in GetFormat(id, data).Own) serializer.CollectReferences(World, id, references);
            return references;
        }

        private GeoData Find(ulong id) => World.TryGet<GeoData>(id, out var data) ? data
            : throw new InvalidOperationException($"The world points to the entity {id}, which it does not have.");

        private GeoKindFormat GetFormat(ulong id, GeoData data)
        {
            if (!_system.TryGetFormat(data.Kind, out var format) || format.Entity != data.Entity)
                throw new NotSupportedException($"The Kind {data.Kind} was not added to the save system.");
            if (format.Own.Count == 0 && World.HasExtra(id))
                throw new NotSupportedException($"The Kind {data.Kind} has data that nothing was added to save with.");
            return format;
        }

        // Staging
        private void Stage(Dictionary<ulong, GroupData> groups)
        {
            using var scope = _entities.BeginChange();
            foreach (var (id, group) in groups) _entities.Set(id, group);
            foreach (var id in _saved.Except(groups.Keys))
                _entities.Set(id, Find(id) switch
                {
                    NodeData node => node with { Segments = node.Segments.Where(_saved.Contains).ToArray() },
                    // Something only points to it. It gets its members where it is loaded from another file.
                    GroupData group => new GroupData { Kind = group.Kind },
                    var data => data,
                });
        }
    }
}
