using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.StateMachines.Usm;
using BlackThunder.UniEngine.StateMachines.Usm.Core;
using NUnit.Framework;
using Parallel = BlackThunder.UniEngine.StateMachines.Usm.Parallel;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture]
    [Category("Usm")]
    public class UsmFrameContextTests
    {
        // Internal
        // Shows the context that a node received. The node keeps running until it is stopped.
        private class ContextProbe : ITransitioner
        {
            public List<FrameContext> Contexts { get; } = new();
            public Action<FrameContext> Updating { get; set; }

            public void Initialize(object owner, PropertyBag blackboard, IEnumerable<INode> children) { }
            public void Start(object input, IFrameContext context) { }

            public OperationInfo Update(IFrameContext context)
            {
                Contexts.Add((FrameContext)context);
                Updating?.Invoke((FrameContext)context);
                return new OperationInfo(DetailedOperationStatus.Running, context.Payload);
            }

            public void Stop(DetailedOperationStatus reason, IFrameContext context) =>
                Contexts.Add((FrameContext)context);
        }

        // Allocates nothing by itself, unlike the work that records its events.
        private class QuietWork : Work
        {
            private readonly Func<bool> _condition;
            private readonly Func<bool> _isDone;

            public QuietWork(Func<bool> condition = null, Func<bool> isDone = null) =>
                (_condition, _isDone) = (condition, isDone);

            public override bool CheckCondition(object input) => _condition == null || _condition();
            public override OperationInfo Update(object input) => _isDone != null && _isDone()
                ? new OperationInfo(DetailedOperationStatus.Success, input)
                : base.Update(input);
        }


        // Content --------------------
        // Rented contexts
        // F1: The host may leave out the context when it only needs the result.
        [Test]
        public void UpdateWithoutAContextReturnsTheSameResult()
        {
            Node Create() => UsmTests.Ready(new Node("root", transitioner: new Sequence(), children: new[]
            {
                new Node("a", new UsmTestWork { Result = Succeed, Output = input => input + "-a" }),
                new Node("b", new UsmTestWork { Result = Succeed, Output = input => input + "-b" })
            }));

            var expected = Create().Update("input");
            var result = Create().Update("input");
            Assert.That(result.DetailedOperationStatus, Is.EqualTo(expected.DetailedOperationStatus));
            Assert.That(result.Result, Is.EqualTo(expected.Result));

            var leaf = UsmTests.Ready(new Node("leaf"));
            Assert.That(leaf.Update().IsRunning, Is.True);
            Assert.That(leaf.LastResult.Result, Is.Null);
            object missing = null;
            Assert.That(leaf.Update(missing).IsRunning, Is.True);
        }

        // F2: The records can be read during the call. Afterwards the context is empty and serves the next call.
        [Test]
        public void RentedContextIsClearedAndLentAgain()
        {
            var probe = new ContextProbe();
            var root = UsmTests.Ready(new Node("root", transitioner: probe));
            probe.Updating = context =>
            {
                Assert.That(context.Id, Is.EqualTo("root"));
                Assert.That(context.Payload, Is.EqualTo("input"));
                Assert.That(context.UpdateCount, Is.EqualTo(1));
                Assert.That(context.MaxNodeUpdates, Is.EqualTo(1024));
                Assert.That(context.Reports, Is.Not.Empty);
                context.GetOrAddNext("child", "child input");
            };

            root.Update("input");
            AssertEmpty(probe.Contexts[0]);
            root.Update("input");
            root.Stop();
            Assert.That(probe.Contexts.Count, Is.EqualTo(3));
            Assert.That(probe.Contexts, Is.All.SameAs(probe.Contexts[0]));
            AssertEmpty(probe.Contexts[0]);
        }

        // F3: The context comes back even if the call fails, and nothing of the failed call remains in it.
        [Test]
        public void RentedContextComesBackAfterAFailure()
        {
            var probe = new ContextProbe();
            var failure = new ApplicationException("run");
            var root = UsmTests.Ready(new Node("root", transitioner: probe));
            probe.Updating = _ => throw failure;
            Assert.That(Assert.Throws<ApplicationException>(() => root.Update("input")), Is.SameAs(failure));
            AssertEmpty(probe.Contexts[0]);

            probe.Updating = null;
            Assert.That(root.Update("next").Result, Is.EqualTo("next"));
            Assert.That(probe.Contexts, Is.All.SameAs(probe.Contexts[0]));
        }

        // F4: A call that starts within another one gets a context of its own.
        [Test]
        public void OverlappingCallsRentSeparateContexts()
        {
            var outerProbe = new ContextProbe();
            var innerProbe = new ContextProbe();
            var outer = UsmTests.Ready(new Node("outer", transitioner: outerProbe));
            var inner = UsmTests.Ready(new Node("inner", transitioner: innerProbe));
            outerProbe.Updating = context =>
            {
                var reports = context.Reports.Count;
                inner.Update("inner input");
                Assert.That(innerProbe.Contexts[0], Is.Not.SameAs(context));
                AssertEmpty(innerProbe.Contexts[0]);
                Assert.That(context.Payload, Is.EqualTo("outer input"));
                Assert.That(context.Reports.Count, Is.EqualTo(reports));
                Assert.That(context.UpdateCount, Is.EqualTo(1));
                outer.Stop();
            };

            var result = outer.Update("outer input");
            Assert.That(result.DetailedOperationStatus, Is.EqualTo(DetailedOperationStatus.HaltedByExternal));
            Assert.That(outerProbe.Contexts[1], Is.Not.SameAs(outerProbe.Contexts[0]));
            Assert.That(outer.IsActive, Is.False);
            Assert.That(inner.IsActive, Is.True);
        }

        // F4: More calls may overlap than contexts are kept.
        [Test]
        public void DeeplyNestedCallsKeepTheirContextsApart()
        {
            const int depth = 20;
            var probes = Enumerable.Range(0, depth).Select(_ => new ContextProbe()).ToArray();
            var roots = probes
                .Select((probe, i) => UsmTests.Ready(new Node($"root {i}", transitioner: probe)))
                .ToArray();

            for (var i = 0; i < depth; i++)
            {
                var index = i;
                probes[i].Updating = context =>
                {
                    if (index + 1 < depth) roots[index + 1].Update(index + 1);
                    Assert.That(context.Payload, Is.EqualTo(index));
                    Assert.That(context.Id, Is.EqualTo($"root {index}"));
                };
            }

            for (var round = 0; round < 2; round++)
            {
                roots[0].Update(0);
                var contexts = probes.Select(probe => probe.Contexts.Last()).ToArray();
                Assert.That(contexts.Distinct().Count(), Is.EqualTo(depth));
                foreach (var context in contexts) AssertEmpty(context);
            }
        }

        // F5: The context of a caller belongs to the caller, so nodes neither clear it nor lend it.
        [Test]
        public void CallerContextIsNeitherClearedNorLent()
        {
            var probe = new ContextProbe();
            var root = UsmTests.Ready(new Node("root", transitioner: probe));
            using var frame = FrameContext.Rent("mine");
            root.Update(frame);
            var records = Describe(frame);
            Assert.That(probe.Contexts[0], Is.SameAs(frame));

            root.Update("other");
            root.Update();
            root.Stop();
            Assert.That(probe.Contexts.Skip(1), Is.All.Not.SameAs(frame));
            Assert.That(Describe(frame), Is.EqualTo(records));
            Assert.That(frame.UpdateCount, Is.EqualTo(1));
        }

        // F6: A context that arrives as a payload would lose its records, so it is rejected before anything runs.
        [Test]
        public void ContextAsAPayloadIsRejected()
        {
            var work = new UsmTestWork();
            var root = UsmTests.Ready(new Node("root", work));
            object payload = FrameContext.Rent("input");
            Assert.Throws<ArgumentException>(() => root.Update(payload));
            Assert.That(root.IsActive, Is.False);
            Assert.That(work.Updates, Is.Zero);
            Assert.That(root.Update("input").Result, Is.EqualTo("input"));
        }

        // F7: Calls without a context follow the same rules as the others.
        [Test]
        public void CallsWithoutAContextFollowTheSameRules()
        {
            var work = new UsmTestWork();
            var root = new Node("root", work);
            Assert.Throws<InvalidOperationException>(() => root.Update());
            Assert.Throws<InvalidOperationException>(() => root.Stop());

            root.Initialize();
            root.Stop();
            Assert.That(work.Stops, Is.Zero);
            root.Update();
            Assert.Throws<ArgumentException>(() => root.Stop(DetailedOperationStatus.Running));
            Assert.That(root.IsActive, Is.True);
            root.Stop(DetailedOperationStatus.Preempted);
            Assert.That(work.StopReason, Is.EqualTo(DetailedOperationStatus.Preempted));

            root.Update();
            root.Stop();
            root.Stop();
            Assert.That(work.StopReason, Is.EqualTo(DetailedOperationStatus.HaltedByExternal));
            Assert.That(work.Stops, Is.EqualTo(2));

            work.Updating = () => root.Update();
            Assert.Throws<InvalidOperationException>(() => root.Update());
            Assert.That(root.IsActive, Is.False);
        }

        // F8: Every thread rents from its own contexts, so trees can run at the same time.
        [Test]
        public void ThreadsDoNotShareContexts()
        {
            const int count = 4;
            var contexts = new HashSet<FrameContext>[count];
            var failures = new Exception[count];
            var barrier = new Barrier(count);
            var threads = Enumerable.Range(0, count).Select(index => new Thread(() =>
            {
                try
                {
                    var probe = new ContextProbe();
                    var steps = new[]
                    {
                        new Node("step", new QuietWork(isDone: () => true)),
                        new Node("probe", transitioner: probe),
                    };

                    var root = UsmTests.Ready(new Node("root", transitioner: new Sequence(), children: steps));

                    barrier.SignalAndWait();
                    for (var i = 0; i < 2000; i++)
                    {
                        var payload = index * 10000 + i;
                        Assert.That(root.Update(payload).Result, Is.EqualTo(payload));
                    }

                    contexts[index] = probe.Contexts.ToHashSet();
                }
                catch (Exception failure) { failures[index] = failure; }
            })).ToArray();

            foreach (var thread in threads) thread.Start();
            foreach (var thread in threads) thread.Join();
            Assert.That(failures, Is.All.Null);

            // The first call visits two children and the later ones only the second, so each thread needs two at most.
            Assert.That(contexts.Select(set => set.Count), Is.All.LessThanOrEqualTo(2));
            Assert.That(contexts.SelectMany(set => set).Distinct().Count(), Is.EqualTo(contexts.Sum(set => set.Count)));
        }

        // F16: A disposed context serves the next rental, cleared and with the limit that this rental asks for.
        [Test]
        public void DisposedContextIsLentAgain()
        {
            var root = UsmTests.Ready(new Node("root"));
            var first = FrameContext.Rent("first", 3);
            first.SetNext("child");
            first.Dispose();
            AssertEmpty(first);
            Assert.That(first.Path, Is.Empty);

            // A second disposal must not hand the context out twice.
            first.Dispose();
            using var second = FrameContext.Rent("second");
            using var third = FrameContext.Rent();
            Assert.That(second, Is.SameAs(first));
            Assert.That(third, Is.Not.SameAs(second));
            Assert.That(second.Payload, Is.EqualTo("second"));
            Assert.That(second.MaxNodeUpdates, Is.EqualTo(1024));
            Assert.That(root.Update(second).Result, Is.EqualTo("second"));
        }

        // F17: More contexts can be rented than are kept, and those left over are simply given up.
        [Test]
        public void ContextsBeyondTheKeptOnesAreGivenUp()
        {
            var frames = Enumerable.Range(0, 20).Select(i => FrameContext.Rent(i)).ToArray();
            Assert.That(frames.Distinct().Count(), Is.EqualTo(frames.Length));
            foreach (var frame in frames) Assert.DoesNotThrow(() => frame.Dispose());
            foreach (var frame in frames) AssertEmpty(frame);

            var again = Enumerable.Range(0, 20).Select(i => FrameContext.Rent(i)).ToArray();
            Assert.That(again.Distinct().Count(), Is.EqualTo(again.Length));
            Assert.That(again.Intersect(frames).Count(), Is.EqualTo(8));
            foreach (var frame in again) frame.Dispose();
        }

        // F18: After its disposal a context may already belong to someone else, so nothing runs with it.
        [Test]
        public void DisposedContextIsRejected()
        {
            var work = new UsmTestWork();
            var root = UsmTests.Ready(new Node("root", work));
            var frame = FrameContext.Rent();
            root.Update(frame);
            frame.Dispose();
            Assert.Throws<ObjectDisposedException>(() => root.Update(frame));
            Assert.Throws<ObjectDisposedException>(() => root.Stop(frame));
            Assert.Throws<ObjectDisposedException>(() => frame.SetNext("child"));
            Assert.That(work.Updates, Is.EqualTo(1));
            Assert.That(root.IsActive, Is.True);
        }

        // F19: The context of a child goes with its root, and a running node holds on to its context.
        [Test]
        public void ContextInUseOrOfAChildCannotBeDisposed()
        {
            var child = new UsmTestWork();
            var children = new[] { new Node("child", child) };
            var root = UsmTests.Ready(new Node("root", transitioner: new Sequence(), children: children));
            using var frame = FrameContext.Rent("input");
            child.Updating = () =>
            {
                Assert.Throws<InvalidOperationException>(() => frame.Dispose());
                Assert.Throws<InvalidOperationException>(() => frame.Nexts[0].Dispose());
            };

            root.Update(frame);
            Assert.That(child.Updates, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => frame.Nexts[0].Dispose());
            Assert.That(frame.Payload, Is.EqualTo("input"));
        }

        // Reset
        // F9: A reset context records the next call exactly as a new one does.
        [Test]
        public void ResetContextRecordsLikeANewOne()
        {
            using var reused = FrameContext.Rent("first");
            var a = CreateMixedTree();
            var b = CreateMixedTree();
            foreach (var input in new[] { "run", "finish", "fail", "run", "fault", "finish", "run" })
            {
                using var fresh = FrameContext.Rent(input);
                reused.Reset();
                AssertEmpty(reused);
                reused.Payload = input;

                if (input == "fault")
                {
                    Assert.Throws<ApplicationException>(() => a.Update(fresh));
                    Assert.Throws<ApplicationException>(() => b.Update(reused));
                }
                else
                {
                    var expected = a.Update(fresh).DetailedOperationStatus;
                    Assert.That(b.Update(reused).DetailedOperationStatus, Is.EqualTo(expected));
                }

                Assert.That(Describe(reused), Is.EqualTo(Describe(fresh)), input);
                Assert.That(reused.UpdateCount, Is.EqualTo(fresh.UpdateCount), input);
            }
        }

        // F10: The limit is a setting of the context and survives a reset, unlike the updates counted so far.
        [Test]
        public void ResetKeepsTheLimitAndClearsTheCount()
        {
            var work = new UsmTestWork();
            var root = UsmTests.Ready(new Node("root", work));
            using var frame = FrameContext.Rent(maxNodeUpdates: 3);
            work.Updating = () => root.ReframeOption = ReframeOption.Update;
            Assert.Throws<InvalidOperationException>(() => root.Update(frame));
            Assert.That(frame.UpdateCount, Is.EqualTo(3));
            Assert.Throws<InvalidOperationException>(() => root.Update(frame));

            work.Updating = null;
            frame.Reset();
            frame.Reset();
            AssertEmpty(frame);
            Assert.That(frame.MaxNodeUpdates, Is.EqualTo(3));
            Assert.That(root.Update(frame).IsRunning, Is.True);
            Assert.That(frame.UpdateCount, Is.EqualTo(1));
        }

        // F11: Equal visits get their former contexts back, and other visits take any that are left.
        [Test]
        public void ResetReusesTheContextsOfTheChildren()
        {
            using var frame = FrameContext.Rent();
            FrameContext[] Visit(params (string Id, int Children)[] visits)
            {
                var contexts = new List<FrameContext>();
                foreach (var (id, children) in visits)
                {
                    var context = frame.GetOrAddNext(id, id);
                    contexts.Add(context);
                    for (var i = 0; i < children; i++) contexts.Add(context.GetOrAddNext($"{id}{i}", i));
                }

                return contexts.ToArray();
            }

            var first = Visit(("a", 2), ("b", 1), ("c", 0));
            Assert.That(first.Distinct().Count(), Is.EqualTo(6));
            frame.Reset();
            foreach (var context in first) AssertEmpty(context);

            Assert.That(Visit(("a", 2), ("b", 1), ("c", 0)), Is.EqualTo(first));
            Assert.That(frame.Nexts.Select(next => next.Id), Is.EqualTo(new[] { "a", "b", "c" }));
            frame.Reset();

            // The same number of visits in a completely different shape needs no other contexts.
            Assert.That(Visit(("deep", 5)), Is.EquivalentTo(first));
            frame.Reset();
            Assert.That(Visit(("deep", 6)).Except(first).Count(), Is.EqualTo(1));
        }

        // F12: Running nodes hold on to their contexts, so a reset has to wait for the end of the call.
        [Test]
        public void ContextInUseCannotBeReset()
        {
            var child = new UsmTestWork();
            var children = new[] { new Node("child", child) };
            var root = UsmTests.Ready(new Node("root", transitioner: new Sequence(), children: children));
            using var frame = FrameContext.Rent("input");
            var checks = 0;
            Action check = () =>
            {
                Assert.Throws<InvalidOperationException>(() => frame.Reset());
                Assert.That(frame.Payload, Is.EqualTo("input"));
                checks++;
            };

            child.Updating = check;
            root.Update(frame);
            child.Updating = () =>
            {
                // The stop within the update ends, but the update itself still uses the context.
                root.Stop(frame);
                check();
            };
            child.Stopping = check;
            frame.Reset();
            frame.Payload = "input";
            root.Update(frame);
            Assert.That(checks, Is.EqualTo(3));

            child.Updating = () => throw new ApplicationException("run");
            child.Stopping = null;
            Assert.Throws<ApplicationException>(() => root.Update(frame));
            Assert.DoesNotThrow(() => frame.Reset());
            AssertEmpty(frame);
        }

        // F13: The context of a child belongs to its root and cannot be cleared by itself.
        [Test]
        public void ContextOfAChildCannotBeReset()
        {
            var children = new[] { new Node("child") };
            var root = UsmTests.Ready(new Node("root", transitioner: new Sequence(), children: children));
            using var frame = FrameContext.Rent("input");
            root.Update(frame);
            var records = Describe(frame);
            Assert.Throws<InvalidOperationException>(() => frame.Nexts[0].Reset());
            Assert.That(Describe(frame), Is.EqualTo(records));
        }

        // Memory
        // F14: Once a tree has run, further calls allocate nothing, whichever way the contexts are reused.
        [TestCase(false)]
        [TestCase(true)]
        public void RepeatedCallsAllocateNoManagedMemory(bool ownContext)
        {
            var isDone = false;
            using var frame = FrameContext.Rent();
            var root = UsmTests.Ready(new Node("root", transitioner: new Selector(LoopType.Conditional), children: new[]
            {
                new Node("skipped", new QuietWork(condition: () => false)),
                new Node("task", transitioner: new Sequence(), children: new[]
                {
                    new Node("go", new QuietWork(isDone: () => isDone)),
                    new Node("do", new QuietWork(isDone: () => isDone))
                })
            }));

            Run(2000);
            var before = GC.GetAllocatedBytesForCurrentThread();
            Run(10000);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);
            TestContext.WriteLine($"Usm calls: ownContext={ownContext}, allocated={allocated} bytes.");

            [MethodImpl(MethodImplOptions.NoInlining)]
            void Run(int repetitions)
            {
                for (var i = 0; i < repetitions; i++)
                {
                    isDone = i % 3 == 0;
                    if (!ownContext) root.Update();
                    else
                    {
                        frame.Reset();
                        root.Update(frame);
                    }

                    if (i % 7 != 0) continue;

                    if (!ownContext) root.Stop();
                    else
                    {
                        frame.Reset();
                        root.Stop(frame);
                    }
                }
            }
        }

        // F15: A context that waits for the next call keeps no payload of the last one alive.
        [Test]
        public void RentedContextHoldsNoPayload()
        {
            var children = new[] { new Node("child") };
            var root = UsmTests.Ready(new Node("root", transitioner: new Sequence(), children: children));
            var payload = Run();

            // The nodes remember their last results, so another call has to replace those first.
            root.Update();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.That(payload.IsAlive, Is.False);
            GC.KeepAlive(root);

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference Run()
            {
                var target = new object();
                root.Update(target);
                return new WeakReference(target);
            }
        }

        // Tools
        private static OperationInfo Succeed(object input) => new(DetailedOperationStatus.Success);

        private static Node CreateMixedTree()
        {
            UsmTestWork Step(string name) => new(name)
            {
                Result = input => input switch
                {
                    "finish" => new OperationInfo(DetailedOperationStatus.Success),
                    "fail" => new OperationInfo(DetailedOperationStatus.Failure),
                    "fault" => throw new ApplicationException(name),
                    _ => new OperationInfo(DetailedOperationStatus.Running),
                }
            };

            return UsmTests.Ready(new Node("root", transitioner: new Selector(LoopType.Forced), children: new[]
            {
                new Node(
                    "sequence",
                    transitioner: new Sequence(),
                    children: new[] { new Node("first", Step("first")), new Node("second", Step("second")) },
                    abortPolicies: AbortPolicies.StopOnFailure),
                new Node("parallel", transitioner: new Parallel(), children: new[]
                {
                    new Node("left", Step("left")),
                    new Node("right", Step("right"))
                })
            }));
        }

        private static void AssertEmpty(FrameContext context)
        {
            Assert.That(context.Id, Is.Null);
            Assert.That(context.Payload, Is.Null);
            Assert.That(context.Reports, Is.Empty);
            Assert.That(context.Nexts, Is.Empty);
            Assert.That(context.UpdateCount, Is.Zero);
        }

        /// <summary>
        /// Writes down everything that can be read from a context, so that two of them can be compared.
        /// </summary>
        internal static string Describe(IFrameContext context)
        {
            var text = new StringBuilder();
            Write(context, 0);
            return text.ToString();

            void Write(IFrameContext current, int depth)
            {
                text.Append(' ', depth).Append(current.Id).Append(" <- ").Append(Show(current.Payload)).Append('\n');
                foreach (var report in current.Reports)
                {
                    text.Append(' ', depth).Append($"- {report.ElementType} {report.FrameType} {report.Phase}: ")
                        .Append(Show(report.OperationInfo)).Append('\n');
                }

                foreach (var next in current.Nexts) Write(next, depth + 2);
            }
        }

        internal static string Show(object value) => value switch
        {
            null => "null",
            OperationInfo info => $"{info.DetailedOperationStatus}({Show(info.Result)})",
            IReadOnlyList<OperationInfo> list => $"[{string.Join(", ", list.Select(info => Show(info)))}]",
            _ => value.ToString(),
        };
    }
}
