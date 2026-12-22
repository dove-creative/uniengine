#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.GeoSystem.World;
using BlackThunder.GeoSystem.World.Unity;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using EcsWorld = Unity.Entities.World;
using GeoAgencyFriflo = BlackThunder.GeoSystem.World.Friflo.GeoAgencyFriflo;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// What only the agency of Unity has. All that it shares with the other one is in the tests of the world.
    /// </summary>
    [Category("GeoSystemWorldUnity")]
    public class GeoAgencyUnityTests
    {
        // Internal
        private struct Weight : IComponentData { public float Value; }
        private struct Load : IComponentData { public float Value; }
        private struct WeightElement : IBufferElementData { public float Value; }
        private struct Pair : IComponentData { public float2 Value; }

        private EcsWorld _world;


        // Content --------------------
        [SetUp]
        public void SetUp() => _world = new EcsWorld("Test");

        [TearDown]
        public void TearDown()
        {
            if (_world.IsCreated) _world.Dispose();
        }

        // Worlds --------------------
        [Test]
        public void AWorldOfTheUserStaysWithoutTheEntitiesOfTheAgency()
        {
            var other = _world.EntityManager.CreateEntity(typeof(Weight));
            var agency = new GeoAgencyUnity(_world);
            agency.Set(1, new NodeData { Kind = GeoKinds.PlanarNode, PlanarPosition = new Vector2(1, 2) });
            Assert.That(agency.EcsWorld, Is.SameAs(_world));
            Assert.Throws<InvalidOperationException>(() => _ = new GeoAgencyUnity(_world));

            agency.Dispose();
            Assert.That(_world.IsCreated, Is.True);
            Assert.That(_world.EntityManager.Exists(other), Is.True);
            using var query = _world.EntityManager.CreateEntityQuery(typeof(GeoKey));
            Assert.That(query.CalculateEntityCount(), Is.Zero);
            Assert.DoesNotThrow(() => new GeoAgencyUnity(_world).Dispose());
        }

        [Test]
        public void AnAgencyEndsAlsoAfterItsWorld()
        {
            var agency = new GeoAgencyUnity(_world);
            agency.Set(1, new NodeData { Kind = GeoKinds.NavNode });
            _world.Dispose();
            Assert.DoesNotThrow(agency.Dispose);

            var own = new GeoAgencyUnity();
            var world = own.EcsWorld;
            own.Dispose();
            Assert.That(world.IsCreated, Is.False);
            Assert.Throws<ArgumentException>(() => _ = new GeoAgencyUnity(world));
        }

        // Components --------------------
        [Test]
        public void SystemsOfTheUserReadTheComponents()
        {
            using var agency = new GeoAgencyUnity(_world);
            agency.Set(1, new NodeData { Kind = GeoKinds.PlanarNode, PlanarPosition = new Vector2(1, 2) });
            agency.Set(2, new ShaperData
            {
                Kind = GeoKinds.Join,
                Values = GeoList.OfNamed(new Dictionary<string, float> { ["SourceSide"] = 1f, ["TargetSide"] = 0f }),
            });

            Assert.That(agency.TryGetEntity(1, out var node), Is.True);
            Assert.That(agency.TryGetEntity(9, out _), Is.False);
            var key = _world.EntityManager.GetComponentData<GeoKey>(node);
            Assert.That((key.Id, key.Entity), Is.EqualTo((1UL, GeoEntity.Node)));
            Assert.That(key.Kind, Is.EqualTo(agency.GetNameNumber(GeoKinds.PlanarNode)));
            Assert.That(agency.GetName(key.Kind), Is.EqualTo(GeoKinds.PlanarNode));
            Assert.That(_world.EntityManager.GetComponentData<PlanarPosition>(node).Value,
                Is.EqualTo(new float2(1, 2)));

            agency.TryGetEntity(2, out var shaper);
            var values = _world.EntityManager.GetBuffer<ShaperValue>(shaper);
            Assert.That(values.Length, Is.EqualTo(2));
            Assert.That(values[0].Name, Is.EqualTo(agency.GetNameNumber("SourceSide")));
        }

        [Test]
        public void ADisabledEntityIsStillAPartOfTheWorld()
        {
            using var agency = new GeoAgencyUnity(_world);
            agency.Set(1, new NodeData { Kind = GeoKinds.NavNode, Segments = new[] { 2UL } });
            agency.Set(2, new SegmentData { Kind = GeoKinds.NavSegment, From = 1 });
            agency.TryGetEntity(2, out var segment);
            _world.EntityManager.SetEnabled(segment, false);

            var found = new List<ulong>();
            agency.CollectReferrers(new HashSet<ulong> { 1 }, GeoReferences.All, found);
            agency.CollectIds(GeoEntity.Segment, found);
            Assert.That(found, Is.EqualTo(new[] { 2UL, 2UL }));
        }

        // Data of user Kinds --------------------
        [Test]
        public void DataWithoutAComponentCannotBeKept()
        {
            using var agency = new GeoAgencyUnity(_world);
            agency.Set(1, new NodeData { Kind = "User.Sign" });
            Assert.Throws<NotSupportedException>(() => agency.SetExtra(1, 2f));

            agency.Map<float, Weight>();
            agency.SetExtra(1, 2f);
            Assert.That(agency.HasExtra(1), Is.True);
            Assert.Throws<NotSupportedException>(() => agency.SetExtraBuffer<float>(1, new[] { 1f }));
            agency.TryGetEntity(1, out var entity);
            Assert.That(_world.EntityManager.GetComponentData<Weight>(entity).Value, Is.EqualTo(2f));

            agency.MapBuffer<float, WeightElement>();
            agency.SetExtraBuffer<float>(1, new[] { 1f, 3f });
            Assert.That(_world.EntityManager.GetBuffer<WeightElement>(entity)[1].Value, Is.EqualTo(3f));
            Assert.That(agency.TryGetExtra<float>(1, out var weight) ? weight : 0f, Is.EqualTo(2f));
        }

        [Test]
        public void AComponentIsForOneTypeOfTheSameSize()
        {
            using var agency = new GeoAgencyUnity(_world);
            agency.Map<float, Weight>();
            Assert.Throws<ArgumentException>(() => agency.Map<float, Load>());
            Assert.Throws<ArgumentException>(() => agency.Map<int, Weight>());
            Assert.Throws<ArgumentException>(() => agency.Map<double, Load>());
            Assert.Throws<ArgumentException>(() => agency.Map<float, Pair>());
            Assert.DoesNotThrow(() => agency.Map<Vector2, Pair>());
        }

        // Tracers --------------------
        [Test]
        public void ManyTracersMoveAtOnceAsEachWouldAlone()
        {
            const int Count = 5000;
            using var agency = new GeoAgencyUnity();
            using var single = new GeoAgencyFriflo();
            var moves = new TracerMove[Count];
            foreach (var world in new GeoAgency[] { agency, single })
            {
                AddRing(world, 40);
                for (int i = 0; i < Count; i++)
                {
                    world.Set((ulong)(1000 + i), new TracerData
                    {
                        Kind = GeoKinds.PlanarTracer, Segment = (ulong)(101 + i % 40),
                        LocationBasis = LocationBasis.Segment, Location = new Location(i % 7, isForward: i % 2 == 0),
                    });
                    moves[i] = new TracerMove((ulong)(1000 + i), i % 113);
                }

                world.MoveTracers(moves);
                Assert.That(moves.All(move => move.HasMoved && move.Remaining == 0f), Is.True);
            }

            for (int i = 0; i < Count; i++)
            {
                agency.TryGet<TracerData>((ulong)(1000 + i), out var actual);
                single.TryGet<TracerData>((ulong)(1000 + i), out var expected);
                Assert.That((actual.Segment, actual.Location.IsForward),
                    Is.EqualTo((expected.Segment, expected.Location.IsForward)));
                Assert.That(actual.Location.Value, Is.EqualTo(expected.Location.Value).Within(1e-3f));
                Assert.That(Vector2.Distance(actual.Transform.Value.Position, expected.Transform.Value.Position),
                    Is.LessThan(1e-3f));
            }
        }

        private static void AddRing(GeoAgency world, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var angle = 2 * Math.PI * i / count;
                var (before, after) = ((ulong)(101 + (i + count - 1) % count), (ulong)(101 + i));
                world.Set((ulong)(1 + i), new NodeData
                {
                    Kind = GeoKinds.PlanarNode,
                    PlanarPosition = new Vector2((float)(60 * Math.Cos(angle)), (float)(60 * Math.Sin(angle))),
                    Segments = new[] { before, after },
                });
            }

            for (int i = 0; i < count; i++)
            {
                var (from, to) = ((ulong)(1 + i), (ulong)(1 + (i + 1) % count));
                world.TryGet<NodeData>(from, out var start);
                world.TryGet<NodeData>(to, out var end);
                world.Set((ulong)(101 + i), new SegmentData
                {
                    Kind = GeoKinds.PlanarLinearSegment, From = from, To = to, Epsilon = 1e-5f,
                    Length = Vector2.Distance(start.PlanarPosition.Value, end.PlanarPosition.Value),
                    TraversalOptions = TraversalOptions.Both,
                });
            }
        }
    }
}
#endif
