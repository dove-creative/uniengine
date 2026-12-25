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
        // The place that is given, to the right of the Spine, lies in the middle. No end of the road can be seen, and
        // the middle of a dash lies in the middle of the picture, however small it is.
        public TemplateScene(Template template, float middle, Vector2 size)
        {
            Size = size;
            const float dash = 3f;
            var reach = dash / 2f + MathF.Ceiling(size.Y / 2f / dash) * dash * 2f;
            var line = new Segment(new Node(new Vector2(-middle, -reach)), new Node(new Vector2(-middle, reach)));
            var road = Add(new Avenue(line), template.Shoulder);
            foreach (var lane in template.Lanes) road.AddLane(lane.Direction, lane.DeltaPosition, lane.Width);
            Refresh();
        }

        // There is nothing to move.
        protected override void Move(Node end, Vector2 position) => throw new NotSupportedException();
    }
}
