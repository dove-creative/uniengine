using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniTest;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemPlanar")]
    [Category("Segment")]
    public class OffsetShaperStateProjectTests
    {
        private const float Length = 12f;
        private const float Middle = 5f;

        private static readonly string[] _path =
        {
            "MoveFirst", "TurnSource", "MoveSecond", "TurnSource", "TakeNode", "TurnSource", "MoveSecond",
            "ShortenSource", "MoveFirst", "TurnSource", "ShortenSource", "TakeNode", "MoveFirst", "BendSource",
            "MoveSecond", "Observe",
        };

        // Two ways beside one source, which share the Node between them.
        private class Scene : IDisposable
        {
            public Planar.Node Start { get; } = new(Vector2.Zero);
            public Planar.Node End { get; } = new(new Vector2(Length, 0f));
            public Planar.ControlHandle Bend { get; } = new(new Vector2(Middle, 0f));
            public Planar.Node[] Nodes { get; } = { new(), new(), new() };
            public Planar.Segment Source { get; }
            public OffsetShaper Shaper { get; }
            public Planar.Segment First { get; }
            public Planar.Segment Second { get; }


            public Scene()
            {
                Source = new Planar.Segment(Start, End, new LegShaper().CreateEntry());
                Source.ShaperEntry.Handles.Add(Bend);
                Shaper = new OffsetShaper(Source);
                First = CreateWay(0, 0f, Middle);
                Second = CreateWay(1, Middle, Length);
            }

            private Planar.Segment CreateWay(int index, float from, float to)
            {
                var way = new Planar.Segment(Nodes[index], Nodes[index + 1], Shaper.CreateEntry());
                way.ShaperEntry.Values[OffsetShaper.From] = from;
                way.ShaperEntry.Values[OffsetShaper.To] = to;
                way.ShaperEntry.Values[OffsetShaper.FromSide] = 0f;
                way.ShaperEntry.Values[OffsetShaper.ToSide] = 0f;

                return way;
            }

            public void Dispose()
            {
                First.Dispose();
                Second.Dispose();
                Shaper.Dispose();
                Source.Dispose();
                foreach (var node in Nodes.Append(Start).Append(End)) node.Dispose();
                Bend.Dispose();
            }
        }

        private class OffsetModel : Model
        {
            public Scene Scene => (Scene)Subject;
            // The direction of each leg of the source, in quarter turns.
            public int FirstTurn { get; set; }
            public int SecondTurn { get; set; }
            public bool IsShort { get; set; }
            public float FirstSide { get; set; }
            public float SecondSide { get; set; }
            // The way that the shared Node goes with, or null when somebody else moved it.
            public int? Owner { get; set; } = 1;
            // The second way changed while the source was too short for it. It takes the Node along as soon as it can,
            // unless the Node was moved before.
            public bool IsWaiting { get; set; }
            public Vector2 Place { get; set; }
        }

        private class OffsetProject : CompactProject<OffsetModel>
        {
            private readonly bool _continuous;


            public OffsetProject(bool continuous = false) : base(ExecutionMode.Inline) => _continuous = continuous;

            public override IEnumerable<CompactLab<OffsetModel>> CreateCompactLabs(OffsetModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return Checked("Create", state => state.Subject = new Scene());
                    yield break;
                }
                if (!_continuous && model.ExecutionCount > _path.Length) yield break;
                foreach (var lab in Operations())
                    if (_continuous || lab.Id == _path[model.ExecutionCount - 1]) yield return lab;
            }

            private IEnumerable<CompactLab<OffsetModel>> Operations()
            {
                yield return Checked("Observe", _ => { });
                yield return Checked("MoveFirst", state =>
                {
                    var side = state.ExecutionCount % 3;
                    if (side != state.FirstSide) state.Owner = 0;
                    state.FirstSide = side;
                    state.Scene.First.ShaperEntry.Values[OffsetShaper.ToSide] = side;
                });
                yield return Checked("MoveSecond", state =>
                {
                    var side = state.ExecutionCount % 4;
                    if (side != state.SecondSide) (state.Owner, state.IsWaiting) =
                        state.IsShort ? (state.Owner, true) : (1, false);
                    state.SecondSide = side;
                    state.Scene.Second.ShaperEntry.Values[OffsetShaper.FromSide] = side;
                });
                yield return Checked("TakeNode", state =>
                {
                    state.Scene.Nodes[1].Position = new Vector2(100f + state.ExecutionCount, 100f);
                    state.Owner = null;
                });
                yield return Checked("TurnSource", state =>
                {
                    state.FirstTurn++;
                    state.SecondTurn++;
                    MoveSource(state);
                });
                yield return Checked("BendSource", state =>
                {
                    // It never goes straight back.
                    state.SecondTurn = state.FirstTurn + (state.SecondTurn - state.FirstTurn + 2) % 3 - 1;
                    MoveSource(state);
                });
                yield return Checked("ShortenSource", state =>
                {
                    state.IsShort = !state.IsShort;
                    if (!state.IsShort && state.IsWaiting) state.Owner = 1;
                    MoveSource(state);
                });
            }

            private static void MoveSource(OffsetModel state)
            {
                var middle = GetDirection(state.FirstTurn) * Middle;
                var rest = state.IsShort ? 2f : Length - Middle;
                var scene = state.Scene;

                // The ways only see the source when it is complete.
                scene.Source.DisconnectNode(ConnectionSide.To);
                scene.Bend.Position = middle;
                scene.End.Position = middle + GetDirection(state.SecondTurn) * rest;
                scene.Source.ConnectNode(ConnectionSide.To, scene.End);
            }

            private static Vector2 GetDirection(int turn) => (turn % 4) switch
            {
                0 => Vector2.UnitX,
                1 => Vector2.UnitY,
                2 => -Vector2.UnitX,
                _ => -Vector2.UnitY,
            };

            private static Vector2 GetRight(int turn) => -GetDirection(turn + 1);

            private CompactLab<OffsetModel> Checked(string id, Action<OffsetModel> actor) =>
                new(id, actor: actor, asserter: Check);

            private static void Check(OffsetModel state)
            {
                var scene = state.Scene;
                var corner = GetDirection(state.FirstTurn) * Middle;
                var right = GetRight(state.FirstTurn);
                if (state.SecondTurn != state.FirstTurn) right += GetRight(state.SecondTurn);

                // Both fit when they agree, and otherwise only the one that took the Node along.
                var node = scene.Nodes[1].Position;
                if (!state.IsShort || node != state.Place) state.IsWaiting = false;
                state.Place = node;

                var hasFirst = IsAt(state.FirstSide);
                var hasSecond = !state.IsShort && IsAt(state.SecondSide);
                if (state.Owner is { } owner) Assert.That(owner == 0 ? hasFirst : hasSecond || state.IsShort, Is.True);
                else Assert.That(hasFirst || hasSecond, Is.False);

                CheckWay(scene.First, hasFirst);
                CheckWay(scene.Second, hasSecond);

                bool IsAt(float side) => Vector2.Distance(node, corner + right * side) < 1e-4f;
            }

            private static void CheckWay(Planar.Segment way, bool hasShape)
            {
                Assert.That((way.Hinges.Count > 0, way.Length > 0f), Is.EqualTo((hasShape, hasShape)));
                if (!hasShape) return;

                Assert.That(way.Hinges.First().Position, Is.EqualTo(way.From.Position));
                Assert.That(way.Hinges.Last().Position, Is.EqualTo(way.To.Position));
                Assert.That(way.Hinges.Last().Distance, Is.EqualTo(way.Length));
            }
        }


        [Test]
        public async Task FixedOffsetTransitions()
        {
            var result = await new OffsetProject().Execute(_path.Length + 1);
            Assert.That(result.AllSucceed(out var cancelled), Is.True, result.GetReport().ToJson());
            Assert.That(cancelled, Is.False);
            Assert.That(result.GetLastNode().Model.ExecutionCount, Is.EqualTo(_path.Length + 1));
        }

        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public Task RandomOffsetTransitions(int seed) =>
            RandomContinuousTest.RunAsync(new OffsetProject(continuous: true), seed);
    }
}
