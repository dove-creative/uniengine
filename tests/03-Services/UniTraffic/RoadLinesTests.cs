using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.RoadMeshFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class RoadLinesTests
    {
        private const float W = 3f;
        private const float Length = 60f;
        private const LaneDirection F = LaneDirection.Forward;
        private const LaneDirection B = LaneDirection.Backward;

        private static Road CreateRoad() => new(Length, W, new Pivot(2), B, B, F, F);

        // Along the x-axis, where the right side of the road has a negative y.
        private static Segment CreateBaseline() => new(new Node(), new Node(new Vector2(Length, 0f)));

        // Paths --------------------
        [Test]
        public void EveryPieceOfALaneHasItsWay()
        {
            var road = CreateRoad();
            road.Cover(3, 20f, 40f, 5f, Cap.Linear, Cap.Linear);
            using var baseline = CreateBaseline();
            var lines = new RoadLines(road, baseline);

            // In the middle of its row, in the direction of the baseline also where the vehicles come from ahead.
            CheckPath(lines, road.Rows[0].Cells[0].Left, (0f, 1.5f * W), (Length, 1.5f * W));
            CheckPath(lines, road.Rows[2].Cells[0].Left, (0f, -0.5f * W), (Length, -0.5f * W));
            CheckPath(lines, road.Rows[3].Cells[0].Left, (0f, -1.5f * W), (20f, -1.5f * W));
            CheckPath(lines, road.Rows[3].Cells[4].Left, (40f, -1.5f * W), (Length, -1.5f * W));

            // The lane ends in a triangle, and a zone is no lane.
            foreach (var cell in road.Rows[3].Cells.Skip(1).Take(3))
                foreach (var piece in new[] { cell.Left, cell.Right })
                    Assert.That(lines.GetPath(piece), Is.Null);
            Assert.Throws<ArgumentNullException>(() => lines.GetPath(null));
            Assert.That(lines.GetPath(CreateRoad().Rows[0].Cells[0].Left), Is.Null);
        }

        [TestCase(Cap.Linear)]
        [TestCase(Cap.Smooth)]
        public void ALaneThatMovesOverKeepsItsWay(Cap cap)
        {
            var road = CreateRoad();
            road.Insert(2, 20f, 50f, 8f, cap, cap);
            using var baseline = CreateBaseline();
            var lines = new RoadLines(road, baseline);

            // From the place of the inner lane to the outside and back, as one way.
            var count = 0;
            for (var piece = road.Rows[2].Cells[0].Left; piece != null; piece = piece.Next, count++)
            {
                var path = lines.GetPath(piece);
                foreach (var hinge in path.Hinges)
                    Assert.That(hinge.Position.Y, Is.EqualTo(-piece.GetOffset(hinge.Position.X)).Within(1e-3f));
                if (piece.Next != null) Assert.That(lines.GetPath(piece.Next).From, Is.SameAs(path.To));
            }
            Assert.That(count, Is.EqualTo(5));
        }

        private static void CheckPath(RoadLines lines, Piece piece, (float X, float Y) from, (float X, float Y) to)
        {
            var path = lines.GetPath(piece);
            Assert.That(Vector2.Distance(path.From.Position, new Vector2(from.X, from.Y)), Is.LessThan(1e-3f));
            Assert.That(Vector2.Distance(path.To.Position, new Vector2(to.X, to.Y)), Is.LessThan(1e-3f));
            Assert.That(path.Length, Is.EqualTo(to.X - from.X).Within(1e-3f));
        }

        // Angles --------------------
        [Test]
        public void ARoadIsSeenFromBothEnds()
        {
            // A quarter of a circle from the east to the north.
            using var baseline = new Segment(
                new Node(), new Node(new Vector2(40f, 40f)), new QuadraticBezierShaper().CreateEntry());
            baseline.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.25f;
            baseline.ShaperEntry.Handles.Add(new ControlHandle(new Vector2(40f, 0f)));
            var lines = new RoadLines(new Road(baseline.Length, W, new Pivot(0), F, F), baseline);

            Assert.That(Turn(lines.GetAngle(RoadSide.Start), 0f), Is.LessThan(1f));
            Assert.That(Turn(lines.GetAngle(RoadSide.End), 270f), Is.LessThan(1f));

            ((Node)baseline.To).Position = Vector2.Zero;
            baseline.ShaperEntry.Handles[0].Position = Vector2.Zero;
            Assert.Throws<InvalidOperationException>(() => lines.GetAngle(RoadSide.End));

            static float Turn(float angle, float other) => MathF.Abs(((angle - other) % 360f + 540f) % 360f - 180f);
        }

        // Shoulders --------------------
        [Test]
        public void ThePavementReachesOverTheShoulders()
        {
            using var baseline = CreateBaseline();
            foreach (var shoulder in new[] { 0f, 1.5f })
            {
                var road = CreateRoad();
                road.Shoulder = shoulder;
                road.Insert(2, 10f, 30f, 6f);
                road.Drop(0, 42f, 6f);
                using var mesh = new RoadMesh(new Model(), road, baseline);

                CheckLikeTable(mesh, (distance, side) => new Vector2(distance, -side),
                    Enumerable.Range(1, 58).Select(i => i + 0.3f));
                CheckSeenFromAbove(mesh);
            }
        }

        // Lifetime --------------------
        [Test]
        public void SeveralMeshesCanShareTheLines()
        {
            using var baseline = CreateBaseline();
            var lines = new RoadLines(CreateRoad(), baseline);
            var (one, other) = (new RoadMesh(new Model(), lines), new RoadMesh(new Model(), lines));

            one.Dispose();
            Assert.That((lines.IsDisposed, other.IsDisposed), Is.EqualTo((false, false)));
            ((Node)baseline.To).Position = new Vector2(0f, Length);
            CheckLikeTable(other, (distance, side) => new Vector2(side, distance), new[] { 1f, 30f, 59f });

            lines.Dispose();
            Assert.That((other.IsDisposed, baseline.IsDisposed), Is.EqualTo((true, false)));
            Assert.That(other.Structure.Model.Elements, Is.Empty);

            // A mesh that was made of a road and a baseline owns its lines.
            var mesh = new RoadMesh(new Model(), lines.Road, baseline);
            mesh.Dispose();
            Assert.That(mesh.Lines.IsDisposed, Is.True);
        }
    }
}
