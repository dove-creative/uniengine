using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Landscaping;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    // Places props on a slope in a real 3D physics engine.
    [TestFixture, Category("Landscaping"), Category("SpatialSystemRapier")]
    public class LandscapeSpatial3DTests
    {
        private class Prop : ISpatialProp<Vector3>
        {
            public ColliderHandle<Vector3> Collider { get; set; }
            public Vector3 Position;
            public void Dispose() => Collider.Dispose();
        }

        private class Factory : IPropFactory
        {
            public CollisionSpace3D Space;
            public IProp Create(Random random)
            {
                var prop = new Prop();
                prop.Collider = Space.CreateSphereCollider(prop, 0.1f);
                prop.Collider.SetTags(new[] { "decor" });
                return prop;
            }
        }

        private class Placer : IPropPlacer<Vector3>
        {
            public void Move(IProp value, PropPlacement<Vector3> placement)
            {
                var prop = (Prop)value;
                prop.Position = placement.Point;
                ((SphereCollider3D)prop.Collider).Pose = new Transform3D(placement.Point, Quaternion.Identity);
            }

            public void Place(IReadOnlyList<IProp> props) { }
        }

        // A square of 10 by 10 that rises by 6 over a depth of 8.
        private static readonly Vector3[] _slope =
        {
            new(0, 0, 0), new(10, 0, 0), new(10, 6, 8), new(0, 6, 8),
        };

        private CollisionAgency3DRapier _agency;
        private CollisionSpace3D _space;


        [SetUp]
        public void SetUp()
        {
            _agency = new CollisionAgency3DRapier();
            _space = new CollisionSpace3D();
            _space.Connect(_agency);
        }

        [TearDown]
        public void TearDown()
        {
            _space.Dispose();
            _agency.Dispose();
        }

        private PolyPlaceMachine<Vector3> Fill(SpatialQueryFilter? filter = null)
        {
            var landscaper = new Landscaper<Vector3>(
                new[] { new Factory { Space = _space } }, new Placer(),
                seed: 20, spatial: new LandscapeSpatial3D(_space, filter));
            var machine = landscaper.Poly(1);
            machine.Start(_slope[0]);
            foreach (var point in _slope.Skip(1)) { machine.AddPreview(point); machine.Decide(); }
            return machine;
        }

        private void AddBall(Vector3 center, float radius, uint layers, params string[] tags)
        {
            var ball = _space.CreateSphereCollider(
                new object(), radius, new Transform3D(center, Quaternion.Identity), layers: layers);
            ball.SetTags(tags);
            _space.Update(0.02f);
        }

        [Test]
        public void PropsKeepTheirDistanceOnASlope()
        {
            using var machine = Fill();
            var points = machine.PreviewProps.Cast<Prop>().Select(prop => prop.Position).ToArray();
            Assert.That(machine.CandidateCount, Is.EqualTo(100));
            Assert.That(points.Length, Is.InRange(30, 70));
            Assert.That(points.All(point => Math.Abs(point.Y - point.Z * 0.75f) < 1e-4f), Is.True);
            for (var first = 0; first < points.Length; first++)
            for (var second = first + 1; second < points.Length; second++)
                Assert.That(Vector3.Distance(points[first], points[second]), Is.GreaterThan(1));
        }

        [Test]
        public void ATaggedColliderClearsTheSphereAroundIt()
        {
            var center = new Vector3(5, 3, 4);
            using (var before = Fill())
                Assert.That(before.PreviewProps.Cast<Prop>().Any(IsNear), Is.True);

            AddBall(center, 2, 1, "decor");
            using var machine = Fill();
            Assert.That(machine.PreviewProps, Is.Not.Empty);
            Assert.That(machine.PreviewProps.Cast<Prop>().Any(IsNear), Is.False);

            bool IsNear(Prop prop) => Vector3.Distance(prop.Position, center) <= 3;
        }

        // The ball stands for the ground, which touches every prop.
        [TestCase("ground", 1U, true)]
        [TestCase("decor", 1U, false)]
        [TestCase("decor", 2U, true)]
        public void TheGroundIsIgnoredByTagOrLayer(string tag, uint layers, bool expected)
        {
            AddBall(Vector3.Zero, 100, layers, tag);
            using var machine = Fill(new SpatialQueryFilter(1U));
            Assert.That(machine.PreviewProps.Count > 0, Is.EqualTo(expected));
        }

        [Test]
        public void ASpaceIsRequired() =>
            Assert.Throws<ArgumentNullException>(() => new LandscapeSpatial3D(null));
    }
}
