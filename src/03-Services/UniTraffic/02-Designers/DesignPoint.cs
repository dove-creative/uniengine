using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // A position on the ground, and its place in the pattern of what lies there.
    internal readonly struct DesignPoint
    {
        // Front
        public Vector2 Position { get; }
        // For the pavement it is the position itself. For everything else Y is the distance along the Spine and X the
        // one across. A line in a Junction, which has no Spine, starts with 0.
        public Vector2 Pattern { get; }


        // Content
        public DesignPoint(Vector2 position, Vector2 pattern) => (Position, Pattern) = (position, pattern);

        public static DesignPoint Lerp(DesignPoint from, DesignPoint to, float rate) => new(
            Vector2.Lerp(from.Position, to.Position, rate), Vector2.Lerp(from.Pattern, to.Pattern, rate));
        public override string ToString() => $"{Position} {Pattern}";
    }
}
