using System;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.SelectionSystem;
using NUnit.Framework;
using Selection = BlackThunder.UniEngine.SelectionSystem.SelectionSystem;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SelectionSystem")]
    public class SharedRayStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomSharedRayConsumers(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Refresh", "Focus", "First", "Next", "Move", "Toggle", "Reconnect" }, Verify), seed);

        private static void Verify(string[] history)
        {
            using var world = new SpatialFixture3D();
            using var selection = new Selection();
            using var other = new Selection();
            world.Hits.Add(new(world.First, Vector3.One, Vector3.UnitY, 1));
            world.Hits.Add(new(world.Second, Vector3.One, Vector3.UnitY, 2));
            var ray = selection.CreateRay(world.Space, Vector3.Zero, Vector3.UnitZ);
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
                        world.Space.RayManager.Update();
                        ready = enabled;
                        if (enabled) queries++;
                        break;
                    case "Move":
                        ray.Origin += Vector3.UnitY;
                        ready = false;
                        last = -1;
                        break;
                    case "Reconnect":
                        Assert.That(world.Space.RayManager.Unregister(ray), Is.True);
                        Assert.Throws<InvalidOperationException>(() => other.RegisterQuery(world.Space, ray));
                        Assert.That(other.ReleaseQuery(ray), Is.False);
                        world.Space.RayManager.Register(ray);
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
