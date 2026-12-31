using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.StateMachines.Usm;
using BlackThunder.UniEngine.StateMachines.Usm.Core;
using Parallel = BlackThunder.UniEngine.StateMachines.Usm.Parallel;

namespace BlackThunder.UniEngine.Samples
{
    public static class UsmSample
    {
        // Content --------------------
        // Scenarios
        public static void Run()
        {
            RunMatrixAndSequence();
            RunSelector();
            RunDirect();
            RunSharedNode();
            RunInjection();
            RunLoopAndReframe();
            RunParallel();
        }

        private static void RunMatrixAndSequence()
        {
            Console.WriteLine("[Matrix + Sequence]");
            var matrix = new DecisionMatrixBuilder()
                .FromEntry().GoTo("prepare")
                .From("prepare").When(DetailedOperationStatus.ChildCompleted).With("input-a-b").GoTo("finish")
                .From("finish").When(DetailedOperationStatus.Success).GoTo(null)
                .Build();

            var root = new Node(
                "root",
                transitioner: new MatrixTransitioner(matrix),
                children: new[]
                {
                    new Node("prepare", transitioner: new Sequence(), children: new[]
                    {
                        new Node("first", new AppendWork("-a")),
                        new Node("second", new AppendWork("-b"))
                    }),
                    new Node("finish", new AppendWork("-end"))
                });

            root.Initialize();
            using var frame = FrameContext.Rent("input");
            var result = root.Update(frame);
            Console.WriteLine($"Result: {result.DetailedOperationStatus}, payload: {result.Result}");
            Console.WriteLine($"Visited: {string.Join(" -> ", frame.Nexts.Select(next => next.Id))}");
        }

        private static void RunSelector()
        {
            Console.WriteLine("[Selector + StopOnFailure]");
            foreach (var policy in new[] { AbortPolicies.None, AbortPolicies.StopOnFailure })
            {
                var attempt = new CountingWork("attempt", succeeds: false);
                var fallback = new CountingWork("fallback");
                var root = new Node(
                    "selector",
                    transitioner: new Selector(),
                    children: new[]
                    {
                        new Node("attempt", attempt, abortPolicies: policy),
                        new Node("fallback", fallback)
                    });

                root.Initialize();
                var result = root.Update("input");
                Console.WriteLine(
                    $"{policy}: {result.DetailedOperationStatus}, "
                    + $"attempt updates: {attempt.Updates}, fallback updates: {fallback.Updates}");

                if (result.IsRunning)
                {
                    root.Update("input");
                    Console.WriteLine(
                        $"Next update: attempt updates: {attempt.Updates}, fallback updates: {fallback.Updates}");
                }

                root.Stop();
            }
        }

        private static void RunDirect()
        {
            Console.WriteLine("[Direct + child-first Stop]");
            var direct = new DirectTransitioner();
            var root = new Node(
                "root",
                new Work().OnStopped(reason => Console.WriteLine($"root stopped: {reason}")),
                direct,
                new[]
                {
                    new Node("idle", new Work()
                        .OnStart(() => Console.WriteLine("idle started"))
                        .OnStopped(reason => Console.WriteLine($"idle stopped: {reason}"))),
                    new Node("move", new Work()
                        .OnStart(() => Console.WriteLine("move started"))
                        .OnStopped(reason => Console.WriteLine($"move stopped: {reason}")))
                });

            root.Initialize();
            direct.SetNext("idle");
            root.Update();
            direct.SetNext("move");
            root.Update();
            root.Stop();
            root.Stop(); // Repeated Stop does not invoke callbacks again.
        }

        private static void RunSharedNode()
        {
            Console.WriteLine("[Shared node]");
            var placing = new CountingWork("place", updatesToComplete: 2);
            placing.OnStopped(reason => Console.WriteLine($"place stopped: {reason}"));

            // Both ways lead to this node. It runs for one of them at a time.
            var place = new Node("place", placing);
            var ways = new DirectTransitioner();
            var root = new Node(
                "root",
                transitioner: ways,
                children: new[] { CreateWay("create", "-drawn"), CreateWay("extend", "-selected") });

            root.Initialize();
            foreach (var way in new[] { "create", "extend", "extend" })
            {
                ways.SetNext(way);
                using var frame = FrameContext.Rent("input");
                var result = root.Update(frame);
                var steps = frame.Nexts.Last().Nexts.Select(step => step.Id);
                Console.WriteLine(
                    $"{way}: {result.DetailedOperationStatus}, steps: {string.Join(" -> ", steps)}, "
                    + $"payload: {result.Result}, place starts: {placing.Starts}");
            }

            Node CreateWay(string id, string suffix) => new Node(
                id,
                transitioner: new Sequence(),
                children: new[] { new Node("prepare", new AppendWork(suffix)), place });
        }

