using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class RayManagerStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomRayLifetime(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Register", "Remove", "Toggle", "Refresh", "World", "Replace" },
                history =>
                {
                    using var world = new SpatialFixture2D();
                    var manager = world.Space.RayManager;
                    var registered = false;
                    var enabled = true;
                    var queries = 0;
                    var ray = new Ray<Vector2>(Vector2.Zero, Vector2.UnitX);
                    foreach (var action in history)
                    {
                        switch (action)
                        {
                            case "Register":
                                if (!registered) manager.Register(ray);
                                registered = true;
                                break;
                            case "Remove":
                                Assert.That(manager.Unregister(ray), Is.EqualTo(registered));
                                registered = false;
                                break;
                            case "Toggle":
                                enabled = !enabled;
                                ray.Enabled = enabled;
                                break;
                            case "Refresh":
                                if (enabled && registered) queries++;
                                manager.Update();
                                break;
                            case "World":
                                world.Space.Update(0.02f);
                                break;
                            case "Replace":
                                ray.Dispose();
                                ray = new Ray<Vector2>(Vector2.Zero, Vector2.UnitX);
                                registered = false;
                                enabled = true;
                                break;
                        }
                        Assert.That(manager.Queries.Count, Is.EqualTo(registered ? 1 : 0));
                        Assert.That(world.QueryCount, Is.EqualTo(queries));
                    }
                    ray.Dispose();
                }), seed);
    }
}
