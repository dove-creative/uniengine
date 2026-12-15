using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class SpatialWorld2DTests
    {
        [Test]
        public void WorldsOwnIndependentTimeAndExposedSettings()
        {
            using var first = new SpatialFixture2D();
            using var second = new SpatialFixture2D();
            first.First.Masks = 0;
            first.Space.Update(0.125f);
            first.Space.Update(0.25f);
            Assert.That(first.ElapsedTime, Is.EqualTo(0.375f));
            Assert.That(first.UpdateCount, Is.EqualTo(2));
            Assert.That(second.UpdateCount, Is.Zero);
            Assert.That(first.First.Masks, Is.Zero);
            Assert.That(first.FirstState.Masks.Value, Is.Zero);
            Assert.That(second.First.Masks, Is.EqualTo(uint.MaxValue));
            second.Space.Update(0.5f);
            Assert.That(second.ElapsedTime, Is.EqualTo(0.5f));
            Assert.That(first.ElapsedTime, Is.EqualTo(0.375f));
        }

        [Test]
        public void UpdateRejectsInvalidTimeAndNestedCallsAndRecoversAfterFailure()
        {
            using var fixture = new SpatialFixture2D();
            foreach (var value in new[] { 0f, -0.1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Space.Update(value));
            Assert.That(fixture.UpdateCount, Is.Zero);
            fixture.OnUpdate = _ => Assert.Throws<InvalidOperationException>(() => fixture.Space.Update(0.01f));
            fixture.Space.Update(0.1f);
            fixture.OnUpdate = _ => throw new SpatialEngineException("Native step failed.", new ApplicationException());
            Assert.Throws<SpatialEngineException>(() => fixture.Space.Update(0.1f));
            fixture.OnUpdate = null;
            fixture.Space.Update(0.1f);
            Assert.That(fixture.UpdateCount, Is.EqualTo(3));
            fixture.Space.Dispose();
            Assert.Throws<ObjectDisposedException>(() => fixture.Space.Update(0.1f));
        }

        [Test]
        public void FactoriesReturnOwnedHandlesWithWorldPoseAndLocalGeometry()
        {
            using var fixture = new SpatialFixture2D();
            var pose = new Transform2D(Vector2.One * 5f, 30f);
            var box = fixture.Space.CreateBoxCollider(new object(), Vector2.One * 2f, pose);
            var ball = fixture.Space.CreateCircleCollider(new object(), 3f, pose);
            var capsule = fixture.Space.CreateCapsuleCollider(new object(), new Vector2(2f, 4f),
                CapsuleDirection2D.Horizontal, pose);
            Assert.That(box.Space, Is.SameAs(fixture.Space));
            Assert.That(ball.Space, Is.SameAs(fixture.Space));
            Assert.That(capsule.Space, Is.SameAs(fixture.Space));
            Assert.That(box.Size, Is.EqualTo(Vector2.One * 2f));
            Assert.That(ball.Radius, Is.EqualTo(3f));
            Assert.That(box.Pose.Position, Is.EqualTo(pose.Position));
            Assert.That(capsule.Pose.Position, Is.EqualTo(pose.Position));
            Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Space.CreateCircleCollider(new object(), -1f));
            box.Dispose();
            Assert.That(box.IsDisposed, Is.True);
            Assert.That(ball.IsValid && capsule.IsValid, Is.True);
        }

        [Test]
        public void InvalidArgumentsAreNamedAfterTheParameterThatReceivedThem()
        {
            using var fixture = new SpatialFixture2D();
            var invalidPose = new Transform2D(new Vector2(float.NaN, 0f), 0f);
            var invalidDirection = (CapsuleDirection2D)9;
            var capsule = fixture.Space.CreateCapsuleCollider(new object(), Vector2.One);

            void Expect(string name, TestDelegate action) =>
                Assert.That(Assert.Throws<ArgumentOutOfRangeException>(action).ParamName, Is.EqualTo(name));

            Expect("pose", () => fixture.Space.CreateBoxCollider(new object(), Vector2.One, invalidPose));
            Expect("pose", () => fixture.Space.OverlapBox(invalidPose, Vector2.One));
            Expect("pose", () => fixture.Space.OverlapCapsule(
                invalidPose, Vector2.One, CapsuleDirection2D.Vertical));
            Expect("direction", () => fixture.Space.OverlapCapsule(
                new Transform2D(Vector2.Zero, 0f), Vector2.One, invalidDirection));
            Expect("value", () => fixture.First.Pose = invalidPose);
            Expect("direction", () => fixture.Space.CreateCapsuleCollider(new object(), Vector2.One, invalidDirection));
            Expect("value", () => capsule.Direction = invalidDirection);
            Expect("direction", () => fixture.Space.RaycastAll(Vector2.Zero, Vector2.Zero));
            Expect("point", () => fixture.Space.OverlapPoint(new Vector2(float.NaN, 0f)));
            Expect("point", () => ScreenProjection.Point(new Vector2(float.NaN, 0f)));
            Expect("direction", () => ScreenProjection.Ray(Vector3.Zero, Vector3.Zero));
            Assert.Throws<ArgumentNullException>(() => fixture.Space.CreateBoxCollider(null, Vector2.One));
        }

        [Test]
        public void ForeignFactoryColliderObjectsAreRejectedWithoutTakingOwnership()
        {
            using var other = new SpatialFixture2D();
            var state = new SpatialFixture2D.ColliderState();
            var foreign = new ColliderObject2D(other.Agency, other.Bindings(state));
            using var agency = new CollisionAgency2D(new CollisionAgencyBindings2D(
                () => true, (_, _, _, _) => Array.Empty<AgencyRaycastHit<Vector2>>(),
                (_, _) => Array.Empty<IColliderObject2D>(),
                (_, _, _) => Array.Empty<IColliderObject2D>(),
                (_, _, _) => Array.Empty<IColliderObject2D>(),
                (_, _, _, _) => Array.Empty<IColliderObject2D>(),
                _ => () => { }, new CollisionAgencyWorldBindings2D(
                    _ => { }, (_, _) => foreign, (_, _) => foreign, (_, _, _) => foreign)));
            using var space = new CollisionSpace2D();
            space.Connect(agency);
            Assert.Throws<InvalidOperationException>(() => space.CreateBoxCollider(new object(), Vector2.One));
            Assert.That(state.Releases, Is.Zero);
            Assert.That(foreign.IsValid && other.First.IsValid && space.IsValid, Is.True);
        }

        [Test]
        public void WorldDisposesFactoryChildrenBeforeNotifying()
        {
            using var fixture = new SpatialFixture2D();
            var order = new List<string>();
            var ball = fixture.Space.CreateCircleCollider(new object(), 1f,
                callbacks: new ColliderCallbacks<Vector2>(disposed: () => order.Add("ball")));
            var box = fixture.Space.CreateBoxCollider(new object(), Vector2.One,
                callbacks: new ColliderCallbacks<Vector2>(disposed: () => order.Add("collider")));
            fixture.Space.Disposed += () =>
            {
                Assert.That(ball.IsDisposed && box.IsDisposed, Is.True);
                order.Add("world");
            };
            fixture.Space.Dispose();
            Assert.That(order.Count, Is.EqualTo(3));
            Assert.That(order[2], Is.EqualTo("world"));
            fixture.Space.Dispose();
            Assert.That(order.Count, Is.EqualTo(3));
            Assert.That(fixture.Releases, Is.Zero);
        }
    }
}
