using System.Collections.Generic;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.LineCraft
{
    // A place that the text gives to a line. Every use of the same one is the same Node.
    internal class NodePlan
    {
        public Vector3 Position { get; }

        public NodePlan(Vector3 position) => Position = position;
    }

    // Everything that the text says about the line of one LINE.
    internal class LinePlan
    {
        // Front
        public string Name { get; }
        public IReadOnlyList<NodePlan> Nodes { get; }
        // How many equal parts each SPLIT makes.
        public List<int> Splits { get; } = new();
        public List<Location> Points { get; } = new();


        // Content
        public LinePlan(string name, IReadOnlyList<NodePlan> nodes) => (Name, Nodes) = (name, nodes);
    }
}