        private static void RunInjection()
        {
            Console.WriteLine("[Injection]");
            var root = new Node("root", transitioner: new Selector(), children: new[]
            {
                new Node("rest"),
                new Node("farm", transitioner: new Sequence(), children: new[]
                {
                    new Node("walk", new AppendWork("-walked")),
                    new Node("harvest", new HarvestWork())
                })
            });

            root.Initialize();
            using var frame = FrameContext.Rent().SetNext("farm").SetNext("harvest", "field 3");
            root.Update(frame);

            // The harvest goes on, so the next path only tells it about another field.
            frame.SetNext("farm").SetNext("harvest", "field 4");
            root.Update(frame);
            root.Stop();
        }

        private static void RunLoopAndReframe()
        {
            Console.WriteLine("[LoopType + Reframe]");
            var step = new CountingWork("step");
            var loop = new Node(
                "loop",
                transitioner: new Sequence(LoopType.Conditional),
                children: new[] { new Node("step", step) });

            loop.Initialize();
            using var frame = FrameContext.Rent();
            for (var tick = 1; tick <= 2; tick++)
            {
                // The records are read every tick, so one context is cleared instead of making new ones.
                frame.Reset();
                frame.Payload = "input";
                var result = loop.Update(frame);
                Console.WriteLine(
                    $"Conditional tick {tick}: {result.DetailedOperationStatus}, "
                    + $"step updates: {step.Updates}, frame updates: {frame.UpdateCount}");
            }

            loop.Stop();

            var retry = new CountingWork("retry", updatesToComplete: 3);
            var replay = new Node("replay", retry);
            retry.OnUpdate(() =>
            {
                // Re-register even the same option to request another replay.
                if (retry.Updates < 3) replay.ReframeOption = ReframeOption.Update;
            });

            replay.Initialize();
            using var replayFrame = FrameContext.Rent("input", maxNodeUpdates: 8);
            var replayResult = replay.Update(replayFrame);
            Console.WriteLine(
                $"Reframe: {replayResult.DetailedOperationStatus}, starts: {retry.Starts}, "
                + $"work updates: {retry.Updates}, frame updates: {replayFrame.UpdateCount}, "
                + $"pending: {replay.ReframeOption}");
        }

        private static void RunParallel()
        {
            Console.WriteLine("[Parallel]");
            var slow = new CountingWork("slow", updatesToComplete: 2);
            var fast = new CountingWork("fast");
            var all = new Node(
                "all",
                transitioner: new Parallel(ParallelCompletionPolicy.AllSuccess),
                children: new[] { new Node("slow", slow), new Node("fast", fast) });

            all.Initialize();
            var first = all.Update("input");
            PrintParallel("AllSuccess tick 1", first);
            PrintParallel("AllSuccess tick 2", all.Update("input"));
            PrintParallel("Saved tick 1 snapshot", first);
            Console.WriteLine($"Work updates: slow={slow.Updates}, fast={fast.Updates}");

            var any = new Node(
                "any",
                transitioner: new Parallel(ParallelCompletionPolicy.AnySuccess),
                children: new[]
                {
                    new Node("slow", new CountingWork("slow", updatesToComplete: 3)),
                    new Node("fast", new CountingWork("fast")),
                    new Node("unvisited", new CountingWork("unvisited"))
                });

            any.Initialize();
            PrintParallel("AnySuccess", any.Update("input"));
        }

        private static void PrintParallel(string label, OperationInfo result)
        {
            if (!result.TryGetResult<IReadOnlyList<OperationInfo>>(out var children))
                throw new InvalidOperationException("Parallel must return a child result snapshot.");

            var values = children.Select(child => $"{child.DetailedOperationStatus}({child.Result ?? "null"})");
            Console.WriteLine($"{label}: {result.DetailedOperationStatus} [{string.Join(", ", values)}]");
        }

        // Work definitions
        private class AppendWork : Work
        {
            private readonly string _suffix;


            public AppendWork(string suffix) => _suffix = suffix;

            public override OperationInfo Update(object input) =>
                new OperationInfo(DetailedOperationStatus.Success, input + _suffix);
        }

        private class HarvestWork : Work
        {
            public override void Start(object input) => Console.WriteLine($"harvest started: {input}");
            public override void Inject(object input, bool isActive) =>
                Console.WriteLine($"harvest injected: {input}, already running: {isActive}");
            public override void Stop(DetailedOperationStatus reason) => Console.WriteLine($"harvest stopped: {reason}");
        }

        private class CountingWork : Work
        {
            // Front
            public int Starts { get; private set; }
            public int Updates { get; private set; }

            // Internal
            private readonly string _name;
            private readonly int _updatesToComplete;
            private readonly bool _succeeds;
            private int _currentUpdates;


            // Content
            public CountingWork(string name, int updatesToComplete = 1, bool succeeds = true)
            {
                _name = name;
                _updatesToComplete = updatesToComplete;
                _succeeds = succeeds;
            }

            public override void Start(object input)
            {
                Starts++;
                _currentUpdates = 0;
                base.Start(input);
            }

            public override OperationInfo Update(object input)
            {
                Updates++;
                _currentUpdates++;
                base.Update(input);
                var status = _currentUpdates < _updatesToComplete
                    ? DetailedOperationStatus.Running
                    : _succeeds ? DetailedOperationStatus.Success : DetailedOperationStatus.Failure;
                return new OperationInfo(status, $"{input}:{_name}");
            }
        }
    }
}

