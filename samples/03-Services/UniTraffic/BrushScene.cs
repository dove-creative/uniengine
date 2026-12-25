using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniTraffic;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Roads that a Brush draws and joins. The points between them can be moved.
    internal abstract class BrushScene : DemoScene
    {
        // Front --------------------
        public Brush Brush { get; }
        public TdlEditor Editor => Brush.Editor;
        // One that comes back stands where it was before, and keeps its color.
        public override IReadOnlyList<Avenue> Avenues => Editor.Roads;
        public override IReadOnlyList<Node> Nodes => _things.OfType<Node>().Where(node => !node.IsDisposed).ToArray();
        public override IReadOnlyList<Vector2> Marks => _things.OfType<INode<Vector2>>()
            .Where(point => point is ISegmentPin).Select(point => point.Position).ToArray();
        public override IReadOnlyList<Segment> Guides =>
            _things.OfType<Segment>().Except(Avenues.Select(GetLine)).ToArray();
        // Where roads turn, or more than two of them meet.
        public IEnumerable<Junction> Junctions => _junctions.Where(junction => !junction.IsDisposed);
        // Every Avenue has another color than the one before it, and the vehicles keep it in a Junction.
        public override IReadOnlyList<(char Group, Lane Lane)> Lanes
        {
            get
            {
                var groups = Avenues.Select((avenue, i) => (avenue, Group: "ABCD"[i % 4]))
                    .ToDictionary(pair => pair.avenue, pair => pair.Group);
                return Avenues.SelectMany(avenue => avenue.Lanes.Select(lane => (groups[avenue], lane)))
                    .Concat(Junctions.SelectMany(junction => junction.Lanes)
                        .Select(lane => (groups[lane.Previous[0].Avenue], lane))).ToArray();
            }
        }

        // What the Brush is told to be pointed at.
        protected Detection<Vector2> Pointed { get; set; }
        // The points and lines that are there.
        protected IReadOnlyList<object> Things => _things;

        // Internal
        private readonly List<object> _things = new();
        private readonly List<Junction> _junctions = new();


        // Content --------------------
        protected BrushScene(Template template)
        {
            Brush = new Brush(template, () => Pointed);
            Editor.Added += _things.Add;
            Editor.Removed += thing => _things.Remove(thing);
            Editor.Drawn += avenue => Add(avenue, avenue.Shoulder);
            Editor.Erased += Hide;
            Editor.Joined += junction =>
            {
                _junctions.RemoveAll(each => each.IsDisposed);
                _junctions.Add(junction);
                Designs.Add(junction);
            };
            Brush.Creator.Begin();
        }

        // Edit
        // Where a road would not fit any more, the point stays. A point without a road can go everywhere.
        protected override void Move(Node end, Vector2 position)
        {
            if (Avenues.Select(GetLine).Any(line => line.From == end || line.To == end)) Editor.TryMove(end, position);
            else end.Position = position;
        }

        // The next point starts somewhere else.
        public virtual void Stop()
        {
            if (Brush.Creator.AnchorNode != null || Brush.Lanes != null) Brush.Creator.Cancel();
        }

        // Lifetime
        public override void Dispose()
        {
            Stop();
            // The editor still joins those that are left.
            while (Avenues.Count > 0) Remove(Avenues[^1]);
            Brush.Dispose();
            foreach (var line in _things.OfType<Segment>().Where(line => !line.IsDisposed)) line.Dispose();
            foreach (var node in Nodes) node.Dispose();
            base.Dispose();
        }
    }
}
