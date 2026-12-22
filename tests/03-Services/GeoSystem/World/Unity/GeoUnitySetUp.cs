#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System.Numerics;
using BlackThunder.GeoSystem.World;
using BlackThunder.GeoSystem.World.Unity;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// Runs all tests of the GeoSystem worlds on Unity ECS instead of the basic agency.
    /// </summary>
    [SetUpFixture]
    public class GeoUnitySetUp
    {
        // The components that the tests have for data of user Kinds
        private struct Number : IComponentData { public int Value; }
        private struct NumberElement : IBufferElementData { public int Value; }
        private struct Reference : IComponentData { public ulong Id; }
        private struct Direction : IComponentData { public float3 Value; }
        private struct PointElement : IBufferElementData { public float2 Value; }


        // Content
        [OneTimeSetUp]
        public void SetUp() => GeoWorldScene.CreateAgency = CreateAgency;

        private static GeoAgency CreateAgency()
        {
            var agency = new GeoAgencyUnity();
            agency.Map<int, Number>();
            agency.MapBuffer<int, NumberElement>();
            agency.Map<ulong, Reference>();
            agency.Map<Vector3, Direction>();
            agency.MapBuffer<Vector2, PointElement>();
            return agency;
        }
    }
}
#endif
