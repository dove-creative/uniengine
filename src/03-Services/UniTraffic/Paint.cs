using System.Numerics;
using BlackThunder.LineCraft;

namespace BlackThunder.UniTraffic
{
    // How lines are painted on the pavement.
    internal static class Paint
    {
        // Front
        public const float LineWidth = 0.15f;
        // What lies above something else has to be a little higher to be seen.
        public const float ZoneHeight = 0.005f;
        public const float WhiteHeight = 0.01f;
        public const float YellowHeight = 0.012f;


        // Content
        // A strip that is seen from above. It can have its middle to the right of the line.
        public static void AddStrip(
            this Blueprint blueprint, Line line, RoadMaterial material, float middle = 0f, float width = LineWidth)
        {
            var height = material == RoadMaterial.Yellow ? YellowHeight : WhiteHeight;
            var strip = Section.Open(
                new Vector2(middle + width / 2f, height), new Vector2(middle - width / 2f, height));
            blueprint.AddShape(line, strip).Material = (int)material;
        }
    }
}
