using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using BlackThunder.UniTest;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemPlanar")]
    [Category("Segment")]
    public class ShapedSegmentStateProjectTests
    {
        private static readonly string[] _path =
        {
            "AddHandle", "QuadraticBezierShaper", "MoveHandle", "MoveFrom", "MoveTo", "Target",
            "AddHandle", "CubicBezierShaper",
            "ReplaceHandle", "DisconnectTo", "ReconnectTo", "DisposeHandle", "RemoveHandle", "QuadraticBezierShaper",
            "ClearHandles", "LegShaper", "ResetTarget", "AddHandle", "Straighten", "MoveHandle", "Target", "MoveTo",
            "Shape", "Dispose", "Recreate", "Observe",
        };

        private class Scene : IDisposable
        {
            public Planar.Node From { get; } = new();
            public Planar.Node To { get; } = new(new Vector2(6f, 0f));
            public Planar.Segment Segment { get; }
            /// <summary>
            /// The entry that the segment has, or had before it became straight.
            /// </summary>
            public ShaperEntry<Vector2> Entry { get; set; } = new LegShaper().CreateEntry();
            public SegmentPin Pin { get; }
            public Route Route { get; } = new();
            public List<Planar.ControlHandle> OwnedHandles { get; } = new();


            public Scene()
            {
                Segment = new Planar.Segment(From, To, Entry);
                Pin = new SegmentPin(Segment, new Location(0.5f, LocationKind.Rate));
                Route.Append(new SegmentView(Segment));
            }

            public Planar.ControlHandle CreateHandle(Vector2 position)
            {
                var handle = new Planar.ControlHandle(position);
                OwnedHandles.Add(handle);
                return handle;
            }

            public void Dispose()
            {
                Route.Dispose();
                Pin.Dispose();
                Segment.Dispose();
                foreach (var handle in OwnedHandles) handle.Dispose();
                From.Dispose();
                To.Dispose();
            }
        }

        private class ShapeModel : Model
        {
            public Scene Scene => (Scene)Subject;
            public Vector2 From { get; set; }
            public Vector2 To { get; set; } = new(6f, 0f);
            public List<(Vector2 Position, bool Disposed)> Handles { get; } = new();
            public bool Connected { get; set; } = true;
            public bool Disposed { get; set; }
            public bool Straight { get; set; }
            public int Degree { get; set; }
            public float Target { get; set; } = 1f;
        }

        private class ShapeProject : CompactProject<ShapeModel>
        {
            private readonly bool _continuous;


            public ShapeProject(bool continuous = false) : base(ExecutionMode.Inline) => _continuous = continuous;

            public override IEnumerable<CompactLab<ShapeModel>> CreateCompactLabs(ShapeModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return Checked("Create", state => state.Subject = new Scene());
                    yield break;
                }
                if (!_continuous && model.ExecutionCount > _path.Length) yield break;
                foreach (var lab in Operations(model))
                    if (_continuous || lab.Id == _path[model.ExecutionCount - 1]) yield return lab;
            }

            private IEnumerable<CompactLab<ShapeModel>> Operations(ShapeModel model)
            {
                yield return Checked("Observe", _ => { });
                yield return Checked("Recreate", state =>
                {
                    state.Scene.Dispose();
                    state.Subject = new Scene();
                    state.From = Vector2.Zero;
                    state.To = new Vector2(6f, 0f);
                    state.Handles.Clear();
                    state.Connected = true;
                    state.Disposed = false;
                    state.Straight = false;
                    state.Degree = 0;
                    state.Target = 1f;
                });
                if (model.Disposed) yield break;

                yield return Checked("MoveFrom", state =>
                {
                    state.From = new Vector2(-1f - state.ExecutionCount % 3, 0f);
                    state.Scene.From.Position = state.From;
                });
                yield return Checked("MoveTo", state =>
                {
                    state.To = new Vector2(6f + state.ExecutionCount % 3, 1f);
                    state.Scene.To.Position = state.To;
                });
                if (model.Handles.Count < 3)
                {
                    yield return Checked("AddHandle", state =>
                    {
                        var point = new Vector2(2f + state.Handles.Count, 2f + state.ExecutionCount % 3);
                        state.Scene.Entry.Handles.Add(state.Scene.CreateHandle(point));
                        state.Handles.Add((point, false));
                    });
                }
                if (model.Handles.Count > 0)
                {
                    yield return Checked("RemoveHandle", state =>
                    {
                        state.Scene.Entry.Handles.RemoveAt(state.Handles.Count - 1);
                        state.Handles.RemoveAt(state.Handles.Count - 1);
                    });
                    yield return Checked("ReplaceHandle", state =>
                    {
                        var point = new Vector2(3f, 2f + state.ExecutionCount % 3);
                        state.Scene.Entry.Handles[0] = state.Scene.CreateHandle(point);
                        state.Handles[0] = (point, false);
                    });
                    if (!model.Handles[0].Disposed)
                    {
                        yield return Checked("MoveHandle", state =>
                        {
                            var point = new Vector2(2f, 1f + state.ExecutionCount % 4);
                            state.Scene.Entry.Handles[0].Position = point;
                            state.Handles[0] = (point, false);
                        });
                    }
                    if (!model.Handles.Last().Disposed)
                    {
                        yield return Checked("DisposeHandle", state =>
                        {
                            var index = state.Handles.Count - 1;
                            state.Scene.Entry.Handles[index].Dispose();
                            state.Handles[index] = (state.Handles[index].Position, true);
                        });
                    }
                }
                yield return Checked("ClearHandles", state =>
                {
                    state.Scene.Entry.Handles.Clear();
                    state.Handles.Clear();
                });
                yield return Checked("Target", state =>
                {
                    state.Target = 0.25f + 0.25f * (state.ExecutionCount % 4);
                    state.Scene.Entry.Values[ShaperValues.TargetSegmentLength] = state.Target;
                });
                yield return Checked("ResetTarget", state =>
                {
                    state.Scene.Entry.Values.Clear();
                    state.Target = 1f;
                });
                if (model.Handles.All(handle => !handle.Disposed))
                {
                    yield return Checked("LegShaper", state => SetShaper(state, new LegShaper(), 0));
                    yield return Checked("QuadraticBezierShaper",
                        state => SetShaper(state, new QuadraticBezierShaper(), 2));
                    yield return Checked("CubicBezierShaper", state => SetShaper(state, new CubicBezierShaper(), 3));
                }
                yield return model.Straight
                    ? Checked("Shape", state =>
                    {
                        state.Scene.Segment.ShaperEntry = state.Scene.Entry;
                        state.Straight = false;
                    })
                    : Checked("Straighten", state =>
                    {
                        state.Scene.Segment.ShaperEntry = null;
                        state.Straight = true;
                    });
                yield return Checked("DisconnectTo", state =>
                {
                    state.Scene.Segment.DisconnectNode(ConnectionSide.To);
                    state.Connected = false;
                });
                yield return Checked("ReconnectTo", state =>
                {
                    state.Scene.Segment.ConnectNode(ConnectionSide.To, state.Scene.To);
                    state.Connected = true;
                });
                yield return Checked("Dispose", state =>
                {
                    state.Scene.Segment.Dispose();
                    state.Disposed = true;
                    state.Connected = false;
                });
            }

            // An entry belongs to its shaper, so another shaper needs a new one with the same inputs.
            private void SetShaper(ShapeModel state, IShaper<Vector2> shaper, int degree)
            {
                var entry = shaper.CreateEntry();
                foreach (var (name, value) in state.Scene.Entry.Values) entry.Values[name] = value;
                foreach (var handle in state.Scene.Entry.Handles) entry.Handles.Add(handle);
                state.Scene.Entry = entry;
                if (!state.Straight) state.Scene.Segment.ShaperEntry = entry;
                state.Degree = degree;
            }

            private CompactLab<ShapeModel> Checked(string id, Action<ShapeModel> actor) =>
                new(id, actor: actor, asserter: Check);

            private void Check(ShapeModel state)
            {
                var scene = state.Scene;
                var segment = scene.Segment;
                Assert.That(segment.IsDisposed, Is.EqualTo(state.Disposed));
                Assert.That(segment.ShaperEntry, Is.SameAs(state.Disposed || state.Straight ? null : scene.Entry));
                Assert.That(scene.Entry.Handles.Select(handle => handle.Position),
                    Is.EqualTo(state.Handles.Select(handle => handle.Position)));
                var valid = !state.Disposed && state.Connected && (state.Straight
                    || (state.Handles.All(handle => !handle.Disposed)
                        && (state.Degree == 0 || state.Handles.Count == state.Degree - 1)));
                Assert.That(scene.Pin.IsDisposed && scene.Route.IsDisposed, Is.EqualTo(state.Disposed));
                if (!valid)
                {
                    Assert.That(segment.Hinges, Is.Empty);
                    Assert.That(segment.Length, Is.Zero);
                    if (!state.Disposed)
                    {
                        Assert.That(segment.TryGetPosition(default, out _), Is.False);
                        Assert.That(segment.TryGetLocation(state.From, out _), Is.False);
                    }
                    return;
                }

                Assert.That(segment.Hinges.First().Position, Is.EqualTo(state.From));
                Assert.That(segment.Hinges.Last().Position, Is.EqualTo(state.To));
                Assert.That(segment.Hinges.First().Distance, Is.Zero);
                Assert.That(segment.Hinges.Last().Distance, Is.EqualTo(segment.Length));
                double expectedLength = 0;
                var previous = state.From;
                if (state.Straight)
                {
                    Assert.That(segment.Hinges.Count, Is.EqualTo(2));
                    expectedLength = Vector2.Distance(state.From, state.To);
                }
                else if (state.Degree == 0)
                {
                    foreach (var point in state.Handles.Select(handle => handle.Position).Append(state.To))
                    {
                        expectedLength += Vector2.Distance(previous, point);
                        previous = point;
                    }
                }
                else
                {
                    for (int i = 1; i <= 1000; i++)
                    {
                        var t = i / 1000f;
                        var u = 1f - t;
                        var point = state.Degree == 2
                            ? u * u * state.From + 2f * u * t * state.Handles[0].Position + t * t * state.To
                            : u * u * u * state.From + 3f * u * u * t * state.Handles[0].Position
                                + 3f * u * t * t * state.Handles[1].Position + t * t * t * state.To;
                        expectedLength += Vector2.Distance(previous, point);
                        previous = point;
                    }
                }
                Assert.That(segment.Length, Is.EqualTo(expectedLength)
                    .Within(state.Straight || state.Degree == 0 ? 0.0001d : 0.1d));
                Assert.That(scene.Route.Length, Is.EqualTo(segment.Length));
                Assert.That(scene.Pin.IsValid, Is.True);
                Assert.That(segment.TryGetPosition(new Location(0.5f, LocationKind.Rate), out var position), Is.True);
                Assert.That(scene.Pin.Position, Is.EqualTo(position));
                Assert.That(segment.TryGetLocation(state.From, out var beginning), Is.True);
                Assert.That(beginning.Value, Is.Zero);
                Assert.That(segment.TryGetLocation(position, out var recovered), Is.True);
                Assert.That(segment.TryGetPosition(recovered, out var recoveredPosition), Is.True);
                Assert.That(Vector2.Distance(position, recoveredPosition), Is.LessThanOrEqualTo(segment.Epsilon));
                Assert.That(scene.Route.TryGetLocation(position, out var routeLocation), Is.True);
                Assert.That(routeLocation.Value, Is.EqualTo(recovered.Value));
                for (int i = 1; i < segment.Hinges.Count; i++)
                {
                    Assert.That(segment.Hinges[i].Distance, Is.GreaterThan(segment.Hinges[i - 1].Distance));
                    if (state.Straight) continue;
                    Assert.That(Vector2.Distance(segment.Hinges[i - 1].Position, segment.Hinges[i].Position),
                        Is.LessThanOrEqualTo(state.Target + 0.00001f));
                }
            }
        }


        [Test]
        public async Task FixedShapedSegmentTransitions()
        {
            var result = await new ShapeProject().Execute(_path.Length + 1);
            Assert.That(result.AllSucceed(out var cancelled), Is.True, result.GetReport().ToJson());
            Assert.That(cancelled, Is.False);
            Assert.That(result.GetLastNode().Model.ExecutionCount, Is.EqualTo(_path.Length + 1));
        }

        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public Task RandomShapedSegmentTransitions(int seed) =>
            RandomContinuousTest.RunAsync(new ShapeProject(continuous: true), seed);
    }
}
