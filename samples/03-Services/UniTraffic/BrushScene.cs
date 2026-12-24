using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Roads that a Brush draws and joins. The points between them can be moved.
    internal abstract class BrushScene : DemoScene
    {
        // Front --------------------
        public Brush Brush { get; }
        public override IReadOnlyList<Node> Nodes => Avenues.Select(GetLine)
            .SelectMany(line => new[] { (Node)line.From, (Node)line.To })
            .Append((Node)Brush.Creator.AnchorNode).Where(node => node != null).Distinct().ToArray();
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

        // Internal
        private readonly List<Junction> _junctions = new();


        // Content --------------------
        protected BrushScene(Template template)
        {
            Brush = new Brush(template, () => Pointed);
            Brush.Drawn += avenue => Add(avenue, avenue.Shoulder);
            Brush.Joined += junction =>
            {
                _junctions.RemoveAll(each => each.IsDisposed);
                _junctions.Add(junction);
                Designs.Add(junction);
            };
            Brush.Creator.Begin();
        }

        // Edit
        // Where a road would not fit any more, the point stays.
        protected override void Move(Node end, Vector2 position)
        {
            if (end.IsIsolated) end.Position = position;
            else Brush.TryMove(end, position);
        }

        // The next point starts somewhere else.
        public virtual void Stop()
        {
            if (Brush.Creator.AnchorNode is not Node anchor) return;
            Brush.Creator.Cancel();
            if (anchor.IsIsolated) anchor.Dispose();
        }

        // Lifetime
        public override void Dispose()
        {
            Stop();
            // The Brush still joins those that are left.
            while (Avenues.Count > 0) Remove(Avenues[^1]);
            Brush.Dispose();
            base.Dispose();
        }
    }
}
