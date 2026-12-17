using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class StructureStateTests
    {
        // Each seed has another number of axes.
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomStructureEdits(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => new[]
            {
                "MoveNode", "JoinNodes", "AddLeg", "RemoveLeg", "AddPoint", "MovePoint", "RemovePoint", "ChangeRule",
                "RemoveMesh",
            }, history =>
            {
                using var run = new Run(seed + 1);
                run.Verify(history);
            }), seed);

        // However a structure got to its state, it looks like one that is made there.
        private class Run : IDisposable
        {
            // The first axis can be bent, and all of them start at the same Node.
            private readonly List<Node> _nodes = new() { new Node() };
            private readonly Route<Vector3, Quaternion> _route = new();
            private readonly Line[] _axes;
            private readonly List<ActualPoint> _points = new();
            private readonly Structure _structure;
            private Random _random = new(0);


            public Run(int axisCount)
            {
                AddLeg(new Vector3(6f, 0f, 0f));
                var ends = new[] { new Node(new Vector3(0f, 3f, 0f)), new Node(new Vector3(0f, 0f, 4f)) };

                _axes = ends.Take(axisCount - 1).Select(end => new Line(new LinearSegment(_nodes[0], end)))
                    .Prepend(new Line(_route)).ToArray();
                _nodes.AddRange(ends.Take(axisCount - 1));
                _structure = new Structure(new Model(), CreateRule(), _axes);
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                    var reports = 0;
                    _structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);
                    Apply(history[step]);
                    _structure.Model.EventHub.Disconnect(this);

                    // Earlier steps were verified when they were the last ones.
                    if (step < history.Length - 1) continue;

                    var isSingle = history[step] != "AddLeg" && history[step] != "RemoveMesh";
                    if (isSingle) Assert.That(reports, Is.LessThanOrEqualTo(1));
                    Compare();
                }
            }

            private void Compare()
            {
                // Other lines through the same Nodes, with the same points.
                var axes = _axes.Select(axis =>
                {
                    var copy = new Line(axis.Segment);
                    foreach (var point in _points.Where(point => point.Line == axis)) copy.AddPoint(point.Location);
                    return copy;
                }).ToArray();
                using var model = new Model();
                var expected = new Structure(model, _structure.Blueprint.Rule, axes);

                for (int i = 0; i < axes.Length; i++)
                    Assert.That(_axes[i].Points.Select(Describe), Is.EqualTo(axes[i].Points.Select(Describe)));
                foreach (var element in _structure.Model.Elements.Where(element => element.Polys.Count > 0))
                    CheckSolid(element);
                CheckLikeNew(_structure, expected);
                foreach (var axis in axes) axis.Dispose();

                static (Vector3, Vector3, float, bool, PointOrigin) Describe(Point point) =>
                    (point.Position, point.Direction, point.Distance, point.IsCorner, point.Origin);
            }

            public void Dispose()
            {
                _structure.Model.Dispose();
                foreach (var axis in _axes) axis.Dispose();
                foreach (var node in _nodes) node.Dispose();
            }

            private void Apply(string action)
            {
                if (action == "MoveNode") Pick(_nodes).Position = GetPosition();
                else if (action == "JoinNodes") Pick(_nodes).Position = Pick(_nodes).Position;
                else if (action == "AddLeg" && _route.Views.Count < 4) AddLeg(GetPosition());
                else if (action == "RemoveLeg" && _route.Views.Count > 1) RemoveLeg();
                else if (action == "AddPoint" && _points.Count < 2 * _axes.Length)
                    _points.Add(Pick(_axes).AddPoint(GetLocation()));
                else if (action == "MovePoint" && _points.Count > 0) Pick(_points).Location = GetLocation();
                else if (action == "RemovePoint" && _points.Count > 0)
                {
                    var point = Pick(_points);
                    _points.Remove(point);
                    point.Dispose();
                }
                else if (action == "ChangeRule") _structure.Blueprint.Rule = CreateRule();
                else if (action == "RemoveMesh")
                {
                    var elements = _structure.Model.Elements.Where(element => element.Polys.Count > 0).ToArray();
                    if (elements.Length > 0) Pick(elements).Dispose();
                    // Everything starts at this Node, so each mesh is drawn again.
                    _nodes[0].Position += new Vector3(0.1f, 0.2f, 0.3f);
                }
            }

            private void AddLeg(Vector3 position)
            {
                var last = _route.Views.Count == 0 ? _nodes[0] : (Node)_route.To;
                var node = new Node(position);
                _nodes.Add(node);
                _route.Append(new SegmentView(new LinearSegment(last, node), true));
            }

            private void RemoveLeg()
            {
                var (last, node) = (_route.Views[_route.Views.Count - 1].Source, (Node)_route.To);
                _route.Remove(last);
                last.Dispose();
                _nodes.Remove(node);
            }

            private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

            // Whole numbers also bring about straight, folded and parallel lines.
            private Vector3 GetPosition() => _random.Next(3) == 0
                ? new Vector3(_random.Next(-3, 8), _random.Next(-3, 4), _random.Next(-3, 4))
                : new Vector3(_random.NextSingle(), _random.NextSingle(), _random.NextSingle()) * 8f;

            private Location GetLocation() => _random.Next(2) == 0
                ? new Location(_random.NextSingle() * 6f, isForward: _random.Next(2) == 0)
                : new Location(_random.Next(5) / 4f, DistanceType.Rate);

            // A grid, and a bar with moved points at each point of the first axis.
            private Rule CreateRule()
            {
                var beams = new BeamRule[_axes.Length];
                for (int i = 0; i < beams.Length; i++)
                {
                    var corner = _random.Next(2) == 0 ? Corner.Mitered : Corner.Block(_random.Next(3) * 0.05f);
                    if (_random.Next(5) > 0) beams[i] = new BeamRule(GetSection(), corner, _random.Next(3));
                }

                var (grid, section) = (new GridRule(_random.Next(2) == 0, beams), GetSection());
                var shift = _random.NextSingle() - 0.5f;

                return new CodeRule(blueprint =>
                {
                    var axes = blueprint.BaseLines.ToArray();
                    blueprint.AddChild(grid, axes);
                    blueprint.ForEach(axes[0], point =>
                    {
                        var line = blueprint.AddLine(axes[axes.Length - 1], point);
                        blueprint.AddShape(line, section);
                        blueprint.ForEach(line, each =>
                        {
                            if (each is FollowPoint follower) follower.DeltaPosition = shift;
                        });
                    });
                });
            }

            private Section GetSection() => _random.Next(3) switch
            {
                0 => new Section(new Vector2(-0.1f, -0.1f), new Vector2(0.2f, -0.1f), new Vector2(0f, 0.2f)),
                1 => new Section(
                    new Vector2(-0.1f, -0.2f), new Vector2(0.1f, -0.2f), new Vector2(0.1f, -0.1f),
                    new Vector2(0f, -0.1f),
                    new Vector2(0f, 0.1f), new Vector2(0.1f, 0.1f), new Vector2(0.1f, 0.2f), new Vector2(-0.1f, 0.2f)),
                _ => Section.Rectangle(0.1f + _random.NextSingle() * 0.2f, 0.1f + _random.NextSingle() * 0.2f),
            };
        }
    }
}
