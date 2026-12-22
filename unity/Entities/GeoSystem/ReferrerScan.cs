using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;

namespace BlackThunder.GeoSystem.World.Unity
{
    /// <summary>
    /// Goes through all entities to find those that point to some of them.
    /// </summary>
    [BurstCompile]
    internal struct ReferrerScan : IJobChunk
    {
        // Front
        [ReadOnly] public NativeHashSet<ulong> Ids;
        public GeoReferences References;
        public NativeList<ulong> Referrers;

        // Internal
        [ReadOnly] private ComponentTypeHandle<GeoKey> _keys;
        [ReadOnly] private ComponentTypeHandle<SegmentEnds> _ends;
        [ReadOnly] private ComponentTypeHandle<HoldPin> _pins;
        [ReadOnly] private BufferTypeHandle<RouteView> _views;
        [ReadOnly] private BufferTypeHandle<ShaperReference> _references;
        [ReadOnly] private ComponentTypeHandle<ShaperEntry> _entries;
        [ReadOnly] private BufferTypeHandle<EntryHandle> _handles;
        [ReadOnly] private ComponentTypeHandle<PathStart> _paths;
        [ReadOnly] private BufferTypeHandle<PathArrow> _arrows;
        [ReadOnly] private ComponentTypeHandle<TracerPlace> _places;
        [ReadOnly] private BufferTypeHandle<GroupMember> _members;


        // Content --------------------
        // Construction
        public ReferrerScan(
            EntityManager manager, NativeHashSet<ulong> ids, GeoReferences references, NativeList<ulong> referrers)
        {
            (Ids, References, Referrers) = (ids, references, referrers);
            _keys = manager.GetComponentTypeHandle<GeoKey>(true);
            _ends = manager.GetComponentTypeHandle<SegmentEnds>(true);
            _pins = manager.GetComponentTypeHandle<HoldPin>(true);
            _views = manager.GetBufferTypeHandle<RouteView>(true);
            _references = manager.GetBufferTypeHandle<ShaperReference>(true);
            _entries = manager.GetComponentTypeHandle<ShaperEntry>(true);
            _handles = manager.GetBufferTypeHandle<EntryHandle>(true);
            _paths = manager.GetComponentTypeHandle<PathStart>(true);
            _arrows = manager.GetBufferTypeHandle<PathArrow>(true);
            _places = manager.GetComponentTypeHandle<TracerPlace>(true);
            _members = manager.GetBufferTypeHandle<GroupMember>(true);
        }

        // Scan
        // All entities of a chunk are of one sort, so each of them gets through at most two of these.
        public void Execute(
            in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var keys = chunk.GetNativeArray(ref _keys);

            if (Looks(GeoReferences.SegmentEnds) && chunk.Has(ref _ends))
            {
                var ends = chunk.GetNativeArray(ref _ends);
                for (int i = 0; i < ends.Length; i++) AddIf(Has(ends[i].From) || Has(ends[i].To), keys[i]);
            }

            if (Looks(GeoReferences.Pins) && chunk.Has(ref _pins))
            {
                var pins = chunk.GetNativeArray(ref _pins);
                for (int i = 0; i < pins.Length; i++)
                    AddIf(Has(pins[i].Value.Node) || Has(pins[i].Value.Segment), keys[i]);
            }

            if (Looks(GeoReferences.Views) && chunk.Has(ref _views))
            {
                var views = chunk.GetBufferAccessor(ref _views);
                for (int i = 0; i < views.Length; i++) AddIf(HasView(views[i]), keys[i]);
            }

            if (Looks(GeoReferences.ShaperReferences) && chunk.Has(ref _references))
            {
                var references = chunk.GetBufferAccessor(ref _references);
                for (int i = 0; i < references.Length; i++) AddIf(HasReference(references[i]), keys[i]);
            }

            if (Looks(GeoReferences.Entries) && chunk.Has(ref _entries))
            {
                var entries = chunk.GetNativeArray(ref _entries);
                var handles = chunk.GetBufferAccessor(ref _handles);
                for (int i = 0; i < entries.Length; i++)
                    AddIf((Looks(GeoReferences.EntryShapers) && Has(entries[i].Shaper))
                        || (Looks(GeoReferences.EntrySegments) && Has(entries[i].Segment))
                        || (Looks(GeoReferences.EntryHandles) && HasAny(handles[i].Reinterpret<ulong>())), keys[i]);
            }

            if (Looks(GeoReferences.Paths) && chunk.Has(ref _paths))
            {
                var paths = chunk.GetNativeArray(ref _paths);
                var arrows = chunk.GetBufferAccessor(ref _arrows);
                for (int i = 0; i < paths.Length; i++)
                    AddIf(Has(paths[i].From) || HasAny(arrows[i].Reinterpret<ulong>()), keys[i]);
            }

            if (Looks(GeoReferences.Tracers) && chunk.Has(ref _places))
            {
                var places = chunk.GetNativeArray(ref _places);
                for (int i = 0; i < places.Length; i++)
                    AddIf(Has(places[i].Route) || Has(places[i].Segment), keys[i]);
            }

            if (Looks(GeoReferences.Groups) && chunk.Has(ref _members))
            {
                var members = chunk.GetBufferAccessor(ref _members);
                for (int i = 0; i < members.Length; i++) AddIf(HasMember(members[i]), keys[i]);
            }
        }

        private bool Looks(GeoReferences reference) => (References & reference) != 0;
        private bool Has(ulong id) => id != 0 && Ids.Contains(id);

        private bool HasAny(DynamicBuffer<ulong> ids)
        {
            foreach (var id in ids)
                if (Has(id)) return true;
            return false;
        }

        private bool HasView(DynamicBuffer<RouteView> views)
        {
            foreach (var view in views)
                if (Has(view.Value.Source)) return true;
            return false;
        }

        private bool HasReference(DynamicBuffer<ShaperReference> references)
        {
            foreach (var reference in references)
                if (Has(reference.Id)) return true;
            return false;
        }

        private bool HasMember(DynamicBuffer<GroupMember> members)
        {
            foreach (var member in members)
                if (Has(member.Id)) return true;
            return false;
        }

        private void AddIf(bool isReferrer, GeoKey key)
        {
            if (isReferrer) Referrers.Add(key.Id);
        }
    }
}
