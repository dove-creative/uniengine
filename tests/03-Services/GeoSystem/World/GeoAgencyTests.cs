using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.GeoSystem.World;
using BlackThunder.UniEngine.Objects;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemWorld")]
    public class GeoAgencyTests
    {
        private GeoAgency _world;
        private List<GeoWorldChange> _changes;

        [SetUp]
        public void SetUp()
        {
            _world = GeoWorldScene.CreateAgency();
            _changes = new List<GeoWorldChange>();
            _world.EventHub.Connect(this).OnUpdated(change => _changes.Add(change));
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        // Each kind of data, with every value set to something that is not its default.
        private static IEnumerable<GeoData> FullData()
        {
            yield return new NodeData
            {
                Kind = GeoKinds.PlanarHold,
                Segments = new ulong[] { 7, 5 },
                PlanarPosition = new Vector2(1, 2),
                SolidPosition = new Vector3(3, 4, 5),
                Pin = new PinData(9, new Location(0.25f, LocationKind.Rate, false)),
            };
            yield return new SegmentData
            {
                Kind = GeoKinds.PlanarRoute,
                From = 3,
                To = 4,
                Length = 6.5f,
                TraversalOptions = TraversalOptions.Backward,
                Epsilon = 0.5f,
                Hinges = new[]
                {
                    new Hinge<Vector2, float>(Vector2.Zero, 0f, 0f),
                    new Hinge<Vector2, float>(new Vector2(6.5f, 0), 0f, 6.5f),
                },
                Up = Vector3.UnitZ,
                Views = new[] { new ViewData(8, false), new ViewData(9, true, new Location(1), new Location(2)) },
            };
            yield return new HandleData
            {
                Kind = GeoKinds.PlanarHandle,
                PlanarPosition = new Vector2(1, 2),
                SolidPosition = new Vector3(3, 4, 5),
            };
            yield return new ShaperData
            {
                Kind = GeoKinds.Offset,
                References = new[] { ("Source", 8UL) },
                Values = new[] { ("Distance", 1.5f) },
            };
            yield return new ShaperEntryData
            {
                Kind = GeoKinds.ShaperEntry,
                Shaper = 6,
                Segment = 7,
                Values = new[] { ("Resolution", 12f) },
                Handles = new ulong[] { 3, 2 },
            };
            yield return new PathData { Kind = GeoKinds.Path, From = 2, Arrows = new ulong[] { 5, 4 } };
            yield return new TracerData
            {
                Kind = GeoKinds.PlanarTracer,
                Route = 4,
                Segment = 5,
                Location = new Location(2f, isForward: false),
                LocationBasis = LocationBasis.Segment,
                MoveFailureOption = MoveFailureOption.TrackingFailure,
                ReservedRoutes = new[] { 2, 0 },
                Transform = new Transform2D(new Vector2(1, 2), 30f),
            };
            yield return new GroupData
            {
                Nodes = new[] { (1UL, 0) },
                Segments = new[] { (2UL, 1) },
                Paths = new[] { (3UL, 2) },
                ChildGroups = new[] { (4UL, 3) },
                Handles = new[] { (5UL, 4) },
                Shapers = new[] { (6UL, 5) },
                Holds = new[] { (7UL, 6) },
                Routes = new[] { (8UL, 7) },
                Tracers = new[] { (9UL, 8) },
            };
        }

        // The same kinds with nothing but what each of them always has.
        private static IEnumerable<GeoData> EmptyData()
        {
            yield return new NodeData { Kind = GeoKinds.PlanarHold };
            yield return new SegmentData { Kind = GeoKinds.PlanarRoute };
            yield return new HandleData { Kind = GeoKinds.PlanarHandle };
            yield return new ShaperData { Kind = GeoKinds.Offset };
            yield return new ShaperEntryData { Kind = GeoKinds.ShaperEntry };
            yield return new PathData { Kind = GeoKinds.Path };
            yield return new TracerData { Kind = GeoKinds.PlanarTracer };
            yield return new GroupData();
        }

        [Test]
        public void EveryValueSurvivesARoundTrip()
        {
            foreach (var (full, empty) in FullData().Zip(EmptyData(), (full, empty) => (full, empty)))
            {
                var id = _world.NewId();
                foreach (var data in new[] { full, empty, full })
                {
                    _world.Set(id, data);
                    Assert.That(_world.TryGet<GeoData>(id, out var read), Is.True);
                    Assert.That(read, Is.EqualTo(data), data.GetType().Name);
                    Assert.That(_world.TryGetKind(id, out var entity, out var kind), Is.True);
                    Assert.That((entity, kind), Is.EqualTo((data.Entity, data.Kind)));
                }
            }

            Assert.That(_world.Count, Is.EqualTo(8));
        }

        [Test]
        public void TryGetTellsMissingEntitiesAndOtherTypes()
        {
            _world.Set(1, new HandleData { Kind = GeoKinds.PlanarHandle });

            Assert.That(_world.TryGet<NodeData>(1, out var node), Is.False);
            Assert.That(node, Is.Null);
            Assert.That(_world.TryGet<HandleData>(2, out _), Is.False);
            Assert.That(_world.TryGetKind(2, out _, out var kind), Is.False);
            Assert.That(kind, Is.Null);
        }

        [Test]
        public void IdsAreNeverGivenTwice()
        {
            Assert.That(_world.NewId(), Is.EqualTo(1));
            _world.Set(10, Node());
            Assert.That(_world.NextId, Is.EqualTo(11));
            _world.Set(4, Node());
            Assert.That(_world.NextId, Is.EqualTo(11));

            Assert.That(_world.Delete(10), Is.True);
            Assert.That(_world.Delete(10), Is.False);
            Assert.That(_world.NewId(), Is.EqualTo(11));
            Assert.That(_world.Count, Is.EqualTo(1));
        }

        [Test]
        public void EntitiesKeepTheirIdsWhenOthersComeAndGo()
        {
            for (ulong id = 1; id <= 50; id++) _world.Set(id, Node(id));
            for (ulong id = 1; id <= 50; id += 2) _world.Delete(id);
            for (ulong id = 51; id <= 80; id++) _world.Set(id, Node(id));

            var ids = new List<ulong>();
            _world.CollectIds(GeoEntity.Node, ids);
            var expected = Enumerable.Range(1, 80).Select(id => (ulong)id).Where(id => id > 50 || id % 2 == 0);
            Assert.That(ids, Is.EquivalentTo(expected));
            foreach (var id in ids)
            {
                _world.TryGet<NodeData>(id, out var node);
                Assert.That(node.PlanarPosition, Is.EqualTo(new Vector2(id, 0)));
            }
        }

        [Test]
        public void InvalidWritesAreErrorsAndChangeNothing()
        {
            _world.Set(1, Node());
            _changes.Clear();

            Assert.Throws<ArgumentOutOfRangeException>(() => _world.Set(0, Node()));
            Assert.Throws<ArgumentOutOfRangeException>(() => _world.Set(ulong.MaxValue, Node()));
            Assert.Throws<ArgumentNullException>(() => _world.Set(2, null));
            Assert.Throws<ArgumentException>(() => _world.Set(2, new NodeData()));
            Assert.Throws<ArgumentException>(() => _world.Set(1, new HandleData { Kind = GeoKinds.PlanarHandle }));
            Assert.Throws<ArgumentException>(() => _world.SetExtra(2, 1));

            Assert.That(_changes, Is.Empty);
            Assert.That(_world.Count, Is.EqualTo(1));
            Assert.That(_world.NextId, Is.EqualTo(2));
        }

        [Test]
        public void OnlyAnEmptyWorldBecomesAnotherOne()
        {
            var id = Guid.NewGuid();
            Assert.That(_world.Id, Is.Not.EqualTo(Guid.Empty));
            _world.Restore(id, 20);
            Assert.That((_world.Id, _world.NextId, _world.NewId()), Is.EqualTo((id, 20UL, 20UL)));

            _world.Set(20, Node());
            Assert.Throws<InvalidOperationException>(() => _world.Restore(Guid.NewGuid(), 1));
            Assert.That(_world.Id, Is.EqualTo(id));
        }

        [Test]
        public void ExtraDataIsKeptByTypeBesideTheValuesOfTheEntity()
        {
            _world.Set(1, Node());
            Assert.That(_world.TryGetExtra<int>(1, out _), Is.False);
            Assert.That(_world.TryGetExtraBuffer<int>(1, out _), Is.False);

            _world.SetExtra(1, 7);
            _world.SetExtraBuffer<int>(1, new[] { 1, 2, 3 });
            _world.SetExtra(1, new Vector3(1, 2, 3));
            _world.Set(1, Node(5));

            Assert.That(_world.TryGetExtra<int>(1, out var value) ? value : 0, Is.EqualTo(7));
            Assert.That(_world.TryGetExtraBuffer<int>(1, out var buffer), Is.True);
            Assert.That(buffer, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(_world.TryGetExtra<Vector3>(1, out var vector), Is.True);
            Assert.That(vector, Is.EqualTo(new Vector3(1, 2, 3)));

            _changes.Clear();
            _world.SetExtra(1, 7);
            _world.SetExtraBuffer<int>(1, new[] { 1, 2, 3 });
            Assert.That(_changes, Is.Empty);
            _world.SetExtraBuffer<int>(1, ReadOnlySpan<int>.Empty);
            Assert.That(_world.TryGetExtraBuffer(1, out buffer) && buffer.Count == 0, Is.True);
            AssertChange(_changes.Single(), changed: new ulong[] { 1 });
        }

        [Test]
        public void EveryWayOfPointingIsFoundOnlyWhenAskedFor()
        {
            const ulong Target = 1;
            var referrers = new (GeoReferences Reference, GeoData Data)[]
            {
                (GeoReferences.SegmentEnds, new SegmentData { Kind = GeoKinds.NavSegment, From = Target }),
                (GeoReferences.SegmentEnds, new SegmentData { Kind = GeoKinds.NavSegment, To = Target }),
                (GeoReferences.Pins, new NodeData { Kind = GeoKinds.PlanarHold, Pin = new PinData(Target) }),
                (GeoReferences.Pins,
                    new NodeData { Kind = GeoKinds.PlanarHold, Pin = new PinData(Target, new Location(1)) }),
                (GeoReferences.Views, new SegmentData
                {
                    Kind = GeoKinds.PlanarRoute, Views = new[] { new ViewData(99, true), new ViewData(Target, true) },
                }),
                (GeoReferences.ShaperReferences,
                    new ShaperData { Kind = GeoKinds.Offset, References = new[] { ("Source", Target) } }),
                (GeoReferences.EntryShapers, new ShaperEntryData { Kind = GeoKinds.ShaperEntry, Shaper = Target }),
                (GeoReferences.EntrySegments, new ShaperEntryData { Kind = GeoKinds.ShaperEntry, Segment = Target }),
                (GeoReferences.EntryHandles,
                    new ShaperEntryData { Kind = GeoKinds.ShaperEntry, Handles = new ulong[] { 99, Target } }),
                (GeoReferences.Paths, new PathData { Kind = GeoKinds.Path, From = Target }),
                (GeoReferences.Paths, new PathData { Kind = GeoKinds.Path, Arrows = new ulong[] { 99, Target } }),
                (GeoReferences.Tracers, new TracerData { Kind = GeoKinds.PlanarTracer, Route = Target }),
                (GeoReferences.Tracers, new TracerData { Kind = GeoKinds.PlanarTracer, Segment = Target }),
                (GeoReferences.Groups, new GroupData { Tracers = new[] { (Target, 0) } }),
            };
            // The Segments of a Node are no reference of their own.
            _world.Set(Target, new NodeData { Kind = GeoKinds.PlanarNode, Segments = new[] { Target } });
            for (int i = 0; i < referrers.Length; i++) _world.Set((ulong)i + 2, referrers[i].Data);

            foreach (GeoReferences asked in Enum.GetValues(typeof(GeoReferences)))
            {
                var found = new List<ulong>();
                _world.CollectReferrers(new HashSet<ulong> { Target }, asked, found);
                var expected = Enumerable.Range(0, referrers.Length)
                    .Where(i => (referrers[i].Reference & asked) != 0).Select(i => (ulong)i + 2);
                Assert.That(found, Is.EquivalentTo(expected), asked.ToString());
            }

            var none = new List<ulong>();
            _world.CollectReferrers(new HashSet<ulong> { 50 }, GeoReferences.All, none);
            _world.CollectReferrers(new HashSet<ulong>(), GeoReferences.All, none);
            Assert.That(none, Is.Empty);
        }

        [Test]
        public void CollectIdsGoesByEntityAndKind()
        {
            _world.Set(1, new SegmentData { Kind = GeoKinds.NavSegment });
            _world.Set(2, new SegmentData { Kind = GeoKinds.PlanarRoute });
            _world.Set(3, Node());

            Assert.That(Ids(GeoEntity.Segment), Is.EquivalentTo(new ulong[] { 1, 2 }));
            Assert.That(Ids(GeoEntity.Segment, GeoKinds.PlanarRoute), Is.EqualTo(new ulong[] { 2 }));
            Assert.That(Ids(GeoEntity.Tracer), Is.Empty);

            List<ulong> Ids(GeoEntity entity, string kind = null)
            {
                var ids = new List<ulong>();
                _world.CollectIds(entity, ids, kind);
                return ids;
            }
        }

        // Changes
        [Test]
        public void AChangeIsToldOfOnceForTheOutermostScope()
        {
            _world.Set(1, Node());
            _world.Set(2, Node());
            _changes.Clear();

            using (_world.BeginChange())
            {
                using (_world.BeginChange()) _world.Set(9, Node());
                _world.Set(5, Node());
                _world.Set(1, Node(3));
                _world.Delete(2);
                Assert.That(_changes, Is.Empty);
            }

            AssertChange(_changes.Single(), new ulong[] { 5, 9 }, new ulong[] { 1 }, new ulong[] { 2 });
        }

        [Test]
        public void WhatIsUndoneInAScopeIsNotToldOf()
        {
            _world.Set(1, Node());
            _changes.Clear();

            _world.Set(1, Node());
            using (_world.BeginChange())
            {
                _world.Set(2, Node());
                _world.Delete(2);
            }
            Assert.That(_changes, Is.Empty);

            using (_world.BeginChange())
            {
                _world.Delete(1);
                _world.Set(1, Node(4));
            }
            AssertChange(_changes.Single(), changed: new ulong[] { 1 });
        }

        [Test]
        public void AChangeByAListenerIsToldOfNext()
        {
            _world.EventHub.Connect(new object()).OnUpdated(change =>
            {
                if (change.Created.Contains(1UL)) _world.Set(2, Node());
            });

            _world.Set(1, Node());

            Assert.That(_changes, Has.Count.EqualTo(2));
            AssertChange(_changes[0], created: new ulong[] { 1 });
            AssertChange(_changes[1], created: new ulong[] { 2 });
        }

        // Edits
        [Test]
        public void OnlyTheOwnerWritesWhatItCheckedOut()
        {
            var owner = new object();
            for (ulong id = 1; id <= 3; id++) _world.Set(id, Node());
            _world.CheckOut(owner, new ulong[] { 1 }, new ulong[] { 2 });

            Assert.That(_world.IsCheckedOut(1), Is.True);
            Assert.That(_world.IsCheckedOut(2), Is.False);
            Assert.Throws<InvalidOperationException>(() => _world.Set(1, Node(5)));
            Assert.Throws<InvalidOperationException>(() => _world.Delete(1));
            Assert.Throws<InvalidOperationException>(() => _world.SetExtra(1, 5));
            Assert.Throws<InvalidOperationException>(() => _world.Set(2, Node(5)));
            Assert.DoesNotThrow(() => _world.Set(1, Node()), "Equal values change nothing.");
            Assert.DoesNotThrow(() => _world.Set(3, Node(5)));

            using (_world.BeginChange(owner))
            {
                _world.Set(1, Node(5));
                _world.Set(2, Node(5));
            }
            Assert.Throws<InvalidOperationException>(() => _world.Set(1, Node(6)));

            _world.CheckIn(owner);
            Assert.That(_world.IsCheckedOut(1), Is.False);
            Assert.DoesNotThrow(() => _world.Set(1, Node(6)));
            Assert.DoesNotThrow(() => _world.Set(2, Node(6)));
        }

        [Test]
        public void EditsShareOnlyWhatBothOfThemRead()
        {
            var (first, second) = (new object(), new object());
            _world.CheckOut(first, new ulong[] { 1 }, new ulong[] { 2 });

            Assert.DoesNotThrow(() => _world.CheckOut(second, new ulong[] { 3 }, new ulong[] { 2 }));
            Assert.Throws<InvalidOperationException>(
                () => _world.CheckOut(second, new ulong[] { 4, 1 }, Array.Empty<ulong>()));
            Assert.Throws<InvalidOperationException>(
                () => _world.CheckOut(second, new ulong[] { 2 }, Array.Empty<ulong>()));
            Assert.Throws<InvalidOperationException>(
                () => _world.CheckOut(second, Array.Empty<ulong>(), new ulong[] { 1 }));
            Assert.That(_world.IsCheckedOut(4), Is.False, "A failed check-out reserves nothing.");

            // An edit can go on to write what only it reads.
            _world.CheckIn(first);
            Assert.DoesNotThrow(() => _world.CheckOut(second, new ulong[] { 2 }, Array.Empty<ulong>()));
            Assert.That(_world.IsCheckedOut(2), Is.True);
            _world.CheckOut(second, Array.Empty<ulong>(), new ulong[] { 2 });
            Assert.That(_world.IsCheckedOut(2), Is.True);
        }

        [Test]
        public void ADisposedWorldRefusesChanges()
        {
            var disposed = false;
            _world.EventHub.Connect(new object()).OnDisposed(() => disposed = true);
            var scope = _world.BeginChange();
            _world.Set(1, Node());
            _world.Dispose();
            _world.Dispose();
            scope.Dispose();

            Assert.That(disposed, Is.True);
            Assert.That(_changes, Is.Empty);
            Assert.Throws<ObjectDisposedException>(() => _world.Set(1, Node()));
            Assert.Throws<ObjectDisposedException>(() => _world.NewId());
        }

        private static NodeData Node(float x = 0f) =>
            new() { Kind = GeoKinds.PlanarNode, PlanarPosition = new Vector2(x, 0) };

        private static void AssertChange(
            GeoWorldChange change, ulong[] created = null, ulong[] changed = null, ulong[] deleted = null)
        {
            Assert.That(change.Created, Is.EqualTo(created ?? Array.Empty<ulong>()));
            Assert.That(change.Changed, Is.EqualTo(changed ?? Array.Empty<ulong>()));
            Assert.That(change.Deleted, Is.EqualTo(deleted ?? Array.Empty<ulong>()));
        }
    }
}
