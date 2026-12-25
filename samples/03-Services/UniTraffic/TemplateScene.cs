using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // A short piece of a kind of road, to see what it looks like. It leads from the bottom to the top.
    internal class TemplateScene : DemoScene
    {
        // Front
        public override Vector2 Size { get; }
        public override IReadOnlyList<Node> Nodes => Array.Empty<Node>();
        public override IReadOnlyList<(char Group, Lane Lane)> Lanes => Array.Empty<(char, Lane)>();


        // Content
        // The place that is given, to the right of the Spine, lies in the middle. No end of the road can be seen.
        public TemplateScene(Template template, float middle, Vector2 size)
        {
            Size = size;
            var line = new Segment(new Node(new Vector2(-middle, -size.Y)), new Node(new Vector2(-middle, size.Y)));
            var road = Add(new Avenue(line), template.Shoulder);
            foreach (var lane in template.Lanes) road.AddLane(lane.Direction, lane.DeltaPosition, lane.Width);
            Refresh();
        }

        // There is nothing to move.
        protected override void Move(Node end, Vector2 position) => throw new NotSupportedException();
    }
}
