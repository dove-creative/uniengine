using System.Numerics;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A position on the ground, and its place in the pattern of what lies there. The pattern does not depend on how
    /// the ground is divided, so it goes on over every cut.
    /// </summary>
    public readonly struct DesignPoint
    {
        // Front
        public Vector2 Position { get; }
        /// <summary>
        /// For the pavement it is the position itself. For a hatching and a line, Y is the distance along the Spine and
        /// X the one across. A line in a Junction, which has no Spine, starts with 0.
        /// </summary>
        public Vector2 Pattern { get; }


        // Content
        public DesignPoint(Vector2 position, Vector2 pattern) => (Position, Pattern) = (position, pattern);
        public override string ToString() => $"{Position} {Pattern}";
    }
}
