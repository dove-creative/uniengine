using System.Collections.Generic;
using BlackThunder.LineCraft;

namespace BlackThunder.UniTraffic
{
    // Lays the pavement of one junction, and the painted lines along those that its JunctionMesh found.
    internal class JunctionRule : Rule
    {
        // Front
        public Line Border { get; set; }
        // Counterclockwise around the junction.
        public IReadOnlyList<Line> Outlines { get; set; }
        // With the road on the right.
        public IReadOnlyList<Line> Stops { get; set; }
        public IReadOnlyList<Line> Guides { get; set; }
        public IReadOnlyList<Line> Dashed { get; set; }
        public IReadOnlyList<Line> Yellow { get; set; }

        // Internal
        private const float StopWidth = 0.6f;


        // Content
        protected internal override void Build(Blueprint blueprint)
        {
            blueprint.AddArea(Border).Material = (int)RoadMaterial.Pavement;

            // They lie on the pavement with their whole width, like the outer lines of the roads.
            foreach (var line in Outlines) blueprint.AddStrip(line, RoadMaterial.White, -Paint.LineWidth / 2f);
            foreach (var line in Stops) blueprint.AddStrip(line, RoadMaterial.White, StopWidth / 2f, StopWidth);
            foreach (var line in Guides) blueprint.AddStrip(line, RoadMaterial.WhiteGuide);
            foreach (var line in Dashed) blueprint.AddStrip(line, RoadMaterial.WhiteDashed);
            foreach (var line in Yellow) blueprint.AddStrip(line, RoadMaterial.Yellow);
        }
    }
}
