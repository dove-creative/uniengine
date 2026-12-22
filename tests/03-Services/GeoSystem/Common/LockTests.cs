using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using NUnit.Framework;
using Hold = BlackThunder.GeoSystem.RouteSystem.Planar.Hold;
using Route = BlackThunder.GeoSystem.RouteSystem.Planar.Route;
using SegmentView = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentView;
using Solid = BlackThunder.GeoSystem.Geometry.Solid;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemLock")]
    public class LockTests
    {
        // Every change that a locked object has to refuse, by name.
        private static IEnumerable<TestCaseData> Changes()
        {
            yield return Case("NavNode.ConnectSegment", () =>
            {
                var node = new NavNode();
                return (node, () => node.ConnectSegment(new NavSegment(), ConnectionSide.From));
            });
            yield return Case("NavNode.ClearSegments", () =>
            {
                var node = new NavNode();
                _ = new NavSegment(node, new NavNode());
                return (node, node.ClearSegments);
            });
            yield return Case("NavNode.Dispose", () =>
            {
                var node = new NavNode();
                return (node, node.Dispose);
            });
            yield return Case("NavSegment.ConnectNode", () =>
            {
                var segment = new NavSegment();
                return (segment, () => segment.ConnectNode(ConnectionSide.From, new NavNode()));
            });
            yield return Case("NavSegment.DisconnectNode", () =>
            {
                var segment = new NavSegment(new NavNode(), new NavNode());
                return (segment, () => segment.DisconnectNode(ConnectionSide.From));
            });
            yield return Case("NavSegment.ClearNodes", () =>
            {
                var segment = new NavSegment(new NavNode(), new NavNode());
                return (segment, segment.ClearNodes);
            });
            yield return Case("NavSegment.TraversalOptions", () =>
            {
                var segment = new NavSegment();
                return (segment, () => segment.TraversalOptions = TraversalOptions.Forward);
            });
            yield return Case("NavSegment.CostPerUnit", () =>
            {
                var segment = new NavSegment();
                return (segment, () => segment.CostPerUnit = 2f);
            });
            yield return Case("NavSegment.Dispose", () =>
            {
                var segment = new NavSegment();
                return (segment, segment.Dispose);
            });
            yield return Case("Planar.Node.Position", () =>
            {
                var node = new Node();
                return (node, () => node.Position = Vector2.One);
            });
            yield return Case("Solid.Node.Position", () =>
            {
                var node = new Solid.Node();
                return (node, () => node.Position = Vector3.One);
            });
            yield return Case("Solid.Segment.Up", () =>
            {
                var segment = new Solid.Segment();
                return (segment, () => segment.Up = Vector3.UnitZ);
            });
            yield return Case("Segment.Epsilon", () =>
            {
                var segment = new Segment();
                return (segment, () => segment.Epsilon = 1f);
            });
            yield return Case("Segment.ShaperEntry", () =>
            {
                var segment = new Segment();
                return (segment, () => segment.ShaperEntry = new QuadraticBezierShaper().CreateEntry());
            });
            yield return Case("ShaperEntry.Values", () =>
            {
                var segment = new Segment(new LegShaper().CreateEntry());
                return (segment, () => segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 2f);
            });
            yield return Case("ShaperEntry.Handles", () =>
            {
                var segment = new Segment(new LegShaper().CreateEntry());
                return (segment, () => segment.ShaperEntry.Handles.Add(new ControlHandle()));
            });
            yield return Case("ControlHandle.Position", () =>
            {
                var handle = new ControlHandle();
                return (handle, () => handle.Position = Vector2.One);
            });
            yield return Case("ControlHandle.Dispose", () =>
            {
                var handle = new ControlHandle();
                return (handle, handle.Dispose);
            });
            yield return Case("OffsetShaper.Dispose", () =>
            {
                var shaper = new OffsetShaper(new Segment(new Node(), new Node(Vector2.One)));
                return (shaper, shaper.Dispose);
            });
            yield return Case("JoinShaper.Dispose", () =>
            {
                var source = new Segment(new Node(), new Node(Vector2.One));
                var shaper = new JoinShaper(source, ConnectionSide.To, source, ConnectionSide.From);
                return (shaper, shaper.Dispose);
            });
            yield return Case("Hold.MoveTo node", () =>
            {
                var hold = new Hold();
                return (hold, () => hold.MoveTo(new Node()));
            });
            yield return Case("Hold.MoveTo segment", () =>
            {
                var hold = new Hold();
                return (hold, () => hold.MoveTo(
                    new Segment(new Node(), new Node(Vector2.One)), new Location(0.5f)));
            });
            yield return Case("Hold.Anchor.Location", () =>
            {
                var hold = new Hold();
                hold.MoveTo(new Segment(new Node(), new Node(Vector2.One)), new Location(0.5f));
                return (hold, () => ((ISegmentPin)hold.Anchor).Location = new Location(1f));
            });
            yield return Case("Route.Append", () =>
            {
                var route = new Route();
                return (route, () => route.Append(new SegmentView(new Segment(new Node(), new Node()))));
            });
            yield return Case("Route.Remove", () =>
            {
                var source = new Segment(new Node(), new Node());
                var route = new Route();
                route.Append(new SegmentView(source));
                return (route, () => route.Remove(source));
            });
            yield return Case("Route.Clear", () =>
            {
                var route = new Route();
                route.Append(new SegmentView(new Segment(new Node(), new Node())));
                return (route, route.Clear);
            });
            yield return Case("Route.TryConnectNode", () =>
            {
                var route = new Route();
                return (route, () => route.TryConnectNode(ConnectionSide.From, new Node()));
            });
            yield return Case("Route.Epsilon", () =>
            {
                var route = new Route();
                return (route, () => route.Epsilon = 1f);
            });
            yield return Case("Route.Dispose", () =>
            {
                var route = new Route();
                return (route, route.Dispose);
            });

            TestCaseData Case(string name, Func<(IGeoLockable, Action)> create) =>
                new TestCaseData(create).SetArgDisplayNames(name);
        }


        [TestCaseSource(nameof(Changes))]
        public void LockedObjectsRefuseEveryChangeUntilTheyAreUnlocked(Func<(IGeoLockable, Action)> create)
        {
            var (target, change) = create();
            var updates = 0;
            ((Core.IEventSubject<int>)target).EventHub.Connect(this).OnUpdated(_ => updates++);

            target.IsLocked = true;
            Assert.That(() => change(), Throws.InvalidOperationException);
            Assert.That(updates, Is.Zero);

            target.IsLocked = false;
            Assert.That(() => change(), Throws.Nothing);
        }

        [Test]
        public void LockedNodesKeepTheirSegments()
        {
            var node = new Node();
            var segment = new Segment(node, new Node(Vector2.One));
            node.IsLocked = true;

            Assert.That(segment.Dispose, Throws.InvalidOperationException);
            Assert.That(segment.ClearNodes, Throws.InvalidOperationException);
            Assert.That(() => segment.DisconnectNode(node), Throws.InvalidOperationException);
            Assert.That(() => new Segment(node, new Node()), Throws.InvalidOperationException);
            Assert.That(segment.IsDisposed, Is.False);
            Assert.That(node.Segments, Is.EqualTo(new[] { segment }));
            Assert.That(segment.To, Is.Not.Null);

            segment.DisconnectNode(ConnectionSide.To);
            Assert.That(segment.To, Is.Null);
        }

        [Test]
        public void LockedSegmentsKeepTheirNodesAndStillFollowThem()
        {
            var (from, to) = (new Node(), new Node(new Vector2(4f, 0f)));
            var segment = new Segment(from, to) { IsLocked = true };

            Assert.That(to.Dispose, Throws.InvalidOperationException);
            Assert.That(to.IsDisposed, Is.False);
            to.Position = new Vector2(6f, 0f);
            Assert.That(segment.Length, Is.EqualTo(6f));
        }

        [Test]
        public void ShapersCannotMoveLockedNodes()
        {
            var source = new Segment(new Node(), new Node(new Vector2(10f, 0f)));
            var segment = new Segment(new Node(), new Node(new Vector2(10f, 0f)));
            var entry = new OffsetShaper(source).CreateEntry();
            (entry.Values[OffsetShaper.From], entry.Values[OffsetShaper.To]) = (0f, 10f);
            (entry.Values[OffsetShaper.FromSide], entry.Values[OffsetShaper.ToSide]) = (1f, 1f);
            ((Node)segment.From).IsLocked = true;

            Assert.That(() => segment.ShaperEntry = entry, Throws.InvalidOperationException);
            Assert.That(segment.ShaperEntry, Is.Null);
            Assert.That(segment.Hinges.Count, Is.EqualTo(2));

            ((Node)segment.From).IsLocked = false;
            segment.ShaperEntry = entry;
            Assert.That(segment.From.Position, Is.EqualTo(new Vector2(0f, -1f)));

            // The way lies elsewhere now, but the node stays.
            ((Node)segment.From).IsLocked = true;
            segment.ShaperEntry.Values[OffsetShaper.FromSide] = 2f;
            Assert.That(segment.From.Position, Is.EqualTo(new Vector2(0f, -1f)));
            Assert.That(segment.Hinges, Is.Empty);
        }
    }
}
