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
    public class JoinShaperStateProjectTests
    {
        private const int StepAngle = 15;
        private const float Reach = 10f;

        private static readonly string[] _path =
        {
            "TurnSource", "TurnTarget", "Meet", "MoveStart", "TurnTarget", "BreakSource", "MoveEnd", "BreakSource",
            "TurnSource", "ChangeShaper", "TurnTarget", "MoveStart", "ChangeShaper", "Meet", "BreakSource",
            "TurnSource", "BreakSource", "Observe",
        };

        // A curve between two segments, and the same curve the other way around.
        private class Scene : IDisposable
        {
            public Planar.Node[] Nodes { get; } = { new(), new(), new(), new() };
            public Planar.Segment Source { get; }
            public Planar.Segment Target { get; }
            public JoinShaper Shaper { get; }
            public JoinShaper Reversed { get; }
            public Planar.Node Start { get; } = new();
            public Planar.Node End { get; } = new(new Vector2(8f, 5f));
            public Planar.Segment Curve { get; }
            public Planar.Segment Back { get; }


            public Scene()
            {
                Source = new Planar.Segment(Nodes[0], Nodes[1]);
                Target = new Planar.Segment(Nodes[2], Nodes[3]);
                Shaper = new JoinShaper(Source, ConnectionSide.To, Target, ConnectionSide.From);
                Reversed = new JoinShaper(Target, ConnectionSide.From, Source, ConnectionSide.To);
                Curve = new Planar.Segment(Start, End, Shaper.CreateEntry());
                Back = new Planar.Segment(End, Start, Reversed.CreateEntry());
                foreach (var curve in new[] { Curve, Back })
                    curve.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.01f;
            }

            public void Dispose()
            {
                foreach (var item in new IDisposable[] { Curve, Back, Shaper, Reversed, Source, Target, Start, End })
                    item.Dispose();
                foreach (var node in Nodes) node.Dispose();
            }
        }

        private class JoinModel : Model
        {
            public Scene Scene => (Scene)Subject;
            // The directions of both segments, in degrees.
            public int Leaving { get; set; }
            public int Arriving { get; set; } = 90;
            public bool IsBroken { get; set; }
            public bool IsStraight { get; set; }
            public Vector2 Start { get; set; }
            public Vector2 End { get; set; } = new(8f, 5f);
        }

        private class JoinProject : CompactProject<JoinModel>
        {
            private readonly bool _continuous;


            public JoinProject(bool continuous = false) : base(ExecutionMode.Inline) => _continuous = continuous;

            public override IEnumerable<CompactLab<JoinModel>> CreateCompactLabs(JoinModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return Checked("Create", state =>
                    {
                        state.Subject = new Scene();
                        PlaceSegments(state);
                    });
                    yield break;
                }
                if (!_continuous && model.ExecutionCount > _path.Length) yield break;
                foreach (var lab in Operations())
                    if (_continuous || lab.Id == _path[model.ExecutionCount - 1]) yield return lab;
            }

            private IEnumerable<CompactLab<JoinModel>> Operations()
            {
                yield return Checked("Observe", _ => { });
                yield return Checked("TurnSource", state =>
                {
                    state.Leaving += StepAngle * (state.ExecutionCount % 7 + 1);
                    PlaceSegments(state);
                });
                yield return Checked("TurnTarget", state =>
                {
                    state.Arriving -= StepAngle * (state.ExecutionCount % 5 + 1);
                    PlaceSegments(state);
                });
                yield return Checked("BreakSource", state =>
                {
                    state.IsBroken = !state.IsBroken;
                    PlaceSegments(state);
                });
                yield return Checked("MoveStart", state =>
                    state.Scene.Start.Position = state.Start = new Vector2(state.ExecutionCount % 4, -1f));
                yield return Checked("MoveEnd", state =>
                    state.Scene.End.Position = state.End = new Vector2(8f, 3f + state.ExecutionCount % 6));
                // Both Nodes come to one place and go apart again.
                yield return Checked("Meet", state =>
                    state.Scene.Start.Position = state.Start = state.Start == state.End ? Vector2.Zero : state.End);
                yield return Checked("ChangeShaper", state =>
                {
                    state.IsStraight = !state.IsStraight;
                    ChangeShaper(state.Scene.Curve, state.IsStraight ? null : state.Scene.Shaper);
                    ChangeShaper(state.Scene.Back, state.IsStraight ? null : state.Scene.Reversed);
                });
            }

            // The segments may be anywhere, because only their directions count.
            private static void PlaceSegments(JoinModel state)
            {
                var nodes = state.Scene.Nodes;
                var origin = new Vector2(-20f, state.ExecutionCount % 9);
                nodes[0].Position = origin;
                nodes[1].Position = state.IsBroken ? origin : origin + GetDirection(state.Leaving) * Reach;
                nodes[2].Position = -origin;
                nodes[3].Position = -origin + GetDirection(state.Arriving) * Reach;
            }

            // Null makes the segment straight.
            private static void ChangeShaper(Planar.Segment segment, JoinShaper shaper)
            {
                var entry = shaper?.CreateEntry();
                if (entry != null) entry.Values[ShaperValues.TargetSegmentLength] = 0.01f;
                segment.ShaperEntry = entry;
            }

            private static Vector2 GetDirection(int degrees) =>
                new(MathF.Cos(degrees * MathF.PI / 180f), MathF.Sin(degrees * MathF.PI / 180f));

            private CompactLab<JoinModel> Checked(string id, Action<JoinModel> actor) =>
                new(id, actor: actor, asserter: Check);

            private static void Check(JoinModel state)
            {
                var scene = state.Scene;
                var hasShape = state.Start != state.End && (state.IsStraight || !state.IsBroken);
                var (positions, back) = (GetPositions(scene.Curve), GetPositions(scene.Back));
                Assert.That((scene.Start.Position, scene.End.Position), Is.EqualTo((state.Start, state.End)));
                Assert.That((positions.Length > 1, back.Length > 1), Is.EqualTo((hasShape, hasShape)));
                if (!hasShape) return;

                Assert.That((positions.First(), positions.Last()), Is.EqualTo((state.Start, state.End)));
                Assert.That(back.Length, Is.EqualTo(positions.Length));
                for (int i = 0; i < positions.Length; i++)
                    Assert.That(Vector2.Distance(positions[i], back[back.Length - 1 - i]), Is.LessThan(1e-3f));
                if (state.IsStraight) return;

                // The corner is closer than the first step only where the curve has no room to turn.
                var hasCorner = scene.Shaper.TryGetCorner(state.Start, state.End, out var corner);
                if (hasCorner && Vector2.Distance(corner, state.Start) < 0.5f) return;
                var first = Vector2.Normalize(positions[1] - positions[0]);
                Assert.That(Vector2.Dot(first, GetDirection(state.Leaving)), Is.GreaterThan(0.99f));
            }

            private static Vector2[] GetPositions(Planar.Segment segment) =>
                segment.Hinges.Select(hinge => hinge.Position).ToArray();
        }


        [Test]
        public async Task FixedJoinTransitions()
        {
            var result = await new JoinProject().Execute(_path.Length + 1);
            Assert.That(result.AllSucceed(out var cancelled), Is.True, result.GetReport().ToJson());
            Assert.That(cancelled, Is.False);
            Assert.That(result.GetLastNode().Model.ExecutionCount, Is.EqualTo(_path.Length + 1));
        }

        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public Task RandomJoinTransitions(int seed) =>
            RandomContinuousTest.RunAsync(new JoinProject(continuous: true), seed);
    }
}
