using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SpatialSystem")]
    public class QueryManagerStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomQueryLifetime(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[]
                {
                    "Create first", "Dispose first", "Toggle first",
                    "Create second", "Dispose second", "Toggle second", "Refresh", "World",
                },
                Verify), seed);

        private static void Verify(string[] history)
        {
            using var world = new SpatialFixture2D();
            var manager = world.Space.QueryManager;
            var expected = new Dictionary<string, Ray<Vector2>>();
            var disposed = new List<Ray<Vector2>>();
            var queries = 0;

            foreach (var entry in history)
            {
                var parts = entry.Split(' ');
                var name = parts.Length == 2 ? parts[1] : null;
                switch (parts[0])
                {
                    case "Create":
                        if (expected.ContainsKey(name))
                            Assert.Throws<InvalidOperationException>(
                                () => new Ray<Vector2>(manager, name, Vector2.Zero, Vector2.UnitX));
                        else expected.Add(name, new Ray<Vector2>(manager, name, Vector2.Zero, Vector2.UnitX));
                        break;
                    case "Dispose":
                        if (!expected.Remove(name, out var removed)) break;
                        removed.Dispose();
                        disposed.Add(removed);
                        break;
                    case "Toggle":
                        if (expected.TryGetValue(name, out var toggled)) toggled.Enabled = !toggled.Enabled;
                        break;
                    case "Refresh":
                        queries += expected.Values.Count(query => query.Enabled);
                        manager.Update();
                        break;
                    case "World":
                        world.Space.Update(0.02f);
                        break;
                }

                // Disposing an old query again must not release the name from its successor.
                foreach (var query in disposed) query.Dispose();
                Assert.That(manager.Queries.Keys, Is.EquivalentTo(expected.Keys));
                foreach (var pair in expected)
                {
                    Assert.That(manager.TryFind(pair.Key, out var found), Is.True);
                    Assert.That(found, Is.SameAs(pair.Value));
                }
                Assert.That(world.QueryCount, Is.EqualTo(queries));
            }

            world.Space.Dispose();
            Assert.That(expected.Values.All(query => query.IsDisposed), Is.True);
        }
    }
}
