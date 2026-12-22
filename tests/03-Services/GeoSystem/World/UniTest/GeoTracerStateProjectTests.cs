using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniTest;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// Drives a Tracer of the domain and one of a world in the same way. Both have to do the same.
    /// </summary>
    [Category("GeoSystem")]
    [Category("GeoSystemWorld")]
    public class GeoTracerStateProjectTests
    {
        private class TracerModel : Model
        {
            public TracerScene Scene => (TracerScene)Subject;
            public int Step { get; set; }
        }

        private class TracerProject : CompactProject<TracerModel>, IDisposable
        {
            private readonly bool _isPoly;
            private readonly SceneKeeper<TracerScene> _scenes = new();


            public TracerProject(bool isPoly) : base(ExecutionMode.Inline) => _isPoly = isPoly;

            public void Dispose() => _scenes.Dispose();

            public override IEnumerable<CompactLab<TracerModel>> CreateCompactLabs(TracerModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return Operation("Create", (m, _) =>
                        m.Subject = _scenes.Add(new TracerScene(_isPoly)));
                    yield break;
                }

                _scenes.KeepOnly(model.Scene);
                yield return Operation("PlaceOnRoute", (m, random) => m.Scene.PlaceOnRoute(
                    random.Next(m.Scene.Routes.Count), GetLocation(random), (LocationBasis)random.Next(2)));
                yield return Operation("PlaceOnSegment", (m, random) => m.Scene.PlaceOnSegment(
                    random.Next(m.Scene.Segments.Count), GetLocation(random)));
                yield return Operation("SetTransform", (m, random) =>
                    m.Scene.SetTransform(GetPosition(random), random.Next(360)));
                yield return Operation("SetOption", (m, random) =>
                    m.Scene.SetOption((MoveFailureOption)random.Next(2)));
                yield return Operation("Reserve", (m, random) =>
                    m.Scene.Reserve(random.Next(3), random.Next(3), random.Next(5) - 1));
                yield return Operation("MoveALittle", (m, random) => m.Scene.Move((float)random.NextDouble() * 6));
                yield return Operation("MoveFar", (m, random) => m.Scene.Move((float)random.NextDouble() * 60));
                yield return Operation("MoveLaps", (m, random) => m.Scene.Move(random.Next(500, 2000)));
                yield return Operation("MoveNode", (m, random) =>
                    m.Scene.MoveNode(random.Next(m.Scene.Nodes.Count), GetPosition(random)));
            }

            private Location GetLocation(Random random)
            {
                var isRate = random.Next(2) == 0;
                return new Location((float)random.NextDouble() * (isRate ? 1f : 30f),
                    isRate ? LocationKind.Rate : LocationKind.Distance, random.Next(2) == 0);
            }

            private Vector2 GetPosition(Random random) => new(random.Next(-8, 22), random.Next(-4, 14));

            private CompactLab<TracerModel> Operation(string id, Action<TracerModel, Random> action) => new(id,
                actor: m => action(m, new Random(m.Step++)), asserter: m => m.Scene.AssertSame(2e-3f));
        }


        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
#if UNITY_2022_3_OR_NEWER
        // Unity ends an async test after three minutes otherwise.
        [Timeout(1800000)]
#endif
        public Task RandomDrives(int seed) => RunAsync(false, seed);

        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
#if UNITY_2022_3_OR_NEWER
        // Unity ends an async test after three minutes otherwise.
        [Timeout(1800000)]
#endif
        public Task RandomDrivesOfAPolyTracer(int seed) => RunAsync(true, seed);

        private static async Task RunAsync(bool isPoly, int seed)
        {
            using var project = new TracerProject(isPoly);
            await RandomContinuousTest.RunAsync(project, seed);
        }
    }
}
