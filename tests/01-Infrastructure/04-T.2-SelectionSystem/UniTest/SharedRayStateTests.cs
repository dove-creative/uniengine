using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SelectionSystem")]
    public class SharedRayStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomSharedRayConsumers(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Refresh", "Focus", "First", "Next", "Move", "Toggle", "Replace" }, Verify), seed);

        private static void Verify(string[] history)
        {
            using var world = new SpatialFixture3D();
            var manager = world.Space.QueryManager;
            world.Hits.Add(new(world.First, Vector3.One, Vector3.UnitY, 1));
            world.Hits.Add(new(world.Second, Vector3.One, Vector3.UnitY, 2));
            var ray = new Ray<Vector3>(manager, "aim", Vector3.Zero, Vector3.UnitZ);
            var click = new SharedRaySelector<Vector3>(ray);
            var focus = new SharedRaySelector<Vector3>(ray);
            var queries = 0;
            var enabled = true;
            var ready = false;
            var last = -1;
            foreach (var action in history)
            {
                switch (action)
                {
                    case "Refresh":
                        manager.Update();
                        ready = enabled;
                        if (enabled) queries++;
                        break;
                    case "Move":
                        ray.Origin += Vector3.UnitY;
                        ready = false;
                        last = -1;
                        break;
                    case "Replace":
                        ray.Dispose();
                        Assert.That(click.Select(), Is.Empty);
                        Assert.That(focus.Hit, Is.Null);
                        ray = new Ray<Vector3>(manager, "aim", Vector3.Zero, Vector3.UnitZ);
                        click = new SharedRaySelector<Vector3>(ray);
                        focus = new SharedRaySelector<Vector3>(ray);
                        enabled = true;
                        ready = false;
                        last = -1;
                        break;
                    case "Toggle":
                        enabled = !enabled;
                        ray.Enabled = enabled;
                        ready = false;
                        last = -1;
                        break;
                    case "Focus":
                        var highlighted = focus.Select();
                        if (ready) Assert.That(highlighted[0], Is.SameAs(world.First));
                        else Assert.That(highlighted, Is.Empty);
                        break;
                    case "First":
                    case "Next":
                        var selected = action == "First" ? click.Select() : click.SelectNext();
                        if (!ready) Assert.That(selected, Is.Empty);
                        else
                        {
                            last = action == "First" ? 0 : (last + 1) % 2;
                            Assert.That(selected[0], Is.SameAs(last == 0 ? world.First : world.Second));
                        }
                        break;
                }
                Assert.That(world.QueryCount, Is.EqualTo(queries));
            }
        }
    }
}
