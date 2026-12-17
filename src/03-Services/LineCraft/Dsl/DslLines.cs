using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// Lines that are written as text, with sentences such as LINE edge AS [(0, 0, 0), (1, 0, 0)]. The text only makes
    /// them. After that they change like any other line.
    /// </summary>
    public class DslLines : IReadOnlyList<(string Name, Line Line)>, IDisposable
    {
        // Front
        public string Text { get; }
        /// <summary>
        /// The ends and turns of the lines, in the order in which the lines use them. A place with a name is one Node for
        /// every line through it.
        /// </summary>
        public IReadOnlyList<Node> Nodes { get; }
        public int Count => _lines.Count;
        public (string Name, Line Line) this[int index] => _lines[index];

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly List<(string Name, Line Line)> _lines = new();
        // Everything that was made, always behind what it needs.
        private readonly List<IDisposable> _made = new();


        // Content --------------------
        // Construction
        /// <exception cref="DslException">The text has a mistake.</exception>
        public DslLines(string text)
        {
            Text = text ?? throw new ArgumentNullException(nameof(text));
            var nodes = new Dictionary<NodePlan, Node>();

            foreach (var plan in LineParser.Read(text))
            {
                var line = Make(new Line(MakeSegment(plan.Nodes.Select(FindNode).ToArray())));
                foreach (var count in plan.Splits) line.Divide(count);
                foreach (var location in plan.Points) line.AddPoint(location);
                _lines.Add((plan.Name, line));
            }

            Nodes = Array.AsReadOnly(_made.OfType<Node>().ToArray());

            Node FindNode(NodePlan plan)
            {
                if (!nodes.TryGetValue(plan, out var node)) nodes.Add(plan, node = Make(new Node(plan.Position)));
                return node;
            }
        }

        private GeoSystem.Geometry.ISegment<Vector3, Quaternion> MakeSegment(Node[] nodes)
        {
            var legs = Enumerable.Range(1, nodes.Length - 1)
                .Select(i => Make(new LinearSegment(nodes[i - 1], nodes[i]))).ToArray();
            if (legs.Length == 1) return legs[0];

            var route = Make(new Route<Vector3, Quaternion>());
            foreach (var leg in legs) route.Append(new SegmentView(leg, true));

            return route;
        }

        private T Make<T>(T made) where T : IDisposable
        {
            _made.Add(made);
            return made;
        }

        // Query
        /// <summary>
        /// Finds the line that LINE gave a name.
        /// </summary>
        public Line this[string name]
        {
            get
            {
                var index = _lines.FindIndex(each => each.Name == name);
                return index >= 0
                    ? _lines[index].Line
                    : throw new ArgumentException($"There is no line '{name}'.", nameof(name));
            }
        }

        public IEnumerator<(string Name, Line Line)> GetEnumerator() => _lines.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        // Lifetime
        /// <summary>
        /// Ends the lines together with their segments and Nodes. Every Structure that has one as its axis ends, too.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            for (int i = _made.Count - 1; i >= 0; i--) _made[i].Dispose();
        }
    }
}
