using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.GeoSystem.World;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using PlanarRoutes = BlackThunder.GeoSystem.RouteSystem.Planar;
using Solid = BlackThunder.GeoSystem.Geometry.Solid;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemWorld")]
    public class GeoEcsEditTests
    {
        private GeoWorldScene _scene;
        private GeoAdaptor Adaptor => _scene.Adaptor;

        [SetUp]
        public void SetUp() => _scene = new GeoWorldScene();

        [TearDown]
        public void TearDown() => _scene.Dispose();

        // Connections --------------------
        [Test]
        public void AStraightSegmentIsConnectedAsInTheDomain()
        {
            var (a, b, c) = (_scene.AddNode(0, 0), _scene.AddNode(3, 4), _scene.AddNode(0, 1));
            var line = _scene.Write(new Planar.Segment())[0];
            var other = _scene.AddLine(a, c);
            _scene.Changes.Clear();

            Adaptor.Connect(line, ConnectionSide.From, a);
            Assert.That(_scene.Get<SegmentData>(line).Length, Is.Zero);
            Adaptor.Connect(line, ConnectionSide.To, b);
            Assert.That(_scene.Get<SegmentData>(line).Length, Is.EqualTo(5));
            Assert.That(_scene.Get<NodeData>(a).Segments, Is.EqualTo(new[] { other, line }));
            Assert.That(_scene.Changes, Has.Count.EqualTo(2));
            AssertDomainAgrees();

            Adaptor.Disconnect(line, ConnectionSide.From);
            Adaptor.Disconnect(line, ConnectionSide.From);
            Assert.That(_scene.Get<SegmentData>(line).Length, Is.Zero);
            Assert.That(_scene.Get<NodeData>(a).Segments, Is.EqualTo(new[] { other }));
            Assert.That(_scene.Changes, Has.Count.EqualTo(3));
            AssertDomainAgrees();
        }

        [Test]
        public void OtherDimensionsAreConnectedInTheSameWay()
        {
            var ids = _scene.Write(
                new Solid.Segment(), new Solid.Node(), new Solid.Node(new Vector3(2, 3, 6)),
                new NavSegment(9), new NavNode(), new NavNode());
            Adaptor.Connect(ids[0], ConnectionSide.From, ids[1]);
            Adaptor.Connect(ids[0], ConnectionSide.To, ids[2]);
            Adaptor.Connect(ids[3], ConnectionSide.To, ids[4]);

            Assert.That(_scene.Get<SegmentData>(ids[0]).Length, Is.EqualTo(7));
            Assert.That(_scene.Get<SegmentData>(ids[3]).Length, Is.EqualTo(9));
            Assert.Throws<ArgumentException>(() => Adaptor.Connect(ids[3], ConnectionSide.From, ids[1]));
            AssertDomainAgrees();
        }

        [Test]
        public void ConnectionsThatTheDomainRefusesAreErrors()
        {
            var (a, b) = (_scene.AddNode(0, 0), _scene.AddNode(3, 4));
            var line = _scene.AddLine(a, b);
            var open = _scene.Write(new Planar.Segment())[0];
            Adaptor.Connect(open, ConnectionSide.From, a);

            AssertRefused<InvalidOperationException>(() => Adaptor.Connect(line, ConnectionSide.From, b));
            AssertRefused<ArgumentException>(() => Adaptor.Connect(open, ConnectionSide.To, a));
            AssertRefused<ArgumentException>(() => Adaptor.Connect(open, ConnectionSide.To, 999));
            AssertRefused<ArgumentException>(() => Adaptor.Connect(a, ConnectionSide.To, b));
        }

        [Test]
        public void AConnectionThatOthersDependOnIsEntangled()
        {
            var (a, b, c) = (_scene.AddNode(0, 0), _scene.AddNode(8, 0), _scene.AddNode(8, 8));
            var line = _scene.AddLine(a, b);
            var curve = _scene.AddCurve(b, c, new Vector2(9, 4));
            AssertRefused<GeoEntangledException>(() => Adaptor.Disconnect(curve, ConnectionSide.To));

            var hold = AddHold(line, 2);
            var error = AssertRefused<GeoEntangledException>(() => Adaptor.Disconnect(line, ConnectionSide.To));
            Assert.That(error.Id, Is.EqualTo(hold));
        }

        // Movement --------------------
        [Test]
        public void StraightSegmentsFollowTheirNodes()
        {
            var (a, b, c) = (_scene.AddNode(0, 0), _scene.AddNode(3, 4), _scene.AddNode(-3, 4));
            var lines = new[] { _scene.AddLine(a, b), _scene.AddLine(c, a) };
            _scene.Changes.Clear();

            Adaptor.Move(new[] { a }, new Vector2(3, -4));
            Assert.That(_scene.Get<SegmentData>(lines[0]).Length, Is.EqualTo(8));
            Assert.That(_scene.Get<SegmentData>(lines[1]).Length, Is.EqualTo(10));
            Assert.That(_scene.Changes.Single().Changed, Is.EqualTo(lines.Prepend(a).OrderBy(id => id)));
            AssertDomainAgrees();

            var solid = _scene.Write(new Solid.Segment(new Solid.Node(), new Solid.Node(Vector3.UnitX)));
            var node = _scene.Get<SegmentData>(solid[0]).To;
            Adaptor.Move(new[] { node }, new Vector3(1, 3, 6));
            Assert.That(_scene.Get<SegmentData>(solid[0]).Length, Is.EqualTo(7));
            AssertRefused<ArgumentException>(() => Adaptor.Move(new[] { node }, Vector2.One));
            AssertRefused<ArgumentException>(() => Adaptor.Move(new[] { a }, Vector3.One));
            AssertRefused<ArgumentException>(() => Adaptor.Move(new[] { lines[0] }, Vector2.One));
            AssertRefused<ArgumentOutOfRangeException>(() => Adaptor.Move(new[] { a }, new Vector2(float.NaN, 0)));
        }

        [Test]
        public void AShapeMovesOnlyTogetherWithAllOfItsInputs()
        {
            var (a, b, c) = (_scene.AddNode(0, 0), _scene.AddNode(8, 0), _scene.AddNode(16, 0));
            var curve = _scene.AddCurve(a, b, new Vector2(4, 4));
            var line = _scene.AddLine(b, c);
            var handle = _scene.GetEntry(curve).Handles[0];
            var hold = AddHold(curve, 2);
            var tracer = AddTracer(curve, 2);
            var before = _scene.Get<SegmentData>(curve);
            var place = _scene.Get<NodeData>(hold).PlanarPosition.Value;

            AssertRefused<GeoEntangledException>(() => Adaptor.Move(new[] { b }, Vector2.One));
            AssertRefused<GeoEntangledException>(() => Adaptor.Move(new[] { handle }, Vector2.One));
            AssertRefused<GeoEntangledException>(() => Adaptor.Move(new[] { a, b }, Vector2.One));

            Adaptor.Move(new[] { a, b, handle }, new Vector2(16, 32));
            var after = _scene.Get<SegmentData>(curve);
            Assert.That(after.Hinges.Value.Count, Is.EqualTo(before.Hinges.Value.Count));
            for (int i = 0; i < after.Hinges.Value.Count; i++)
                Assert.That(Vector2.Distance(after.Hinges.Value[i].Position,
                    before.Hinges.Value[i].Position + new Vector2(16, 32)), Is.LessThan(1e-5f));
            Assert.That(after.Length, Is.EqualTo(before.Length));
            Assert.That(_scene.Get<SegmentData>(line).Length, Is.EqualTo((float)Math.Sqrt(8 * 8 + 32 * 32)));
            Assert.That(Vector2.Distance(
                _scene.Get<NodeData>(hold).PlanarPosition.Value, place + new Vector2(16, 32)), Is.LessThan(1e-5f));
            Assert.That(Vector2.Distance(
                _scene.Get<TracerData>(tracer).Transform.Value.Position, place + new Vector2(16, 32)),
                Is.LessThan(1e-5f));
        }

        [Test]
        public void ARouteAndAMovedEndAreEntangled()
        {
            var (a, b) = (_scene.AddNode(0, 0), _scene.AddNode(8, 0));
            var line = _scene.AddLine(a, b);
            var edit = Adaptor.Open(line);
            var route = new PlanarRoutes.Route();
            route.Append(new PlanarRoutes.SegmentView(edit.Get<Planar.Segment>(line)));
            edit.Include(route);
            edit.Apply();

            AssertRefused<GeoEntangledException>(() => Adaptor.Move(new[] { a }, Vector2.One));
            Adaptor.Move(new[] { a, b }, Vector2.One);
            AssertDomainAgrees();
        }

        // Duplication --------------------
        [Test]
        public void ACopyHasEverythingThatItIsMadeFrom()
        {
            var source = new Planar.Segment(new Planar.Node(), new Planar.Node(new Vector2(8, 0)));
            var shaper = new Planar.OffsetShaper(source);
            var beside = new Planar.Segment(new Planar.Node(), new Planar.Node(), shaper.CreateEntry());
            foreach (var (name, value) in new[] { ("From", 1f), ("To", 7f), ("FromSide", 2f), ("ToSide", 2f) })
                beside.ShaperEntry.Values[name] = value;
            var route = new PlanarRoutes.Route();
            route.Append(new PlanarRoutes.SegmentView(new PlanarRoutes.Clip(
                new PlanarRoutes.SegmentPin(beside, new Location(5)),
                new PlanarRoutes.SegmentPin(beside, new Location(1)))));
            var tracer = new Tracer<Vector2, float>();
            tracer.PlaceOnRoute(route, new Location(1));
            var ids = _scene.Write(tracer, route, beside, shaper, source, source.From, beside.From);
            var extra = _scene.AddLine(ids[5], _scene.AddNode(0, 9));
            var before = _scene.GetAll();
            _scene.Changes.Clear();

            var copies = Adaptor.Duplicate(new[] { ids[0] }, new Vector2(64, 0));
            Assert.That(copies.Keys, Is.SupersetOf(ids));
            Assert.That(copies.ContainsKey(extra), Is.False);
            Assert.That(_scene.Changes.Single().Created, Is.EqualTo(copies.Values.OrderBy(id => id)));
            foreach (var (id, data) in before) Assert.That(_scene.Get<GeoData>(id), Is.EqualTo(data));

            Assert.That(_scene.Get<TracerData>(copies[ids[0]]).Route, Is.EqualTo(copies[ids[1]]));
            Assert.That(_scene.Get<TracerData>(copies[ids[0]]).Transform.Value.Position,
                Is.EqualTo(_scene.Get<TracerData>(ids[0]).Transform.Value.Position + new Vector2(64, 0)));
            Assert.That(_scene.Get<SegmentData>(copies[ids[1]]).Views.Value[0].Source, Is.EqualTo(copies[ids[2]]));
            Assert.That(_scene.GetEntry(copies[ids[2]]).Shaper, Is.EqualTo(copies[ids[3]]));
            Assert.That(_scene.Get<ShaperData>(copies[ids[3]]).References,
                Is.EqualTo(new[] { ("Source", copies[ids[4]]) }));
            Assert.That(_scene.Get<NodeData>(copies[ids[5]]).Segments, Is.EqualTo(new[] { copies[ids[4]] }));
            Assert.That(_scene.Get<NodeData>(copies[ids[6]]).PlanarPosition, Is.EqualTo(new Vector2(65, -2)));
            AssertDomainAgrees();
        }

        [Test]
        public void ACopyBelongsToNoGroupAndAGroupHasNoCopy()
        {
            var line = _scene.AddLine(_scene.AddNode(0, 0), _scene.AddNode(1, 0));
            var group = Adaptor.CreateGroup(line);
            var data = _scene.Get<GroupData>(group);

            Adaptor.Duplicate(new[] { line });
            Assert.That(_scene.Get<GroupData>(group), Is.EqualTo(data));
            AssertRefused<ArgumentException>(() => Adaptor.Duplicate(new[] { group }));
        }

        // Groups --------------------
        [Test]
        public void AGroupKeepsEachEntityInTheListOfItsSort()
        {
            var line = new Planar.Segment(new Planar.Node(), new Planar.Node(new Vector2(8, 0)));
            var curve = new Planar.Segment(line.From, line.To, new Planar.QuadraticBezierShaper().CreateEntry());
            curve.ShaperEntry.Handles.Add(new Planar.ControlHandle(new Vector2(4, 4)));
            var route = new PlanarRoutes.Route();
            var path = new Path(line.From, new[] { new Arrow(line, line.To) });
            var ids = _scene.Write(line.From, line, path, curve.ShaperEntry.Handles[0],
                curve.ShaperEntry.Shaper, new PlanarRoutes.Hold(), route, new Tracer<Vector2, float>());
            var child = Adaptor.CreateGroup();

            var group = Adaptor.CreateGroup(ids.Append(child).ToArray());
            Assert.That(_scene.Get<GroupData>(group), Is.EqualTo(new GroupData
            {
                Nodes = List(ids[0]), Segments = List(ids[1]), Paths = List(ids[2]), Handles = List(ids[3]),
                Shapers = List(ids[4]), Holds = List(ids[5]), Routes = List(ids[6]), Tracers = List(ids[7]),
                ChildGroups = List(child),
            }));

            Adaptor.RemoveFromGroup(group, ids[1..]);
            Assert.That(_scene.Get<GroupData>(group),
                Is.EqualTo(new GroupData { Nodes = List(ids[0]), ChildGroups = List(child) }));

            GeoList<(ulong, int)> List(ulong id) => new[] { (id, 0) };
        }

        [Test]
        public void MembersKeepTheirPlacesInAGroup()
        {
            var nodes = Enumerable.Range(0, 4).Select(i => _scene.AddNode(i, 0)).ToArray();
            var group = Adaptor.CreateGroup(nodes[0], nodes[1], nodes[2]);
            Adaptor.RemoveFromGroup(group, nodes[1]);
            Adaptor.AddToGroup(group, nodes[3], nodes[0], nodes[1]);
            Assert.That(_scene.Get<GroupData>(group).Nodes, Is.EqualTo(
                new[] { (nodes[0], 0), (nodes[2], 2), (nodes[3], 3), (nodes[1], 4) }));

            _scene.Changes.Clear();
            Adaptor.AddToGroup(group, nodes[0]);
            Assert.That(_scene.Changes, Is.Empty);
        }

        [Test]
        public void AGroupNeverContainsItself()
        {
            var inner = Adaptor.CreateGroup();
            var middle = Adaptor.CreateGroup(inner);
            var outer = Adaptor.CreateGroup(middle);
            AssertRefused<ArgumentException>(() => Adaptor.AddToGroup(inner, inner));
            AssertRefused<ArgumentException>(() => Adaptor.AddToGroup(inner, outer));
            Adaptor.AddToGroup(outer, inner);

            Adaptor.DeleteGroup(middle);
            Assert.That(_scene.Get<GroupData>(outer).ChildGroups, Is.EqualTo(new[] { (inner, 1) }));
            Assert.That(_scene.Get<GroupData>(inner), Is.Not.Null);
            AssertRefused<ArgumentException>(() => Adaptor.DeleteGroup(middle));
        }

        // Tools --------------------
        private ulong AddHold(ulong segment, float distance)
        {
            var edit = Adaptor.Open(segment);
            var hold = new PlanarRoutes.Hold();
            hold.MoveTo(edit.Get<Planar.IReadOnlySegment>(segment), new Location(distance));
            edit.Include(hold);
            return edit.Apply()[hold];
        }

        private ulong AddTracer(ulong segment, float distance)
        {
            var edit = Adaptor.Open(segment);
            var tracer = new Tracer<Vector2, float>();
            tracer.PlaceOnSegment(edit.Get<Planar.IReadOnlySegment>(segment), new Location(distance));
            edit.Include(tracer);
            return edit.Apply()[tracer];
        }

        private T AssertRefused<T>(Action change) where T : Exception
        {
            var before = _scene.GetAll();
            var changes = _scene.Changes.Count;
            var error = Assert.Throws(Is.InstanceOf<T>(), () => change());
            Assert.That(_scene.GetAll(), Is.EqualTo(before));
            Assert.That(_scene.Changes, Has.Count.EqualTo(changes));
            return (T)error;
        }

        // The objects work everything out again, so an edit without a change shows whether the world has the same.
        private void AssertDomainAgrees()
        {
            var changes = _scene.Changes.Count;
            var edit = Adaptor.Open(_scene.GetAll()
                .Where(each => each.Value.Entity is not (GeoEntity.Group or GeoEntity.ShaperEntry))
                .Select(each => each.Key).ToArray());
            edit.Apply();
            Assert.That(_scene.Changes, Has.Count.EqualTo(changes));
        }
    }
}
