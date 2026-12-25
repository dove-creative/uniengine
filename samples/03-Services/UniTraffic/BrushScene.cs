using System;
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
    // Roads that are drawn from point to point and joined. The points between them can be moved.
    internal abstract class BrushScene : DemoScene
    {
        // Front --------------------
        public TdlEditor Editor { get; } = new();
        // The tools that draw roads and move points. Everything that they do is a text in the end.
        public TdlManipulator Manipulator { get; }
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

        // The points and lines that are there.
        protected IReadOnlyList<object> Things => _things;

        // Internal
        private readonly List<object> _things = new();
        private readonly List<Junction> _junctions = new();


        // Content --------------------
        protected BrushScene(Template template)
        {
            Manipulator = new TdlManipulator(Editor, template);
            Manipulator.Mover.Snap = Round;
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
        }

        // Nobody points more exactly than this, and the texts stay easy to read.
        protected static Vector2 Round(Vector2 place) => new(MathF.Round(place.X, 1), MathF.Round(place.Y, 1));

        // Edit --------------------
        public override void Press(Node end, Vector2 place) =>
            Manipulator.Press(place, new Detection<Vector2>(end.Position, end));

        // The tool knows by itself what it holds, and nothing moves when it holds nothing any more.
        protected override void Move(Node end, Vector2 position) => Manipulator.Drag(position);

        // The scene follows a text by itself.
        public override void EndTurn()
        {
            if (Manipulator.Release() == ManipulatorResult.Canceled) Refresh();
        }

        public override void CancelTurn()
        {
            if (Manipulator.Mover.Cancel()) Refresh();
        }

        // Ends what the pointer is doing. The tool stays and begins again.
        public void Stop()
        {
            var isMoving = Manipulator.Mover.State == ManipulatorState.Dragging;
            Manipulator.Take(Manipulator.Tool);
            if (isMoving) Refresh();
        }

        // Lifetime
        public override void Dispose()
        {
            Manipulator.Dispose();
            // The editor still joins those that are left.
            while (Avenues.Count > 0) Remove(Avenues[^1]);
            Editor.Dispose();
            foreach (var line in _things.OfType<Segment>().Where(line => !line.IsDisposed)) line.Dispose();
            foreach (var node in Nodes) node.Dispose();
            base.Dispose();
        }
    }
}
