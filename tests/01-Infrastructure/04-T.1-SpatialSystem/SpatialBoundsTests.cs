using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class SpatialBoundsTests
    {
        private sealed class RequestingAgency : CollisionAgency2D
        {
            public SpatialBoundsRequest<Vector2>? Request;
            public override SpatialBoundsRequest<Vector2>? RequestedBounds => Request;

            public RequestingAgency(CollisionAgencyBindings2D bindings) : base(bindings) { }

            public void Change(SpatialBoundsRequest<Vector2>? request)
            {
                Request = request;
                NotifyRequestedBoundsChanged();
            }
        }

        private static SpatialProperty<T> Cell<T>(T value) => new SpatialFixture2D.Cell<T>(value).Property;

        private static RequestingAgency CreateBoxAgency()
        {
            RequestingAgency agency = null;
            IColliderObject2D Box(Transform2D pose, Vector2 size) => new ColliderObject2D(agency,
                new BoxColliderBindings2D(Cell(size), Cell(Vector2.Zero), Cell(pose), Cell(true), Cell(false),
                    () => true, (_, _) => { }));
            agency = new RequestingAgency(new CollisionAgencyBindings2D(() => true,
                (_, _, _, _) => Array.Empty<AgencyRaycastHit<Vector2>>(),
                (_, _) => Array.Empty<IColliderObject<Vector2>>(),
                (_, _, _) => Array.Empty<IColliderObject<Vector2>>(),
                (_, _, _) => Array.Empty<IColliderObject<Vector2>>(),
                (_, _, _, _) => Array.Empty<IColliderObject<Vector2>>(), _ => () => { },
                new CollisionAgencyWorldBindings2D(_ => { }, Box, (_, _) => throw new NotSupportedException(),
                    (_, _, _) => throw new NotSupportedException())));
            return agency;
        }

        [Test]
        public void RequestedBoundsReplaceReservedWallsAndFollowTheAgency()
        {
            var requested = new SpatialBounds<Vector2>(-Vector2.One, Vector2.One);
            using var agency = CreateBoxAgency();
            agency.Request = new SpatialBoundsRequest<Vector2>(SpatialBoundsMode.Physical, requested);
            using var space = new CollisionSpace2D();
            space.SetBounds(new SpatialBounds<Vector2>(Vector2.Zero, Vector2.One), SpatialBoundsMode.Physical);
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Physical));
            Assert.That(agency.ColliderObjects, Is.Empty);

            space.Connect(agency);
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Physical));
            Assert.That(space.Bounds, Is.EqualTo(requested));
            Assert.That(agency.ColliderObjects.Count, Is.EqualTo(4));

            agency.Change(new SpatialBoundsRequest<Vector2>(SpatialBoundsMode.Logical, requested));
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
            Assert.That(agency.ColliderObjects, Is.Empty);
            agency.Change(new SpatialBoundsRequest<Vector2>(SpatialBoundsMode.Physical, requested));
            Assert.That(agency.ColliderObjects.Count, Is.EqualTo(4));
            Assert.Throws<ArgumentOutOfRangeException>(() => agency.Change(new SpatialBoundsRequest<Vector2>(
                SpatialBoundsMode.Physical, new SpatialBounds<Vector2>(Vector2.Zero, new Vector2(float.MaxValue)))));
            Assert.That(space.Bounds, Is.EqualTo(requested));

            // Losing the agency also loses the walls, which leaves the range as logical bounds.
            agency.Dispose();
            Assert.That(space.IsConnected, Is.False);
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
            Assert.That(space.Bounds, Is.EqualTo(requested));
        }

        [Test]
        public void BoundsIncludeBothCornersAndClampEachAxisIndependently()
        {
            var area = new SpatialBounds<Vector2>(new Vector2(-3, 4), new Vector2(7, 12));
            Assert.That(area.Center, Is.EqualTo(new Vector2(2, 8)));
            Assert.That(area.Size, Is.EqualTo(new Vector2(10, 8)));
            Assert.That(area.Contains(area.Min) && area.Contains(area.Max), Is.True);
            Assert.That(area.Contains(new Vector2(2, 3)), Is.False);
            Assert.That(area.Clamp(new Vector2(9, 2)), Is.EqualTo(new Vector2(7, 4)));

            var volume = new SpatialBounds<Vector3>(new Vector3(-4, 2, -8), new Vector3(2, 6, 2));
            Assert.That(volume.Center, Is.EqualTo(new Vector3(-1, 4, -3)));
            Assert.That(volume.Size, Is.EqualTo(new Vector3(6, 4, 10)));
            Assert.That(volume.Contains(volume.Min) && volume.Contains(volume.Max), Is.True);
            Assert.That(volume.Contains(new Vector3(0, 4, 3)), Is.False);
            Assert.That(volume.Clamp(new Vector3(-5, 3, 8)), Is.EqualTo(new Vector3(-4, 3, 2)));
        }

        [Test]
        public void InvalidCoordinatesAndSizesAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SpatialBounds<Vector2>(Vector2.UnitY, Vector2.Zero));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SpatialBounds<Vector3>(Vector3.UnitZ, Vector3.Zero));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new SpatialBounds<Vector2>(new Vector2(float.NaN), Vector2.One));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new SpatialBounds<Vector3>(Vector3.Zero, new Vector3(1, 1, float.PositiveInfinity)));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new SpatialBounds<Vector2>(new Vector2(float.MinValue), new Vector2(float.MaxValue)));
            Assert.Throws<ArgumentOutOfRangeException>(() => default(SpatialBounds<Vector2>).Clamp(new(float.NaN)));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                default(SpatialBounds<Vector3>).Contains(new(float.NegativeInfinity)));
        }

        [Test]
        public void GenericSpaceWithoutBoxBindingsRetainsItsLogicalBounds()
        {
            var bindings = new CollisionAgencyBindings<Vector2>(() => true,
                (_, _, _, _) => Array.Empty<AgencyRaycastHit<Vector2>>(),
                (_, _) => Array.Empty<IColliderObject<Vector2>>(), _ => () => { }, _ => { });
            using var agency = new CollisionAgency<Vector2>(bindings);
            using var space = new CollisionSpace<Vector2>();
            space.Connect(agency);
            var area = new SpatialBounds<Vector2>(Vector2.Zero, Vector2.One);
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.None));
            Assert.That(space.Bounds, Is.Null);
            Assert.That(space.HasBounds, Is.False);
            space.SetBounds(area);
            Assert.Throws<NotSupportedException>(() => space.SetBounds(area, SpatialBoundsMode.Physical));
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
            Assert.That(space.Bounds, Is.EqualTo(area));
            space.SetBounds(area, SpatialBoundsMode.None);
            Assert.That(space.HasBounds, Is.False);
            space.Dispose();
            Assert.Throws<ObjectDisposedException>(() => space.SetBounds(area));
            Assert.Throws<ObjectDisposedException>(space.ClearBounds);
        }

        [Test]
        public void OnlyTheSpaceCanChangeThePhysicalEnclosure()
        {
            using var fixture = new SpatialFixture2D();
            var space = fixture.Space;
            var area = new SpatialBounds<Vector2>(-Vector2.One, Vector2.One);
            space.SetBounds(area, SpatialBoundsMode.Physical);
            var walls = fixture.Agency.ColliderObjects.Where(c => space.FindCollider(c)?.Subject == space).ToArray();
            Assert.That(walls.Length, Is.EqualTo(4));
            var wall = (BoxCollider2D)space.FindCollider(walls[0]);
            Assert.Throws<InvalidOperationException>(() => wall.Enabled = false);
            Assert.Throws<InvalidOperationException>(() => wall.IsTrigger = true);
            Assert.Throws<InvalidOperationException>(() => wall.Masks = 0);
            Assert.Throws<InvalidOperationException>(() => wall.Layers = 0);
            Assert.Throws<InvalidOperationException>(() => wall.Pose = default);
            Assert.Throws<InvalidOperationException>(() => wall.Size = Vector2.Zero);
            Assert.Throws<InvalidOperationException>(() => wall.Offset = Vector2.Zero);
            space.SetBounds(area, SpatialBoundsMode.Physical);
            Assert.That(walls.All(w => w.IsValid), Is.True);
            Assert.Throws<ArgumentOutOfRangeException>(() => space.SetBounds(area, (SpatialBoundsMode)55));
            Assert.Throws<ArgumentOutOfRangeException>(() => space.SetBounds(default, SpatialBoundsMode.Physical));
            Assert.That(space.Bounds, Is.EqualTo(area));
            Assert.That(walls.All(w => w.IsValid), Is.True);
            space.SetBounds(new SpatialBounds<Vector2>(Vector2.Zero, Vector2.One), SpatialBoundsMode.Physical);
            Assert.That(walls.All(w => w.IsDisposed), Is.True);
            Assert.That(fixture.Agency.ColliderObjects.Count, Is.EqualTo(6));
            space.SetBounds(default);
            Assert.That(space.HasBounds, Is.True);
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
            Assert.That(fixture.Agency.ColliderObjects.Count, Is.EqualTo(2));
        }

        [Test]
        public void LosingOneWallRemovesTheEnclosureButKeepsTheVolume()
        {
            using var fixture = new SpatialFixture3D();
            var space = fixture.Space;
            var volume = new SpatialBounds<Vector3>(-Vector3.One, Vector3.One);
            space.SetBounds(volume, SpatialBoundsMode.Physical);
            var walls = space.Agency.ColliderObjects.Where(c => space.FindCollider(c)?.Subject == space).ToArray();
            Assert.That(walls.Length, Is.EqualTo(6));
            var wall = (BoxCollider3D)space.FindCollider(walls[0]);
            Assert.Throws<InvalidOperationException>(() => wall.Pose = default);
            Assert.Throws<InvalidOperationException>(() => wall.Size = Vector3.One);
            Assert.Throws<InvalidOperationException>(() => wall.Center = Vector3.Zero);
            wall.Dispose();
            Assert.That(walls.All(w => w.IsDisposed), Is.True);
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Logical));
            Assert.That(space.Bounds, Is.EqualTo(volume));
            Assert.That(space.Agency.ColliderObjects.Count, Is.EqualTo(2));
        }

        [Test]
        public void PartialCreationFailureRestoresThePreviousEnclosure()
        {
            using var fixture = new SpatialFixture2D();
            var space = fixture.Space;
            var area = new SpatialBounds<Vector2>(Vector2.Zero, Vector2.One);
            space.SetBounds(area, SpatialBoundsMode.Physical);
            var previous = space.Agency.ColliderObjects.ToArray();
            var previousWalls = previous.Where(c => space.FindCollider(c)?.Subject == space).ToArray();
            var count = 0;
            fixture.BeforeCreateBox = () =>
            {
                if (++count == 3) throw new InvalidOperationException("Failed to create the third replacement wall.");
            };
            Assert.Throws<InvalidOperationException>(() =>
                space.SetBounds(new SpatialBounds<Vector2>(-Vector2.One, Vector2.One), SpatialBoundsMode.Physical));
            Assert.That(count, Is.EqualTo(3));
            Assert.That(space.BoundsMode, Is.EqualTo(SpatialBoundsMode.Physical));
            Assert.That(space.Bounds, Is.EqualTo(area));
            Assert.That(space.Agency.ColliderObjects, Is.EquivalentTo(previous));
            space.Dispose();
            Assert.That(previousWalls.Length, Is.EqualTo(4));
            Assert.That(previousWalls.All(c => c.IsDisposed), Is.True);
            Assert.That(fixture.FirstObject.IsValid && fixture.SecondObject.IsValid, Is.True);
        }

        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomBoundsChanges(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Logical", "Physical", "Resize", "LoseWall", "Clear", "Update" },
                history =>
                {
                    using var two = new SpatialFixture2D();
                    using var three = new SpatialFixture3D();
                    VerifyHistory(two.Space, Vector2.One, Vector2.One * 2f, 4, history);
                    VerifyHistory(three.Space, Vector3.One, Vector3.One * 2f, 6, history);
                }), seed);

        private static void VerifyHistory<TPosition>(CollisionSpace<TPosition> space, TPosition small, TPosition large,
            int faces, string[] history)
        {
            var count = space.Agency.ColliderObjects.Count;
            var mode = SpatialBoundsMode.None;
            SpatialBounds<TPosition>? expected = null;
            foreach (var action in history)
            {
                switch (action)
                {
                    case "Physical":
                    case "Logical":
                    case "Resize":
                        mode = action == "Logical" ? SpatialBoundsMode.Logical : SpatialBoundsMode.Physical;
                        expected = new SpatialBounds<TPosition>(default, action == "Resize" ? large : small);
                        space.SetBounds(expected.Value, mode);
                        break;
                    case "LoseWall":
                        if (mode != SpatialBoundsMode.Physical) break;
                        space.Agency.ColliderObjects.First(c => space.FindCollider(c)?.Subject == space).Dispose();
                        mode = SpatialBoundsMode.Logical;
                        break;
                    case "Clear":
                        space.ClearBounds();
                        mode = SpatialBoundsMode.None;
                        expected = null;
                        break;
                    case "Update":
                        space.Update(0.02f);
                        break;
                }
                Assert.That(space.BoundsMode, Is.EqualTo(mode));
                Assert.That(space.HasBounds, Is.EqualTo(expected.HasValue));
                Assert.That(space.Bounds, Is.EqualTo(expected));
                var walls = mode == SpatialBoundsMode.Physical ? faces : 0;
                Assert.That(space.Agency.ColliderObjects.Count, Is.EqualTo(count + walls));
            }
        }
    }
}
