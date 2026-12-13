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
    public class SpatialAgency2DTests
    {
        private class NativeCollider
        {
            public bool Alive = true;
            public bool Enabled = true;
            public bool Trigger;
            public int Releases;
            public Transform2D Pose = new Transform2D(Vector2.Zero, 0f);
        }

        private class BoxColliderObject : ColliderObject2D
        {
            private Vector2 _size;
            private Vector2 _center;

            public BoxColliderObject(CollisionAgency2D agency, ColliderBindings2D bindings, Vector2 size)
                : base(agency, bindings) => _size = size;

            public override ColliderHandle2D CreateHandle(CollisionSpace<Vector2> space, object subject,
                ColliderCallbacks<Vector2> callbacks, uint layers, uint masks) => new BoxCollider2D(
                space, this, new(() => _size, value => _size = value), new(() => _center, value => _center = value),
                    subject, callbacks, layers, masks);
        }

        private class Fixture : IDisposable
        {
            public readonly CollisionAgency2D Agency;
            public readonly List<IColliderObject2D> ColliderObjects = new();
            public readonly List<NativeCollider> Sources = new();
            public readonly List<AgencyRaycastHit<Vector2>> Hits = new();
            public Action<AgencyCollisionNotification<Vector2>> Notify;
            public Action OnAdvance;
            public bool Alive = true;
            public int Advances;
            public int Releases;
            public int Disconnects;

            public Fixture(SpatialSimulationMode mode = SpatialSimulationMode.Manual)
            {
                Agency = new(new CollisionAgencyBindings2D(
                    () => Alive, (_, _, _, _) => Hits,
                    (_, _, _) => ColliderObjects, (_, _, _) => ColliderObjects, (_, _, _, _) => ColliderObjects,
                    callback => { Notify = callback; return () => { Notify = null; Disconnects++; }; },
                    new CollisionAgencyWorldBindings2D(
                        _ => { Advances++; OnAdvance?.Invoke(); },
                        (pose, size) => Create(size, pose), (_, _) => throw new NotSupportedException(),
                        (_, _, _) => throw new NotSupportedException()),
                    () => Releases++), mode);
            }

            public IColliderObject2D Create(Vector2? size = null, Transform2D? pose = null)
            {
                var source = new NativeCollider();
                if (pose.HasValue) source.Pose = pose.Value;
                Sources.Add(source);
                var colliderObject = new BoxColliderObject(Agency, new ColliderBindings2D(
                    new(() => source.Pose, value => source.Pose = value),
                    new(() => source.Enabled, value => source.Enabled = value),
                    new(() => source.Trigger, value => source.Trigger = value),
                    () => source.Alive, (_, _) => { }, () => source.Releases++), size ?? Vector2.One);
                ColliderObjects.Add(colliderObject);
                return colliderObject;
            }

            public void Send(bool entering, long id = 1) => Notify?.Invoke(
                new AgencyCollisionNotification<Vector2>(ColliderObjects[0], ColliderObjects[1], false,
                    entering ? CollisionPhase.Enter : CollisionPhase.Exit, id));

            public void Dispose() => Agency.Dispose();
        }

        [Test]
        public void PreexistingColliderObjectsBindOnceAndQueriesExposeOnlyDomainColliders()
        {
            using var fixture = new Fixture();
            var first = fixture.Create();
            var second = fixture.Create();
            using var space = new CollisionSpace2D(fixture.Agency);
            var collider = SpatialTestEvents2D.Bind(space, first, new object());
            Assert.That(space.OverlapBox(new Transform2D(Vector2.Zero, 0f), Vector2.One),
                    Is.EqualTo(new[] { collider }));
            fixture.Hits.Add(new(first, Vector2.Zero, Vector2.UnitX, 2f));
            fixture.Hits.Add(new(second, Vector2.Zero, Vector2.UnitX, 1f));
            Assert.That(space.RaycastAll(Vector2.Zero, Vector2.UnitX)[0].Collider, Is.SameAs(collider));
            var other = SpatialTestEvents2D.Bind(space, second, new object());
            Assert.That(space.RaycastAll(Vector2.Zero, Vector2.UnitX)[0].Collider, Is.SameAs(other));
            Assert.Throws<InvalidOperationException>(() => SpatialTestEvents2D.Bind(space, first, new object()));
            Assert.Throws<InvalidOperationException>(() => new ColliderHandle2D(space, first, new object()));
            Assert.That(collider.IsValid, Is.True);
        }

        [Test]
        public void DuplicateSpaceCannotReplaceTheExistingSubscription()
        {
            using var fixture = new Fixture();
            fixture.Create();
            fixture.Create();
            using var space = new CollisionSpace2D(fixture.Agency);
            SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[0], new object());
            SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[1], new object());
            Assert.Throws<InvalidOperationException>(() => new CollisionSpace2D(fixture.Agency));
            var enters = 0;
            space.CollisionEnter += _ => enters++;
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
            using var space = new CollisionSpace2D(fixture.Agency);
            var foreign = other.Create();
            Assert.Throws<ArgumentException>(() => SpatialTestEvents2D.Bind(space, foreign, new object()));
            Assert.That(foreign.IsValid, Is.True);
            var dead = fixture.Create();
            dead.Dispose();
            Assert.Throws<ObjectDisposedException>(() => SpatialTestEvents2D.Bind(space, dead, new object()));
        }

        [TestCase(SpatialSimulationMode.Manual, 1)]
        [TestCase(SpatialSimulationMode.External, 0)]
        public void UpdateDrainsEventsButOnlyManualModeAdvancesTheEngine(SpatialSimulationMode mode, int expected)
        {
            using var fixture = new Fixture(mode);
            fixture.Create();
            fixture.Create();
            using var space = new CollisionSpace2D(fixture.Agency);
            var first = SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[0], new object());
            var second = SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[1], new object());
            var enters = 0;
            SpatialTestEvents2D.For(first).CollisionEnter += pair => { Assert.That(pair.Other(first),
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
            using var space = new CollisionSpace2D(fixture.Agency);
            SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[0], new object());
            SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[1], new object());
            var inside = false;
            var enters = 0;
            fixture.OnAdvance = () => { inside = true; fixture.Send(true); inside = false; };
            space.CollisionEnter += _ => { Assert.That(inside, Is.False); enters++; };
            space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
        }

        [Test]
        public void CreatedShapesUseTheSameHandleMappingAndSettings()
        {
            using var fixture = new Fixture();
            using var space = new CollisionSpace2D(fixture.Agency);
            var collider = space.CreateBoxCollider(new object(), Vector2.One * 3f);
            Assert.That(collider.ColliderObject, Is.SameAs(fixture.ColliderObjects[0]));
            Assert.That(collider.Size, Is.EqualTo(Vector2.One * 3f));
            collider.Size = Vector2.One * 5f;
            Assert.That(collider.Size, Is.EqualTo(Vector2.One * 5f));
            Assert.That(space.OverlapBox(new Transform2D(Vector2.Zero, 0f), Vector2.One)[0], Is.SameAs(collider));
        }

        [Test]
        public void UnboundEventsAreNotReplayedAfterBinding()
        {
            using var fixture = new Fixture();
            fixture.Create();
            fixture.Create();
            using var space = new CollisionSpace2D(fixture.Agency);
            SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[0], new object());
            fixture.Send(true);
            SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[1], new object());
            var enters = 0;
            space.CollisionEnter += _ => enters++;
            space.Update(0.02f);
            Assert.That(enters, Is.Zero);
            fixture.Send(true, 2);
            space.Update(0.02f);
            Assert.That(enters, Is.EqualTo(1));
        }

        [Test]
        public void DisposalAndExternalInvalidationReleaseEachConnectionOnce()
        {
            using var fixture = new Fixture();
            var colliderObject = fixture.Create();
            using var space = new CollisionSpace2D(fixture.Agency);
            var collider = SpatialTestEvents2D.Bind(space, colliderObject, new object());
            var events = 0;
            SpatialTestEvents2D.For(collider).Disposed += () => events++;
            colliderObject.Dispose();
            Assert.That(collider.IsDisposed, Is.True);
            Assert.That(events, Is.EqualTo(1));
            Assert.That(fixture.Sources[0].Releases, Is.EqualTo(1));
            fixture.Alive = false;
            Assert.That(space.IsValid, Is.False);
            Assert.That(space.IsDisposed, Is.True);
            Assert.That(fixture.Releases, Is.EqualTo(1));
            Assert.That(fixture.Disconnects, Is.EqualTo(1));
        }

        [Test]
        public void InvalidAgencyNotificationIsHandledAfterTheEngineBoundary()
        {
            using var fixture = new Fixture();
            using var space = new CollisionSpace2D(fixture.Agency);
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
            using var space = new CollisionSpace2D(fixture.Agency);
            SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[0], new object());
            SpatialTestEvents2D.Bind(space, fixture.ColliderObjects[1], new object());
            var exits = 0;
            space.CollisionEnter += _ => fixture.Send(false);
            space.CollisionExit += _ => exits++;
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
            using var space = new CollisionSpace2D(fixture.Agency);
            var colliders = new List<ColliderHandle2D>();
            foreach (var action in history)
            {
                switch (action)
                {
                    case "Create": fixture.Create(); break;
                    case "Bind":
                        foreach (var colliderObject in fixture.ColliderObjects)
                        {
                            if (!colliderObject.IsValid || colliderObject.Handle != null) continue;
                            colliders.Add(SpatialTestEvents2D.Bind(space, colliderObject, new object()));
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
                var expected = new List<ColliderHandle2D>();
                foreach (var collider in colliders)
                    if (collider.IsValid) expected.Add(collider);
                Assert.That(space.OverlapBox(new Transform2D(Vector2.Zero, 0f), Vector2.One),
                    Is.EquivalentTo(expected));
                Assert.That(fixture.Advances, Is.Zero);
                foreach (var source in fixture.Sources) Assert.That(source.Releases, Is.InRange(0, 1));
            }
            space.Dispose();
            Assert.That(fixture.Releases, Is.EqualTo(1));
            foreach (var source in fixture.Sources) Assert.That(source.Releases, Is.EqualTo(1));
        }
    }
}
