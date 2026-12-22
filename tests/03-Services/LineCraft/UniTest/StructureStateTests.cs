using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using Segment = BlackThunder.GeoSystem.Geometry.Solid.Segment;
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

                _axes = ends.Take(axisCount - 1).Select(end => new Line(new Segment(_nodes[0], end)))
                    .Prepend(new Line(_route)).ToArray();
                _nodes.AddRange(ends.Take(axisCount - 1));
                _structure = CreateStructure(new Model(), CreateRule(), _axes);
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                    var (reports, propReports) = (0, 0);
                    _structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);
                    _structure.EventHub.Connect(this).OnUpdated(() => propReports++);
                    Apply(history[step]);
                    _structure.Model.EventHub.Disconnect(this);
                    _structure.EventHub.Disconnect(this);

                    // Earlier steps were verified when they were the last ones.
                    if (step < history.Length - 1) continue;

                    var isSingle = history[step] != "AddLeg" && history[step] != "RemoveMesh";
                    if (isSingle) Assert.That((reports, propReports), Is.AnyOf((0, 0), (0, 1), (1, 0), (1, 1)));
                    Compare();
                }
            }

            private void Compare()
            {
                // Other lines through the same Nodes, with the same points.
                var axes = _axes.Select(axis =>
                {
                    var copy = new Line((IReadOnlySegment<Vector3, Quaternion>)axis.Segment);
                    foreach (var point in _points.Where(point => point.Line == axis)) copy.AddPoint(point.Location);
                    return copy;
                }).ToArray();
                using var model = new Model();
                var expected = CreateStructure(model, _structure.Blueprint.Rule, axes);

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
                _route.Append(new SegmentView(new Segment(last, node), true));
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
                : new Location(_random.Next(5) / 4f, LocationKind.Rate);

            // The names are only for the Rules that are written as text.
            private static Structure CreateStructure(Model model, Rule rule, Line[] axes)
            {
                var named = axes.Select((axis, i) => (Name: "abc"[i].ToString(), Line: axis)).ToArray();
                return new Structure(model, rule, named[0], named.Skip(1).ToArray());
            }

            private Rule CreateRule() => _random.Next(2) == 0 ? CreateGridRule() : CreateSdlRule();

            // Props along the last axis, a lattice between the first two, and a box between all three. The numbers can be
            // too large for them.
            private Rule CreateSdlRule()
            {
                var text = $@"
                    DEFINE s AS square({GetNumber(1, 3)}) DEFINE d AS 'd' DEFINE e AS 'e'
                    DEFINE l AS [(-0.1, -0.1), (0.2, -0.1), (0, 0.2), (-0.1, -0.1)]
                    DEFINE last_axis AS baselines['{"abc"[_axes.Length - 1]}']
                    SHAPE l n FROM last_axis
                    DIVIDE n FROM last_axis.points p {PickText("", "WHERE p.index % 2 = 0", "WHERE p IS NOT stop")}
                    PLACE d AT (0, {GetNumber(0, 3)}) FROM n.points q WHERE q IS NOT stop
                    PLACE e AT (0.1, -0.1) FROM q WHERE q IS stop AND q.index != {_random.Next(4)}";

                if (_axes.Length > 1)
                {
                    text += $@"
                    DEFINE a AS baselines['a'] DEFINE b AS baselines['b'] DEFINE w AS blueprints['w']
                    SHAPE s m FROM a, b
                    DIVIDE m FROM a.points x, b.points y DROP {GetChoice()} AND y.index BETWEEN {GetRange()}
                    DIVIDE m FROM x WHERE x.index > {_random.Next(5)} DROP x.index BETWEEN {GetRange()}
                    FILL w FROM m
                    FILL w AT {PickText("x", "y")}.index BETWEEN {GetRange()} FROM m {PickText("EACH", "WHOLE")}";
                }

                if (_axes.Length > 2)
                {
                    text += $@"
                    DEFINE c AS baselines['c']
                    SHAPE s box FROM {PickText("a, b, c", "c, a, b")}
                    DIVIDE box FROM x, y, c.points z
                        DROP {GetFace()} AND {GetChoice()} AND y.index BETWEEN {GetRange()}
                    DIVIDE box FROM z WHERE z.index > {_random.Next(5)} DROP z.index BETWEEN {GetRange()}
                    FILL w AT {GetFace()} FROM box {PickText("EACH", "WHOLE")}
                    FILL w AT y.index BETWEEN {GetRange()} FROM box";
                }

                return new SdlRule(text, new Dictionary<string, Rule> { ["w"] = new PanelRule(0.02f, 1) });

                string GetNumber(int from, int to) =>
                    (_random.Next(from, to + 1) / 10f).ToString(CultureInfo.InvariantCulture);
                string GetChoice() => PickText("x.index % 2 != 0", "x IS NOT stop", $"x.index BETWEEN {GetRange()}");
                string GetFace() => $"{PickText("x", "y", "z")}.index = {PickText("first", "last")}";
                string GetRange() => $"{_random.Next(3)} AND {PickText("last", "1", "2", "3")}";
                string PickText(params string[] texts) => Pick(texts);
            }

            // A grid, and a bar with moved points at each point of the first axis.
            private Rule CreateGridRule()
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
