using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniTest;
using NUnit.Framework;
using Selection = BlackThunder.UniEngine.SelectionSystem.SelectionSystem;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("SelectionSystem")]
    public class SelectionStateTests
    {
        private static readonly string[] _actions =
        {
            "Clean", "Add", "Remove", "Clear", "DisposeTarget", "ResetTarget", "DisposeSystem", "ResetSystem", "Next",
        };


        [Test]
        public async Task FixedSelectionLifetimePath()
        {
            var path = new[]
            {
                "Clean", "Add", "Next", "Next", "DisposeTarget", "Next", "Remove", "ResetTarget", "Add",
                "Clear", "DisposeSystem", "Clean", "DisposeTarget", "ResetSystem", "ResetTarget", "Clean",
            };
            var project = new InfrastructureContinuousProject(
                history => history.Length < path.Length ? new[] { path[history.Length] } : Array.Empty<string>(),
                Verify);
            var result = await project.Execute(path.Length);
            Assert.That(result.AllSucceed(out var cancelled), Is.True);
            Assert.That(cancelled, Is.False);
        }

        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomSelectionLifetimePath(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => _actions, Verify), seed);

        private static void Verify(string[] history)
        {
            using var world = new SpatialFixture3D();
            var handles = new[] { SelectionTests.CreateCollider(world), SelectionTests.CreateCollider(world) };
            var system = new Selection();
            var expected = new HashSet<int>();
            var ray = new SelectionTests.TestRay();
            var last = -1;
            try
            {
                foreach (var action in history)
                {
                    if (action == "DisposeTarget") { handles[0].Dispose(); expected.Remove(0); }
                    else if (action == "ResetTarget")
                    {
                        handles[0].Dispose();
                        expected.Remove(0);
                        handles[0] = SelectionTests.CreateCollider(world);
                        if (last == 0) last = -1;
                    }
                    else if (action == "DisposeSystem") { system.Dispose(); expected.Clear(); }
                    else if (action == "ResetSystem")
                    {
                        system.Dispose();
                        system = new Selection();
                        expected.Clear();
                    }
                    else if (action == "Next")
                    {
                        ray.Candidates.Clear();
                        ray.Candidates.AddRange(handles);
                        var live = Enumerable.Range(0, handles.Length).Where(i => !handles[i].IsDisposed).ToList();
                        last = live[(live.IndexOf(last) + 1) % live.Count];
                        Assert.That(ray.SelectNext().Single(), Is.SameAs(handles[last]));
                    }
                    else
                    {
                        var type = action == "Add" ? SelectType.Additional
                            : action == "Remove" ? SelectType.Subtractive : SelectType.Clean;
                        var selected = action == "Clear" ? Array.Empty<ColliderHandle3D>()
                            : action == "Clean" ? handles : new[] { handles[0] };
                        if (system.IsDisposed)
                            Assert.Throws<ObjectDisposedException>(() => system.Select(selected, type));
                        else
                        {
                            if (type == SelectType.Clean) expected.Clear();
                            foreach (var handle in selected)
                            {
                                if (handle.IsDisposed) continue;
                                var index = Array.IndexOf(handles, handle);
                                if (type == SelectType.Subtractive) expected.Remove(index);
                                else expected.Add(index);
                            }
                            system.Select(selected, type);
                        }
                    }
                    Assert.That(system.Selections, Is.EquivalentTo(expected.Select(i => handles[i])));
                    Assert.That(system.Selections.All(handle => !handle.IsDisposed), Is.True);
                }
            }
            finally
            {
                system.Dispose();
                foreach (var handle in handles) handle.Dispose();
            }
        }
    }
}
