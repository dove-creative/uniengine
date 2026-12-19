using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using Spatial = BlackThunder.GeoSystem.Geometry.Spatial;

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
            using var line = new Planar.LinearSegment(from, to);
            CheckHinges(line, (1f, 1f, 90f, 0f), (1f, 4f, 90f, 3f));

            to.Position = Vector2.One;
            Assert.That(line.Hinges, Is.Empty);
            to.Position = new Vector2(5f, 1f);
            CheckHinges(line, (1f, 1f, 0f, 0f), (5f, 1f, 0f, 4f));
            line.DisconnectNode(ConnectionSide.To);
            Assert.That(line.Hinges, Is.Empty);
            line.Dispose();
            Assert.That(line.Hinges, Is.Empty);

            using var start = new Spatial.Node(Vector3.Zero);
            using var end = new Spatial.Node(new Vector3(0f, 0f, 2f));
            using var spatial = new Spatial.LinearSegment(start, end);
            Assert.That(spatial.Hinges.Select(hinge => (hinge.Position, hinge.Distance)), Is.EqualTo(new[]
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
            using var first = new Planar.LinearSegment(a, b);
            // It goes back from the end of the route.
            using var second = new Planar.PolySegment(c, b);
            second.Values[ShaperValues.TargetSegmentLength] = 100f;
            second.Handles.Add(handle);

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
            using var segment = new Planar.PolySegment(from, to);
            segment.Values[ShaperValues.TargetSegmentLength] = 100f;
            segment.Handles.Add(handle);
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
    }
}
