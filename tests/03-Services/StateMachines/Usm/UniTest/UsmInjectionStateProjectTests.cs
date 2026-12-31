using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BlackThunder.UniEngine.StateMachines.Usm;
using BlackThunder.UniEngine.StateMachines.Usm.Core;
using BlackThunder.UniTest;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [Category("Usm")]
    public class UsmInjectionStateProjectTests
    {
        private static readonly string[] _fixedPath =
        {
            "Observe", "Run", "InjectPull", "InjectPull", "Run", "InjectChair", "InjectFarm", "InjectRest",
            "InjectChair", "InjectRest", "Reject", "Finish", "Reject", "InjectGo", "Reject", "Unknown",
            "InjectCarry", "Finish", "InjectGo", "Finish", "InjectRest", "Stop", "Stop", "InjectFarm", "InjectFarm", "Observe", "Stop", "Unknown"
        };

        // The tree is root > farm (Sequence) > go, pull, carry and root > rest (Selector) > bed, chair.
        // The model knows only the active mode and step, and writes down the events that every call has to cause.
        private class InjectionModel : Model
        {
            public Node Root => (Node)Subject;
            public List<string> Events { get; } = new();
            public List<string> Expected { get; } = new();
            public bool IsActive { get; set; }
            public string Mode { get; set; }
            public string Step { get; set; }
        }

        private class InjectionProject : CompactProject<InjectionModel>
        {
            private readonly bool _continuous;

            public InjectionProject(bool continuous) : base(ExecutionMode.Inline) => _continuous = continuous;

            public override IEnumerable<CompactLab<InjectionModel>> CreateCompactLabs(InjectionModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return Checked("Create", target => target.Subject = CreateTree(target.Events));
                    yield break;
                }

                if (!_continuous && model.ExecutionCount > _fixedPath.Length) yield break;

                foreach (var operation in Operations())
                {
                    if (_continuous || operation.Id == _fixedPath[model.ExecutionCount - 1]) yield return operation;
                }
            }

            private static CompactLab<InjectionModel> Checked(string id, Action<InjectionModel> action) => new(
                id,
                actor: model =>
                {
                    model.Events.Clear();
                    model.Expected.Clear();
                    action(model);
                },
                asserter: AssertState);

            private static IEnumerable<CompactLab<InjectionModel>> Operations()
            {
                yield return Checked("Run", model => Update(model, "run"));
                yield return Checked("Finish", model => Update(model, "finish"));
                yield return Checked("InjectFarm", model => Update(model, "run", "farm"));
                yield return Checked("InjectRest", model => Update(model, "run", "rest"));
                yield return Checked("InjectGo", model => Update(model, "run", "farm", "go"));
                yield return Checked("InjectPull", model => Update(model, "run", "farm", "pull"));
                yield return Checked("InjectCarry", model => Update(model, "run", "farm", "carry"));
                yield return Checked("InjectChair", model => Update(model, "run", "rest", "chair"));
                yield return Checked("Reject", model =>
                {
                    // The step never accepts this payload, so the update is an ordinary one.
                    using var frame = FrameContext.Rent("run")
                        .SetNext("rest", "never", ConditionOption.Check)
                        .SetNext("bed");

                    model.Root.Update(frame);
                    Expect(model, "run", null, null);
                });
                yield return Checked("Unknown", model =>
                {
                    using var frame = FrameContext.Rent("run").SetNext("farm").SetNext("chair");
                    Assert.Throws<InvalidOperationException>(() => model.Root.Update(frame));
                });
                yield return Checked("Stop", model =>
                {
                    model.Root.Stop();
                    if (!model.IsActive) return;
                    Leave(model, "HaltedByParent");
                    model.Expected.Add("root:stop:HaltedByExternal");
                    model.IsActive = false;
                });
                yield return Checked("Observe", model => { });
            }

            private static Node CreateTree(List<string> events)
            {
                return UsmTests.Ready(new Node("root", Work("root"), new DirectTransitioner(), new[]
                {
                    new Node("farm", Work("farm"), new Sequence(), new[]
                    {
                        new Node("go", Step("go")),
                        new Node("pull", Step("pull")),
                        new Node("carry", Step("carry"))
                    }),
                    new Node("rest", Work("rest"), new Selector(), new[]
                    {
                        new Node("bed", Step("bed")),
                        new Node("chair", Step("chair"))
                    })
                }));

                UsmTestWork Work(string name) => new(name, events)
                {
                    IsInjectable = true,
                    Condition = input => !Equals(input, "never")
                };

                UsmTestWork Step(string name)
                {
                    var work = Work(name);
                    work.Result = input => new OperationInfo(
                        Equals(input, "finish") ? DetailedOperationStatus.Success : DetailedOperationStatus.Running);
                    return work;
                }
            }

            private static void Update(InjectionModel model, string input, string mode = null, string step = null)
            {
                using var frame = FrameContext.Rent(input);
                if (mode != null) frame.SetNext(mode);
                if (step != null) frame.SetNext(step, "target");
                model.Root.Update(frame);
                Assert.That(frame.Path, Is.Empty);
                Expect(model, input, mode, step);
            }

            // Follows the rules of the documents, not the code.
            private static void Expect(InjectionModel model, string input, string mode, string step)
            {
                if (!model.IsActive) model.Expected.Add("root:start");
                model.IsActive = true;
                model.Expected.Add($"root:update:{input}");

                if (mode != null)
                {
                    var goesOn = mode == model.Mode;
                    if (!goesOn) Leave(model, "Preempted");
                    model.Mode = mode;
                    model.Expected.Add($"{mode}:inject:{input}:{(goesOn ? "active" : "new")}");
                }

                if (model.Mode == null) return;
                model.Expected.Add($"{model.Mode}:update:{input}");

                if (step != null)
                {
                    var goesOn = step == model.Step;
                    if (!goesOn && model.Step != null) model.Expected.Add($"{model.Step}:stop:Preempted");
                    model.Step = step;
                    model.Expected.Add($"{step}:inject:target:{(goesOn ? "active" : "new")}");
                    model.Expected.Add($"{step}:update:target");
                    return;
                }

                if (model.Step == null)
                {
                    model.Step = model.Mode == "farm" ? "go" : "bed";
                    model.Expected.Add($"{model.Step}:start");
                }

                model.Expected.Add($"{model.Step}:update:{input}");
                if (input != "finish") return;

                model.Expected.Add($"{model.Step}:stop:Success");
                if (model.Mode == "farm")
                {
                    var steps = new[] { "go", "pull", "carry" };
                    foreach (var next in steps[(Array.IndexOf(steps, model.Step) + 1)..])
                    {
                        model.Expected.Add($"{next}:start");
                        model.Expected.Add($"{next}:update:{input}");
                        model.Expected.Add($"{next}:stop:Success");
                    }
                }

                model.Expected.Add($"{model.Mode}:stop:ChildCompleted");
                model.Expected.Add("root:stop:ChildCompleted");
                (model.IsActive, model.Mode, model.Step) = (false, null, null);
            }

            private static void Leave(InjectionModel model, string reason)
            {
                if (model.Step != null) model.Expected.Add($"{model.Step}:stop:HaltedByParent");
                if (model.Mode != null) model.Expected.Add($"{model.Mode}:stop:{reason}");
                (model.Mode, model.Step) = (null, null);
            }

            private static void AssertState(InjectionModel model)
            {
                Assert.That(string.Join("\n", model.Events), Is.EqualTo(string.Join("\n", model.Expected)));
                Assert.That(model.Root.IsActive, Is.EqualTo(model.IsActive));
                foreach (var mode in model.Root.Children)
                {
                    Assert.That(mode.IsActive, Is.EqualTo(mode.Id == model.Mode), mode.Id);
                    foreach (var step in mode.Children)
                        Assert.That(step.IsActive, Is.EqualTo(step.Id == model.Step), step.Id);
                }
            }
        }


        [Test]
        public async Task FixedPathsFollowTheRules()
        {
            var result = await new InjectionProject(false).Execute(_fixedPath.Length + 1);
            Assert.That(result.AllSucceed(out var cancelled), Is.True, result.GetReport().ToJson());
            Assert.That(cancelled, Is.False);
            Assert.That(result.GetLastNode().Model.ExecutionCount, Is.EqualTo(_fixedPath.Length + 1));
        }

        [Category("RandomContinuous")]
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public async Task RandomContinuousPathsFollowTheRules(int seed) =>
            await RandomContinuousTest.RunAsync(new InjectionProject(true), seed);
    }
}
