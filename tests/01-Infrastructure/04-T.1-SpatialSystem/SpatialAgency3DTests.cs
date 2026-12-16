using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniTest;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class SpatialAgency3DTests
    {
        private class NativeCollider
        {
            public bool Alive = true;
            public bool Enabled = true;
            public bool Trigger;
            public int Releases;
            public Vector3 Size = Vector3.One;
            public Vector3 Center;
            public Transform3D Pose = new Transform3D(Vector3.Zero, Quaternion.Identity);
        }

        private class Fixture : IDisposable
        {
            public readonly CollisionAgency3D Agency;
            public readonly List<IColliderObject3D> ColliderObjects = new();
            public readonly List<NativeCollider> Sources = new();
            public readonly List<AgencyRaycastHit<Vector3>> Hits = new();
            public Action<AgencyCollisionNotification<Vector3>> Notify;
            public Action OnAdvance;
            public bool Alive = true;
            public int Advances;
            public int Releases;
            public int Disconnects;

            public Fixture(SpatialSimulationMode mode = SpatialSimulationMode.Manual)
            {
                Agency = new(new CollisionAgencyBindings3D(
                    () => Alive, (_, _, _, _) => Hits,
                    (_, _) => ColliderObjects, (_, _, _) => ColliderObjects, (_, _, _) => ColliderObjects,
                    (_, _, _, _) => ColliderObjects,
                    callback => { Notify = callback; return () => { Notify = null; Disconnects++; }; },
                    new CollisionAgencyWorldBindings3D(
                        _ => { Advances++; OnAdvance?.Invoke(); },
                        (pose, size) => Create(size, pose), (_, _) => throw new NotSupportedException(),
                        (_, _, _, _) => throw new NotSupportedException()),
                    () => Releases++), mode);
            }

            public IColliderObject3D Create(Vector3? size = null, Transform3D? pose = null)
            {
                var source = new NativeCollider();
                if (pose.HasValue) source.Pose = pose.Value;
                Sources.Add(source);
                source.Size = size ?? Vector3.One;
                var colliderObject = new ColliderObject3D(Agency, new BoxColliderBindings3D(
                    new(() => source.Size, value => source.Size = value),
                    new(() => source.Center, value => source.Center = value),
                    new(() => source.Pose, value => source.Pose = value),
                    new(() => source.Enabled, value => source.Enabled = value),
                    new(() => source.Trigger, value => source.Trigger = value),
                    () => source.Alive, (_, _) => { }, () => source.Releases++));
                ColliderObjects.Add(colliderObject);
                return colliderObject;
            }

            public void Send(bool entering, long id = 1) => Notify?.Invoke(
                new AgencyCollisionNotification<Vector3>(ColliderObjects[0], ColliderObjects[1], false,
                    entering ? CollisionPhase.Enter : CollisionPhase.Exit, id));

            public void Dispose() => Agency.Dispose();
        }

        private static CollisionSpace3D Connect(Fixture fixture)
        {
            var space = new CollisionSpace3D();
            space.Connect(fixture.Agency);
            return space;
        }

        [Test]
        public void PreexistingColliderObjectsBindOnceAndQueriesExposeOnlyDomainColliders()
        {
            using var fixture = new Fixture();
            var first = fixture.Create();
            var second = fixture.Create();
            using var space = Connect(fixture);
            var collider = SpatialTestEvents3D.Bind(space, first, new object());
            Assert.That(space.OverlapBox(new Transform3D(Vector3.Zero, Quaternion.Identity), Vector3.One),
                    Is.EqualTo(new[] { collider }));
            fixture.Hits.Add(new(first, Vector3.Zero, Vector3.UnitX, 2f));
            fixture.Hits.Add(new(second, Vector3.Zero, Vector3.UnitX, 1f));
            Assert.That(space.RaycastAll(Vector3.Zero, Vector3.UnitX)[0].Collider, Is.SameAs(collider));
            var other = SpatialTestEvents3D.Bind(space, second, new object());
            Assert.That(space.RaycastAll(Vector3.Zero, Vector3.UnitX)[0].Collider, Is.SameAs(other));
            Assert.Throws<InvalidOperationException>(() => SpatialTestEvents3D.Bind(space, first, new object()));
            using var duplicate = new ColliderHandle3D(space, new object());
            Assert.Throws<InvalidOperationException>(() => duplicate.Connect(first));
            Assert.That(duplicate.IsConnected, Is.False);
            Assert.That(space.FindCollider(first), Is.SameAs(collider));
            Assert.That(first.Handle, Is.SameAs(collider));
            Assert.That(collider.IsValid, Is.True);
        }

        [Test]
        public void DuplicateSpaceCannotReplaceTheExistingSubscription()
        {
            using var fixture = new Fixture();
            fixture.Create();
            fixture.Create();
            using var space = Connect(fixture);
            var collider = SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[0], new object());
            SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[1], new object());
            using var duplicate = new CollisionSpace3D();
            Assert.Throws<InvalidOperationException>(() => duplicate.Connect(fixture.Agency));
            Assert.That(duplicate.IsConnected, Is.False);
            Assert.That(fixture.Agency.Space, Is.SameAs(space));
            var enters = 0;
            SpatialTestEvents3D.For(collider).CollisionEnter += _ => enters++;
            fixture.Send(true);
            space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
            Assert.That(fixture.Disconnects, Is.Zero);
        }

        [Test]
        public void ForeignAndDisposedColliderObjectsAreRejectedWithoutTakingOwnership()
        {
            using var fixture = new Fixture();
            using var other = new Fixture();
            using var space = Connect(fixture);
            var foreign = other.Create();
            Assert.Throws<ArgumentException>(() => SpatialTestEvents3D.Bind(space, foreign, new object()));
            Assert.That(foreign.IsValid, Is.True);
            var dead = fixture.Create();
            dead.Dispose();
            Assert.Throws<ObjectDisposedException>(() => SpatialTestEvents3D.Bind(space, dead, new object()));
        }

        [TestCase(SpatialSimulationMode.Manual, 1)]
        [TestCase(SpatialSimulationMode.External, 0)]
        public void UpdateDrainsEventsButOnlyManualModeAdvancesTheEngine(SpatialSimulationMode mode, int expected)
        {
            using var fixture = new Fixture(mode);
            fixture.Create();
            fixture.Create();
            using var space = Connect(fixture);
            var first = SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[0], new object());
            var second = SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[1], new object());
            var enters = 0;
            SpatialTestEvents3D.For(first).CollisionEnter += pair => { Assert.That(pair.Other(first),
                Is.SameAs(second)); enters++; };
            fixture.Send(true);
            fixture.Send(true);
            Assert.That(enters, Is.Zero);
            space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
            Assert.That(fixture.Advances, Is.EqualTo(expected));
            first.Enabled = false;
            space.Update(0.02f);
            Assert.That(fixture.Sources[0].Enabled, Is.False);
        }

        [Test]
        public void EngineCallbacksDuringManualAdvanceAreDeliveredAfterItReturns()
        {
            using var fixture = new Fixture();
            fixture.Create();
            fixture.Create();
            using var space = Connect(fixture);
            var collider = SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[0], new object());
            SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[1], new object());
            var inside = false;
            var enters = 0;
            fixture.OnAdvance = () => { inside = true; fixture.Send(true); inside = false; };
            SpatialTestEvents3D.For(collider).CollisionEnter += _ => { Assert.That(inside, Is.False); enters++; };
            space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
        }

        [Test]
        public void CreatedShapesUseTheSameHandleMappingAndSettings()
        {
            using var fixture = new Fixture();
            using var space = Connect(fixture);
            var collider = space.CreateBoxCollider(new object(), Vector3.One * 3f);
            Assert.That(collider.ColliderObject, Is.SameAs(fixture.ColliderObjects[0]));
            Assert.That(collider.Size, Is.EqualTo(Vector3.One * 3f));
            collider.Size = Vector3.One * 5f;
            Assert.That(collider.Size, Is.EqualTo(Vector3.One * 5f));
            Assert.That(space.OverlapBox(new Transform3D(Vector3.Zero, Quaternion.Identity), Vector3.One)[0],
                    Is.SameAs(collider));
        }

        [Test]
        public void UnboundEventsAreNotReplayedAfterBinding()
        {
            using var fixture = new Fixture();
            fixture.Create();
            fixture.Create();
            using var space = Connect(fixture);
            var collider = SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[0], new object());
            fixture.Send(true);
            SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[1], new object());
            var enters = 0;
            SpatialTestEvents3D.For(collider).CollisionEnter += _ => enters++;
            space.Update(0.02f);
            Assert.That(enters, Is.Zero);
            fixture.Send(true, 2);
            space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
        }

        [Test]
        public void LosingEitherSideDisconnectsWithoutDisposingTheOther()
        {
            using var fixture = new Fixture();
            var colliderObject = fixture.Create();
            using var space = Connect(fixture);
            var collider = SpatialTestEvents3D.Bind(space, colliderObject, new object());
            Assert.That(colliderObject.Handle, Is.SameAs(collider));
            Assert.That(fixture.Agency.Space, Is.SameAs(space));
            var disposed = 0;
            var disconnected = 0;
            var spaceDisconnected = 0;
            SpatialTestEvents3D.For(collider).Disposed += () => disposed++;
            SpatialTestEvents3D.For(collider).Disconnected += () => disconnected++;
            space.Disconnected += () => spaceDisconnected++;

            colliderObject.Dispose();
            Assert.That(collider.IsDisposed, Is.False);
            Assert.That(collider.IsConnected, Is.False);
            Assert.That(collider.ColliderObject, Is.Null);
            Assert.That(colliderObject.Handle, Is.Null);
            Assert.That(disconnected, Is.EqualTo(1));
            Assert.That(disposed, Is.Zero);
            Assert.That(fixture.Sources[0].Releases, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => collider.Connect(fixture.Create()));
            collider.Dispose();
            Assert.That(disposed, Is.EqualTo(1));
            Assert.That(disconnected, Is.EqualTo(1));

            var other = SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[1], new object());
            fixture.Alive = false;
            Assert.That(space.IsValid, Is.True);
            Assert.That(space.IsConnected, Is.False);
            Assert.That(other.IsValid, Is.True);
            Assert.That(other.IsConnected, Is.False);
            Assert.That(fixture.Agency.Space, Is.Null);
            Assert.That(fixture.ColliderObjects[1].Handle, Is.Null);
            Assert.That(spaceDisconnected, Is.EqualTo(1));
            Assert.That(fixture.Releases, Is.EqualTo(1));
            Assert.That(fixture.Disconnects, Is.EqualTo(1));
        }

        [Test]
        public void DisposingTheSpaceLeavesTheAgencyAndItsObjects()
        {
            using var fixture = new Fixture();
            var colliderObject = fixture.Create();
            var space = Connect(fixture);
            var collider = SpatialTestEvents3D.Bind(space, colliderObject, new object());
            space.Dispose();
            Assert.That(collider.IsDisposed, Is.True);
            Assert.That(fixture.Agency.IsValid, Is.True);
            Assert.That(colliderObject.IsValid, Is.True);
            Assert.That(colliderObject.Handle, Is.Null);
            Assert.That(fixture.Agency.Space, Is.Null);
            using var next = new CollisionSpace3D();
            Assert.Throws<InvalidOperationException>(() => next.Connect(fixture.Agency));
            Assert.That(fixture.Agency.Space, Is.Null);
            Assert.That(fixture.Releases, Is.Zero);
            Assert.That(fixture.Sources[0].Releases, Is.Zero);
            Assert.That(fixture.Disconnects, Is.EqualTo(1));
        }

        [Test]
        public void InvalidAgencyNotificationIsHandledAfterTheEngineBoundary()
        {
            using var fixture = new Fixture();
            using var space = Connect(fixture);
            Assert.DoesNotThrow(() => fixture.Notify(default));
            Assert.Throws<InvalidOperationException>(() => space.Update(0.02f));
            Assert.That(space.IsValid && fixture.Agency.IsValid, Is.True);
        }

        [Test]
        public void NativeEventsReceivedDuringUserCallbacksWaitForTheNextUpdate()
        {
            using var fixture = new Fixture(SpatialSimulationMode.External);
            fixture.Create();
            fixture.Create();
            using var space = Connect(fixture);
            var collider = SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[0], new object());
            SpatialTestEvents3D.Bind(space, fixture.ColliderObjects[1], new object());
            var exits = 0;
            SpatialTestEvents3D.For(collider).CollisionEnter += _ => fixture.Send(false);
            SpatialTestEvents3D.For(collider).CollisionExit += _ => exits++;
            fixture.Send(true);
            space.Update(0.02f);
            Assert.That(exits, Is.Zero);
            space.Update(0.02f);
            Assert.That(exits, Is.EqualTo(1));
        }

        private static readonly string[] _actions = { "Create", "Bind", "Dispose", "Destroy", "Update", "Query" };

        [Test]
        public async Task FixedAgencyLifetimePath()
        {
            var path = new[] { "Create", "Query", "Bind", "Query", "Destroy", "Update", "Query",
                "Create", "Bind", "Dispose", "Query", "Create", "Bind", "Update" };
            var project = new InfrastructureContinuousProject(
                history => history.Length < path.Length ? new[] { path[history.Length] } : Array.Empty<string>(),
                VerifyHistory);
            var result = await project.Execute(path.Length);
            Assert.That(result.AllSucceed(out var cancelled), Is.True);
            Assert.That(cancelled, Is.False);
        }

        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomAgencyLifetimePath(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => _actions, VerifyHistory), seed);

        private static void VerifyHistory(string[] history)
        {
            using var fixture = new Fixture(SpatialSimulationMode.External);
            using var space = Connect(fixture);
            var colliders = new List<ColliderHandle3D>();
            var bound = new HashSet<IColliderObject3D>();
            foreach (var action in history)
            {
                switch (action)
                {
                    case "Create": fixture.Create(); break;
                    case "Bind":
                        foreach (var colliderObject in fixture.ColliderObjects)
                        {
                            if (!colliderObject.IsValid || !bound.Add(colliderObject)) continue;
                            colliders.Add(SpatialTestEvents3D.Bind(space, colliderObject, new object()));
                            break;
                        }
                        break;
                    case "Dispose":
                        foreach (var collider in colliders)
                        {
                            if (collider.IsDisposed) continue;
                            collider.Dispose();
                            break;
                        }
                        break;
                    case "Destroy":
                        foreach (var source in fixture.Sources)
                        {
                            if (!source.Alive) continue;
                            source.Alive = false;
                            break;
                        }
                        break;
                    case "Update": space.Update(0.02f); break;
                }
                var expected = new List<ColliderHandle3D>();
                foreach (var collider in colliders)
                    if (collider.IsConnected) expected.Add(collider);
                Assert.That(space.OverlapBox(new Transform3D(Vector3.Zero, Quaternion.Identity), Vector3.One),
                    Is.EquivalentTo(expected));
                Assert.That(fixture.Advances, Is.Zero);
                foreach (var source in fixture.Sources) Assert.That(source.Releases, Is.InRange(0, 1));
            }
            space.Dispose();
            Assert.That(fixture.Releases, Is.Zero);
            fixture.Agency.Dispose();
            Assert.That(fixture.Releases, Is.EqualTo(1));
            foreach (var source in fixture.Sources) Assert.That(source.Releases, Is.EqualTo(1));
        }
    }
}
