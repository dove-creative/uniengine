using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.StateMachines.Usm;
using BlackThunder.UniEngine.StateMachines.Usm.Core;
using NUnit.Framework;
using Parallel = BlackThunder.UniEngine.StateMachines.Usm.Parallel;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture]
    [Category("Usm")]
    public class UsmInjectionTests
    {
        // Internal
        public enum Kind { Selector, Sequence, Matrix, Direct }

        // A root with the children a, b, and c. The works write down what happens to them.
        private class Machine
        {
            public List<string> Events { get; } = new();
            public UsmTestWork RootWork { get; }
            public UsmTestWork A { get; }
            public UsmTestWork B { get; }
            public UsmTestWork C { get; }
            public Transitioner Flow { get; }
            public Node Root { get; }

            public Machine(
                Kind kind,
                AbortPolicies a = AbortPolicies.None,
                AbortPolicies b = AbortPolicies.None,
                AbortPolicies c = AbortPolicies.None)
            {
                RootWork = new UsmTestWork("root", Events);
                A = new UsmTestWork("a", Events) { IsInjectable = true };
                B = new UsmTestWork("b", Events) { IsInjectable = true };
                C = new UsmTestWork("c", Events) { IsInjectable = true };
                Flow = CreateFlow(kind);
                Root = UsmTests.Ready(new Node("root", RootWork, Flow, new[]
                {
                    new Node("a", A, abortPolicies: a),
                    new Node("b", B, abortPolicies: b),
                    new Node("c", C, abortPolicies: c)
                }));
            }

            public string[] Update(object input, params string[] path)
            {
                using var frame = FrameContext.Rent(input);
                foreach (var id in path) frame.SetNext(id);
                return Update(frame);
            }

            public string[] Update(FrameContext frame)
            {
                Events.Clear();
                Root.Update(frame);
                return Events.Where(entry => !entry.StartsWith("root")).ToArray();
            }
        }


        // Content --------------------
        // Entering
        // I1: Whatever the transitioner would choose, the update enters the child of the path and goes on with it.
        [Test]
        public void PathEntersTheChildInsteadOfTheUsualOne([Values] Kind kind)
        {
            var machine = new Machine(kind);
            machine.B.Condition = _ => false;
            Assert.That(machine.Update("x", "b"), Is.EqualTo(new[] { "b:inject:x:new", "b:update:x" }));
            Assert.That(machine.B.Starts, Is.Zero);
            Assert.That(machine.Update("y"), Is.EqualTo(new[] { "b:update:y" }));
        }

        // I2: Every layer of the path is entered in one update. The updated node itself starts as usual.
        [Test]
        public void PathLeadsThroughAllLayers()
        {
            var events = new List<string>();
            var root = CreateDeepTree(events);
            using var frame = FrameContext.Rent("input").SetNext("farm").SetNext("harvest", "field 3").SetNext("pull");
            Assert.That(frame.Path.Select(step => step.Id), Is.EqualTo(new[] { "farm", "harvest", "pull" }));

            root.Update(frame);
            Assert.That(events, Is.EqualTo(new[]
            {
                "root:start", "root:update:input",
                "farm:inject:input:new", "farm:update:input",
                "harvest:inject:field 3:new", "harvest:update:field 3",
                "pull:inject:field 3:new", "pull:update:field 3"
            }));
            Assert.That(frame.Path, Is.Empty);
            Assert.That(frame.Nexts.Single().Nexts.Single().Nexts.Single().Id, Is.EqualTo("pull"));
        }

        // I3: A payload reaches its own step only. The others get the output of their parent, as always.
        [Test]
        public void PayloadBelongsToItsStep()
        {
            var events = new List<string>();
            var root = CreateDeepTree(events, output: input => $"{input}+");
            using var frame = FrameContext.Rent("input")
                .SetNext("farm", "land")
                .SetNext("harvest")
                .SetNext("pull", "carrot");

            root.Update(frame);
            Assert.That(events.Where(entry => entry.Contains(":update:")), Is.EqualTo(new[]
            {
                "root:update:input", "farm:update:land", "harvest:update:land+", "pull:update:carrot"
            }));
        }

        // I4: A path may end above the leaves. From there on the transitioners choose as usual.
        [Test]
        public void TransitionersChooseBelowTheEndOfThePath()
        {
            var events = new List<string>();
            var root = CreateDeepTree(events);
            using var frame = FrameContext.Rent("input").SetNext("farm").SetNext("harvest");
            root.Update(frame);
            Assert.That(events.Skip(6), Is.EqualTo(new[] { "go:start", "go:update:input" }));
        }

        // I5: A work that knows nothing of injections starts as usual, and goes on unchanged if it already runs.
        [Test]
        public void WorkWithoutAnInjectionStartsAsUsual()
        {
            var machine = new Machine(Kind.Direct);
            machine.B.IsInjectable = false;
            Assert.That(machine.Update("x", "b"), Is.EqualTo(new[] { "b:start", "b:update:x" }));
            Assert.That(machine.Update("y", "b"), Is.EqualTo(new[] { "b:update:y" }));

            var started = 0;
            var plain = UsmTests.Ready(new Node("root", transitioner: new Selector(), children: new[]
            {
                new Node("first"),
                new Node("second", new Work().OnStart(() => started++))
            }));
            using var frame = FrameContext.Rent().SetNext("second");
            plain.Update(frame);
            Assert.That(started, Is.EqualTo(1));
        }

        // I6: A child that already runs keeps running and only receives the payload. This holds on every layer.
        [Test]
        public void RunningChildIsNotStopped([Values] Kind kind)
        {
            var machine = new Machine(kind);
            machine.Update("x", "b");
            using var frame = FrameContext.Rent("y").SetNext("b", "field 4");
            Assert.That(machine.Update(frame), Is.EqualTo(new[] { "b:inject:field 4:active", "b:update:field 4" }));
            Assert.That(machine.B.Stops, Is.Zero);

            var events = new List<string>();
            var root = CreateDeepTree(events);
            using var first = FrameContext.Rent("1").SetNext("farm").SetNext("harvest").SetNext("go");
            root.Update(first);
            events.Clear();
            using var second = FrameContext.Rent("2").SetNext("farm").SetNext("harvest").SetNext("pull");
            root.Update(second);
            Assert.That(events, Is.EqualTo(new[]
            {
                "root:update:2",
                "farm:inject:2:active", "farm:update:2",
                "harvest:inject:2:active", "harvest:update:2",
                "go:stop:Preempted", "pull:inject:2:new", "pull:update:2"
            }));
        }

        // I6: To begin anew the host stops the tree first.
        [Test]
        public void StoppedTreeIsEnteredAnew()
        {
            var machine = new Machine(Kind.Sequence);
            machine.Update("x", "b");
            machine.Root.Stop();
            Assert.That(machine.Update("y", "b"), Is.EqualTo(new[] { "b:inject:y:new", "b:update:y" }));
        }

        // I7: The path leaves the previous child exactly as an ordinary transition does.
        [Test]
        public void PreviousChildIsPreempted([Values] Kind kind)
        {
            var machine = new Machine(kind);
            machine.Update("x", "a");
            Assert.That(machine.Update("y", "c"), Is.EqualTo(new[]
            {
                "a:stop:Preempted", "c:inject:y:new", "c:update:y"
            }));

            var events = new List<string>();
            var root = CreateDeepTree(events);
            using var first = FrameContext.Rent("1").SetNext("farm").SetNext("harvest").SetNext("pull");
            root.Update(first);
            events.Clear();
            using var second = FrameContext.Rent("2").SetNext("rest");
            root.Update(second);
            Assert.That(events.Skip(1).Take(3), Is.EqualTo(new[]
            {
                "pull:stop:HaltedByParent", "harvest:stop:HaltedByParent", "farm:stop:Preempted"
            }));
        }

        // Conditions
        // I8: Check asks for the input that the child would get.
        [Test]
        public void CheckedStepAsksTheChild([Values] Kind kind)
        {
            var machine = new Machine(kind);
            var asked = new List<object>();
            machine.B.Condition = input => { asked.Add(input); return true; };
            using var own = FrameContext.Rent("x").SetNext("b", "field", ConditionOption.Check);
            Assert.That(machine.Update(own), Is.EqualTo(new[] { "b:inject:field:new", "b:update:field" }));
            Assert.That(asked, Is.EqualTo(new[] { "field" }));

            machine.Root.Stop();
            using var parent = FrameContext.Rent("x").SetNext("b", condition: ConditionOption.Check);
            machine.Update(parent);
            Assert.That(asked, Is.EqualTo(new[] { "field", "x" }));
        }

        // I9: Without the consent of the child the rest of the path is dropped, and the transitioner chooses as usual.
        [Test]
        public void RejectedStepDropsThePath()
        {
            foreach (var isRunning in new[] { false, true })
            {
                var events = new List<string>();
                var root = CreateDeepTree(events, condition: name => name != "harvest");
                if (isRunning) root.Update("before");
                events.Clear();

                using var frame = FrameContext.Rent("input")
                    .SetNext("farm")
                    .SetNext("harvest", "field", ConditionOption.Check)
                    .SetNext("pull");

                root.Update(frame);
                Assert.That(events.TakeLast(3), Is.EqualTo(isRunning
                    ? new[] { "farm:inject:input:active", "farm:update:input", "sow:update:input" }
                    : new[] { "farm:update:input", "sow:start", "sow:update:input" }));
                Assert.That(frame.Path, Is.Empty);
                Assert.That(events, Has.None.Contains("stop"));
            }
        }

        // I10: Default follows the rule of the transitioner. Matrix and Direct only ask children with Self.
        [TestCase(Kind.Selector, false, true)]
        [TestCase(Kind.Sequence, false, true)]
        [TestCase(Kind.Matrix, false, false)]
        [TestCase(Kind.Matrix, true, true)]
        [TestCase(Kind.Direct, false, false)]
        [TestCase(Kind.Direct, true, true)]
        public void DefaultFollowsTheTransitioner(Kind kind, bool hasSelf, bool isAsked)
        {
            var machine = new Machine(kind, b: hasSelf ? AbortPolicies.Self : AbortPolicies.None);
            machine.B.Condition = _ => false;
            using var frame = FrameContext.Rent("x").SetNext("b", condition: ConditionOption.Default);
            machine.Update(frame);
            Assert.That(machine.B.Injections, Is.EqualTo(isAsked ? 0 : 1));
        }

        // I11: The update of the path belongs to its child. Preemption and Self act again from the next update on.
        [TestCase(Kind.Selector)]
        [TestCase(Kind.Sequence)]
        public void PreemptionWaitsForTheNextUpdate(Kind kind)
        {
            var machine = new Machine(kind, a: AbortPolicies.LowerPriority);
            Assert.That(machine.Update("x", "b"), Is.EqualTo(new[] { "b:inject:x:new", "b:update:x" }));
            Assert.That(machine.Update("y", "b"), Is.EqualTo(new[] { "b:inject:y:active", "b:update:y" }));
            Assert.That(machine.Update("z"), Is.EqualTo(new[] { "b:stop:Preempted", "a:start", "a:update:z" }));
        }

        [Test]
        public void SelfWaitsForTheNextUpdate([Values] Kind kind)
        {
            var machine = new Machine(kind, b: AbortPolicies.Self);
            machine.B.Condition = _ => false;
            Assert.That(machine.Update("x", "b"), Is.EqualTo(new[] { "b:inject:x:new", "b:update:x" }));
            Assert.That(machine.Update("y").First(), Is.EqualTo("b:stop:HaltedBySelf"));
        }

        // After the child
        // I12: The transitioner treats the result of the child as that of one it has chosen itself.
        [Test]
        public void TransitionersGoOnFromTheChildOfThePath()
        {
            var sequence = new Machine(Kind.Sequence);
            sequence.B.Result = _ => new OperationInfo(DetailedOperationStatus.Success);
            Assert.That(sequence.Update("x", "b"), Is.EqualTo(new[]
            {
                "b:inject:x:new", "b:update:x", "b:stop:Success", "c:start", "c:update:x"
            }));

            var selector = new Machine(Kind.Selector, b: AbortPolicies.StopOnFailure);
            selector.B.Result = _ => new OperationInfo(DetailedOperationStatus.Failure);
            Assert.That(selector.Update("x", "b"), Is.EqualTo(new[]
            {
                "b:inject:x:new", "b:update:x", "b:stop:Failure", "c:start", "c:update:x"
            }));

            var matrix = new Machine(Kind.Matrix);
            matrix.B.Result = _ => new OperationInfo(DetailedOperationStatus.Success);
            Assert.That(matrix.Update("x", "b"), Is.EqualTo(new[]
            {
                "b:inject:x:new", "b:update:x", "b:stop:Success", "c:start", "c:update:x"
            }));

            var direct = new Machine(Kind.Direct);
            direct.B.Result = _ => new OperationInfo(DetailedOperationStatus.Success);
            direct.Update("x", "b");
            Assert.That(direct.Root.LastResult.IsSuccess, Is.True);
        }

        // I12: Only the child of the path is spared its condition, not the one that follows it in the same update.
        [Test]
        public void ChildAfterThePathIsCheckedAsUsual()
        {
            var machine = new Machine(Kind.Matrix, c: AbortPolicies.Self);
            machine.B.Result = _ => new OperationInfo(DetailedOperationStatus.Success);
            machine.C.Condition = _ => false;
            Assert.That(machine.Update("x", "b").Last(), Is.EqualTo("b:stop:Success"));
            var status = machine.Root.LastResult.DetailedOperationStatus;
            Assert.That(status, Is.EqualTo(DetailedOperationStatus.HaltedBySelf));
        }

        // I13: A path replaces the request that waits in a DirectTransitioner, but not one that it causes itself.
        [Test]
        public void PathReplacesAWaitingRequest()
        {
            var machine = new Machine(Kind.Direct);
            var flow = (DirectTransitioner)machine.Flow;
            flow.SetNext("a");
            Assert.That(machine.Update("x", "b"), Is.EqualTo(new[] { "b:inject:x:new", "b:update:x" }));
            Assert.That(machine.Update("y"), Is.EqualTo(new[] { "b:update:y" }));

            machine.B.Stopping = () => flow.SetNext("a");
            Assert.That(machine.Update("z", "c").Last(), Is.EqualTo("c:update:z"));
            Assert.That(machine.Update("w"), Is.EqualTo(new[] { "c:stop:Preempted", "a:start", "a:update:w" }));

            // Without the path the request is all that is left.
            machine.B.Condition = _ => false;
            flow.SetNext("c");
            using var rejected = FrameContext.Rent("v").SetNext("b", condition: ConditionOption.Check);
            Assert.That(machine.Update(rejected), Is.EqualTo(new[] { "a:stop:Preempted", "c:start", "c:update:v" }));
        }

        // Rejected paths
        // I14: A path that cannot be followed is rejected as a whole, before anything has run.
        [TestCase("nowhere")]
        [TestCase("farm", "nowhere")]
        [TestCase("farm", "harvest", "pull", "deeper")]
        [TestCase("both", "left")]
        [TestCase("own", "leaf")]
        public void ImpossiblePathIsRejectedBeforeAnythingRuns(params string[] path)
        {
            foreach (var isRunning in new[] { false, true })
            {
                var events = new List<string>();
                var root = CreateDeepTree(events);
                if (isRunning) root.Update("before");
                events.Clear();

                using var frame = FrameContext.Rent("input");
                foreach (var id in path) frame.SetNext(id);
                Assert.Throws<InvalidOperationException>(() => root.Update(frame));
                Assert.That(events, Is.Empty);
                Assert.That(root.IsActive, Is.EqualTo(isRunning));
                Assert.That(frame.Reports, Is.Empty);
                Assert.DoesNotThrow(() => root.Update("after"));
            }
        }

        // I14: The node of a Parallel or of a transitioner without paths can still be the end of a path.
        [TestCase("both", "left:start", "right:start")]
        [TestCase("own", "leaf:start")]
        public void PathMayEndAtANodeThatCannotFollowIt(string id, params string[] starts)
        {
            var events = new List<string>();
            var root = CreateDeepTree(events);
            using var frame = FrameContext.Rent("input").SetNext(id);
            root.Update(frame);
            Assert.That(events.Where(entry => entry.EndsWith(":start")).Skip(1), Is.EqualTo(starts));
        }

        // I15: The arguments and the moment of SetNext are checked right away.
        [Test]
        public void SetNextRejectsWrongUse()
        {
            using var frame = FrameContext.Rent();
            Assert.Throws<ArgumentNullException>(() => frame.SetNext(null));
            Assert.Throws<ArgumentException>(() => frame.SetNext(" "));
            Assert.Throws<ArgumentException>(() => frame.SetNext("a", ConditionOption.Check));
            Assert.Throws<ArgumentOutOfRangeException>(() => frame.SetNext("a", condition: (ConditionOption)3));
            Assert.That(frame.Path, Is.Empty);
            Assert.That(frame.SetNext("b"), Is.SameAs(frame));

            var machine = new Machine(Kind.Direct);
            machine.B.Updating = () => Assert.Throws<InvalidOperationException>(() => frame.SetNext("c"));
            machine.Update(frame);
            Assert.That(machine.B.Updates, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => frame.Nexts[0].SetNext("c"));
        }

        // Lifetime of a path
        // I16: A path is for one update. What the update does not reach is not left for the next one.
        [Test]
        public void PathIsUsedUpByOneUpdate()
        {
            var machine = new Machine(Kind.Sequence);
            using var frame = FrameContext.Rent("x").SetNext("b");
            machine.RootWork.Result = _ => new OperationInfo(DetailedOperationStatus.Success);
            Assert.That(machine.Update(frame), Is.Empty);
            Assert.That(frame.Path, Is.Empty);

            machine.RootWork.Result = _ => new OperationInfo(DetailedOperationStatus.Running);
            Assert.That(machine.Update(frame), Is.EqualTo(new[] { "a:start", "a:update:x" }));

            frame.SetNext("c").Reset();
            Assert.That(frame.Path, Is.Empty);
            Assert.That(machine.Update(frame), Is.EqualTo(new[] { "a:update:" }));
        }

        // I16: One context without a reset can carry one path after another.
        [Test]
        public void ContextCarriesOnePathAfterAnother()
        {
            var machine = new Machine(Kind.Selector);
            using var frame = FrameContext.Rent("x");
            Assert.That(machine.Update(frame.SetNext("b")).First(), Is.EqualTo("b:inject:x:new"));
            Assert.That(machine.Update(frame), Is.EqualTo(new[] { "b:update:x" }));
            Assert.That(machine.Update(frame.SetNext("b")).First(), Is.EqualTo("b:inject:x:active"));
            Assert.That(machine.Update(frame), Is.EqualTo(new[] { "b:update:x" }));
        }

        // I17: A replay in the same frame is an ordinary update.
        [Test]
        public void ReframeInjectsOnce()
        {
            var machine = new Machine(Kind.Matrix);
            machine.Root.ReframeOption = ReframeOption.Update;
            Assert.That(machine.Update("x", "b"), Is.EqualTo(new[] { "b:inject:x:new", "b:update:x", "b:update:x" }));

            machine.Root.Stop();
            machine.Root.Children[1].ReframeOption = ReframeOption.Update;
            Assert.That(machine.Update("x", "b"), Is.EqualTo(new[] { "b:inject:x:new", "b:update:x", "b:update:x" }));
        }

        // I18: Stopping and failing within an injection cleans up like in any other callback.
        [Test]
        public void InjectionCanBeInterrupted([Values] bool fails)
        {
            var events = new List<string>();
            UsmTestWork pull = null;
            var root = CreateDeepTree(events, prepare: work => { if (work.Name == "pull") pull = work; });
            var failure = new ApplicationException("inject");
            pull.Injecting = () =>
            {
                if (fails) throw failure;
                root.Stop();
            };

            using var frame = FrameContext.Rent("x").SetNext("farm").SetNext("harvest").SetNext("pull");
            if (fails) Assert.That(Assert.Throws<ApplicationException>(() => root.Update(frame)), Is.SameAs(failure));
            else
            {
                var status = root.Update(frame).DetailedOperationStatus;
                Assert.That(status, Is.EqualTo(DetailedOperationStatus.HaltedByExternal));
            }

            Assert.That(root.IsActive, Is.False);
            Assert.That(pull.Stops, Is.EqualTo(1));
            Assert.That(pull.Updates, Is.Zero);
            pull.Injecting = null;
            events.Clear();
            root.Update("y");
            Assert.That(events, Has.None.Contains("inject"));
        }

        // I18: A child that refuses its update never gets the injection, not even in the next update of the context.
        [Test]
        public void FailedEntryLeavesNoInjectionBehind()
        {
            var machine = new Machine(Kind.Selector);
            machine.Root.Update("x");
            using var frame = FrameContext.Rent("y").SetNext("a");
            machine.A.Updating = () => Assert.Throws<InvalidOperationException>(() => machine.Root.Update(frame));
            ((Node)machine.Root.Children[0]).Update("host");
            Assert.That(machine.Root.IsActive, Is.False);

            machine.A.Updating = null;
            Assert.That(machine.Update(frame).First(), Is.EqualTo("a:start"));
            Assert.That(machine.A.Injections, Is.Zero);
        }

        // I18: The previous child may stop everything while the path replaces it.
        [Test]
        public void StopWhileLeavingThePreviousChildEndsThePath([Values] Kind kind)
        {
            var machine = new Machine(kind);
            machine.Update("x", "a");
            machine.A.Stopping = () => machine.Root.Stop();
            Assert.That(machine.Update("y", "b"), Is.EqualTo(new[] { "a:stop:Preempted" }));
            Assert.That(machine.Root.IsActive, Is.False);
            machine.A.Stopping = null;
            Assert.That(machine.Update("z", "b"), Is.EqualTo(new[] { "b:inject:z:new", "b:update:z" }));
        }

        // I19: The records show an injection where a start would stand.
        [Test]
        public void RecordsShowTheInjection()
        {
            var machine = new Machine(Kind.Selector);
            using var frame = FrameContext.Rent("x").SetNext("b");
            machine.Update(frame);
            var works = frame.Nexts.Single().Reports.Where(report => report.ElementType == ElementType.Work);
            Assert.That(works.Select(report => (report.FrameType, report.Phase)), Is.EqualTo(new[]
            {
                (FrameType.Inject, ExecutionPhase.Entered), (FrameType.Inject, ExecutionPhase.Exited),
                (FrameType.Update, ExecutionPhase.Entered), (FrameType.Update, ExecutionPhase.Exited)
            }));
        }

        // I20: A node under several parents is entered through the parent that the path names.
        [Test]
        public void PathChoosesTheParentOfASharedNode()
        {
            var events = new List<string>();
            var work = new UsmTestWork("place", events) { IsInjectable = true };
            var place = new Node("place", work);
            var root = UsmTests.Ready(new Node("root", transitioner: new DirectTransitioner(), children: new[]
            {
                new Node("create", transitioner: new Sequence(), children: new[] { new Node("draw"), place }),
                new Node("extend", transitioner: new Sequence(), children: new[] { new Node("select"), place })
            }));

            using var create = FrameContext.Rent("1").SetNext("create").SetNext("place");
            root.Update(create);
            using var extend = FrameContext.Rent("2").SetNext("extend").SetNext("place");
            root.Update(extend);
            Assert.That(events, Is.EqualTo(new[]
            {
                "place:inject:1:new", "place:update:1", "place:stop:HaltedByParent",
                "place:inject:2:new", "place:update:2"
            }));
            Assert.That(extend.Nexts.Last().Id, Is.EqualTo("extend"));
            Assert.That(extend.Nexts.Last().Nexts.Single().Id, Is.EqualTo("place"));
        }

        // Memory
        // I21: Once a tree has run, updates with a path allocate nothing.
        [Test]
        public void RepeatedPathsAllocateNoManagedMemory()
        {
            var root = UsmTests.Ready(new Node("root", transitioner: new DirectTransitioner(), children: new[]
            {
                new Node("a", transitioner: new Sequence(), children: new[] { new Node("first"), new Node("second") }),
                new Node("b", transitioner: new Selector(), children: new[] { new Node("first"), new Node("second") })
            }));

            Run(2000);
            var before = GC.GetAllocatedBytesForCurrentThread();
            Run(10000);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);
            TestContext.WriteLine($"Usm paths: allocated={allocated} bytes.");

            [MethodImpl(MethodImplOptions.NoInlining)]
            void Run(int repetitions)
            {
                for (var i = 0; i < repetitions; i++)
                {
                    using var frame = FrameContext.Rent("input")
                        .SetNext(i % 2 == 0 ? "a" : "b")
                        .SetNext(i % 3 == 0 ? "first" : "second", "target", ConditionOption.Check);

                    root.Update(frame);
                    root.Update("input");
                }
            }
        }

        // Tools
        private static Transitioner CreateFlow(Kind kind) => kind switch
        {
            Kind.Selector => new Selector(),
            Kind.Sequence => new Sequence(),
            Kind.Direct => new DirectTransitioner(),
            _ => new MatrixTransitioner(new DecisionMatrixBuilder()
                .FromEntry().GoTo("a")
                .From("b").When(DetailedOperationStatus.Success).GoTo("c")
                .Build()),
        };

        // root > farm > harvest > go, pull; farm > sow, harvest; root > rest, both (Parallel), own (without paths).
        private static Node CreateDeepTree(
            List<string> events,
            Func<object, object> output = null,
            Func<string, bool> condition = null,
            Action<UsmTestWork> prepare = null)
        {
            return UsmTests.Ready(new Node("root", Work("root"), new Selector(), new[]
            {
                new Node("farm", Work("farm"), new Selector(), new[]
                {
                    new Node("sow", Work("sow")),
                    new Node("harvest", Work("harvest"), new Sequence(), new[]
                    {
                        new Node("go", Work("go")),
                        new Node("pull", Work("pull"))
                    })
                }),
                new Node("rest", Work("rest")),
                new Node("both", Work("both"), new Parallel(), new[]
                {
                    new Node("left", Work("left")),
                    new Node("right", Work("right"))
                }),
                new Node("own", Work("own"), new OwnTransitioner(), new[] { new Node("leaf", Work("leaf")) })
            }));

            UsmTestWork Work(string name)
            {
                var work = new UsmTestWork(name, events)
                {
                    IsInjectable = true,
                    Output = output ?? (input => input),
                    Condition = _ => condition == null || condition(name)
                };

                prepare?.Invoke(work);
                return work;
            }
        }

        // Written before paths existed, so it says nothing about them.
        private class OwnTransitioner : Transitioner
        {
            public override OperationInfo Update(IFrameContext context) =>
                UpdateChild(Children[0], (FrameContext)context, false);
        }
    }
}
