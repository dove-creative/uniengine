using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniEngine.Samples.LineCraft
{
    internal enum MarkPolicy { Cells, Spacing, Fixed }

    // A bent beam above and a window grid below. Only Nodes and settings of the axes are changed here, and the
    // structures follow on their own.
    internal class DemoScene : IDisposable
    {
        // Front --------------------
        // Beam
        public Axis Beam { get; }
        public IReadOnlyList<Node> BeamNodes { get; }
        public Structure BeamStructure { get; }

        // Window
        public Axis Across { get; }
        public Axis Up { get; }
        // Both axes start at the first one.
        public IReadOnlyList<Node> WindowNodes { get; }
        public Structure Window { get; }
        public MarkPolicy Policy { get; private set; } = MarkPolicy.Cells;

        // Mesh
        public Model Model { get; } = new();
        public MeshBuffer Mesh { get; } = new();
        // How many bars the last edit has made or changed.
        public int ChangedBars { get; private set; }

        // Internal
        private const float MinCell = 0.15f;
        private const float BlockMargin = 0.03f;
        private readonly List<IDisposable> _lines = new();
        private readonly HashSet<Element> _known = new();
        private readonly HashSet<Element> _changed = new();


        // Content --------------------
        // Construction
        public DemoScene()
        {
            BeamNodes = CreateNodes((-1f, 5f, 4f), (-1f, 5f, 0f), (6f, 5f, 0f));
            var route = new Route<Vector3, Quaternion>();
            route.Append(new SegmentView(CreateLine(BeamNodes[0], BeamNodes[1]), true));
            route.Append(new SegmentView(CreateLine(BeamNodes[1], BeamNodes[2]), true));
            _lines.Add(route);
            Beam = new Axis(route)
            {
                Marks = Marks.Spacing(1f),
                Section = CreateBeamSection(),
                Corner = Corner.Block(BlockMargin),
            };

            WindowNodes = CreateNodes((0f, 0f, 0f), (7f, 0f, 0f), (0f, 3f, 0f));
            Across = new Axis(CreateLine(WindowNodes[0], WindowNodes[1]))
            {
                Marks = Marks.Cells(7),
                Section = Section.Rectangle(0.06f, 0.07f),
            };
            Up = new Axis(CreateLine(WindowNodes[0], WindowNodes[2]))
            {
                Marks = Marks.At(new Location(0.5f, isForward: false)),
                Section = Section.Rectangle(0.1f, 0.08f),
            };

            BeamStructure = new Structure(Model, Beam);
            Window = new Structure(Model, Across, Up);
            Refresh();
        }

        private static Node[] CreateNodes(params (float X, float Y, float Z)[] positions) =>
            positions.Select(each => new Node(new Vector3(each.X, each.Y, each.Z))).ToArray();

        private LinearSegment CreateLine(Node from, Node to)
        {
            var line = new LinearSegment(from, to);
            _lines.Add(line);
            return line;
        }

        private static Section CreateBeamSection() => new(
            new Vector2(-0.16f, -0.2f), new Vector2(0.16f, -0.2f), new Vector2(0.16f, -0.14f),
            new Vector2(0.04f, -0.14f), new Vector2(0.04f, 0.14f), new Vector2(0.16f, 0.14f),
            new Vector2(0.16f, 0.2f), new Vector2(-0.16f, 0.2f), new Vector2(-0.16f, 0.14f),
            new Vector2(-0.04f, 0.14f), new Vector2(-0.04f, -0.14f), new Vector2(-0.16f, -0.14f));

        // Edit
        public void Move(Node node, Vector3 position) => Edit(() => node.Position = position);

        // Marks are numbered from the start of the axis, which is the first one and cannot be moved, like the end.
        public void MoveMark(Axis axis, int index, float distance)
        {
            var marks = GetMarks(axis);
            if (index <= 0 || index >= marks.Length - 1) throw new ArgumentOutOfRangeException(nameof(index));
            if (marks[index + 1] - marks[index - 1] < 2f * MinCell) return;

            marks[index] = Math.Clamp(distance, marks[index - 1] + MinCell, marks[index + 1] - MinCell);
            if (axis == Across) Policy = MarkPolicy.Fixed;
            Edit(() => axis.Marks = GetFixed(marks));
        }

        // Every policy starts with the cells that are there.
        public void SetPolicy(MarkPolicy policy)
        {
            var marks = GetMarks(Across);
            if (Policy == policy || marks.Length < 2) return;

            Policy = policy;
            Edit(() => Across.Marks = policy switch
            {
                MarkPolicy.Cells => Marks.Cells(marks.Length - 1),
                MarkPolicy.Spacing => Marks.Spacing(Across.Length / (marks.Length - 1)),
                _ => GetFixed(marks),
            });
        }

        public void SetBlock(bool isBlock) =>
            Edit(() => Beam.Corner = isBlock ? Corner.Block(BlockMargin) : Corner.Mitered);

        private void Edit(Action edit)
        {
            _changed.Clear();
            edit();
            Refresh();
        }

        private void Refresh()
        {
            _known.RemoveWhere(bar => bar.IsDisposed);
            foreach (var bar in Model.Elements.Where(_known.Add))
            {
                _changed.Add(bar);
                bar.EventHub.Connect(this).OnUpdated(() => _changed.Add(bar));
            }

            ChangedBars = _changed.Count(bar => !bar.IsDisposed);
            Mesh.Clear();
            Model.WriteTo(Mesh);
        }

        // Query
        public static float[] GetMarks(Axis axis) =>
            axis.Points.Where(point => point.IsMark).Select(point => point.Distance).ToArray();

        private static Marks GetFixed(float[] marks) =>
            Marks.At(marks.Skip(1).SkipLast(1).Select(mark => new Location(mark)).ToArray());

        // Lifetime
        public void Dispose()
        {
            Model.Dispose();
            foreach (var axis in new[] { Beam, Across, Up }) axis.Dispose();
            foreach (var line in _lines) line.Dispose();
            foreach (var node in BeamNodes.Concat(WindowNodes)) node.Dispose();
        }
    }
}
