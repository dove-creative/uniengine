using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.StateMachines.Usm;
using BlackThunder.UniEngine.StateMachines.Usm.Core;
using NUnit.Framework;
using Parallel = BlackThunder.UniEngine.StateMachines.Usm.Parallel;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture]
    [Category("Usm")]
    public class UsmSharedNodeTests
    {
        // Internal
        // Two ways that lead to the same steps: create prepares a spine, extend prepares lanes, and construct goes on
        // with whatever it gets.
        private class Machine
        {
            public List<string> Events { get; } = new();
            public DirectTransitioner Flow { get; } = new();
            public UsmTestWork DrawSpine { get; }
            public UsmTestWork SelectLanes { get; }
            public UsmTestWork ConstructWork { get; }
            public UsmTestWork Normal { get; }
            public UsmTestWork Joint { get; }
            public Node Construct { get; }
            public Node Create { get; }
            public Node Extend { get; }
            public Node Root { get; }

            public Machine()
            {
                DrawSpine = new UsmTestWork("draw", Events) { Result = Succeed, Output = _ => "spine" };
                SelectLanes = new UsmTestWork("select", Events) { Result = Succeed, Output = _ => "lanes" };
                ConstructWork = new UsmTestWork("construct", Events);
                Normal = new UsmTestWork("normal", Events) { Condition = input => !Equals(input, "lanes") };
                Joint = new UsmTestWork("joint", Events);
                Construct = new Node("construct", ConstructWork, new Selector(), new[]
                {
                    new Node("normal", Normal),
                    new Node("joint", Joint),
                });

                Create = CreateWay("create", new Node("draw", DrawSpine));
                Extend = CreateWay("extend", new Node("select", SelectLanes));
                Root = UsmTests.Ready(new Node("root", transitioner: Flow, children: new[] { Create, Extend }));

                Node CreateWay(string id, Node preparation)
                {
                    var matrix = new DecisionMatrixBuilder()
                        .FromEntry().GoTo(preparation.Id)
                        .From(preparation.Id).When(DetailedOperationStatus.Success).GoTo("construct")
                        .Build();

                    var steps = new[] { preparation, Construct };
                    return new Node(id, new UsmTestWork(id, Events), new MatrixTransitioner(matrix), steps);
                }
            }

            public FrameContext Go(string id, object input = null)
            {
                Flow.SetNext(id);
                var frame = FrameContext.Rent(input);
                Root.Update(frame);
                return frame;
            }
        }

        private class LoggedSelector : Selector
        {
            private readonly Action _initializing;

            public LoggedSelector(Action initializing) => _initializing = initializing;

            public override void Initialize(object owner, PropertyBag blackboard, IEnumerable<INode> children)
            {
                base.Initialize(owner, blackboard, children);
                _initializing();
            }
        }

        // Runs all of its children at the same time like a Parallel, but the tree does not know that about it.
        private class Together : Transitioner
        {
            public override OperationInfo Update(IFrameContext context)
            {
                var frame = (FrameContext)context;
                var input = frame.Payload;
                foreach (var child in Children)
                {
                    frame.Payload = input;
                    UpdateChild(child, frame, false);
                    if (!IsRunning) break;
                }

                return Running(frame);
            }
        }

        // Two parents that run at the same time and can both choose x.
        private class Pair
        {
            public List<string> Events { get; } = new();
            public DirectTransitioner FlowOfA { get; } = new();
            public DirectTransitioner FlowOfB { get; } = new();
            public UsmTestWork A { get; }
            public UsmTestWork B { get; }
            public UsmTestWork Shared { get; }
            public Node X { get; }
            public Node Root { get; }

            public Pair(AbortPolicies policies = AbortPolicies.None)
            {
                A = new UsmTestWork("a", Events);
                B = new UsmTestWork("b", Events);
                Shared = new UsmTestWork("x", Events);
                X = new Node("x", Shared, abortPolicies: policies);
                Root = UsmTests.Ready(new Node("root", transitioner: new Together(), children: new[]
                {
                    new Node("a", A, FlowOfA, new[] { X, new Node("y", new UsmTestWork("y", Events)) }),
                    new Node("b", B, FlowOfB, new[] { X, new Node("z", new UsmTestWork("z", Events)) }),
                }));
            }

            public FrameContext Go(string a = null, string b = null)
            {
                if (a != null) FlowOfA.SetNext(a);
                if (b != null) FlowOfB.SetNext(b);
                Events.Clear();
                var frame = FrameContext.Rent();
                Root.Update(frame);
                return frame;
            }
        }


        // Content --------------------
        // Structure
        // S1: Nobody is initialized twice, although several parents lead to the same nodes.
        [Test]
        public void SharedNodesAreInitializedOnceAfterTheirChildren()
        {
            var order = new List<string>();
            UsmTestWork Step(string name) => new() { Initializing = () => order.Add(name) };

            var leaf = new Node("leaf", Step("leaf"));
            var sharedWork = Step("shared");
            var shared = new Node("shared", sharedWork, new LoggedSelector(() => order.Add("shared flow")), new[]
            {
                new Node("first", Step("first"), new Selector(), new[] { leaf }),
                new Node("second", Step("second"), new Selector(), new[] { leaf }),
            });

            var root = new Node("root", Step("root"), new Selector(), new[]
            {
                new Node("a", Step("a"), new Selector(), new[] { shared }),
                new Node("b", Step("b"), new Selector(), new[] { new Node("alone", Step("alone")), shared }),
                shared,
            });

            var owner = new object();
            var blackboard = new PropertyBag();
            root.Initialize(owner, blackboard);
            Assert.That(order, Is.EqualTo(new[]
            {
                "leaf", "first", "second", "shared", "shared flow", "a", "alone", "b", "root",
            }));

            Assert.That(sharedWork.Owner, Is.SameAs(owner));
            Assert.That(sharedWork.Blackboard, Is.SameAs(blackboard));
            Assert.Throws<InvalidOperationException>(() => shared.Initialize());
            Assert.Throws<InvalidOperationException>(() => leaf.Initialize());
        }

        // S6: The branches of a Parallel run together, so they cannot meet at any depth.
        [TestCase("child and descendant")]
        [TestCase("two descendants")]
        [TestCase("inner parallel")]
        [TestCase("inner and outer branch")]
        [TestCase("below a selector")]
        public void BranchesOfAParallelCannotShareANode(string shape)
        {
            var initializations = 0;
            var x = new Node("x", new UsmTestWork { Initializing = () => initializations++ });
            Node Way(string id, Node child) => new(id, transitioner: new Selector(), children: new[] { child });
            Node Together(params Node[] branches) => new("together", transitioner: new Parallel(), children: branches);

            var root = shape switch
            {
                "child and descendant" => Together(x, Way("a", x)),
                "two descendants" => Together(Way("a", Way("a1", x)), new Node("free"), Way("b", Way("b1", x))),
                "inner parallel" => Together(Together(Way("a", x), Way("b", x)), new Node("free")),
                "inner and outer branch" => Together(Together(Way("a", x), new Node("free")), Way("b", x)),
                "below a selector" => Way("root", Way("inner", Together(Way("a", x), Way("b", x)))),
                _ => throw new ArgumentOutOfRangeException(nameof(shape)),
            };

            var error = Assert.Throws<InvalidOperationException>(() => root.Initialize());
            Assert.That(error.Message, Does.Contain("branches of a Parallel"));
            Assert.That(initializations, Is.Zero);
            Assert.Throws<InvalidOperationException>(() => root.Initialize());
            Assert.Throws<InvalidOperationException>(() => root.Update());
        }

        // S7: Wherever only one parent can run at a time, a node can be shared, also around a Parallel.
        [TestCase("within a branch")]
        [TestCase("the parallel itself")]
        [TestCase("inside and outside")]
        public void NodesCanBeSharedAroundAParallel(string shape)
        {
            var flow = new DirectTransitioner();
            var work = new UsmTestWork("x");
            var x = new Node("x", work);
            Node Way(string id, Node child) => new(id, transitioner: new Selector(), children: new[] { child });
            Node Together(params Node[] branches) => new("together", transitioner: new Parallel(), children: branches);
            Node Choice(params Node[] ways) => new("choice", transitioner: flow, children: ways);

            Node root;
            switch (shape)
            {
                case "within a branch":
                    root = Together(new Node("free"), Choice(Way("a", x), Way("b", x)));
                    break;

                case "the parallel itself":
                    var parallel = Together(new Node("free"), x);
                    root = Choice(Way("a", parallel), Way("b", parallel));
                    break;

                default:
                    var inside = new[] { x, new Node("free") };
                    root = Choice(new Node("a", transitioner: new Parallel(), children: inside), x);
                    break;
            }

            root.Initialize();
            var last = shape == "inside and outside" ? "x" : "b";
            foreach (var id in new[] { "a", last, "a" })
            {
                flow.SetNext(id);
                root.Update();
                Assert.That(x.IsActive, Is.True, id);
            }

            Assert.That(work.Starts, Is.EqualTo(3));
            Assert.That(work.Stops, Is.EqualTo(2));
            root.Stop();
            Assert.That(work.Stops, Is.EqualTo(3));
        }

        // S8: A parent still tells its children apart by their IDs, and a node belongs to a single tree.
        [Test]
        public void ANodeCannotStandTwiceInAParentOrInTwoTrees()
        {
            var twice = new Node("twice");
            var parent = new Node("root", transitioner: new Sequence(), children: new[] { twice, twice });
            Assert.Throws<InvalidOperationException>(() => parent.Initialize());

            var x = new Node("x");
            Node CreateTree() => new("root", transitioner: new Sequence(), children: new[]
            {
                new Node("a", transitioner: new Sequence(), children: new[] { x }),
                new Node("b", transitioner: new Sequence(), children: new[] { x }),
            });

            var first = UsmTests.Ready(CreateTree());
            Assert.Throws<InvalidOperationException>(() => CreateTree().Initialize());
            Assert.That(first.Update().IsRunning, Is.True);
            Assert.That(x.IsActive, Is.True);
        }

        // Runs --------------------
        // S2: The one that has started the run gets what comes out of it.
        [Test]
        public void EachRunReturnsToTheParentThatStartedIt()
        {
            var machine = new Machine();
            foreach (var work in new[] { machine.Normal, machine.Joint })
            {
                work.Result = Succeed;
                work.Output = input => $"{input} on {work.Name}";
            }

            var created = machine.Go("create");
            Assert.That(created.Payload, Is.EqualTo("spine on normal"));
            Assert.That(GetPaths(created), Is.EqualTo(new[] { "root/create/draw", "root/create/construct/normal" }));
            var status = machine.Root.LastResult.DetailedOperationStatus;
            Assert.That(status, Is.EqualTo(DetailedOperationStatus.ChildCompleted));
            Assert.That(machine.Create.LastResult.Result, Is.EqualTo("spine on normal"));
            Assert.That(machine.Extend.LastResult.OperationStatus, Is.EqualTo(OperationStatus.NeverRun));

            var extended = machine.Go("extend");
            Assert.That(extended.Payload, Is.EqualTo("lanes on joint"));
            Assert.That(GetPaths(extended), Is.EqualTo(new[] { "root/extend/select", "root/extend/construct/joint" }));
            Assert.That(machine.Extend.LastResult.Result, Is.EqualTo("lanes on joint"));
            Assert.That(machine.Create.LastResult.Result, Is.EqualTo("spine on normal"));
            Assert.That(machine.Construct.LastResult.Result, Is.EqualTo("lanes on joint"));

            Assert.That(machine.ConstructWork.Starts, Is.EqualTo(2));
            Assert.That(machine.ConstructWork.Stops, Is.EqualTo(2));
            Assert.That(machine.Construct.IsActive, Is.False);
        }

        // S2: Both parents can run the node within one call, and each visit is recorded where it happened.
        [Test]
        public void OneCallCanRunTheNodeForBothParents()
        {
            var x = new Node("x", new UsmTestWork { Result = Succeed, Output = input => input + "x" });
            Node Way(string id) => new(id, transitioner: new Sequence(), children: new[] { x });
            var root = UsmTests.Ready(new Node(
                "root", transitioner: new Sequence(), children: new[] { Way("a"), Way("b"), x }));
            using var frame = FrameContext.Rent("-");
            Assert.That(root.Update(frame).Result, Is.EqualTo("-xxx"));
            Assert.That(GetPaths(frame), Is.EqualTo(new[] { "root/a/x", "root/b/x", "root/x" }));
            Assert.That(frame.UpdateCount, Is.EqualTo(6));
        }

        // S3: The former parent ends the run before the next one begins its own.
        [Test]
        public void SwitchingToAnotherParentStartsANewRun()
        {
            var machine = new Machine();
            machine.Go("create");
            machine.Root.Update();
            Assert.That(machine.ConstructWork.Starts, Is.EqualTo(1));
            Assert.That(machine.Normal.Updates, Is.EqualTo(2));

            machine.Events.Clear();
            var frame = machine.Go("extend", "again");
            Assert.That(machine.Events, Is.EqualTo(new[]
            {
                "normal:stop:HaltedByParent", "construct:stop:HaltedByParent", "create:stop:Preempted",
                "extend:start", "extend:update:again",
                "select:start", "select:update:again", "select:stop:Success",
                "construct:start", "construct:update:lanes", "joint:start", "joint:update:lanes",
            }));

            Assert.That(GetPaths(frame), Is.EqualTo(new[]
            {
                "root/create/construct/normal", "root/extend/select", "root/extend/construct/joint",
            }));
            Assert.That(machine.Construct.IsActive, Is.True);
        }

        // S3: A request belongs to the run that goes on, so it is gone when another parent begins the next one.
        [Test]
        public void RequestEndsWithTheRunOfTheFormerParent()
        {
            var ways = new DirectTransitioner();
            var steps = new DirectTransitioner();
            var first = new Node("first");
            var second = new Node("second");
            var shared = new Node("shared", transitioner: steps, children: new[] { first, second });
            Node Way(string id) => new(id, transitioner: new Sequence(), children: new[] { shared });
            var root = UsmTests.Ready(new Node("root", transitioner: ways, children: new[] { Way("a"), Way("b") }));

            ways.SetNext("a");
            steps.SetNext("first");
            root.Update();
            Assert.That(first.IsActive, Is.True);

            ways.SetNext("b");
            steps.SetNext("second");
            root.Update();
            Assert.That(shared.IsActive, Is.True);
            Assert.That(first.IsActive || second.IsActive, Is.False);

            steps.SetNext("second");
            root.Update();
            Assert.That(second.IsActive, Is.True);
        }

        // S4: One of the parents can stand above another one. It can take the node over, and it leaves the node alone
        // as long as the other one runs it.
        [Test]
        public void ParentsCanStandAtDifferentDepths()
        {
            var events = new List<string>();
            var work = new UsmTestWork("x", events) { Condition = input => !Equals(input, "calm") };
            var x = new Node("x", work, abortPolicies: AbortPolicies.LowerPriority);
            var a = new Node(
                "a", new UsmTestWork("a", events) { Output = _ => "from a" }, new Sequence(), new[] { x });
            var root = UsmTests.Ready(new Node("root", transitioner: new Selector(), children: new[] { x, a }));

            root.Update("calm");
            root.Update("calm");
            Assert.That(events, Is.EqualTo(new[]
            {
                "a:start", "a:update:calm", "x:start", "x:update:from a", "a:update:calm", "x:update:from a",
            }));

            // The root stops a, and a stops x. The place of x in front of a changes nothing about that.
            events.Clear();
            using var stopping = FrameContext.Rent();
            root.Stop(stopping);
            Assert.That(events, Is.EqualTo(new[] { "x:stop:HaltedByParent", "a:stop:HaltedByParent" }));
            Assert.That(GetPaths(stopping), Is.EqualTo(new[] { "root/a/x" }));

            root.Update("calm");
            events.Clear();
            using var frame = FrameContext.Rent("urgent");
            root.Update(frame);
            Assert.That(events, Is.EqualTo(new[]
            {
                "x:stop:HaltedByParent", "a:stop:Preempted", "x:start", "x:update:urgent",
            }));
            Assert.That(GetPaths(frame), Is.EqualTo(new[] { "root/a/x", "root/x" }));

            events.Clear();
            root.Stop();
            Assert.That(events, Is.EqualTo(new[] { "x:stop:HaltedByParent" }));
            Assert.That(work.Starts, Is.EqualTo(3));
        }

        // S5: What is below a shared node can have several parents again.
        [Test]
        public void SharedNodesCanShareTheirOwnChildren()
        {
            var ways = new DirectTransitioner();
            var steps = new DirectTransitioner();
            var work = new UsmTestWork();
            var leaf = new Node("leaf", work);
            Node Way(string id, Node child) => new(id, transitioner: new Sequence(), children: new[] { child });
            var shared = new Node(
                "shared", transitioner: steps, children: new[] { Way("first", leaf), Way("second", leaf) });
            var root = UsmTests.Ready(new Node(
                "root", transitioner: ways, children: new[] { Way("a", shared), Way("b", shared), leaf }));

            var runs = 0;
            foreach (var way in new[] { "a", "b", "a" })
            {
                ways.SetNext(way);
                root.Update();
                foreach (var step in new[] { "first", "second" })
                {
                    steps.SetNext(step);
                    using var frame = FrameContext.Rent();
                    root.Update(frame);
                    Assert.That(GetPaths(frame).Last(), Is.EqualTo($"root/{way}/shared/{step}/leaf"));
                    Assert.That(work.Starts, Is.EqualTo(++runs));
                    Assert.That(work.Stops, Is.EqualTo(runs - 1));
                }
            }

            ways.SetNext("leaf");
            root.Update();
            Assert.That(shared.IsActive, Is.False);
            Assert.That(leaf.IsActive, Is.True);
            root.Stop();
            Assert.That(work.Starts, Is.EqualTo(runs + 1));
            Assert.That(work.Stops, Is.EqualTo(runs + 1));
        }

        // S12: Whatever ends a run, the node is free for every parent afterwards.
        [TestCase("fault")]
        [TestCase("stop inside")]
        [TestCase("stop inside the parent")]
        public void InterruptedRunLeavesTheNodeFree(string interruption)
        {
            var machine = new Machine();
            machine.Go("create");
            machine.Normal.Updating = interruption switch
            {
                "fault" => () => throw new ApplicationException("normal"),
                "stop inside" => () => machine.Root.Stop(),
                _ => () => machine.Create.Stop(),
            };

            if (interruption == "fault") Assert.Throws<ApplicationException>(() => machine.Root.Update());
            else machine.Root.Update();

            foreach (var node in new[] { machine.Root, machine.Create, machine.Construct })
                Assert.That(node.IsActive, Is.False, node.Id);

            Assert.That(machine.Normal.Stops, Is.EqualTo(1));
            Assert.That(machine.ConstructWork.Stops, Is.EqualTo(1));

            machine.Normal.Updating = null;
            foreach (var id in new[] { "extend", "create" })
            {
                Assert.That(GetPaths(machine.Go(id)).Last(), Does.StartWith($"root/{id}/construct/"));
                Assert.That(machine.Construct.IsActive, Is.True);
            }

            Assert.That(machine.ConstructWork.Starts, Is.EqualTo(3));
            Assert.That(machine.ConstructWork.Stops, Is.EqualTo(2));
        }

        // S12: Another round within the call belongs to the same parent, also when the node has ended in between.
        [TestCase(false)]
        [TestCase(true)]
        public void ReframeStaysWithTheSameParent(bool ends)
        {
            var machine = new Machine();
            machine.Go("create");
            if (ends) machine.ConstructWork.Result = _ => new OperationInfo(
                machine.ConstructWork.Updates == 2 ? DetailedOperationStatus.Success : DetailedOperationStatus.Running);

            machine.Construct.ReframeOption = ReframeOption.Update;
            machine.Root.Update();
            Assert.That(machine.ConstructWork.Updates, Is.EqualTo(3));
            Assert.That(machine.ConstructWork.Starts, Is.EqualTo(ends ? 2 : 1));
            Assert.That(machine.Construct.IsActive, Is.True);

            machine.Go("extend");
            Assert.That(machine.ConstructWork.Stops, Is.EqualTo(ends ? 2 : 1));
            Assert.That(machine.Joint.Starts, Is.EqualTo(1));
        }

        // Limits --------------------
        // S9: Nothing can know in advance what a transitioner of the user does, so the second parent is refused when
        // it comes. The run of the first one ends once, together with the tree.
        [TestCase(false)]
        [TestCase(true)]
        public void TwoParentsCannotRunTheNodeAtTheSameTime(bool isRejected)
        {
            var pair = new Pair(AbortPolicies.Self);
            var accepts = true;
            pair.Shared.Condition = _ => accepts;
            pair.Go("x", "z");

            // The turn of b comes after the one of a.
            pair.B.Updating = () => accepts = !isRejected;
            var error = Assert.Throws<InvalidOperationException>(() => pair.Go(b: "x"));
            Assert.That(error.Message, Does.Contain("Another parent"));
            Assert.That(pair.Events, Is.EqualTo(new[]
            {
                "a:update:", "x:update:", "b:update:", "z:stop:Preempted", "b:stop:Failure",
                "x:stop:HaltedByParent", "a:stop:HaltedByParent",
            }));
            Assert.That(pair.Root.IsActive, Is.False);

            pair.B.Updating = null;
            accepts = true;
            Assert.That(GetPaths(pair.Go("y", "x")), Is.EqualTo(new[] { "root/a/y", "root/b/x" }));
        }

        // S10: A parent that has left the node does not end the run of another one.
        [Test]
        public void OnlyTheRunningParentStopsTheNode()
        {
            var pair = new Pair();
            pair.Go("x", "z");

            // b ends by itself.
            pair.B.Result = Succeed;
            var frame = pair.Go();
            Assert.That(pair.Events, Is.EqualTo(new[]
            {
                "a:update:", "x:update:", "b:update:", "z:stop:HaltedByParent", "b:stop:Success",
            }));
            Assert.That(GetPaths(frame), Is.EqualTo(new[] { "root/a/x", "root/b/z" }));
            Assert.That(pair.X.IsActive, Is.True);

            // b has run x, and still points to it when a takes it over. Then b goes on to z.
            pair.B.Result = _ => new OperationInfo(DetailedOperationStatus.Running);
            pair.Shared.Result = Succeed;
            pair.Shared.Updating = () => pair.FlowOfB.SetNext("z");
            pair.Go("y", "x");
            Assert.That(pair.X.IsActive, Is.False);

            pair.Shared.Result = _ => new OperationInfo(DetailedOperationStatus.Running);
            pair.Shared.Updating = null;
            pair.Go("x");
            Assert.That(pair.Events, Is.EqualTo(new[]
            {
                "a:update:", "y:stop:Preempted", "x:start", "x:update:", "b:update:", "z:start", "z:update:",
            }));
            Assert.That(pair.X.IsActive, Is.True);

            pair.Events.Clear();
            pair.Root.Stop();
            Assert.That(pair.Events, Is.EqualTo(new[]
            {
                "x:stop:HaltedByParent", "a:stop:HaltedByParent", "z:stop:HaltedByParent", "b:stop:HaltedByParent",
            }));
        }

        // S11: The host can go on with a run and end it, and the run stays with the parent that has started it.
        [Test]
        public void HostContinuesAndStopsTheRunOfAParent()
        {
            var machine = new Machine();
            machine.Go("create");
            Assert.That(machine.Construct.Update("host").Result, Is.EqualTo("host"));
            Assert.That(machine.Construct.Update("host").IsRunning, Is.True);
            Assert.That(machine.Normal.Updates, Is.EqualTo(3));
            Assert.That(machine.ConstructWork.Starts, Is.EqualTo(1));

            machine.Go("extend");
            Assert.That(machine.ConstructWork.Starts, Is.EqualTo(2));
            Assert.That(machine.ConstructWork.Stops, Is.EqualTo(1));

            machine.Construct.Stop();
            Assert.That(machine.ConstructWork.StopReason, Is.EqualTo(DetailedOperationStatus.HaltedByExternal));
            Assert.That(machine.Joint.StopReason, Is.EqualTo(DetailedOperationStatus.HaltedByParent));
            Assert.That(machine.Extend.IsActive, Is.True);

            machine.Root.Update("lanes");
            Assert.That(machine.Construct.IsActive, Is.True);
            Assert.That(machine.Joint.Starts, Is.EqualTo(2));
        }

        // S11: Without a parent nobody could tell where the result belongs.
        [Test]
        public void HostCannotStartANodeWithSeveralParents()
        {
            var machine = new Machine();
            Assert.Throws<InvalidOperationException>(() => machine.Construct.Update());

            machine.DrawSpine.Result = _ => new OperationInfo(DetailedOperationStatus.Running);
            var frame = machine.Go("create");
            var error = Assert.Throws<InvalidOperationException>(() => machine.Construct.Update());
            Assert.That(error.Message, Does.Contain("several parents"));
            Assert.Throws<InvalidOperationException>(() => machine.Construct.Update());
            Assert.That(machine.ConstructWork.Starts, Is.Zero);
            Assert.That(machine.Create.IsActive, Is.True);

            // The context of a parent stands for it, but only while the parent runs.
            var context = frame.Nexts[0];
            Assert.That(context.Id, Is.EqualTo("create"));
            machine.Construct.Update(context.GetOrAddNext("construct", "spine"));
            Assert.That(machine.Construct.IsActive, Is.True);
            machine.Go("extend");
            Assert.That(machine.ConstructWork.Stops, Is.EqualTo(1));
            machine.Construct.Stop();
            Assert.Throws<InvalidOperationException>(
                () => machine.Construct.Update(context.GetOrAddNext("construct", "spine")));
            Assert.That(machine.Construct.IsActive, Is.False);
        }

        // S11: A run that the host continues can end in the middle of the call, and the rest still belongs to it.
        [Test]
        public void HostSeesTheEndOfARunWithARejectedReframe()
        {
            var machine = new Machine();
            machine.Go("create");
            machine.ConstructWork.Result = Succeed;
            machine.ConstructWork.Condition = _ => false;
            machine.Construct.ReframeOption = ReframeOption.CheckConditionThenUpdate;
            var result = machine.Construct.Update("host");
            Assert.That(result.DetailedOperationStatus, Is.EqualTo(DetailedOperationStatus.HaltedBySelf));
            Assert.That(machine.ConstructWork.Stops, Is.EqualTo(1));
            Assert.That(machine.Create.IsActive, Is.True);
        }

        // S15: The names are the same in every tree and under both parents, so the records of a context go on. A run
        // still belongs to the parent that calls now.
        [Test]
        public void ContextCanGoOnToAnotherTreeAndAnotherParent()
        {
            using var ofTrees = FrameContext.Rent();
            using var ofParents = FrameContext.Rent();
            for (var i = 0; i < 2; i++)
            {
                var flow = new DirectTransitioner();
                var x = new Node("x");
                Node Way(string id) => new(id, transitioner: new Sequence(), children: new[] { x });
                var a = Way("a");
                var b = Way("b");
                var root = UsmTests.Ready(new Node("root", transitioner: flow, children: new[] { a, b }));

                flow.SetNext("a");
                root.Update(ofTrees);
                a.Update(ofParents);
                Assert.That(x.IsActive, Is.True);

                flow.SetNext("b");
                root.Update();
                b.Update(ofParents);
                Assert.That(x.IsActive, Is.True);
            }

            Assert.That(GetPaths(ofTrees), Is.EqualTo(new[] { "root/a/x" }));
            Assert.That(GetPaths(ofParents), Is.EqualTo(new[] { "b/x" }));
        }

        // Memory --------------------
        // S13: To know the parent of a run costs no allocation.
        [Test]
        public void SwitchingBetweenParentsAllocatesNoManagedMemory()
        {
            var flow = new DirectTransitioner();
            var shared = new Node(
                "shared", transitioner: new Selector(), children: new[] { new Node("leaf") });
            Node Way(string id) => new(id, transitioner: new Sequence(), children: new[] { shared });
            var root = UsmTests.Ready(new Node(
                "root", transitioner: flow, children: new[] { Way("a"), Way("b"), shared }));
            var ids = new[] { "a", "b", "shared" };

            Run(2000);
            var before = GC.GetAllocatedBytesForCurrentThread();
            Run(10000);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);

            [MethodImpl(MethodImplOptions.NoInlining)]
            void Run(int repetitions)
            {
                for (var i = 0; i < repetitions; i++)
                {
                    flow.SetNext(ids[i % ids.Length]);
                    root.Update();
                    root.Update();
                    if (i % 7 == 0) root.Stop();
                }
            }
        }

        // S14: The contexts know the nodes that run with them, and forget them when the call is over.
        [Test]
        public void ContextsKeepNoNodeAliveAfterACall()
        {
            var nodes = Run();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.That(nodes.Select(node => node.IsAlive), Is.All.False);

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference[] Run()
            {
                var machine = new Machine();
                machine.Flow.SetNext("create");
                machine.Root.Update();
                machine.Flow.SetNext("extend");
                machine.Root.Update();
                machine.Root.Stop();
                return new[] { new WeakReference(machine.Root), new WeakReference(machine.Construct) };
            }
        }

        // Tools
        private static OperationInfo Succeed(object input) => new(DetailedOperationStatus.Success);

        /// <summary>
        /// Lists the ways to the last nodes of a call, in the order in which they were visited.
        /// </summary>
        internal static string[] GetPaths(IFrameContext context) => context.Nexts.Count == 0
            ? new[] { context.Id }
            : context.Nexts.SelectMany(GetPaths).Select(path => $"{context.Id}/{path}").ToArray();
    }
}
