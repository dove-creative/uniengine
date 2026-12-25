using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BlackThunder.UniEngine.StateMachines.Usm;
using BlackThunder.UniEngine.StateMachines.Usm.Core;
using BlackThunder.UniTest;
using NUnit.Framework;
using Parallel = BlackThunder.UniEngine.StateMachines.Usm.Parallel;

namespace BlackThunder.UniEngine.Tests
{
    [Category("Usm")]
    public class UsmFrameContextStateProjectTests
    {
        private static readonly string[] _fixedPath =
        {
            "Observe", "Run", "Finish", "Run", "Other", "Run", "Fail", "Other", "Finish", "Fault", "Run", "Replay",
            "Stop", "Stop", "Other", "Fault", "Replay", "Fail", "StopInside", "Run", "StopInside", "Finish", "Observe"
        };

        // Three equal trees receive the same calls: with a new context each time, with one context that is reset,
        // and without a context. They must do the same work, and the first two must record the same.
        private class FrameModel : Model
        {
            public Node Fresh => (Node)Subject;
            public Node Reused { get; set; }
            public Node Rented { get; set; }
            public List<string>[] Events { get; } = { new(), new(), new() };
            public FrameContext Frame { get; } = new();
        }

        private class FrameProject : CompactProject<FrameModel>
        {
            private readonly bool _continuous;

            public FrameProject(bool continuous) : base(ExecutionMode.Inline) => _continuous = continuous;

            public override IEnumerable<CompactLab<FrameModel>> CreateCompactLabs(FrameModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return Checked("Create", Create);
                    yield break;
                }

                if (!_continuous && model.ExecutionCount > _fixedPath.Length) yield break;

                foreach (var operation in Operations())
                {
                    if (_continuous || operation.Id == _fixedPath[model.ExecutionCount - 1]) yield return operation;
                }
            }

            // The events are compared after every step, so each step starts with empty lists.
            private static CompactLab<FrameModel> Checked(string id, Action<FrameModel> action) => new(
                id,
                actor: model =>
                {
                    foreach (var events in model.Events) events.Clear();
                    action(model);
                },
                asserter: AssertState);

            private IEnumerable<CompactLab<FrameModel>> Operations()
            {
                yield return Checked("Run", model => Update(model, "run"));
                yield return Checked("Finish", model => Update(model, "finish"));
                yield return Checked("Fail", model => Update(model, "fail"));
                yield return Checked("Other", model => Update(model, "other"));
                yield return Checked("Fault", model => Update(model, "fault"));
                yield return Checked("StopInside", model => Update(model, "stop inside"));
                yield return Checked("Replay", model =>
                {
                    foreach (var root in new[] { model.Fresh, model.Reused, model.Rented })
                        root.ReframeOption = ReframeOption.Update;

                    Update(model, "run");
                });
                yield return Checked("Stop", model =>
                {
                    var fresh = new FrameContext();
                    model.Frame.Reset();
                    model.Fresh.Stop(fresh);
                    model.Reused.Stop(model.Frame);
                    model.Rented.Stop();
                    AssertRecords(model, fresh);
                });
                yield return Checked("Observe", model =>
                {
                    Assert.Throws<ArgumentException>(() => model.Rented.Update((object)model.Frame));
                    Assert.Throws<ArgumentException>(() => model.Rented.Stop(DetailedOperationStatus.Running));
                });
            }

            private static void Create(FrameModel model)
            {
                model.Subject = CreateTree(model.Events[0], root => root.Stop(new FrameContext()));
                model.Reused = CreateTree(model.Events[1], root => root.Stop(new FrameContext()));
                model.Rented = CreateTree(model.Events[2], root => root.Stop());
            }

            private static Node CreateTree(List<string> events, Action<Node> stop)
            {
                Node root = null;
                UsmTestWork Step(string name) => new(name, events)
                {
                    Result = input => input switch
                    {
                        "finish" => new OperationInfo(DetailedOperationStatus.Success),
                        "fail" => new OperationInfo(DetailedOperationStatus.Failure),
                        "fault" => throw new ApplicationException(name),
                        "stop inside" => Stop(),
                        _ => new OperationInfo(DetailedOperationStatus.Running),
                    }
                };

                OperationInfo Stop()
                {
                    stop(root);
                    return new OperationInfo(DetailedOperationStatus.Running);
                }

                var task = new UsmTestWork("task", events) { Condition = input => !Equals(input, "other") };
                root = new Node("root", new UsmTestWork("root", events), new Selector(LoopType.Conditional), new[]
                {
                    new Node(
                        "task",
                        task,
                        new Sequence(),
                        new[] { new Node("go", Step("go")), new Node("do", Step("do")) },
                        AbortPolicies.Self | AbortPolicies.LowerPriority | AbortPolicies.StopOnFailure),
                    new Node("both", transitioner: new Parallel(), children: new[]
                    {
                        new Node("left", Step("left")),
                        new Node("right", Step("right"))
                    })
                });

                root.Initialize();
                return root;
            }

            private static void Update(FrameModel model, string input)
            {
                var fresh = new FrameContext(input);
                model.Frame.Reset();
                model.Frame.Payload = input;

                var expected = Run(() => model.Fresh.Update(fresh));
                Assert.That(Run(() => model.Reused.Update(model.Frame)), Is.EqualTo(expected));
                Assert.That(Run(() => model.Rented.Update(input)), Is.EqualTo(expected));
                AssertRecords(model, fresh);
            }

            private static string Run(Func<OperationInfo> update)
            {
                try { return UsmFrameContextTests.Show(update()); }
                catch (ApplicationException failure) { return failure.Message; }
            }

            private static void AssertRecords(FrameModel model, FrameContext fresh)
            {
                var expected = UsmFrameContextTests.Describe(fresh);
                Assert.That(UsmFrameContextTests.Describe(model.Frame), Is.EqualTo(expected));
                Assert.That(model.Frame.UpdateCount, Is.EqualTo(fresh.UpdateCount));
            }

            private static void AssertState(FrameModel model)
            {
                foreach (var root in new[] { model.Reused, model.Rented })
                {
                    Assert.That(root.IsActive, Is.EqualTo(model.Fresh.IsActive));
                    Assert.That(root.ReframeOption, Is.EqualTo(model.Fresh.ReframeOption));
                    Assert.That(UsmFrameContextTests.Show(root.LastResult),
                        Is.EqualTo(UsmFrameContextTests.Show(model.Fresh.LastResult)));
                }

                var expected = string.Join("\n", model.Events[0]);
                Assert.That(string.Join("\n", model.Events[1]), Is.EqualTo(expected));
                Assert.That(string.Join("\n", model.Events[2]), Is.EqualTo(expected));
            }
        }


        [Test]
        public async Task FixedCallsMatchWhicheverContextIsUsed()
        {
            var result = await new FrameProject(false).Execute(_fixedPath.Length + 1);
            Assert.That(result.AllSucceed(out var cancelled), Is.True, result.GetReport().ToJson());
            Assert.That(cancelled, Is.False);
            Assert.That(result.GetLastNode().Model.ExecutionCount, Is.EqualTo(_fixedPath.Length + 1));
        }

        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public async Task RandomContinuousCallsMatchWhicheverContextIsUsed(int seed) =>
            await RandomContinuousTest.RunAsync(new FrameProject(true), seed);
    }
}
