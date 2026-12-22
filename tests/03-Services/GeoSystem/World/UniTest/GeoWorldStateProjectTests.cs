using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.Storage;
using BlackThunder.GeoSystem.World;
using BlackThunder.UniTest;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using PlanarRoutes = BlackThunder.GeoSystem.RouteSystem.Planar;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// Makes the same random changes to a network of the domain and to a world, where each change opens only the part
    /// that it needs. Both have to stay the same.
    /// </summary>
    [Category("GeoSystem")]
    [Category("GeoSystemWorld")]
    public class GeoWorldStateProjectTests
    {
        private class Scene : IDisposable
        {
            // Front
            public GeoWorldScene World { get; } = new();
            /// <summary>
            /// The objects of the network that never leaves the domain, by the ids of their entities.
            /// </summary>
            public Dictionary<ulong, object> Domain { get; } = new();


            // Content
            public void Dispose()
            {
                World.Dispose();
                foreach (var target in Domain.Values.OfType<IDisposable>()) target.Dispose();
            }

            public ulong[] GetIds<T>() => Domain.Where(each => each.Value is T).Select(each => each.Key)
                .OrderBy(id => id).ToArray();

            /// <summary>
            /// Makes one change to both. New objects are returned in the same order from either of them.
            /// </summary>
            public void Change(ulong[] opened, Func<Func<ulong, object>, IEnumerable<object>> change)
            {
                var edit = World.Adaptor.Open(opened);
                var added = change(edit.Get<object>).ToArray();
                foreach (var each in added) edit.Include(each);
                var ids = edit.Apply();

                var targets = change(id => Domain[id]).ToArray();
                for (int i = 0; i < targets.Length; i++) Domain.Add(ids[added[i]], targets[i]);
                RemoveDisposed();
            }

            // A Handle leaves the world with the last Segment that uses it.
            private void RemoveDisposed()
            {
                foreach (var (id, target) in Domain.ToArray())
                    if (target is Core.ILifecycleSubject { IsDisposed: true }) Domain.Remove(id);

                var used = Domain.Values.OfType<Planar.Segment>().Where(each => each.ShaperEntry != null)
                    .SelectMany(each => each.ShaperEntry.Handles).ToHashSet();
                foreach (var (id, target) in Domain.ToArray())
                    if (target is Planar.ControlHandle handle && !used.Contains(handle)) Domain.Remove(id);
            }

            public void AssertSame()
            {
                var ids = Domain.ToDictionary(each => each.Value, each => each.Key);
                foreach (var (id, target) in Domain)
                {
                    if (target is Planar.INode node)
                    {
                        var data = World.Get<NodeData>(id);
                        AssertEqual(data.PlanarPosition, node.Position, id);
                        AssertEqual(data.Segments, node.Segments.Select(GetId).ToArray(), id);
                    }
                    else if (target is Planar.IReadOnlySegment segment)
                    {
                        var data = World.Get<SegmentData>(id);
                        AssertEqual(data.Length, segment.Length, id);
                        AssertEqual((data.From, data.To), (GetId(segment.From), GetId(segment.To)), id);
                        if (data.Hinges is { } hinges) AssertEqual(hinges, segment.Hinges.ToArray(), id);
                    }
                }

                // The curves have a Shaper and an entry each, which the domain side does not list.
                var curves = Domain.Values.Count(each => each is Planar.Segment { ShaperEntry: not null });
                Assert.That(World.World.Count, Is.EqualTo(Domain.Count + 2 * curves));

                // The end of a Clip is no Node of the network.
                ulong GetId(object target) => target != null && ids.TryGetValue(target, out var id) ? id : 0;
            }

            // A constraint is slow to make, and a run compares some millions of values.
            private static void AssertEqual<T>(T actual, T expected, ulong id)
            {
                if (!EqualityComparer<T>.Default.Equals(actual, expected))
                    Assert.That(actual, Is.EqualTo(expected), $"Entity {id}");
            }

            /// <summary>
            /// Makes every object again. They work out their values anew, which has to give what the world has.
            /// </summary>
            public void AssertRebuilt()
            {
                var before = World.Changes.Count;
                World.Adaptor.Open(World.GetAll().Where(each => each.Value.Entity != GeoEntity.ShaperEntry)
                    .Select(each => each.Key).ToArray()).Apply();
                Assert.That(World.Changes, Has.Count.EqualTo(before));
            }

            /// <summary>
            /// Loads the network from one file, or from two that have different parts of it, in either order.
            /// </summary>
            public void AssertSaved(Random random)
            {
                var ids = Domain.Keys.OrderBy(_ => random.Next()).ToArray();
                var group = World.Adaptor.CreateGroup(ids);
                var system = new GeoSaveSystem(World.World);
                var files = random.Next(3) switch
                {
                    0 => new[] { system.Save(group) },
                    1 => new[] { SaveFirst(), SaveLast() },
                    _ => new[] { SaveLast(), SaveFirst() },
                };

                using var loaded = new GeoWorldScene();
                var target = new GeoSaveSystem(loaded.World);
                target.LoadWorld(system.SaveWorld());
                foreach (var file in files) target.Load(file);

                var (all, expected) = (loaded.GetAll(), World.GetAll());
                Assert.That(all.Keys, Is.EqualTo(expected.Keys));
                foreach (var (id, data) in expected) AssertEqual(Sort(all[id]), Sort(data), id);
                World.Adaptor.DeleteGroup(group);

                string SaveFirst() => system.Save(group, ids.Take(2 * ids.Length / 3));
                string SaveLast() => system.Save(group, ids.Skip(ids.Length / 3));
                // Only the files themselves keep the order of the connections.
                GeoData Sort(GeoData data) => files.Length > 1 && data is NodeData node
                    ? node with { Segments = node.Segments.OrderBy(id => id).ToArray() } : data;
            }
        }

        private class WorldModel : Model
        {
            public Scene Scene => (Scene)Subject;
            public int Step { get; set; }
        }

        private class WorldProject : CompactProject<WorldModel>, IDisposable
        {
            // Internal
            private readonly SceneKeeper<Scene> _scenes = new();


            // Content --------------------
            // Construction
            public WorldProject() : base(ExecutionMode.Inline) { }

            public void Dispose() => _scenes.Dispose();

            public override IEnumerable<CompactLab<WorldModel>> CreateCompactLabs(WorldModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return Operation("Create", (m, _) => m.Subject = _scenes.Add(new Scene()));
                    yield break;
                }

                _scenes.KeepOnly(model.Scene);
                yield return Operation("AddNode", (m, random) =>
                {
                    var position = GetPosition(random);
                    m.Scene.Change(Array.Empty<ulong>(), _ => new object[] { new Planar.Node(position) });
                });

                var nodes = model.Scene.GetIds<Planar.INode>();
                if (nodes.Length < 3) yield break;

                yield return Operation("AddLine", (m, random) => AddSegment(m.Scene, random,
                    (from, to, _) => new[] { new Planar.Segment(from, to) }));
                yield return Operation("AddCurve", (m, random) => AddSegment(m.Scene, random, (from, to, corner) =>
                {
                    var curve = new Planar.Segment(from, to, new Planar.QuadraticBezierShaper().CreateEntry());
                    var handle = new Planar.ControlHandle(corner);
                    curve.ShaperEntry.Handles.Add(handle);
                    return new object[] { curve, handle };
                }));

                yield return Operation("MoveNode", (m, random) =>
                {
                    var (id, position) = (Pick(m.Scene.GetIds<Planar.Node>(), random), GetPosition(random));
                    m.Scene.Change(new[] { id }, get => Do(() => ((Planar.Node)get(id)).Position = position));
                });
                yield return Operation("MoveNodeInTheWorld", (m, random) => MoveInTheWorld(m.Scene, random));
                yield return Operation("Cancel", (m, random) =>
                {
                    var id = Pick(m.Scene.GetIds<Planar.Node>(), random);
                    using var edit = m.Scene.World.Adaptor.Open(id);
                    edit.Get<Planar.Node>(id).Position = GetPosition(random);
                });
                yield return Operation("Rebuild", (m, _) => m.Scene.AssertRebuilt());
                yield return Operation("SaveAndLoad", (m, random) => m.Scene.AssertSaved(random));
                yield return Operation("DeleteNode", (m, random) =>
                {
                    var id = Pick(m.Scene.GetIds<Planar.Node>(), random);
                    m.Scene.Change(new[] { id }, get => Do(((IDisposable)get(id)).Dispose));
                });

                if (model.Scene.GetIds<Planar.IReadOnlySegment>().Length == 0) yield break;

                yield return Operation("DeleteSegment", (m, random) =>
                {
                    var id = Pick(m.Scene.GetIds<Planar.IReadOnlySegment>(), random);
                    m.Scene.Change(WithEnds(m.Scene, id), get => Do(((IDisposable)get(id)).Dispose));
                });
                yield return Operation("AddRoute", (m, random) =>
                {
                    var id = Pick(m.Scene.GetIds<Planar.IReadOnlySegment>(), random);
                    var isForward = random.Next(2) == 0;
                    m.Scene.Change(new[] { id }, get =>
                    {
                        var route = new PlanarRoutes.Route();
                        route.Append(new PlanarRoutes.SegmentView((Planar.IReadOnlySegment)get(id), isForward));
                        return new object[] { route };
                    });
                });
                yield return Operation("AddClip", (m, random) =>
                {
                    var id = Pick(m.Scene.GetIds<Planar.IReadOnlySegment>(), random);
                    var (from, to) = ((float)random.NextDouble(), (float)random.NextDouble());
                    m.Scene.Change(new[] { id }, get =>
                    {
                        var source = (Planar.IReadOnlySegment)get(id);
                        var clip = new PlanarRoutes.Clip(Pin(source, from), Pin(source, to));
                        var route = new PlanarRoutes.Route();
                        route.Append(new PlanarRoutes.SegmentView(clip));
                        return new object[] { route };
                    });

                    PlanarRoutes.SegmentPin Pin(Planar.IReadOnlySegment source, float rate) =>
                        new(source, new Location(rate, LocationKind.Rate));
                });
                yield return Operation("AddHold", (m, random) =>
                {
                    var id = Pick(m.Scene.GetIds<Planar.IReadOnlySegment>(), random);
                    var rate = (float)random.NextDouble();
                    m.Scene.Change(new[] { id }, get =>
                    {
                        var hold = new PlanarRoutes.Hold();
                        hold.MoveTo((Planar.IReadOnlySegment)get(id), new Location(rate, LocationKind.Rate));
                        return new object[] { hold };
                    });
                });

                if (model.Scene.GetIds<Planar.ControlHandle>().Length == 0) yield break;

                yield return Operation("MoveHandle", (m, random) =>
                {
                    var (id, position) = (Pick(m.Scene.GetIds<Planar.ControlHandle>(), random), GetPosition(random));
                    m.Scene.Change(new[] { id }, get => Do(() => ((Planar.ControlHandle)get(id)).Position = position));
                });
            }

            // Changes
            private void AddSegment(
                Scene scene, Random random, Func<Planar.INode, Planar.INode, Vector2, IEnumerable<object>> create)
            {
                var nodes = scene.GetIds<Planar.INode>().OrderBy(_ => random.Next()).Take(2).ToArray();
                var corner = GetPosition(random);
                scene.Change(nodes, get => create((Planar.INode)get(nodes[0]), (Planar.INode)get(nodes[1]), corner));
            }

            private void MoveInTheWorld(Scene scene, Random random)
            {
                var (id, offset) = (Pick(scene.GetIds<Planar.Node>(), random), new Vector2(random.Next(-9, 10), 1));
                var node = (Planar.Node)scene.Domain[id];
                var isStraight = node.Segments.All(each => each is Planar.Segment { ShaperEntry: null });
                if (!isStraight || node.Segments.Any(each => scene.Domain.Values.Any(other => DependsOn(other, each))))
                {
                    Assert.Throws<GeoEntangledException>(() => scene.World.Adaptor.Move(new[] { id }, offset));
                    return;
                }

                scene.World.Adaptor.Move(new[] { id }, offset);
                node.Position += offset;
            }

            private bool DependsOn(object target, object segment) => target switch
            {
                PlanarRoutes.Hold hold => IsOn(hold.Anchor, segment),
                PlanarRoutes.Route route => route.Views.Any(view => ReferenceEquals(view.Source, segment)
                    || (view.Source is PlanarRoutes.Clip clip && (IsOn(clip.From, segment) || IsOn(clip.To, segment)))),
                _ => false,
            };
            private bool IsOn(object pin, object segment) =>
                pin is PlanarRoutes.SegmentPin { AnchorSegment: { } anchor } && ReferenceEquals(anchor, segment);

            private ulong[] WithEnds(Scene scene, ulong segment)
            {
                var data = scene.World.Get<SegmentData>(segment);
                return data.Views != null ? new[] { segment }
                    : new[] { segment, data.From, data.To }.Where(id => id != 0).ToArray();
            }

            private IEnumerable<object> Do(Action change)
            {
                change();
                return Array.Empty<object>();
            }

            // Tools
            private ulong Pick(ulong[] ids, Random random) => ids[random.Next(ids.Length)];
            private Vector2 GetPosition(Random random) => new(random.Next(-50, 50), random.Next(-50, 50));

            private CompactLab<WorldModel> Operation(string id, Action<WorldModel, Random> action) => new(id,
                actor: m => action(m, new Random(m.Step++)), asserter: m => m.Scene.AssertSame());
        }


        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
#if UNITY_2022_3_OR_NEWER
        // Unity ends an async test after three minutes otherwise.
        [Timeout(1800000)]
#endif
        public async Task RandomEdits(int seed)
        {
            using var project = new WorldProject();
            await RandomContinuousTest.RunAsync(project, seed);
        }
    }
}
