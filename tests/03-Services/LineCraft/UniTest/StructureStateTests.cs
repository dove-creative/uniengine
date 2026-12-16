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
                "MoveNode", "JoinNodes", "AddLeg", "RemoveLeg", "ChangeMarks", "ChangeSection", "ChangeCorner",
                "ChangeMaterial", "RemoveBar",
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
            private readonly Axis[] _axes;
            private readonly Structure _structure;
            private Random _random = new(0);


            public Run(int axisCount)
            {
                AddLeg(new Vector3(6f, 0f, 0f));
                var ends = new[] { new Node(new Vector3(0f, 3f, 0f)), new Node(new Vector3(0f, 0f, 4f)) };

                _axes = ends.Take(axisCount - 1).Select(end => new Axis(new LinearSegment(_nodes[0], end)))
                    .Prepend(new Axis(_route)).ToArray();
                foreach (var axis in _axes) axis.Section = Section.Rectangle(0.1f, 0.2f);
                _nodes.AddRange(ends.Take(axisCount - 1));
                _structure = new Structure(new Model(), _axes);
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

                    var isSingle = history[step] != "AddLeg" && history[step] != "RemoveBar";
                    if (isSingle && _structure.Model.Elements.Count > 0) Assert.That(reports, Is.LessThanOrEqualTo(1));
                    Compare();
                }
            }

            private void Compare()
            {
                var axes = _axes.Select(axis => new Axis(axis.Path)
                {
                    Marks = axis.Marks, Section = axis.Section, Corner = axis.Corner, Material = axis.Material,
                }).ToArray();
                using var model = new Model();
                var expected = new Structure(model, axes);
                var counts = axes.Select(axis => GetMarks(axis).Count()).ToArray();

                for (int i = 0; i < axes.Length; i++)
                {
                    Assert.That(_axes[i].Points, Is.EqualTo(axes[i].Points));
                    var bars = _structure.GetBars(_axes[i]);
                    var isEmpty = counts.Contains(0) || axes[i].Section == null;
                    var count = counts.Where((_, other) => other != i).Aggregate(1, (product, each) => product * each);
                    Assert.That(bars.Count, Is.EqualTo(isEmpty ? 0 : count));

                    foreach (var (bar, other) in bars.Zip(expected.GetBars(axes[i])))
                    {
                        CheckSolid(bar);
                        Assert.That(Describe(bar), Is.EqualTo(Describe(other)));
                    }
                }

                Assert.That(_structure.Model.Elements.Count, Is.EqualTo(expected.Model.Elements.Count));
                foreach (var axis in axes) axis.Dispose();
            }

            public void Dispose()
            {
                _structure.Model.Dispose();
                foreach (var axis in _axes) axis.Dispose();
                foreach (var node in _nodes) node.Dispose();
            }

            private void Apply(string action)
            {
                var axis = Pick(_axes);

                if (action == "MoveNode") Pick(_nodes).Position = GetPosition();
                else if (action == "JoinNodes") Pick(_nodes).Position = Pick(_nodes).Position;
                else if (action == "AddLeg" && _route.Views.Count < 4) AddLeg(GetPosition());
                else if (action == "RemoveLeg" && _route.Views.Count > 1) RemoveLeg();
                else if (action == "ChangeMarks") axis.Marks = GetMarksPolicy();
                else if (action == "ChangeSection") axis.Section = GetSection();
                else if (action == "ChangeCorner")
                    axis.Corner = _random.Next(2) == 0 ? Corner.Mitered : Corner.Block(_random.Next(3) * 0.05f);
                else if (action == "ChangeMaterial") axis.Material = _random.Next(3);
                else if (action == "RemoveBar" && _structure.Model.Elements.Count > 0)
                {
                    Pick(_structure.Model.Elements).Dispose();
                    // The structure finds out with the next change.
                    axis.Material += 1;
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

            private Marks GetMarksPolicy() => _random.Next(3) switch
            {
                0 => Marks.Cells(_random.Next(1, 4)),
                1 => Marks.Spacing(3f + _random.NextSingle() * 3f),
                _ => Marks.At(
                    new Location(_random.NextSingle() * 6f, isForward: _random.Next(2) == 0),
                    new Location(_random.NextSingle(), DistanceType.Rate)),
            };

            private Section GetSection() => _random.Next(4) switch
            {
                0 => null,
                1 => new Section(new Vector2(-0.1f, -0.1f), new Vector2(0.2f, -0.1f), new Vector2(0f, 0.2f)),
                2 => new Section(
                    new Vector2(-0.1f, -0.2f), new Vector2(0.1f, -0.2f), new Vector2(0.1f, -0.1f),
                    new Vector2(0f, -0.1f),
                    new Vector2(0f, 0.1f), new Vector2(0.1f, 0.1f), new Vector2(0.1f, 0.2f), new Vector2(-0.1f, 0.2f)),
                _ => Section.Rectangle(0.1f + _random.NextSingle() * 0.2f, 0.1f + _random.NextSingle() * 0.2f),
            };
        }
    }
}
