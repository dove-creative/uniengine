using System.Collections.Generic;
using System.Numerics;
using BlackThunder.LineCraft;

namespace BlackThunder.UniTraffic
{
    // Lays the pavement, the zones and the painted lines of one road along the lines that its RoadMesh found.
    internal class RoadRule : Rule
    {
        // Internal
        private const float LineWidth = 0.15f;
        // What lies above something else has to be a little higher to be seen.
        private const float ZoneHeight = 0.005f;
        private const float WhiteHeight = 0.01f;
        private const float YellowHeight = 0.012f;
        private readonly Line _baseline;
        private readonly (Line Left, Line Right) _pavement;
        private readonly IReadOnlyList<(Line Left, Line Right)> _zones;
        private readonly IReadOnlyList<Line> _dashed;
        private readonly IReadOnlyList<Line> _yellow;


        // Content
        public RoadRule(
            Line baseline,
            (Line Left, Line Right) pavement,
            IReadOnlyList<(Line Left, Line Right)> zones,
            IReadOnlyList<Line> dashed,
            IReadOnlyList<Line> yellow)
        {
            (_baseline, _pavement, _zones) = (baseline, pavement, zones);
            (_dashed, _yellow) = (dashed, yellow);
        }

        protected internal override void Build(Blueprint blueprint)
        {
            Fill(_pavement, 0f, RoadMaterial.Pavement);
            foreach (var zone in _zones) Fill(zone, ZoneHeight, RoadMaterial.Zone);

            // The outer lines lie on the pavement with their whole width.
            Paint(_pavement.Left, LineWidth / 2f, WhiteHeight, RoadMaterial.White);
            Paint(_pavement.Right, -LineWidth / 2f, WhiteHeight, RoadMaterial.White);
            foreach (var line in _dashed) Paint(line, 0f, WhiteHeight, RoadMaterial.WhiteDashed);
            foreach (var line in _yellow) Paint(line, 0f, YellowHeight, RoadMaterial.Yellow);

            void Fill((Line Left, Line Right) sides, float height, RoadMaterial material)
            {
                var surface = blueprint.AddSurface(sides.Left, sides.Right);
                (surface.Along, surface.Height, surface.Material) = (_baseline, height, (int)material);
            }

            // A strip that is seen from above, with its middle to the right of the line.
            void Paint(Line line, float middle, float height, RoadMaterial material)
            {
                var strip = Section.Open(
                    new Vector2(middle + LineWidth / 2f, height), new Vector2(middle - LineWidth / 2f, height));
                blueprint.AddShape(line, strip).Material = (int)material;
            }
        }
    }
}
