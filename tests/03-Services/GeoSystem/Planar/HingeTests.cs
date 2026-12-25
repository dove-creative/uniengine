using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using Solid = BlackThunder.GeoSystem.Geometry.Solid;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemPlanar")]
    public class HingeTests
    {
        // Every hinge is where the segment is at its distance, and the segment is straight between two of them.
        private static void CheckHinges(
            IReadOnlySegment<Vector2, float> segment,
            params (float X, float Y, float Rotation, float Distance)[] expected)
        {
            var hinges = segment.Hinges;
            Assert.That(hinges.Count, Is.EqualTo(expected.Length));

            for (int i = 0; i < expected.Length; i++)
            {
                var (x, y, rotation, distance) = expected[i];
                Assert.That(Vector2.Distance(hinges[i].Position, new Vector2(x, y)), Is.LessThan(1e-4f));
                Assert.That(hinges[i].Rotation % 360f, Is.EqualTo(rotation).Within(1e-3f));
                Assert.That(hinges[i].Distance, Is.EqualTo(distance).Within(1e-4f));
                Assert.That(segment.TryGetPosition(new Location(hinges[i].Distance), out var position), Is.True);
                Assert.That(Vector2.Distance(position, hinges[i].Position), Is.LessThan(1e-4f));
            }
        }


        [Test]
        public void AStraightSegmentHasBothEnds()
        {
            using var from = new Planar.Node(Vector2.One);
            using var to = new Planar.Node(new Vector2(1f, 4f));
            using var line = new Planar.Segment(from, to);
            CheckHinges(line, (1f, 1f, 90f, 0f), (1f, 4f, 90f, 3f));

            to.Position = Vector2.One;
            Assert.That(line.Hinges, Is.Empty);
            to.Position = new Vector2(5f, 1f);
            CheckHinges(line, (1f, 1f, 0f, 0f), (5f, 1f, 0f, 4f));
            line.DisconnectNode(ConnectionSide.To);
            Assert.That(line.Hinges, Is.Empty);
            line.Dispose();
            Assert.That(line.Hinges, Is.Empty);

            using var start = new Solid.Node(Vector3.Zero);
            using var end = new Solid.Node(new Vector3(0f, 0f, 2f));
            using var solid = new Solid.Segment(start, end);
            Assert.That(solid.Hinges.Select(hinge => (hinge.Position, hinge.Distance)), Is.EqualTo(new[]
            {
                (Vector3.Zero, 0f), (new Vector3(0f, 0f, 2f), 2f),
            }));
        }

        [Test]
        public void ARouteJoinsTheHingesOfItsViews()
        {
            using var a = new Planar.Node(Vector2.Zero);
            using var b = new Planar.Node(new Vector2(4f, 0f));
            using var c = new Planar.Node(new Vector2(4f, 6f));
            using var handle = new Planar.ControlHandle(new Vector2(4f, 2f));
            using var first = new Planar.Segment(a, b);
            // It goes back from the end of the route.
            using var second = new Planar.Segment(c, b, new LegShaper().CreateEntry());
            second.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 100f;
            second.ShaperEntry.Handles.Add(handle);

            using var route = new Route();
            Assert.That(route.Hinges, Is.Empty);
            route.Append(new SegmentView(first, true));
            route.Append(new SegmentView(second, false));
            CheckHinges(route, (0f, 0f, 0f, 0f), (4f, 0f, 90f, 4f), (4f, 2f, 90f, 6f), (4f, 6f, 90f, 10f));

            handle.Position = new Vector2(6f, 0f);
            Assert.That(route.Hinges[2].Position, Is.EqualTo(new Vector2(6f, 0f)));

            using var back = new Route();
            back.Append(new SegmentView(second, true));
            back.Append(new SegmentView(first, false));
            Assert.That(back.Hinges.Select(hinge => hinge.Position),
                Is.EqualTo(route.Hinges.Select(hinge => hinge.Position).Reverse()));
        }

        [Test]
        public void AClipHasTheHingesBetweenItsPins()
        {
            using var from = new Planar.Node(Vector2.Zero);
            using var to = new Planar.Node(new Vector2(4f, 6f));
            using var handle = new Planar.ControlHandle(new Vector2(4f, 0f));
            using var segment = new Planar.Segment(from, to, new LegShaper().CreateEntry());
            segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 100f;
            segment.ShaperEntry.Handles.Add(handle);
            using var start = new SegmentPin(segment, new Location(1f));
            using var end = new SegmentPin(segment, new Location(7f));

            using var clip = new Clip(start, end);
            CheckHinges(clip, (1f, 0f, 0f, 0f), (4f, 0f, 90f, 3f), (4f, 3f, 90f, 6f));
            using var back = new Clip(end, start);
            CheckHinges(back, (4f, 3f, 270f, 0f), (4f, 0f, 180f, 3f), (1f, 0f, 180f, 6f));

            // At a hinge there is only the end of the clip.
            start.Location = new Location(4f);
            CheckHinges(clip, (4f, 0f, 90f, 0f), (4f, 3f, 90f, 3f));
            end.Location = new Location(4f);
            Assert.That(clip.Hinges, Is.Empty);
        }

        // Both lengths are rounded, and the end may not get lost for that.
        [Test]
        public void ALongClipReachesTheEndOfItsSource([Values] bool isForward)
        {
            var random = new System.Random(0);
            for (int i = 0; i < 500; i++)
            {
                using var from = new Planar.Node(new Vector2(-80f, 0f));
                using var to = new Planar.Node(new Vector2(78f + random.NextSingle(), 7f * random.NextSingle()));
                using var segment = new Planar.Segment(from, to);
                using var start = new SegmentPin(segment, new Location(20f * random.NextSingle()));
                using var end = new SegmentPin(segment, new Location(0f, isForward: false));
                using var clip = isForward ? new Clip(start, end) : new Clip(end, start);

                Assert.That(clip.Hinges.Count, Is.EqualTo(2), $"{to.Position} {start.Location}");
                Assert.That(Vector2.Distance(clip.Hinges[isForward ? 1 : 0].Position, to.Position), Is.LessThan(1e-4f));
            }
        }

        [Test]
        public void ClipsAndRoutesKeepTheirHingesUntilTheyChange()
        {
            using var from = new Planar.Node(Vector2.Zero);
            using var to = new Planar.Node(new Vector2(10f, 0f));
            using var line = new Planar.Segment(from, to);
            using var start = new SegmentPin(line, new Location(2f));
            using var end = new SegmentPin(line, new Location(8f));
            using var clip = new Clip(start, end);
            using var inner = new Route();
            inner.Append(new SegmentView(clip));
            using var outer = new Route();
            outer.Append(new SegmentView(inner, false));
            var targets = new IReadOnlySegment<Vector2, float>[] { clip, inner, outer };

            // An observer that reads during the change gets the new hinges too.
            var seen = new List<float>();
            outer.EventHub.Connect(new object()).OnUpdated(_ => seen.Add(outer.Hinges.LastOrDefault().Distance));

            CheckChange(() => to.Position = new Vector2(20f, 0f), 6f);
            CheckChange(() => from.Position = new Vector2(-5f, 0f), 6f);
            CheckChange(() => end.Location = new Location(12f), 10f);
            CheckChange(() => inner.Epsilon = 0.01f, 10f, inner, outer);
            Assert.That(seen, Is.Not.Empty);
            Assert.That(seen.Last(), Is.EqualTo(10f));

            line.Dispose();
            Assert.That(targets.All(target => target.Hinges.Count == 0), Is.True);

            void CheckChange(System.Action change, float length, params IReadOnlySegment<Vector2, float>[] changed)
            {
                var before = targets.Select(target => target.Hinges).ToArray();
                var copies = before.Select(hinges => hinges.ToArray()).ToArray();
                for (int i = 0; i < targets.Length; i++) Assert.That(targets[i].Hinges, Is.SameAs(before[i]));

                change();

                for (int i = 0; i < targets.Length; i++)
                {
                    var isChanged = changed.Length == 0 || changed.Contains(targets[i]);
                    Assert.That(ReferenceEquals(targets[i].Hinges, before[i]), Is.EqualTo(!isChanged));
                    Assert.That(before[i], Is.EqualTo(copies[i]));
                    Assert.That(targets[i].Hinges.Last().Distance, Is.EqualTo(length).Within(1e-4f));
                }
            }
        }

        [Test]
        public void AnyHintLeadsToTheSamePlace()
        {
            using var from = new Planar.Node(Vector2.Zero);
            using var to = new Planar.Node(new Vector2(4f, 6f));
            using var handle = new Planar.ControlHandle(new Vector2(4f, 0f));
            using var line = new Planar.Segment(from, to);
            using var poly = new Planar.Segment(from, to, new LegShaper().CreateEntry());
            poly.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 1f;
            poly.ShaperEntry.Handles.Add(handle);

            foreach (var segment in new Segment<Vector2, float>[] { line, poly })
            {
                var pieces = segment.Hinges.Count - 1;
                var places = Enumerable.Range(0, 41).Select(i => segment.Length * i / 40f)
                    .Concat(segment.Hinges.Select(hinge => hinge.Distance));
                foreach (var distance in places)
                foreach (var isForward in new[] { true, false })
                {
                    var location = new Location(distance, isForward: isForward);
                    Assert.That(segment.TryGetTransform(location, out Vector2 position, out var rotation), Is.True);
                    for (int start = -2; start < pieces + 2; start++)
                    {
                        var hint = start;
                        Assert.That(segment.TryGetTransform(
                            location, ref hint, out var actual, out var actualRotation, null), Is.True);
                        Assert.That(actual, Is.EqualTo(position));
                        Assert.That(actualRotation, Is.EqualTo(rotation));
                        Assert.That(hint, Is.InRange(0, pieces - 1));

                        var kept = hint;
                        segment.TryGetTransform(location, ref hint, out _, out _, null);
                        Assert.That(hint, Is.EqualTo(kept));
                    }
                }
            }
        }
    }
}
