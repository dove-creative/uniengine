using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.World;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// An ECS World with an adaptor, and what its event hub told of.
    /// </summary>
    internal class GeoWorldScene : IDisposable
    {
        // Front
        public GeoAgency World { get; } = CreateAgency();
        public GeoAdaptor Adaptor { get; }
        public List<GeoWorldChange> Changes { get; } = new();
        /// <summary>
        /// Makes the agency of every test, so that the same tests run on each engine.
        /// </summary>
        public static Func<GeoAgency> CreateAgency { get; set; } = () => new GeoAgencyBasic();


        // Content --------------------
        // Construction
        public GeoWorldScene()
        {
            Adaptor = new GeoAdaptor(World);
            World.EventHub.Connect(this).OnUpdated(change => Changes.Add(change));
        }

        public void Dispose() => World.Dispose();

        // Making entities from objects
        /// <summary>
        /// Writes the objects, with all that they point to, and returns their ids in the same order.
        /// </summary>
        public ulong[] Write(params object[] objects)
        {
            var edit = Adaptor.Open();
            foreach (var target in objects) edit.Include(target);
            var ids = edit.Apply();
            return objects.Select(target => ids[target]).ToArray();
        }

        public ulong AddNode(float x, float y) => Write(new Node(new Vector2(x, y)))[0];

        public ulong AddLine(ulong from, ulong to) =>
            AddSegment(from, to, (start, end) => new Segment(start, end));

        public ulong AddCurve(ulong from, ulong to, Vector2 corner) => AddSegment(from, to, (start, end) =>
        {
            var segment = new Segment(new QuadraticBezierShaper().CreateEntry());
            segment.ShaperEntry.Handles.Add(new ControlHandle(corner));
            segment.ConnectNode(ConnectionSide.From, start);
            segment.ConnectNode(ConnectionSide.To, end);
            return segment;
        });

        public ulong AddSegment(ulong from, ulong to, Func<INode, INode, INavSegment> create)
        {
            var edit = Adaptor.Open(from, to);
            var segment = create(edit.Get<INode>(from), edit.Get<INode>(to));
            return edit.Apply()[segment];
        }

        // Reading
        public T Get<T>(ulong id) where T : GeoData => World.TryGet<T>(id, out var data) ? data : null;

        public ShaperEntryData GetEntry(ulong segment)
        {
            var entries = new List<ulong>();
            World.CollectReferrers(new HashSet<ulong> { segment }, GeoReferences.EntrySegments, entries);
            return Get<ShaperEntryData>(entries.Single());
        }

        /// <summary>
        /// All entities by id.
        /// </summary>
        public SortedDictionary<ulong, GeoData> GetAll()
        {
            var all = new SortedDictionary<ulong, GeoData>();
            foreach (GeoEntity entity in Enum.GetValues(typeof(GeoEntity)))
            {
                var ids = new List<ulong>();
                World.CollectIds(entity, ids);
                foreach (var id in ids) all.Add(id, Get<GeoData>(id));
            }

            return all;
        }
    }
}
