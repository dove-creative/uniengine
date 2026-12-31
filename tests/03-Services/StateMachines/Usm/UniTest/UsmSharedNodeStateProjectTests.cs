using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlackThunder.UniEngine.StateMachines.Usm;
using BlackThunder.UniEngine.StateMachines.Usm.Core;
using BlackThunder.UniTest;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [Category("Usm")]
    public class UsmSharedNodeStateProjectTests
    {
        private static readonly string[] _fixedPath =
        {
            "Observe", "Run", "GoIdle", "GoCreate", "Observe", "HostUpdate", "Replay", "GoExtend", "Joint", "HostStop",
            "Run", "GoConstruct", "Joint", "GoCreate", "Fail", "Close", "GoExtend", "Fault", "GoConstruct",
            "StopInside", "Stop", "GoCreate", "Stop", "GoExtend", "Finish", "GoCreate", "Finish", "GoExtend",
            "Close", "GoConstruct", "Finish", "Observe",
        };

        // Two trees with the same ways receive the same calls. Where the ways meet, the parents of the first tree share
        // one node, and each parent of the second tree has a node of its own. Only one parent runs at a time, so both
        // trees must do and record the same.
        private class SharingModel : Model
        {
            public Machine Shared => (Machine)Subject;
            public Machine Separate { get; set; }
            public HashSet<string> Paths { get; } = new();
        }

        private class Machine
        {
            public List<string> Events { get; } = new();
            public DirectTransitioner Flow { get; } = new();
            public List<Node> Constructs { get; } = new();
            public List<Node> Confirms { get; } = new();
            public Node Root { get; }

            private readonly bool _isShared;


            public Machine(bool isShared)
            {
                _isShared = isShared;
                var matrix = new DecisionMatrixBuilder()
                    .FromEntry().GoTo("draw")
                    .From("draw").When(DetailedOperationStatus.Success).GoTo("construct")
                    .From("construct").When(DetailedOperationStatus.ChildCompleted).GoTo(null)
                    .Build();

                Root = UsmTests.Ready(new Node("root", new UsmTestWork("root", Events), Flow, new[]
                {
                    new Node("idle", new UsmTestWork("idle", Events)),
                    new Node("create", new UsmTestWork("create", Events), new MatrixTransitioner(matrix), new[]
                    {
                        CreateStep("draw"),
                        Meet(Constructs, CreateConstruct),
                    }),
                    new Node("extend", new UsmTestWork("extend", Events), new Sequence(), new[]
                    {
                        CreateStep("select"),
                        Meet(Constructs, CreateConstruct),
                    }),
                    Meet(Constructs, CreateConstruct),
                }));
            }

            private Node Meet(List<Node> nodes, Func<Node> create)
            {
                if (!_isShared || nodes.Count == 0) nodes.Add(create());
                return nodes.Last();
            }

            private Node CreateConstruct()
            {
                var work = new UsmTestWork("construct", Events) { Condition = input => !Equals(input, "closed") };
                var normal = new UsmTestWork("normal", Events) { Condition = input => !Equals(input, "joint") };
                return new Node("construct", work, new Selector(), new[]
                {
                    new Node(
                        "normal",
                        normal,
                        new Sequence(),
                        new[] { CreateStep("place"), Meet(Confirms, () => CreateStep("confirm")) },
                        AbortPolicies.Self | AbortPolicies.LowerPriority | AbortPolicies.StopOnFailure),
                    new Node("joint", new UsmTestWork("joint", Events), new Sequence(), new[]
                    {
                        Meet(Confirms, () => CreateStep("confirm")),
                        CreateStep("bend"),
                    }),
                }, AbortPolicies.Self);
            }

            private Node CreateStep(string name)
            {
                return new Node(name, new UsmTestWork(name, Events)
                {
                    Result = input => input switch
                    {
                        "finish" => new OperationInfo(DetailedOperationStatus.Success),
                        "fail" => new OperationInfo(DetailedOperationStatus.Failure),
                        "fault" => throw new ApplicationException(name),
                        "stop inside" => Stop(),
                        "next" when name == "place" => new OperationInfo(DetailedOperationStatus.Success),
                        "next" or "joint" or "closed" when name == "draw" || name == "select" =>
                            new OperationInfo(DetailedOperationStatus.Success),
                        _ => new OperationInfo(DetailedOperationStatus.Running),
                    },
                });

                OperationInfo Stop()
                {
                    Root.Stop();
                    return new OperationInfo(DetailedOperationStatus.Running);
                }
            }

            public static Node FindActive(List<Node> nodes) => nodes.SingleOrDefault(node => node.IsActive);
        }

        private class SharingProject : CompactProject<SharingModel>
        {
            private readonly bool _continuous;


            public SharingProject(bool continuous) : base(ExecutionMode.Inline) => _continuous = continuous;

            public override IEnumerable<CompactLab<SharingModel>> CreateCompactLabs(SharingModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return new CompactLab<SharingModel>("Create", actor: Create, asserter: AssertState);
                    yield break;
                }

                if (!_continuous && model.ExecutionCount > _fixedPath.Length) yield break;

                foreach (var operation in Operations())
                {
                    if (_continuous || operation.Id == _fixedPath[model.ExecutionCount - 1]) yield return operation;
                }
            }

            private static void Create(SharingModel model)
            {
                model.Subject = new Machine(isShared: true);
                model.Separate = new Machine(isShared: false);
                Assert.That(model.Shared.Constructs.Count, Is.EqualTo(1));
                Assert.That(model.Shared.Confirms.Count, Is.EqualTo(1));
                Assert.That(model.Separate.Constructs.Count, Is.EqualTo(3));
                Assert.That(model.Separate.Confirms.Count, Is.EqualTo(6));
            }

            // The events are compared after every step, so each step starts with empty lists.
            private static CompactLab<SharingModel> Checked(string id, Action<SharingModel> action) => new(
                id,
                actor: model =>
                {
                    model.Shared.Events.Clear();
                    model.Separate.Events.Clear();
                    action(model);
                },
                asserter: AssertState);

            private IEnumerable<CompactLab<SharingModel>> Operations()
            {
                yield return Checked("GoIdle", model => Go(model, "idle"));
                yield return Checked("GoCreate", model => Go(model, "create"));
                yield return Checked("GoExtend", model => Go(model, "extend"));
                yield return Checked("GoConstruct", model => Go(model, "construct"));
                yield return Checked("Run", model => Update(model, "run"));
                yield return Checked("Finish", model => Update(model, "finish"));
                yield return Checked("Fail", model => Update(model, "fail"));
                yield return Checked("Joint", model => Update(model, "joint"));
                yield return Checked("Close", model => Update(model, "closed"));
                yield return Checked("Fault", model => Update(model, "fault"));
                yield return Checked("StopInside", model => Update(model, "stop inside"));
                yield return Checked("Replay", model =>
                {
                    foreach (var machine in new[] { model.Shared, model.Separate })
                        (Machine.FindActive(machine.Constructs) ?? machine.Root).ReframeOption = ReframeOption.Update;

                    Update(model, "run");
                });

                yield return Checked("HostUpdate", model =>
                    CallActive(model, machine => machine.Constructs, (node, frame) => node.Update(frame)));
                yield return Checked("HostStop", model =>
                    CallActive(model, machine => machine.Confirms, (node, frame) => Stop(node, frame)));
                yield return Checked("Stop", model =>
                    Call(model, null, (machine, frame) => Stop(machine.Root, frame)));
                yield return Checked("Observe", model =>
                {
                    Assert.Throws<InvalidOperationException>(() => model.Shared.Root.Initialize());
                    foreach (var node in model.Shared.Constructs.Concat(model.Shared.Confirms))
                    {
                        Assert.Throws<InvalidOperationException>(() => node.Initialize());
                        // Only a parent can start a shared node, while the host could start one with a single parent.
                        if (!node.IsActive) Assert.Throws<InvalidOperationException>(() => node.Update("host"));
                    }
                });
            }

            private static void Go(SharingModel model, string way)
            {
                model.Shared.Flow.SetNext(way);
                model.Separate.Flow.SetNext(way);
                Update(model, "next");
            }

            private static void Update(SharingModel model, string input) =>
                Call(model, input, (machine, frame) => machine.Root.Update(frame));

            private static void CallActive(
                SharingModel model,
                Func<Machine, List<Node>> getNodes,
                Func<Node, FrameContext, OperationInfo> call)
            {
                if (Machine.FindActive(getNodes(model.Shared)) == null) return;
                Call(model, "next", (machine, frame) => call(Machine.FindActive(getNodes(machine)), frame));
            }

            private static OperationInfo Stop(Node node, FrameContext frame)
            {
                node.Stop(frame);
                return node.LastResult;
            }

            private static void Call(
                SharingModel model,
                string input,
                Func<Machine, FrameContext, OperationInfo> call)
            {
                using var frame = FrameContext.Rent(input);
                using var expectedFrame = FrameContext.Rent(input);
                var result = Run(() => call(model.Shared, frame));
                Assert.That(result, Is.EqualTo(Run(() => call(model.Separate, expectedFrame))));

                var expected = UsmFrameContextTests.Describe(expectedFrame);
                Assert.That(UsmFrameContextTests.Describe(frame), Is.EqualTo(expected));
                Assert.That(frame.UpdateCount, Is.EqualTo(expectedFrame.UpdateCount));
                model.Paths.UnionWith(UsmSharedNodeTests.GetPaths(frame));
            }

            private static string Run(Func<OperationInfo> call)
            {
                try { return UsmFrameContextTests.Show(call()); }
                catch (ApplicationException failure) { return failure.Message; }
            }

            private static void AssertState(SharingModel model)
            {
                var (shared, separate) = (model.Shared, model.Separate);
                Assert.That(string.Join("\n", shared.Events), Is.EqualTo(string.Join("\n", separate.Events)));
                Assert.That(shared.Root.IsActive, Is.EqualTo(separate.Root.IsActive));
                Assert.That(UsmFrameContextTests.Show(shared.Root.LastResult),
                    Is.EqualTo(UsmFrameContextTests.Show(separate.Root.LastResult)));

                AssertNode(shared.Constructs.Single(), separate.Constructs);
                AssertNode(shared.Confirms.Single(), separate.Confirms);
            }

            private static void AssertNode(Node node, List<Node> others)
            {
                var active = Machine.FindActive(others);
                Assert.That(node.IsActive, Is.EqualTo(active != null));
                if (active != null)
                {
                    Assert.That(UsmFrameContextTests.Show(node.LastResult),
                        Is.EqualTo(UsmFrameContextTests.Show(active.LastResult)));
                }

                var work = (UsmTestWork)node.Work;
                var works = others.Select(other => (UsmTestWork)other.Work).ToArray();
                Assert.That(work.Starts, Is.EqualTo(works.Sum(other => other.Starts)));
                Assert.That(work.Updates, Is.EqualTo(works.Sum(other => other.Updates)));
                Assert.That(work.Stops, Is.EqualTo(works.Sum(other => other.Stops)));
                Assert.That(work.Starts - work.Stops, Is.EqualTo(node.IsActive ? 1 : 0));
            }
        }


        [Test]
        public async Task FixedCallsMatchATreeWithoutSharing()
        {
            var result = await new SharingProject(false).Execute(_fixedPath.Length + 1);
            Assert.That(result.AllSucceed(out var cancelled), Is.True, result.GetReport().ToJson());
            Assert.That(cancelled, Is.False);

            var model = (SharingModel)result.GetLastNode().Model;
            Assert.That(model.ExecutionCount, Is.EqualTo(_fixedPath.Length + 1));
            foreach (var way in new[] { "root", "root/create", "root/extend" })
            {
                foreach (var kind in new[] { "normal", "joint" })
                    Assert.That(model.Paths, Does.Contain($"{way}/construct/{kind}/confirm"));
            }
        }

        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public async Task RandomContinuousCallsMatchATreeWithoutSharing(int seed) =>
            await RandomContinuousTest.RunAsync(new SharingProject(true), seed);
    }
}
