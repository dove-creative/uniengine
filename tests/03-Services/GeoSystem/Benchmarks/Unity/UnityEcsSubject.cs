#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.World.Unity;
using Unity.Collections;
using Unity.Entities;

namespace BlackThunder.UniEngine.Benchmarks
{
    /// <summary>
    /// The agency on Unity ECS, whose components can also be read without the agency.
    /// </summary>
    internal class UnityEcsSubject : AgencySubject
    {
        // Front
        // The profiler of Unity does not count the chunks, which have nearly all of the memory.
        public override long NativeMemory =>
            (long)_manager.UniversalQueryWithSystems.CalculateChunkCountWithoutFiltering() * ChunkSize;

        // Internal
        private const int ChunkSize = 16 * 1024;
        private readonly EntityManager _manager;
        private readonly EntityQuery _poses;


        // Content
        public UnityEcsSubject() : this(new GeoAgencyUnity()) { }
        private UnityEcsSubject(GeoAgencyUnity agency) : base(agency)
        {
            _manager = agency.EcsWorld.EntityManager;
            _poses = _manager.CreateEntityQuery(ComponentType.ReadOnly<PlanarPose>());
        }

        public override IEnumerable<(string Name, Action Run)> Others =>
            base.Others.Append(("Read components", ReadComponents));

        private void ReadComponents()
        {
            using var poses = _poses.ToComponentDataArray<PlanarPose>(Allocator.TempJob);
            var sum = 0d;
            foreach (var pose in poses) sum += pose.Position.x + pose.Position.y;
            if (double.IsNaN(sum)) throw new InvalidOperationException("A pose is broken.");
        }
    }
}
#endif
