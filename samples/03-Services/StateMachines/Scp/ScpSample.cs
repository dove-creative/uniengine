using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.StateMachines.Scp;

namespace BlackThunder.UniEngine.Samples
{
    public static class ScpSample
    {
        // Content --------------------
        // Scenarios
        public static void Run()
        {
            RunBranchAndJoin();
            RunCheckTypes();
            RunBlackboard();
            RunStory();
            RunSchema();
            RunStop();
            RunFailure();
        }

        private static void RunBranchAndJoin()
        {
            Console.WriteLine("[Branch + Join]");
            foreach (var answer in new[] { "granted", "denied" })
            {
                var trace = new Trace();
                var unlock = trace.Watch(new Clip("unlock").OnUpdated((clip, _) => clip.Stop(answer)));
                var open = trace.Watch(new Delay("open", 0.5f));
                var chime = trace.Watch(new Delay("chime", 0.25f));
                var enter = trace.Watch(new Delay("enter", 0.25f));
                var notice = trace.Watch(new Delay("notice", 0.25f));

                var sequence = new Sequence()
                    .Add(unlock)
                    .Add(new TokenCondition(unlock).WithResult("granted"), open)
                    .Add(new TokenCondition(unlock).WithResult("granted"), chime)
                    .Add(new PlayCondition(open, chime), enter)
                    .Add(new TokenCondition(unlock).WithResult("denied"), notice);

                Console.WriteLine($"Answer: {answer}");
                trace.Play(sequence);
            }
        }

        private static void RunCheckTypes()
        {
            Console.WriteLine("[CheckType]");
            foreach (var checkType in new[] { CheckType.All, CheckType.Any })
            {
                var trace = new Trace();
                var slow = trace.Watch(new Delay("slow", 0.75f));
                var fast = trace.Watch(new Delay("fast", 0.25f));
                var next = trace.Watch(new Delay("next", 0.25f));

                var sequence = new Sequence()
                    .Add(slow)
                    .Add(fast)
                    .Add(new PlayCondition(slow, fast).SetCheckType(checkType), next);

                Console.WriteLine($"Check type: {checkType}");
                trace.Play(sequence);
            }
        }

        private static void RunBlackboard()
        {
            Console.WriteLine("[Blackboard]");
            var width = new Measure("width", 3);
            var height = new Measure("height", 2);
            var report = new Clip<Measurements>("report")
                .OnUpdated((clip, _) =>
                {
                    var values = clip.Blackboard.Values.Select(entry => $"{entry.Key}={entry.Value}");
                    Console.WriteLine($"Report: {string.Join(", ", values)}");
                    clip.Stop();
                });

            var sequence = new Sequence<Measurements>()
                .Add(width)
                .AddAfter(width, height)
                .AddAfter(height, report);

            PlayToEnd();
            var first = sequence.Blackboard;

            // A finished sequence plays again from its first clips.
            PlayToEnd();
            Console.WriteLine($"Same blackboard in both runs: {ReferenceEquals(first, sequence.Blackboard)}");

            void PlayToEnd()
            {
                while (sequence.Update(Trace.DeltaTime, out _)) { }
            }
        }

        // The first fight is lost. The story is saved in the middle of the second one and goes on in a new sequence.
        private static void RunStory()
        {
            Console.WriteLine("[Story]");
            var carrots = 0;
            var trace = new Trace();
            var story = CreateStory(trace, new[] { "lose", "win" }, () => carrots);
            for (int i = 0; i < 5; i++) trace.Step(story);

            var state = story.Export();
            var arena = (SequenceState)state.RunningClips.Single(clip => clip.State != null).State;
            Console.WriteLine($"Saved: {Describe(state)}, inside fight: {Describe(arena)}");

            trace = new Trace();
            story = CreateStory(trace, new[] { "win" }, () => carrots);
            story.Start(state);
            for (int i = 0; i < 4; i++) trace.Step(story);

            carrots = 3;
            story.Check();
            trace.Play(story);

            string Describe(SequenceState level)
            {
                var ended = string.Join(" ", level.Tokens.Select(token => token.ClipId));
                var running = string.Join(" ", level.RunningClips.Select(clip => clip.ClipId));

                return $"ended [{ended}] running [{running}]";
            }
        }

        // The graph of this sequence is drawn in 'Usage.md' of the documents of Scp.
        private static Sequence<object> CreateStory(Trace trace, IEnumerable<string> results, Func<int> countCarrots)
        {
            var nextResult = new Queue<string>(results);
            var enter = trace.Watch(new Delay("enter", 0.25f) { Id = "enter" });
            var duel = trace.Watch(new Clip("duel") { Id = "duel" }
                .OnUpdated((clip, _) => clip.Stop(nextResult.Dequeue())));

            var arena = new Sequence()
                .Add(enter)
                .AddAfter(enter, duel)
                .AddExit(new TokenCondition(duel));

            var intro = trace.Watch(new Delay("intro", 0.25f) { Id = "intro" });
            var fight = trace.Watch(new SequenceClip("fight", arena) { Id = "fight" });
            var retry = trace.Watch(new Delay("retry", 0.25f) { Id = "retry" });
            var errand = trace.Watch(new Delay("errand", 0.5f) { Id = "errand" });
            var feast = trace.Watch(new Delay("feast", 0.25f) { Id = "feast" });

            var lost = new PlayCondition(new TokenCondition(fight).WithResult("lose")).SetReplay();
            var ready = new PlayCondition(new TokenCondition(fight).WithResult("win"), new TokenCondition(errand))
                .SetPredicate(() => countCarrots() >= 3);

            return new Sequence()
                .SetIdlePolicy(IdlePolicy.Wait)
                .Add(intro)
                .AddAfter(intro, fight)
                .AddAfter(intro, errand)
                .Add(lost, retry)
                .Add(new PlayCondition(retry).SetReplay(), fight)
                .Add(ready, feast)
                .AddExit(new TokenCondition(feast));
        }

