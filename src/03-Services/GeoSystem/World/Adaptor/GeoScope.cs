using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Which entities belong to an edit: the chosen ones and all that change with them, which it writes, and what
    /// those are made from, which it only reads.
    /// </summary>
    internal class GeoScope
    {
        // Front
        public HashSet<ulong> Written { get; }
        public HashSet<ulong> Read { get; }
        /// <summary>
        /// The entry that a Shaper has for each Segment, by the id of the Segment.
        /// </summary>
        public Dictionary<ulong, ulong> Entries { get; }

        /// <summary>
        /// The ways of pointing that make an entity change together with the one that it points to.
        /// </summary>
        public const GeoReferences Dependents = GeoReferences.SegmentEnds | GeoReferences.Pins | GeoReferences.Views
            | GeoReferences.ShaperReferences | GeoReferences.Entries;

        // Internal
        private readonly GeoAdaptor _adaptor;
        private IGeoEcsWorld World => _adaptor.World;


        // Content --------------------
        // Construction
        public GeoScope(GeoAdaptor adaptor)
        {
            _adaptor = adaptor;
            (Written, Read, Entries) = (new(), new(), new());
        }

        private GeoScope(GeoScope source)
        {
            _adaptor = source._adaptor;
            (Written, Read, Entries) = (new(source.Written), new(source.Read), new(source.Entries));
        }

        public GeoScope Expand(IEnumerable<ulong> ids)
        {
            var scope = new GeoScope(this);
            scope.AddWritten(ids);
            scope.AddRead();
            return scope;
        }

        /// <summary>
        /// The given entities and all that they are made from, with the entries of the Segments among them.
        /// </summary>
        public IReadOnlyCollection<ulong> FollowSources(IEnumerable<ulong> ids)
        {
            var scope = new GeoScope(this);
            scope.Written.UnionWith(ids);
            foreach (var id in scope.Written) ValidateTarget(id);
            scope.AddRead();
            return scope.GetReserved(scope.Written).Concat(scope.GetReserved(scope.Read)).ToArray();
        }

        // The ids that the world has to reserve. An entry goes with its Segment.
        public IReadOnlyCollection<ulong> GetReserved(HashSet<ulong> ids) =>
            ids.Concat(Entries.Where(each => ids.Contains(each.Key)).Select(each => each.Value)).ToArray();

        // Written entities --------------------
        private void AddWritten(IEnumerable<ulong> ids)
        {
            var frontier = new HashSet<ulong>(ids);
            foreach (var id in frontier) ValidateTarget(id);
            frontier.ExceptWith(Written);

            while (frontier.Count > 0)
            {
                Written.UnionWith(frontier);
                Read.ExceptWith(frontier);

                var next = new HashSet<ulong>();
                foreach (var id in _adaptor.FindReferrers(frontier, Dependents))
                    next.Add(World.TryGet<ShaperEntryData>(id, out var entry) ? AddEntry(id, entry) : id);
                foreach (var id in frontier)
                    if (MovesEnds(id) && World.TryGet<SegmentData>(id, out var segment))
                        next.UnionWith(new[] { segment.From, segment.To });

                next.Remove(0);
                next.ExceptWith(Written);
                frontier = next;
            }
        }

        private void ValidateTarget(ulong id)
        {
            if (!World.TryGetKind(id, out var entity, out _))
                throw new ArgumentException($"There is no entity {id}.", nameof(id));
            if (entity == GeoEntity.Group)
                throw new ArgumentException("A group is edited in the world itself.", nameof(id));
            if (entity == GeoEntity.ShaperEntry)
                throw new ArgumentException("An entry is edited with its Segment.", nameof(id));
        }

        private ulong AddEntry(ulong id, ShaperEntryData entry)
        {
            Entries[entry.Segment] = id;
            return entry.Segment;
        }

        /// <summary>
        /// Whether the Shaper of a Segment decides where it starts and ends, so that its Nodes depend on it.
        /// </summary>
        private bool MovesEnds(ulong segment) =>
            Entries.TryGetValue(segment, out var id) && World.TryGet<ShaperEntryData>(id, out var entry)
            && World.TryGetKind(entry.Shaper, out _, out var kind) && _adaptor.GetConverter(kind).MovesEnds;

        // Read entities --------------------
        private void AddRead()
        {
            var frontier = new HashSet<ulong>(Written);

            while (frontier.Count > 0)
            {
                AddEntries(frontier);
                var next = new HashSet<ulong>(frontier.SelectMany(GetSources));
                next.Remove(0);
                next.ExceptWith(Written);
                next.ExceptWith(Read);
                Read.UnionWith(next);
                frontier = next;
            }
        }

        private void AddEntries(IEnumerable<ulong> ids)
        {
            var missing = new HashSet<ulong>(ids.Where(id => !Entries.ContainsKey(id)
                && World.TryGetKind(id, out var entity, out _) && entity == GeoEntity.Segment));
            foreach (var id in _adaptor.FindReferrers(missing, GeoReferences.EntrySegments))
                if (World.TryGet<ShaperEntryData>(id, out var entry)) AddEntry(id, entry);
        }

        // What the object of an entity is made from.
        private IEnumerable<ulong> GetSources(ulong id)
        {
            if (!World.TryGet<GeoData>(id, out var data))
                throw new InvalidOperationException($"The world points to the entity {id}, which it does not have.");

            var sources = _adaptor.GetSources(id, data);
            return Entries.TryGetValue(id, out var entry) && World.TryGet<ShaperEntryData>(entry, out var inputs)
                ? sources.Concat(_adaptor.GetSources(entry, inputs)) : sources;
        }
    }
}
