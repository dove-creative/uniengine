using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.GeoSystem.World;
using BlackThunder.UniEngine.Objects;
using NUnit.Framework;
using Clip = BlackThunder.GeoSystem.RouteSystem.Planar.Clip;
using ControlHandle = BlackThunder.GeoSystem.Geometry.Planar.ControlHandle;
using Hold = BlackThunder.GeoSystem.RouteSystem.Planar.Hold;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Route = BlackThunder.GeoSystem.RouteSystem.Planar.Route;
using SegmentPin = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentPin;
using SegmentView = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentView;
using Solid = BlackThunder.GeoSystem.Geometry.Solid;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemWorld")]
    public class GeoEditTests
    {
        private GeoWorldScene _scene;

        [SetUp]
        public void SetUp() => _scene = new GeoWorldScene();

        [TearDown]
        public void TearDown() => _scene.Dispose();

        // Converters --------------------
        // One object of every Kind, or of a Kind with more than one form, together with what it needs.
        internal static IEnumerable<TestCaseData> Kinds()
        {
            yield return Case(GeoKinds.NavNode, () => new NavNode());
            yield return Case(GeoKinds.PlanarNode, () => new Node(new Vector2(1, 2)));
            yield return Case(GeoKinds.SolidNode, () => new Solid.Node(new Vector3(1, 2, 3)));
            yield return Case(GeoKinds.PlanarHold, () => new Hold(), "Unanchored");
            yield return Case(GeoKinds.PlanarHold, () =>
            {
                var hold = new Hold();
                hold.MoveTo(new Node(new Vector2(3, 4)));
                return hold;
            }, "Node");
            yield return Case(GeoKinds.PlanarHold, () =>
            {
                var hold = new Hold();
                hold.MoveTo(Line(), new Location(0.25f, LocationKind.Rate, false));
                return hold;
            }, "Segment");

            yield return Case(GeoKinds.NavSegment, () => new NavSegment(new NavNode(), new NavNode(), 7)
            {
                TraversalOptions = TraversalOptions.Backward, CostPerUnit = 0.5f,
            });
            yield return Case(GeoKinds.PlanarSegment, () => new Segment(), "Isolated");
            yield return Case(GeoKinds.PlanarSegment, () => Line());
            yield return Case(GeoKinds.SolidSegment,
                () => new Solid.Segment(new Solid.Node(), new Solid.Node(new Vector3(1, 2, 2)))
                {
                    Up = Vector3.UnitZ, Epsilon = 0.01f,
                });
            yield return Case(GeoKinds.PlanarSegment,
                () => Curve(new QuadraticBezierShaper(), new Vector2(2, 3)), "Quadratic");
            yield return Case(GeoKinds.PlanarSegment,
                () => Curve(new CubicBezierShaper(), new Vector2(2, 3), new Vector2(6, 3)), "Cubic");
            yield return Case(GeoKinds.PlanarSegment, () => Offset(Line(), 2f), "Offset");
            yield return Case(GeoKinds.PlanarSegment, () =>
            {
                var shaper = new JoinShaper(Line(), ConnectionSide.To, Line(20, 9), ConnectionSide.From);
                return new Segment(new Node(new Vector2(8, 0)), new Node(new Vector2(20, 9)), shaper.CreateEntry());
            }, "Join");

            yield return Case(GeoKinds.PlanarRoute, () => new Route(), "Isolated");
            yield return Case(GeoKinds.PlanarRoute, () =>
            {
                var route = new Route();
                route.ConnectNode(ConnectionSide.To, new Node(new Vector2(2, 2)));
                return route;
            }, "End");
            yield return Case(GeoKinds.PlanarRoute, () => Route(out _), "Clip");
            yield return Case(GeoKinds.PlanarHandle, () => new ControlHandle(new Vector2(1, 2)));
            yield return Case(GeoKinds.SolidHandle, () => new ControlHandle<Vector3>(new Vector3(1, 2, 3)));

            yield return Case(GeoKinds.Path, () =>
            {
                var line = Line();
                var next = new Segment(new Node(new Vector2(8, 8)), line.To);
                return new BlackThunder.GeoSystem.Navigation.Path(line.From, new[]
                {
                    new BlackThunder.GeoSystem.Navigation.Arrow(line, line.To),
                    new BlackThunder.GeoSystem.Navigation.Arrow(next, next.From),
                });
            });
            yield return Case(GeoKinds.PlanarTracer, () => new Tracer<Vector2, float>(), "NoPose");
            yield return Case(GeoKinds.PlanarTracer, () =>
            {
                var tracer = new Tracer<Vector2, float>();
                tracer.SetTransform(new Vector2(5, 6), 70);
                return tracer;
            }, "Derailed");
            yield return Case(GeoKinds.PlanarTracer, () =>
            {
                var tracer = new Tracer<Vector2, float>();
                tracer.PlaceOnSegment(Line(), new Location(2, isForward: false));
                return tracer;
            }, "Rolling");
            foreach (LocationBasis basis in Enum.GetValues(typeof(LocationBasis)))
                yield return Case(GeoKinds.PlanarTracer, () =>
                {
                    var tracer = new Tracer<Vector2, float>();
                    tracer.Wheel.MoveFailureOption = MoveFailureOption.TrackingFailure;
                    tracer.Wheel.ReservedRoutes.Enqueue(2);
                    tracer.Wheel.ReservedRoutes.Enqueue(0);
                    tracer.PlaceOnRoute(Route(out _), new Location(9), basis);
                    return tracer;
                }, basis.ToString());

            TestCaseData Case(string kind, Func<object> create, string form = null) =>
                new TestCaseData(kind, create).SetName(form == null ? $"{{m}}({kind})" : $"{{m}}({kind}.{form})");
        }

        [TestCaseSource(nameof(Kinds))]
        public void AnUneditedObjectWritesWhatItWasReadFrom(string kind, Func<object> create)
        {
            var id = _scene.Write(create())[0];
            Assert.That(_scene.World.TryGetKind(id, out _, out var written), Is.True);
            Assert.That(written, Is.EqualTo(kind));
            var before = _scene.GetAll();
            _scene.Changes.Clear();

            foreach (var ids in new[] { new[] { id }, before.Keys.Where(CanOpen).ToArray() })
            {
                var edit = _scene.Adaptor.Open(ids);
                Assert.That(edit.Get<object>(id).GetType(), Is.EqualTo(create().GetType()));
                Assert.That(edit.Apply(), Is.Empty);
                AssertSame(_scene.GetAll(), before);
                Assert.That(_scene.Changes, Is.Empty);
            }

            bool CanOpen(ulong each) => before[each].Entity != GeoEntity.ShaperEntry;
        }

        [Test]
        public void ObjectsAreWrittenWithTheirReferencesAsIds()
        {
            var route = Route(out var clip);
            var end = clip.To.Location;
            var hold = new Hold();
            hold.MoveTo((Segment)route.Views[0].Source, new Location(2));
            var ids = _scene.Write(route, hold, route.Views[0].Source, route.From);

            var line = _scene.Get<SegmentData>(ids[2]);
            var data = _scene.Get<SegmentData>(ids[0]);
            Assert.That(line.From, Is.EqualTo(ids[3]));
            Assert.That(line.Length, Is.EqualTo(8));
            Assert.That(data.From, Is.EqualTo(ids[3]));
            Assert.That(data.To, Is.Zero, "The end of a clip is no Node of the network.");
            Assert.That(data.Length, Is.EqualTo(13).Within(1e-4));
            Assert.That(data.Views.Value[0], Is.EqualTo(new ViewData(ids[2], true)));
            Assert.That(data.Views.Value[1].IsClip, Is.True);
            Assert.That(data.Views.Value[1].To, Is.EqualTo(end));
            Assert.That(_scene.Get<NodeData>(ids[1]).Pin, Is.EqualTo(new PinData(ids[2], new Location(2))));
            Assert.That(_scene.Get<NodeData>(ids[1]).PlanarPosition, Is.EqualTo(new Vector2(2, 0)));
            Assert.That(_scene.Get<NodeData>(ids[3]).Segments, Is.EqualTo(new[] { ids[2] }));
        }

        [Test]
        public void WhatTheWorldCannotKeepIsAnError()
        {
            var edit = _scene.Adaptor.Open();
            Assert.Throws<NotSupportedException>(() => edit.Include(new object()));
            Assert.Throws<NotSupportedException>(() => edit.Include(new Clip()));

            var line = Line();
            var hold = new Hold();
            hold.MoveTo(line, new Location(2));
            _ = new Segment((INode)hold.Anchor, new Node());
            edit.Include(hold);
            Assert.Throws<NotSupportedException>(() => edit.Apply());

            Assert.That(edit.IsOpen, Is.True);
            Assert.That(_scene.World.Count, Is.Zero);
            Assert.That(_scene.Changes, Is.Empty);
        }

        // Scope --------------------
        [Test]
        public void AnEditHoldsDependentsAndLocksInputs()
        {
            var (center, ends, lines) = AddJunction();
            var edit = _scene.Adaptor.Open(lines[0], lines[1]);

            Assert.That(edit.Objects, Has.Count.EqualTo(5));
            Assert.That(edit.TryGet<object>(lines[2], out _), Is.False);
            var node = edit.Get<Node>(center);
            Assert.That(node.IsLocked, Is.True);
            Assert.That(edit.Get<Segment>(lines[0]).IsLocked, Is.False);
            Assert.Throws<InvalidOperationException>(() => node.Position = Vector2.One);
            Assert.Throws<InvalidOperationException>(() => _ = new Segment(node, new Node()));
            Assert.Throws<InvalidOperationException>(() => edit.Delete(node));

            edit.Add(center);
            Assert.That(edit.Get<Node>(center), Is.SameAs(node));
            Assert.That(node.IsLocked, Is.False);
            Assert.That(node.Segments.Select(GetId), Is.EqualTo(lines), "The Segments keep their order.");
            Assert.That(edit.Get<Segment>(lines[2]).IsLocked, Is.False);
            Assert.That(edit.Get<Node>(ends[2]).IsLocked, Is.True);

            node.Position = new Vector2(0, 1);
            edit.Apply();
            Assert.That(_scene.Get<NodeData>(center).PlanarPosition, Is.EqualTo(new Vector2(0, 1)));
            Assert.That(_scene.Get<NodeData>(center).Segments, Is.EqualTo(lines));
            Assert.That(_scene.Get<SegmentData>(lines[2]).Length, Is.EqualTo(11));
            Assert.That(_scene.Changes[^1].Changed, Is.EqualTo(lines.Append(center).OrderBy(id => id)));

            ulong GetId(object target) => edit.TryGetId(target, out var id) ? id : 0;
        }

        [Test]
        public void DependentsAreFollowedToTheEnd()
        {
            var (source, beside, next, route, hold) = Create();
            var ids = _scene.Write(
                source, source.ShaperEntry.Handles[0], beside, beside.To, next, next.To, route, hold);

            // Handle -> source -> Shaper -> beside -> its moved Nodes -> next -> route -> hold.
            var edit = _scene.Adaptor.Open(ids[1]);
            foreach (var id in new[] { ids[0], ids[2], ids[3], ids[4], ids[6], ids[7] })
                Assert.That(((IGeoLockable)edit.Get<object>(id)).IsLocked, Is.False);
            Assert.That(edit.Get<Node>(ids[5]).IsLocked, Is.True);

            edit.Get<ControlHandle>(ids[1]).Position = new Vector2(4, 8);
            edit.Apply();

            // The same objects without a world between.
            (source, beside, next, route, hold) = Create();
            source.ShaperEntry.Handles[0].Position = new Vector2(4, 8);
            Assert.That(_scene.Get<NodeData>(ids[3]).PlanarPosition, Is.EqualTo(beside.To.Position));
            Assert.That(_scene.Get<SegmentData>(ids[2]).Hinges, Is.EqualTo(beside.Hinges));
            Assert.That(_scene.Get<SegmentData>(ids[4]).Length, Is.EqualTo(next.Length));
            Assert.That(_scene.Get<SegmentData>(ids[6]).Length, Is.EqualTo(route.Length));
            Assert.That(_scene.Get<NodeData>(ids[7]).PlanarPosition, Is.EqualTo(hold.Position));

            (Segment, Segment, Segment, Route, Hold) Create()
            {
                var curve = Curve(new QuadraticBezierShaper(), new Vector2(4, 4));
                var offset = Offset(curve, 2f);
                var line = new Segment(offset.To, new Node(new Vector2(20, 20)));
                var way = new Route();
                way.Append(new SegmentView(line));
                var pinned = new Hold();
                pinned.MoveTo(way, new Location(1));
                return (curve, offset, line, way, pinned);
            }
        }

        [Test]
        public void InputsAreLockedWithTheirParts()
        {
            var route = Route(out _);
            var hold = new Hold();
            hold.MoveTo(route, new Location(1));
            var end = new Node(new Vector2(0, 9));
            var ids = _scene.Write(route, hold, new Segment(hold, end));

            using var edit = _scene.Adaptor.Open(ids[2]);
            var pinned = edit.Get<Hold>(ids[1]);
            var clip = (Clip)edit.Get<Route>(ids[0]).Views[1].Source;
            Assert.That(pinned.IsLocked, Is.True);
            Assert.Throws<InvalidOperationException>(() => ((SegmentPin)pinned.Anchor).Location = default);
            Assert.Throws<InvalidOperationException>(() => clip.From.Location = default);
            Assert.Throws<InvalidOperationException>(clip.Dispose);
            Assert.Throws<InvalidOperationException>(edit.Get<Route>(ids[0]).Clear);
        }

        [Test]
        public void OnlyExistingEntitiesOfTheNetworkCanBeOpened()
        {
            var (_, _, lines) = AddJunction();
            var curve = _scene.Write(Curve(new QuadraticBezierShaper(), Vector2.One))[0];
            var entries = new List<ulong>();
            _scene.World.CollectIds(GeoEntity.ShaperEntry, entries);
            var group = _scene.Adaptor.CreateGroup(lines);

            Assert.Throws<ArgumentException>(() => _scene.Adaptor.Open(999));
            Assert.Throws<ArgumentException>(() => _scene.Adaptor.Open(group));
            Assert.Throws<ArgumentException>(() => _scene.Adaptor.Open(entries[0]));
            Assert.That(_scene.Adaptor.OpenEdits, Is.Empty);
            Assert.DoesNotThrow(() => _scene.Adaptor.Open(lines.Append(curve).ToArray()));
        }

        // Several edits --------------------
        [Test]
        public void EditsCannotOverlap()
        {
            var (center, ends, lines) = AddJunction();
            var first = _scene.Adaptor.Open(lines[0]);
            var second = _scene.Adaptor.Open(lines[1]);

            Assert.Throws<InvalidOperationException>(() => _scene.Adaptor.Open(lines[0]));
            Assert.Throws<InvalidOperationException>(() => _scene.Adaptor.Open(center));
            Assert.Throws<InvalidOperationException>(() => second.Add(ends[0]), "The first edit reads this Node.");
            Assert.Throws<InvalidOperationException>(() => _scene.Adaptor.Move(new[] { ends[0] }, Vector2.One));
            Assert.That(second.TryGet<object>(ends[0], out _), Is.False);
            Assert.That(second.Get<Node>(center).IsLocked, Is.True, "A failed Add changes nothing.");

            first.Cancel();
            second.Add(ends[0]);
            Assert.That(second.Get<Segment>(lines[0]).IsLocked, Is.False);
            second.Cancel();
            Assert.That(_scene.Adaptor.OpenEdits, Is.Empty);
            Assert.DoesNotThrow(() => _scene.Adaptor.Move(new[] { center }, Vector2.One));
        }

        [Test]
        public void AnObjectOfAnotherEditIsAnError()
        {
            var (_, ends, _) = AddJunction();
            var lone = _scene.AddNode(50, 50);
            var first = _scene.Adaptor.Open(ends[0]);
            var second = _scene.Adaptor.Open(lone);
            var line = new Segment(first.Get<Node>(ends[0]), second.Get<Node>(lone));

            var before = _scene.GetAll();
            Assert.Throws<InvalidOperationException>(() => second.Apply());
            AssertSame(_scene.GetAll(), before);

            line.Dispose();
            Assert.DoesNotThrow(() => second.Apply());
        }

        // Apply --------------------
        [Test]
        public void NewObjectsGetIdsWhenTheyAreWritten()
        {
            var (center, _, lines) = AddJunction();
            var edit = _scene.Adaptor.Open(center);
            var far = new Node(new Vector2(5, 5));
            var line = new Segment(edit.Get<Node>(center), far);
            var lone = new Node(new Vector2(9, 9));
            _ = new Node(new Vector2(7, 7));
            edit.Include(lone);
            Assert.That(edit.TryGetId(line, out _), Is.False);

            var ids = edit.Apply();
            Assert.That(ids.Keys, Is.EquivalentTo(new object[] { line, far, lone }),
                "Nothing points to the other Node.");
            Assert.That(_scene.Get<NodeData>(center).Segments, Is.EqualTo(lines.Append(ids[line])));
            Assert.That(_scene.Get<NodeData>(ids[lone]).PlanarPosition, Is.EqualTo(new Vector2(9, 9)));
            Assert.That(_scene.Changes[^1].Created, Is.EqualTo(ids.Values.OrderBy(id => id)));
        }

        [Test]
        public void TheObjectsEndWithTheEdit()
        {
            var (center, _, lines) = AddJunction();
            foreach (var isApplied in new[] { true, false })
            {
                var edit = _scene.Adaptor.Open(center);
                var objects = edit.Objects.Cast<Core.ILifecycleSubject>().ToArray();
                edit.Get<Node>(center).Position += Vector2.One;
                var before = _scene.GetAll();
                if (isApplied) edit.Apply();
                else edit.Cancel();

                Assert.That(objects.All(each => each.IsDisposed), Is.True);
                Assert.That(edit.IsOpen, Is.False);
                Assert.That(edit.Objects, Is.Empty);
                Assert.That(_scene.World.IsCheckedOut(lines[0]), Is.False);
                Assert.Throws<InvalidOperationException>(() => edit.Apply());
                Assert.Throws<InvalidOperationException>(edit.Cancel);
                Assert.Throws<InvalidOperationException>(() => edit.Add(center));
                Assert.DoesNotThrow(edit.Dispose);
                if (!isApplied) AssertSame(_scene.GetAll(), before);
            }
        }

        [Test]
        public void AFailedApplyWritesNothingAndLeavesTheEditOpen()
        {
            var curve = Curve(new QuadraticBezierShaper(), new Vector2(4, 4));
            var ids = _scene.Write(curve, curve.From, curve.ShaperEntry.Handles[0]);
            var before = _scene.GetAll();
            _scene.Changes.Clear();

            var edit = _scene.Adaptor.Open(ids);
            var segment = edit.Get<Segment>(ids[0]);
            edit.Get<Node>(ids[1]).Position = new Vector2(-5, 0);
            edit.Get<ControlHandle>(ids[2]).Dispose();
            Assert.Throws<InvalidOperationException>(() => edit.Apply());

            AssertSame(_scene.GetAll(), before);
            Assert.That(_scene.Changes, Is.Empty);
            Assert.That(edit.IsOpen, Is.True);

            segment.ShaperEntry.Handles[0] = new ControlHandle(new Vector2(4, 8));
            var created = edit.Apply();
            Assert.That(_scene.Get<GeoData>(ids[2]), Is.Null);
            Assert.That(_scene.GetEntry(ids[0]).Handles, Is.EqualTo(created.Values));
            Assert.That(_scene.Changes, Has.Count.EqualTo(1));
        }

        [Test]
        public void AListenerFindsTheEditEnded()
        {
            var (center, _, _) = AddJunction();
            var edit = _scene.Adaptor.Open(center);
            edit.Get<Node>(center).Position = Vector2.One;
            var isOpen = true;
            _scene.World.EventHub.Connect(new object()).OnUpdated(_ =>
            {
                isOpen = edit.IsOpen;
                _scene.Adaptor.Open(center).Cancel();
            });

            edit.Apply();
            Assert.That(isOpen, Is.False);
        }

        [Test]
        public void AFailingListenerLeavesTheChangeWrittenAndTheEditEnded()
        {
            var (center, _, _) = AddJunction();
            var edit = _scene.Adaptor.Open(center);
            edit.Get<Node>(center).Position = Vector2.One;
            var listener = new object();
            _scene.World.EventHub.Connect(listener).OnUpdated(_ => throw new InvalidOperationException("Listener"));

            Assert.That(() => edit.Apply(), Throws.Exception);
            Assert.That(edit.IsOpen, Is.False);
            Assert.That(_scene.World.IsCheckedOut(center), Is.False);
            Assert.That(_scene.World.TryGet<NodeData>(center, out var node), Is.True);
            Assert.That(node.PlanarPosition, Is.EqualTo(Vector2.One));
        }

        [Test]
        public void AFailingDisposalLeavesTheChangeWrittenAndTheEditEnded()
        {
            var (center, _, _) = AddJunction();
            var edit = _scene.Adaptor.Open(center);
            var node = edit.Get<Node>(center);
            node.Position = Vector2.One;
            var listener = new object();
            node.EventHub.Connect(listener).OnDisposed(() => throw new InvalidOperationException("Listener"));
            var changes = new List<GeoWorldChange>();
            _scene.World.EventHub.Connect(changes).OnUpdated(changes.Add);

            Assert.That(() => edit.Apply(), Throws.Exception);
            Assert.That(edit.IsOpen, Is.False);
            Assert.That(_scene.World.IsCheckedOut(center), Is.False);
            Assert.That(_scene.World.TryGet<NodeData>(center, out var data), Is.True);
            Assert.That(data.PlanarPosition, Is.EqualTo(Vector2.One));
            Assert.That(changes, Has.Count.EqualTo(1));
        }

        [Test]
        public void AHoldThatLostItsPlaceStaysWhereItWas()
        {
            var anchor = Line(0, 5);
            var hold = new Hold();
            hold.MoveTo(anchor, new Location(3));
            var line = new Segment(hold, new Node(new Vector2(3, 0)));
            var ids = _scene.Write(hold, line, anchor.To);

            // The anchor is open without its end, so the pin has no place on it any more.
            var edit = _scene.Adaptor.Open(ids[2]);
            edit.Get<Node>(ids[2]).Dispose();
            edit.Apply();
            var before = _scene.GetAll();
            Assert.That(_scene.Get<NodeData>(ids[0]).PlanarPosition, Is.EqualTo(new Vector2(3, 5)));
            Assert.That(_scene.Get<SegmentData>(ids[1]).Length, Is.EqualTo(5));

            edit = _scene.Adaptor.Open(ids[0]);
            Assert.That(edit.Get<Hold>(ids[0]).Position, Is.EqualTo(new Vector2(3, 5)));
            Assert.That(edit.Get<Segment>(ids[1]).Length, Is.EqualTo(5));
            edit.Apply();
            AssertSame(_scene.GetAll(), before);
        }

        // Deletion --------------------
        [Test]
        public void DisposedObjectsAreDeletedWithAllThatCannotBeWithoutThem()
        {
            var line = Line();
            var next = new Segment(line.To, new Node(new Vector2(8, 8)));
            var route = new Route();
            route.Append(new SegmentView(line));
            route.Append(new SegmentView(next));
            var hold = new Hold();
            hold.MoveTo(line, new Location(1));
            var ids = _scene.Write(line, line.From, line.To, next, route, hold);

            var edit = _scene.Adaptor.Open(ids[0], ids[1], ids[2]);
            edit.Get<Segment>(ids[0]).Dispose();
            edit.Apply();

            Assert.That(_scene.Get<GeoData>(ids[0]), Is.Null);
            Assert.That(_scene.Get<GeoData>(ids[4]), Is.Null, "The Route ends with a Segment of it.");
            Assert.That(_scene.Get<GeoData>(ids[5]), Is.Null, "The Hold ends with its anchor.");
            Assert.That(_scene.Get<NodeData>(ids[1]).Segments, Is.Empty);
            Assert.That(_scene.Get<NodeData>(ids[2]).Segments, Is.EqualTo(new[] { ids[3] }));
            Assert.That(_scene.Changes[^1].Deleted, Is.EqualTo(new[] { ids[0], ids[4], ids[5] }.OrderBy(id => id)));
        }

        [Test]
        public void ShapersAndHandlesGoWithTheLastSegmentThatUsesThem()
        {
            var shaper = new QuadraticBezierShaper();
            var handle = new ControlHandle(new Vector2(4, 4));
            var (first, second) = (Create(), Create());
            var ids = _scene.Write(first, second, shaper, handle);

            Change(ids[0], segment => segment.ShaperEntry.Handles.Clear());
            Assert.That(_scene.Get<GeoData>(ids[3]), Is.Not.Null);
            Change(ids[0], segment => segment.ShaperEntry = new CubicBezierShaper().CreateEntry());
            Assert.That(_scene.Get<GeoData>(ids[2]), Is.Not.Null);

            // Both are listed in a group, which is not a use of them.
            var group = _scene.Adaptor.CreateGroup(ids);
            var cubic = _scene.GetEntry(ids[0]).Shaper;
            Change(ids[1], _ => { }, second: true);
            Assert.That(_scene.Get<GeoData>(ids[2]), Is.Null);
            Assert.That(_scene.Get<GeoData>(ids[3]), Is.Null);
            Assert.That(_scene.Get<GeoData>(cubic), Is.Not.Null);
            Assert.That(_scene.Get<GroupData>(group).Shapers, Is.Empty);
            Assert.That(_scene.Get<GroupData>(group).Handles, Is.Empty);
            Assert.That(_scene.Get<GroupData>(group).Segments, Is.EqualTo(new[] { (ids[0], 0) }));

            // A straight line has neither.
            Change(ids[0], segment => segment.ShaperEntry = null);
            Assert.That(_scene.Get<GeoData>(cubic), Is.Null);
            Assert.That(_scene.GetAll().Values.OfType<ShaperEntryData>(), Is.Empty);
            Assert.That(_scene.Get<SegmentData>(ids[0]).Hinges, Is.Null);

            Segment Create()
            {
                var segment = new Segment(new Node(), new Node(new Vector2(8, 0)), shaper.CreateEntry());
                segment.ShaperEntry.Handles.Add(handle);
                return segment;
            }

            void Change(ulong id, Action<Segment> change, bool second = false)
            {
                var data = _scene.Get<SegmentData>(id);
                var edit = _scene.Adaptor.Open(id, data.From, data.To);
                if (second) edit.Get<Segment>(id).Dispose();
                else change(edit.Get<Segment>(id));
                edit.Apply();
            }
        }

        [Test]
        public void AStraightSegmentGetsItsHingesWithAnEntry()
        {
            var ids = _scene.Write(Line());
            Assert.That(_scene.Get<SegmentData>(ids[0]).Hinges, Is.Null);
            Assert.That(_scene.GetAll().Values.Select(data => data.Entity), Is.EquivalentTo(
                new[] { GeoEntity.Node, GeoEntity.Node, GeoEntity.Segment }));

            var edit = _scene.Adaptor.Open(ids[0]);
            var entry = new QuadraticBezierShaper().CreateEntry();
            entry.Handles.Add(new ControlHandle(new Vector2(4, 4)));
            var segment = edit.Get<Segment>(ids[0]);
            segment.ShaperEntry = entry;
            var hinges = segment.Hinges.ToArray();
            edit.Apply();

            Assert.That(_scene.Get<SegmentData>(ids[0]).Hinges, Is.EqualTo(hinges));
            Assert.That(_scene.GetEntry(ids[0]).Handles.Count, Is.EqualTo(1));
            Assert.That(_scene.Get<ShaperData>(_scene.GetEntry(ids[0]).Shaper), Is.Not.Null);
        }

        // There is no shaper for solid segments to store yet.
        [Test]
        public void ASolidSegmentCannotBeWrittenWithAnEntry()
        {
            var segment = new Solid.Segment(new Solid.Node(), new Solid.Node(Vector3.UnitX));
            segment.ShaperEntry = new SolidShaper().CreateEntry();
            Assert.Throws<NotSupportedException>(() => _scene.Write(segment));
            Assert.That(_scene.GetAll(), Is.Empty);
        }

        [Test]
        public void AnUnusedShaperStaysWhenItIsIncluded()
        {
            var curve = Curve(new QuadraticBezierShaper(), new Vector2(4, 4));
            var ids = _scene.Write(curve, curve.ShaperEntry.Shaper);
            var edit = _scene.Adaptor.Open(ids[0]);
            edit.Include(edit.Get<QuadraticBezierShaper>(ids[1]));
            edit.Get<Segment>(ids[0]).ShaperEntry = null;
            edit.Apply();

            Assert.That(_scene.Get<ShaperData>(ids[1]), Is.Not.Null);
        }

        [Test]
        public void ObjectsThatCannotBeDisposedAreDeletedByTheEdit()
        {
            var tracer = new Tracer<Vector2, float>();
            var line = Line();
            var path = new BlackThunder.GeoSystem.Navigation.Path(
                line.From, new[] { new BlackThunder.GeoSystem.Navigation.Arrow(line, line.To) });
            var ids = _scene.Write(tracer, path, line);

            var edit = _scene.Adaptor.Open(ids[0], ids[1]);
            edit.Delete(edit.Get<object>(ids[0]));
            edit.Delete(edit.Get<object>(ids[1]));
            edit.Apply();
            Assert.That(_scene.Get<GeoData>(ids[0]), Is.Null);
            Assert.That(_scene.Get<GeoData>(ids[1]), Is.Null);
            Assert.That(_scene.Get<GeoData>(ids[2]), Is.Not.Null);
        }

        // Others outside of the edit --------------------
        [Test]
        public void GroupsAndPathsOutsideFollowADeletion()
        {
            var (center, ends, lines) = AddJunction();
            var edit = _scene.Adaptor.Open(lines[0], lines[1]);
            var first = edit.Get<Segment>(lines[0]);
            var second = edit.Get<Segment>(lines[1]);
            var path = new BlackThunder.GeoSystem.Navigation.Path(second.From, new[]
            {
                new BlackThunder.GeoSystem.Navigation.Arrow(second, second.To),
            });
            var both = new BlackThunder.GeoSystem.Navigation.Path(first.To, new[]
            {
                new BlackThunder.GeoSystem.Navigation.Arrow(first, first.From),
                new BlackThunder.GeoSystem.Navigation.Arrow(second, second.To),
            });
            edit.Include(path);
            edit.Include(both);
            var paths = edit.Apply();
            var inner = _scene.Adaptor.CreateGroup(lines);
            var outer = _scene.Adaptor.CreateGroup(inner, paths[path], paths[both], ends[0]);

            edit = _scene.Adaptor.Open(center, ends[0]);
            edit.Get<Segment>(lines[0]).Dispose();
            edit.Get<Node>(ends[0]).Dispose();
            edit.Apply();

            Assert.That(_scene.Get<PathData>(paths[path]), Is.Not.Null);
            Assert.That(_scene.Get<PathData>(paths[both]), Is.Null);
            Assert.That(_scene.Get<GroupData>(inner).Segments, Is.EqualTo(new[] { (lines[1], 1), (lines[2], 2) }));
            Assert.That(_scene.Get<GroupData>(outer).Paths, Is.EqualTo(new[] { (paths[path], 0) }));
            Assert.That(_scene.Get<GroupData>(outer).Nodes, Is.Empty);
            Assert.That(_scene.Changes[^1].Deleted, Is.EqualTo(
                new[] { lines[0], ends[0], paths[both] }.OrderBy(id => id)));

            // A Path also goes when its Segments do not meet any more.
            edit = _scene.Adaptor.Open(center);
            edit.Get<Segment>(lines[1]).DisconnectNode(ConnectionSide.From);
            edit.Apply();
            Assert.That(_scene.Get<PathData>(paths[path]), Is.Null);
        }

        [Test]
        public void TracersOutsideDerailWhenTheirPlaceIsGone()
        {
            var ids = AddTracers(out var line, out var end, out var route);
            var poses = ids.Select(id => _scene.Get<TracerData>(id).Transform).ToArray();

            // The line gets shorter than the places on it.
            var edit = _scene.Adaptor.Open(end);
            edit.Get<Node>(end).Position = new Vector2(1, 0);
            edit.Apply();

            foreach (var (id, pose) in ids.Zip(poses, (id, pose) => (id, pose)))
            {
                var tracer = _scene.Get<TracerData>(id);
                Assert.That((tracer.Route, tracer.Segment, tracer.Location), Is.EqualTo((0UL, 0UL, default(Location))));
                Assert.That(tracer.Transform, Is.EqualTo(pose));
            }

            Assert.That(_scene.Get<SegmentData>(route), Is.Not.Null);
            Assert.That(_scene.Get<SegmentData>(line).Length, Is.EqualTo(1));
        }

        [Test]
        public void TracersOutsideStayOnTheirMovedTracks()
        {
            var ids = AddTracers(out _, out var end, out _);
            var edit = _scene.Adaptor.Open(end);
            edit.Get<Node>(end).Position = new Vector2(0, 20);
            edit.Apply();

            foreach (var id in ids)
            {
                var pose = _scene.Get<TracerData>(id).Transform.Value;
                Assert.That(pose.Position.Y, Is.EqualTo(3).Within(1e-5));
                Assert.That(pose.Rotation, Is.EqualTo(90).Within(1e-4));
            }
        }

        [Test]
        public void ATracerKeepsItsPlaceOnTheSegmentWhenTheRouteChangesBeforeIt()
        {
            var first = Line();
            var second = new Segment(first.To, new Node(new Vector2(18, 0)));
            var route = new Route();
            route.Append(new SegmentView(first));
            route.Append(new SegmentView(second));
            var tracers = Enum.GetValues(typeof(LocationBasis)).Cast<LocationBasis>().Select(basis =>
            {
                var tracer = new Tracer<Vector2, float>();
                tracer.PlaceOnRoute(route, new Location(10), basis);
                return tracer;
            }).ToArray();
            var ids = _scene.Write(tracers[0], tracers[1], route, first.From, second);

            var edit = _scene.Adaptor.Open(ids[3]);
            edit.Get<Node>(ids[3]).Position = new Vector2(-2, 0);
            edit.Apply();
            Assert.That(_scene.Get<TracerData>(ids[0]).Location, Is.EqualTo(new Location(10)));
            Assert.That(_scene.Get<TracerData>(ids[0]).Transform.Value.Position, Is.EqualTo(new Vector2(8, 0)));
            Assert.That(_scene.Get<TracerData>(ids[1]).Location, Is.EqualTo(new Location(12)));
            Assert.That(_scene.Get<TracerData>(ids[1]).Transform.Value.Position, Is.EqualTo(new Vector2(10, 0)));

            // Without the Route only the one that measures along the Segment stays there.
            edit = _scene.Adaptor.Open(ids[2]);
            edit.Get<Route>(ids[2]).Dispose();
            edit.Apply();
            Assert.That(_scene.Get<TracerData>(ids[0]).Segment, Is.Zero);
            var rolling = _scene.Get<TracerData>(ids[1]);
            Assert.That((rolling.Route, rolling.Segment, rolling.Location), Is.EqualTo((0UL, ids[4], new Location(2))));
        }

        // User Kinds --------------------
        private class SolidShaper : IShaper<Vector3>
        {
            public bool TryShape(
                Vector3 from,
                Vector3 to,
                IReadOnlyDictionary<string, float> values,
                IReadOnlyList<Vector3> handles,
                ICollection<Vector3> positions)
            {
                foreach (var position in new[] { from, Vector3.UnitZ, to }) positions.Add(position);
                return true;
            }
        }

        private class Freehand : Shaper
        {
            public List<Vector2> Points { get; } = new();
            public IReadOnlySegment<Vector2, float> Guide { get; set; }
            protected override int RequiredHandleCount => 0;

            protected override bool TryCreatePositions(Vector2 from, Vector2 to, IReadOnlyList<Vector2> handles,
                float targetLength, List<Vector2> positions)
            {
                positions.AddRange(Points.Append(to));
                return true;
            }
        }

        private class FreehandConverter : ShaperConverter<Freehand>
        {
            public override bool HasOwnReferences => true;


            public FreehandConverter() : base("User.Freehand", () => new Freehand()) { }

            protected override Freehand Create(GeoObjectReader reader, ulong id, ShaperData data)
            {
                var shaper = base.Create(reader, id, data);
                if (reader.World.TryGetExtraBuffer<Vector2>(id, out var points)) shaper.Points.AddRange(points);
                if (reader.World.TryGetExtra<ulong>(id, out var guide))
                    shaper.Guide = reader.Get<IReadOnlySegment<Vector2, float>>(guide);
                return shaper;
            }

            protected override ShaperData Write(GeoObjectWriter writer, ulong id, Freehand shaper)
            {
                writer.SetExtraBuffer(id, shaper.Points);
                writer.SetExtra(id, writer.GetId(shaper.Guide));
                return base.Write(writer, id, shaper);
            }

            public override void CollectReferences(IGeoEcsWorld world, ulong id, ICollection<ulong> references)
            {
                if (world.TryGetExtra<ulong>(id, out var guide)) references.Add(guide);
            }
        }

        [Test]
        public void AUserKindKeepsDataAndReferencesOfItsOwn()
        {
            Assert.Throws<NotSupportedException>(() => _scene.Write(new Freehand()));
            _scene.Adaptor.AddConverter(new FreehandConverter());
            Assert.Throws<ArgumentException>(() => _scene.Adaptor.AddConverter(new FreehandConverter()));

            var shaper = new Freehand { Guide = Line() };
            shaper.Points.AddRange(new[] { new Vector2(1, 3), new Vector2(5, 3) });
            var segment = new Segment(new Node(), new Node(new Vector2(8, 0)), shaper.CreateEntry());
            var hinges = segment.Hinges.ToArray();
            var ids = _scene.Write(segment, shaper, shaper.Guide);
            Assert.That(_scene.World.TryGetExtraBuffer<Vector2>(ids[1], out var points), Is.True);
            Assert.That(points, Is.EqualTo(shaper.Points));
            Assert.That(_scene.Get<SegmentData>(ids[0]).Hinges.Value.Count, Is.EqualTo(4));

            // The guide brings the Shaper that points to it, and the Segment that this one shapes.
            var edit = _scene.Adaptor.Open(ids[2]);
            Assert.That(edit.Get<Segment>(ids[0]).IsLocked, Is.False);
            Assert.That(edit.Get<Freehand>(ids[1]).Guide, Is.SameAs(edit.Get<Segment>(ids[2])));
            Assert.That(edit.Get<Segment>(ids[0]).Hinges, Is.EqualTo(hinges));
            edit.Get<Freehand>(ids[1]).Points.RemoveAt(0);
            edit.Apply();
            Assert.That(_scene.World.TryGetExtraBuffer(ids[1], out points), Is.True);
            Assert.That(points, Is.EqualTo(new[] { new Vector2(5, 3) }));
        }

        // Objects --------------------
        private static Segment Line(float x = 0f, float y = 0f) =>
            new(new Node(new Vector2(x, y)), new Node(new Vector2(x + 8, y)));

        private static Segment Curve(IShaper<Vector2> shaper, params Vector2[] handles)
        {
            var segment = new Segment(shaper.CreateEntry())
            {
                Epsilon = 0.0002f, TraversalOptions = TraversalOptions.Forward,
            };
            foreach (var handle in handles) segment.ShaperEntry.Handles.Add(new ControlHandle(handle));
            segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 2f;
            segment.ConnectNode(ConnectionSide.From, new Node());
            segment.ConnectNode(ConnectionSide.To, new Node(new Vector2(8, 0)));
            return segment;
        }

        private static Segment Offset(IReadOnlySegment<Vector2, float> source, float side)
        {
            var segment = new Segment(new Node(), new Node(), new OffsetShaper(source).CreateEntry());
            segment.ShaperEntry.Values[OffsetShaper.From] = 1f;
            segment.ShaperEntry.Values[OffsetShaper.To] = 6f;
            segment.ShaperEntry.Values[OffsetShaper.FromSide] = side;
            segment.ShaperEntry.Values[OffsetShaper.ToSide] = side + 1f;
            return segment;
        }

        // A line of 8 and 5 of another one, that is clipped.
        private static Route Route(out Clip clip)
        {
            var line = Line();
            var next = new Segment(line.To, new Node(new Vector2(8, 20)));
            clip = new Clip(new SegmentPin(next, new Location(0)), new SegmentPin(next, new Location(5)));
            var route = new Route { TraversalOptions = TraversalOptions.Forward, Epsilon = 0.0003f };
            route.Append(new SegmentView(line));
            route.Append(new SegmentView(clip));
            return route;
        }

        private (ulong Center, ulong[] Ends, ulong[] Lines) AddJunction()
        {
            var center = _scene.AddNode(0, 0);
            var ends = new[] { _scene.AddNode(-10, 0), _scene.AddNode(10, 0), _scene.AddNode(0, -10) };
            return (center, ends, ends.Select(end => _scene.AddLine(center, end)).ToArray());
        }

        // Three on the same line: two on a Route along it with either basis, and one on the line itself.
        private ulong[] AddTracers(out ulong lineId, out ulong endId, out ulong routeId)
        {
            var line = Line();
            var route = new Route();
            route.Append(new SegmentView(line));
            var tracers = new[] { new Tracer<Vector2, float>(), new(), new() };
            tracers[0].PlaceOnRoute(route, new Location(3));
            tracers[1].PlaceOnRoute(route, new Location(3), LocationBasis.Segment);
            tracers[2].PlaceOnSegment(line, new Location(3));

            var ids = _scene.Write(tracers[0], tracers[1], tracers[2], line, line.To, route);
            (lineId, endId, routeId) = (ids[3], ids[4], ids[5]);
            return ids.Take(3).ToArray();
        }

        private static void AssertSame(
            SortedDictionary<ulong, GeoData> actual, SortedDictionary<ulong, GeoData> expected)
        {
            Assert.That(actual.Keys, Is.EqualTo(expected.Keys));
            foreach (var (id, data) in expected) Assert.That(actual[id], Is.EqualTo(data), $"{id}: {data.Kind}");
        }
    }
}
