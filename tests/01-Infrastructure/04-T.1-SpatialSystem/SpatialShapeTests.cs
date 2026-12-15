using System;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class SpatialShapeTests
    {
        private static T Connect<T>(T handle, IColliderObject<Vector2> colliderObject) where T : ColliderHandle2D
        {
            handle.Connect(colliderObject);
            return handle;
        }

        private static T Connect<T>(T handle, IColliderObject<Vector3> colliderObject) where T : ColliderHandle3D
        {
            handle.Connect(colliderObject);
            return handle;
        }

        [Test]
        public void Basic2DShapesReadAndWriteLocalGeometry()
        {
            using var fixture = new SpatialFixture2D();
            var size = new SpatialFixture2D.Cell<Vector2>(Vector2.One);
            var offset = new SpatialFixture2D.Cell<Vector2>(Vector2.Zero);
            var radius = new SpatialFixture2D.Cell<float>(1f);
            var direction = new SpatialFixture2D.Cell<CapsuleDirection2D>(CapsuleDirection2D.Vertical);
            ColliderObject2D Object(Func<SpatialFixture2D.ColliderState, ColliderBindings2D> create) =>
                new(fixture.Agency, create(new SpatialFixture2D.ColliderState()));
            using var box = Connect(new BoxCollider2D(fixture.Space, new object()), Object(state =>
                new BoxColliderBindings2D(size.Property, offset.Property, state.Pose.Property,
                    state.Enabled.Property, state.Trigger.Property, () => state.Alive, (_, _) => { })));
            using var circle = Connect(new CircleCollider2D(fixture.Space, new object()), Object(state =>
                new CircleColliderBindings2D(radius.Property, offset.Property, state.Pose.Property,
                    state.Enabled.Property, state.Trigger.Property, () => state.Alive, (_, _) => { })));
            using var capsule = Connect(new CapsuleCollider2D(fixture.Space, new object()), Object(state =>
                new CapsuleColliderBindings2D(size.Property, offset.Property, direction.Property, state.Pose.Property,
                    state.Enabled.Property, state.Trigger.Property, () => state.Alive, (_, _) => { })));
            box.Size = new Vector2(2f, 3f);
            circle.Radius = 4f;
            capsule.Offset = new Vector2(5f, 6f);
            capsule.Direction = CapsuleDirection2D.Horizontal;
            Assert.That(size.Value, Is.EqualTo(new Vector2(2f, 3f)));
            Assert.That(radius.Value, Is.EqualTo(4f));
            Assert.That(offset.Value, Is.EqualTo(new Vector2(5f, 6f)));
            Assert.That(direction.Value, Is.EqualTo(CapsuleDirection2D.Horizontal));
            radius.Value = 8f;
            Assert.That(circle.Radius, Is.EqualTo(8f));
            Assert.Throws<ArgumentOutOfRangeException>(() => circle.Radius = -1f);
            Assert.Throws<ArgumentOutOfRangeException>(() => capsule.Direction = (CapsuleDirection2D)9);
            Assert.Throws<ArgumentOutOfRangeException>(() => box.Size = -Vector2.One);
            capsule.Dispose();
            Assert.Throws<ObjectDisposedException>(() => _ = capsule.Size);
        }

        [Test]
        public void Basic3DShapesReadAndWriteLocalGeometry()
        {
            using var fixture = new SpatialFixture3D();
            var size = new SpatialFixture3D.Cell<Vector3>(Vector3.One);
            var center = new SpatialFixture3D.Cell<Vector3>(Vector3.Zero);
            var radius = new SpatialFixture3D.Cell<float>(1f);
            var height = new SpatialFixture3D.Cell<float>(2f);
            var direction = new SpatialFixture3D.Cell<CapsuleDirection3D>(CapsuleDirection3D.Y);
            ColliderObject3D Object(Func<SpatialFixture3D.ColliderState, ColliderBindings3D> create) =>
                new(fixture.Agency, create(new SpatialFixture3D.ColliderState()));
            using var box = Connect(new BoxCollider3D(fixture.Space, new object()), Object(state =>
                new BoxColliderBindings3D(size.Property, center.Property, state.Pose.Property,
                    state.Enabled.Property, state.Trigger.Property, () => state.Alive, (_, _) => { })));
            using var sphere = Connect(new SphereCollider3D(fixture.Space, new object()), Object(state =>
                new SphereColliderBindings3D(radius.Property, center.Property, state.Pose.Property,
                    state.Enabled.Property, state.Trigger.Property, () => state.Alive, (_, _) => { })));
            using var capsule = Connect(new CapsuleCollider3D(fixture.Space, new object()), Object(state =>
                new CapsuleColliderBindings3D(radius.Property, height.Property, center.Property, direction.Property,
                    state.Pose.Property, state.Enabled.Property, state.Trigger.Property, () => state.Alive,
                    (_, _) => { })));
            box.Size = new Vector3(2f, 3f, 4f);
            sphere.Radius = 4f;
            capsule.Center = new Vector3(5f, 6f, 7f);
            capsule.Height = 9f;
            capsule.Direction = CapsuleDirection3D.Z;
            Assert.That(size.Value, Is.EqualTo(new Vector3(2f, 3f, 4f)));
            Assert.That(radius.Value, Is.EqualTo(4f));
            Assert.That(center.Value, Is.EqualTo(new Vector3(5f, 6f, 7f)));
            Assert.That(height.Value, Is.EqualTo(9f));
            Assert.That(direction.Value, Is.EqualTo(CapsuleDirection3D.Z));
            radius.Value = 8f;
            Assert.That(sphere.Radius, Is.EqualTo(8f));
            Assert.Throws<ArgumentOutOfRangeException>(() => sphere.Radius = -1f);
            Assert.Throws<ArgumentOutOfRangeException>(() => capsule.Direction = (CapsuleDirection3D)9);
            Assert.Throws<ArgumentOutOfRangeException>(() => capsule.Height = float.NaN);
            Assert.Throws<ArgumentOutOfRangeException>(() => box.Size = -Vector3.One);
            capsule.Dispose();
            Assert.Throws<ObjectDisposedException>(() => _ = capsule.Height);
        }

        [Test]
        public void ShapeHandlesAcceptOnlyTheirShapeAndBindPicksTheMatchingHandle()
        {
            using var fixture = new SpatialFixture3D();
            var state = new SpatialFixture3D.ColliderState();
            var plain = new ColliderObject3D(fixture.Agency, fixture.Bindings(state));
            using var box = new BoxCollider3D(fixture.Space, new object());
            Assert.Throws<ArgumentException>(() => box.Connect(plain));
            Assert.That(plain.IsConnected, Is.False);
            Assert.That(box.IsConnected, Is.False);

            var shaped = new ColliderObject3D(fixture.Agency, new BoxColliderBindings3D(
                new SpatialFixture3D.Cell<Vector3>(Vector3.One).Property,
                new SpatialFixture3D.Cell<Vector3>(Vector3.Zero).Property, state.Pose.Property,
                state.Enabled.Property, state.Trigger.Property, () => state.Alive, (_, _) => { }));
            Assert.That(fixture.Space.BindCollider(shaped, new object()), Is.InstanceOf<BoxCollider3D>());
            Assert.That(fixture.Space.BindCollider(plain, new object()).GetType(), Is.EqualTo(typeof(ColliderHandle3D)));
        }

        [Test]
        public void UnconnectedHandlesReserveValuesUntilTheNextUpdate()
        {
            using var fixture = new SpatialFixture3D();
            var state = new SpatialFixture3D.ColliderState();
            var size = new SpatialFixture3D.Cell<Vector3>(Vector3.One);
            var center = new SpatialFixture3D.Cell<Vector3>(Vector3.Zero);
            var pose = new Transform3D(Vector3.UnitX, Quaternion.Identity);
            using var box = new BoxCollider3D(fixture.Space, new object(), layers: 2U);
            Assert.Throws<InvalidOperationException>(() => _ = box.Size);
            Assert.Throws<InvalidOperationException>(() => _ = box.Enabled);
            Assert.That(box.Layers, Is.EqualTo(2U));
            box.Size = Vector3.One * 4f;
            box.Pose = pose;
            box.Enabled = false;
            Assert.That(box.Size, Is.EqualTo(Vector3.One * 4f));
            Assert.That(box.Enabled, Is.False);
            fixture.Space.Update(0.02f);

            box.Connect(new ColliderObject3D(fixture.Agency, new BoxColliderBindings3D(size.Property, center.Property,
                state.Pose.Property, state.Enabled.Property, state.Trigger.Property, () => state.Alive,
                (layers, masks) => { state.Layers.Value = layers; state.Masks.Value = masks; })));
            Assert.That(size.Value, Is.EqualTo(Vector3.One));
            Assert.That(box.Size, Is.EqualTo(Vector3.One * 4f));
            Assert.That(box.Center, Is.EqualTo(Vector3.Zero));
            fixture.Space.Update(0.02f);
            Assert.That(size.Value, Is.EqualTo(Vector3.One * 4f));
            Assert.That(state.Pose.Value, Is.EqualTo(pose));
            Assert.That(state.Enabled.Value, Is.False);
            Assert.That(state.Layers.Value, Is.EqualTo(2U));
            box.Size = Vector3.One * 2f;
            Assert.That(size.Value, Is.EqualTo(Vector3.One * 2f));
        }

        [Test]
        public void ShapesCreatedOnAnUnconnectedSpaceAreMadeWhenItConnects()
        {
            using var fixture = new SpatialFixture2D();
            using var space = new CollisionSpace2D();
            var box = space.CreateBoxCollider(new object(), Vector2.One * 2f);
            var circle = space.CreateCircleCollider(new object(), 3f);
            Assert.That(box.IsValid && circle.IsValid, Is.True);
            Assert.That(box.IsConnected, Is.False);
            Assert.That(box.Size, Is.EqualTo(Vector2.One * 2f));
            Assert.That(box.Offset, Is.EqualTo(Vector2.Zero));
            Assert.That(space.OverlapCircle(Vector2.Zero, 1f), Is.Empty);
            box.Size = Vector2.One * 5f;
            var before = fixture.Agency.ColliderObjects.Count;

            space.Connect(new CollisionAgency2D(new CollisionAgencyBindings2D(() => true,
                (_, _, _, _) => Array.Empty<AgencyRaycastHit<Vector2>>(),
                (_, _) => Array.Empty<IColliderObject<Vector2>>(),
                (_, _, _) => Array.Empty<IColliderObject<Vector2>>(),
                (_, _, _) => Array.Empty<IColliderObject<Vector2>>(),
                (_, _, _, _) => Array.Empty<IColliderObject<Vector2>>(), _ => () => { },
                new CollisionAgencyWorldBindings2D(_ => { },
                    (pose, size) => new ColliderObject2D(space.Agency, new BoxColliderBindings2D(
                        new SpatialFixture2D.Cell<Vector2>(size).Property,
                        new SpatialFixture2D.Cell<Vector2>(Vector2.Zero).Property,
                        new SpatialFixture2D.Cell<Transform2D>(pose).Property,
                        new SpatialFixture2D.Cell<bool>(true).Property,
                        new SpatialFixture2D.Cell<bool>(false).Property, () => true, (_, _) => { })),
                    (pose, radius) => new ColliderObject2D(space.Agency, new CircleColliderBindings2D(
                        new SpatialFixture2D.Cell<float>(radius).Property,
                        new SpatialFixture2D.Cell<Vector2>(Vector2.Zero).Property,
                        new SpatialFixture2D.Cell<Transform2D>(pose).Property,
                        new SpatialFixture2D.Cell<bool>(true).Property,
                        new SpatialFixture2D.Cell<bool>(false).Property, () => true, (_, _) => { })),
                    (_, _, _) => throw new NotSupportedException()))));
            Assert.That(box.IsConnected && circle.IsConnected, Is.True);
            Assert.That(box.Size, Is.EqualTo(Vector2.One * 5f));
            Assert.That(circle.Radius, Is.EqualTo(3f));
            Assert.That(fixture.Agency.ColliderObjects.Count, Is.EqualTo(before));
            var created = box.ColliderObject;
            box.Dispose();
            Assert.That(created.IsDisposed, Is.True);
            space.Agency.Dispose();
        }
    }
}
