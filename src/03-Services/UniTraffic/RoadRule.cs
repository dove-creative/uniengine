using System.Collections.Generic;
using BlackThunder.LineCraft;

namespace BlackThunder.UniTraffic
{
    // Lays the pavement, the zones and the painted lines of one road along the lines that its RoadMesh found.
    internal class RoadRule : Rule
    {
        // Front
        public Line Baseline { get; set; }
        public (Line Left, Line Right) Pavement { get; set; }
        public (Line Left, Line Right) Outline { get; set; }
        public IReadOnlyList<(Line Left, Line Right)> Zones { get; set; }
        public IReadOnlyList<Line> Dashed { get; set; }
        public IReadOnlyList<Line> Yellow { get; set; }
        // Where a zone is closed at an end of the road, with the road on the right.
        public IReadOnlyList<Line> ZoneEnds { get; set; }


        // Content
        protected internal override void Build(Blueprint blueprint)
        {
            Fill(Pavement, 0f, RoadMaterial.Pavement);
            foreach (var zone in Zones) Fill(zone, Paint.ZoneHeight, RoadMaterial.Zone);

            // The outer lines lie inside of the road with their whole width.
            blueprint.AddStrip(Outline.Left, RoadMaterial.White, Paint.LineWidth / 2f);
            blueprint.AddStrip(Outline.Right, RoadMaterial.White, -Paint.LineWidth / 2f);
            foreach (var line in Dashed) blueprint.AddStrip(line, RoadMaterial.WhiteDashed);
            foreach (var line in Yellow) blueprint.AddStrip(line, RoadMaterial.Yellow);
            foreach (var line in ZoneEnds) blueprint.AddStrip(line, RoadMaterial.Yellow, Paint.LineWidth / 2f);

            void Fill((Line Left, Line Right) sides, float height, RoadMaterial material)
            {
                var surface = blueprint.AddSurface(sides.Left, sides.Right);
                (surface.Along, surface.Height, surface.Material) = (Baseline, height, (int)material);
            }
        }
    }
}