        // The same kind of story, but what opens what is written in JSON. Only the actions and predicates are code.
        private static void RunSchema()
        {
            Console.WriteLine("[Schema]");
            const string json = @"{
  ""Sequences"": [
    { ""Id"": ""story"", ""Conditions"": [""start"", ""lost"", ""won""], ""Exits"": [""done""] }
  ],
  ""Conditions"": [
    { ""Id"": ""start"", ""Open"": [""fight""] },
    { ""Id"": ""lost"", ""Open"": [""fight""], ""Tokens"": [{ ""Clip"": ""fight"", ""Result"": ""lose"" }],
      ""Replay"": true },
    { ""Id"": ""won"", ""Open"": [""feast""], ""Tokens"": [{ ""Clip"": ""fight"", ""Result"": ""win"" }],
      ""Predicate"": ""carrots >= 3"" },
    { ""Id"": ""done"", ""Tokens"": [{ ""Clip"": ""feast"" }] }
  ],
  ""Clips"": [
    { ""Id"": ""fight"", ""Action"": ""fight(player, fox) IF player wins THEN \""win\"" ELSE \""lose\"""" },
    { ""Id"": ""feast"", ""Action"": ""WAIT 0.25s"" }
  ]
}";

            var trace = new Trace();
            var results = new Queue<string>(new[] { "lose", "win" });
            var builder = new SequenceBuilder(SequenceSchema.Read(json))
                .SetAction("fight", clip => trace.Watch(clip).OnUpdated((self, _) => self.Stop(results.Dequeue())));

            try
            {
                builder.Build("story");
            }
            catch (InvalidOperationException error)
            {
                Console.WriteLine(error.Message);
            }

            var carrots = 3;
            builder
                .SetPredicate("won", () => carrots >= 3)
                .SetClip("feast", data => trace.Watch(new Delay(data.Id, 0.25f) { Id = data.Id }));

            trace.Play(builder.Build("story"));
        }

        private static void RunStop()
        {
            Console.WriteLine("[Stop]");
            var trace = new Trace();
            var intro = trace.Watch(new Delay("intro", 1f));
            var ending = trace.Watch(new Delay("ending", 1f));

            var sequence = new Sequence()
                .Add(intro)
                .AddAfter(intro, ending);

            sequence.Stopped += succeeded => Console.WriteLine($"Sequence stopped, succeeded: {succeeded}");
            trace.Step(sequence);

            try
            {
                sequence.Add(new Clip("late"));
            }
            catch (InvalidOperationException)
            {
                Console.WriteLine("Adding a clip to an active sequence is rejected (expected).");
            }

            sequence.Stop();
            sequence.Stop(); // Repeated Stop does not notify again.
            Console.WriteLine($"intro playing: {intro.IsPlaying}, ending playing: {ending.IsPlaying}");
        }

        private static void RunFailure()
        {
            Console.WriteLine("[Failure]");
            var trace = new Trace();
            var broken = trace.Watch(new Clip("broken")
                .OnUpdated((_, _) => throw new InvalidOperationException("The clip failed.")));

            var other = trace.Watch(new Delay("other", 1f));

            trace.Play(new Sequence().Add(broken).Add(other));
        }

        // Clip definitions
        private class Measurements
        {
            public Dictionary<string, int> Values { get; } = new();
        }

        private class Measure : Clip<Measurements>
        {
            private readonly int _value;


            public Measure(string name, int value) : base(name) => _value = value;

            protected override void OnUpdate(float deltaTime)
            {
                Blackboard.Values.Add(Name, _value);
                Stop();
            }
        }

        // Prints what the watched clips did up to the end of each update on one line.
        private class Trace
        {
            // Front
            public const float DeltaTime = 0.25f;

            // Internal
            private readonly List<string> _events = new();
            private int _ticks;


            // Content
            public Clip<TBlackboard> Watch<TBlackboard>(Clip<TBlackboard> clip) where TBlackboard : class =>
                clip
                    .OnStarted((self, befores) =>
                    {
                        var names = string.Join(" + ", befores.Select(token => ((Clip<TBlackboard>)token.Clip).Name));
                        _events.Add(names.Length > 0 ? $"{self.Name} started after {names}" : $"{self.Name} started");
                    })
                    .OnStopped(self => _events.Add($"{self.Name} stopped"));

            public void Play(Sequence<object> sequence)
            {
                while (Step(sequence)) { }
            }

            public bool Step(Sequence<object> sequence)
            {
                var playing = sequence.Update(DeltaTime, out var succeeded);
                var events = _events.Count > 0 ? string.Join(", ", _events) : "-";
                Console.WriteLine($"Tick {++_ticks}: {events} | returned: {playing}, succeeded: {succeeded}");
                _events.Clear();

                return playing;
            }
        }
    }
}
