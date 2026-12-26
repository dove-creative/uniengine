using System.Linq;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniTraffic
{
    // The line of a road in the network that a TdlEditor edits. It remembers of which kind the road is, also while it
    // is dropped and nobody drives there.
    internal class RoadLine : Segment
    {
        // Front
        public Template Template { get; }
        // Null until the first text with it is done.
        public BrushRoad Road { get; set; }
        // The one that it was split from.
        public RoadLine Source { get; set; }
        // The one with another Template that lay here before, until there is a road on this one.
        public RoadLine Former { get; set; }
        // Its place among all roads, which it has from the beginning.
        public double Order { get; set; }
        // Neither dropped nor left without its Avenue.
        public bool IsPresent =>
            !IsDisposed && From != null && To != null && Road?.Avenue.IsDisposed != true;


        // Content
        public RoadLine(INode from, INode to, Template template) : base(from, to) => Template = template;

        // What a road like it is drawn with. The lanes can have been changed since then.
        public Template GetTemplate()
        {
            if (Road is not { IsPlain: true, Avenue: var avenue }) return Template;

            var lanes = avenue.Lanes.Select(lane =>
                new LaneData(avenue.GetWay(lane).From.Side, avenue.GetDirection(lane), lane.Width)).ToArray();
            return avenue.Shoulder == Template.Shoulder && lanes.SequenceEqual(Template.Lanes)
                ? Template : new Template(avenue.Shoulder, lanes);
        }
    }
}
