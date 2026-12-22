using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// The changes that an edit is about to make to an ECS World. Until it is written, everything can still fail
    /// without a trace.
    /// </summary>
    internal class GeoBatch
    {
        // Front
        public IGeoEcsWorld World { get; }

        // Internal
        private readonly Dictionary<ulong, GeoData> _data = new();
        private readonly HashSet<ulong> _deleted = new();
        private readonly List<Action<IGeoEcsWorld>> _extras = new();


        // Content --------------------
        // Construction
        public GeoBatch(IGeoEcsWorld world) => World = world;

        // Entities
        /// <summary>
        /// The values of an entity after the changes, or null when it does not exist then.
        /// </summary>
        public GeoData Find(ulong id) =>
            _deleted.Contains(id) ? null : _data.TryGetValue(id, out var data) ? data : FindBefore(id);
        public T Find<T>(ulong id) where T : GeoData => Find(id) as T;
        private GeoData FindBefore(ulong id) => World.TryGet<GeoData>(id, out var data) ? data : null;

        public void Set(ulong id, GeoData data) => _data[id] = data;
        public void Delete(ulong id) => _deleted.Add(id);
        public bool IsDeleted(ulong id) => _deleted.Contains(id);
        public void AddExtra(Action<IGeoEcsWorld> write) => _extras.Add(write);

        // Others that the changes concern --------------------
        /// <summary>
        /// Puts the entities right that point to changed ones without being a part of the edit. Those in the edit are
        /// left as they are.
        /// </summary>
        public void Complete(ISet<ulong> edited)
        {
            var touched = new HashSet<ulong>(_data.Keys.Where(id => World.TryGetKind(id, out _, out _)));
            touched.UnionWith(_deleted);

            foreach (var id in FindReferrers(touched, GeoReferences.Paths))
                if (!edited.Contains(id) && Find<PathData>(id) is { } path && !path.IsContinuous(Find)) Delete(id);

            var follower = new TracerFollower(FindBefore, Find);
            foreach (var id in FindReferrers(touched, GeoReferences.Tracers))
                if (!edited.Contains(id) && Find<TracerData>(id) is { } tracer) Set(id, follower.Follow(tracer));

            foreach (var id in FindReferrers(_deleted, GeoReferences.Groups))
                if (Find<GroupData>(id) is { } group)
                    Set(id, group.Select(members => members.Where(each => !_deleted.Contains(each.Id)).ToArray()));
        }

        private List<ulong> FindReferrers(ISet<ulong> ids, GeoReferences references)
        {
            var referrers = new List<ulong>();
            World.CollectReferrers(ids, references, referrers);
            return referrers;
        }

        // Writing
        /// <summary>
        /// The ids of the entities that will not be as they are.
        /// </summary>
        public IReadOnlyCollection<ulong> FindChanged() => _deleted
            .Concat(_data.Where(each => !_deleted.Contains(each.Key) && !each.Value.Equals(FindBefore(each.Key)))
                .Select(each => each.Key))
            .ToArray();

        /// <summary>
        /// Writes everything at once. The caller holds the scope that tells of it.
        /// </summary>
        public void Write()
        {
            foreach (var (id, data) in _data)
                if (!_deleted.Contains(id)) World.Set(id, data);
            foreach (var write in _extras) write(World);
            foreach (var id in _deleted) World.Delete(id);
        }

        /// <summary>
        /// Writes everything as a change of its own, outside of any edit. When an open edit holds one of the entities,
        /// it fails before it starts.
        /// </summary>
        public void WriteAlone()
        {
            World.CheckOut(this, FindChanged(), Array.Empty<ulong>());
            using (World.BeginChange(this))
            {
                try { Write(); }
                finally { World.CheckIn(this); }
            }
        }
    }
}
