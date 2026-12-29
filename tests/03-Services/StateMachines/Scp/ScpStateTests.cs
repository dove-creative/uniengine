using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Infrastructure;
using BlackThunder.UniEngine.StateMachines.Scp;

namespace BlackThunder.UniEngine.Tests.StateMachines.Scp
{
    [Category("Scp")]
    [NonParallelizable]
    public class ScpStateTests
    {
        // A clip that goes on where it was.
        private class Walk : Clip
        {
            public int Steps { get; private set; }

            public Walk(string id) : base(id) => Id = id;

            protected override void OnStart(IEnumerable<ClipToken> befores) => Steps = 0;
            protected override void OnRestore(IEnumerable<ClipToken> befores, object state) => Steps = (int)state;
            protected override void OnUpdate(float deltaTime) => Steps++;
            protected override object OnExport() => Steps;
        }

        // The chapters of a story. The fight is a sequence of its own.
        private class Story
        {
            public Sequence Sequence { get; }
            public Sequence Inner { get; }
            public List<string> Started { get; } = new();
            public List<object> Befores { get; } = new();
            public Dictionary<string, Clip> Clips { get; } = new();

            public Story(bool withNewChapter = false)
            {
                var intro = Create("intro");
                var talk = Create("talk");
                var hit = Create("hit");
                Inner = new Sequence()
                    .SetIdlePolicy(IdlePolicy.Wait)
                    .Add(talk)
                    .AddAfter(talk, hit)
                    .AddExit(new TokenCondition(hit));

                var fight = Watch(new SequenceClip("fight", Inner) { Id = "fight" });
                var good = Create("good");
                var bad = Create("bad");
                Sequence = new Sequence()
                    .SetIdlePolicy(IdlePolicy.Wait)
                    .Add(intro)
                    .Add(new TokenCondition(intro).WithResult("go"), fight)
                    .Add(new TokenCondition(fight).WithResult("win"), good)
                    .Add(new TokenCondition(fight).WithResult("lose"), bad);

                if (withNewChapter) Sequence.AddAfter(good, Create("chapter 2")).Add(Create("side story"));
            }

            private Clip Create(string id) => Watch(new Clip(id) { Id = id });
            private Clip Watch(Clip clip)
            {
                Clips.Add(clip.Id, clip);

                return clip.OnStarted((_, befores) =>
                {
                    Started.Add(clip.Id);
                    Befores.AddRange(befores.Select(before => before.Result));
                });
            }

            public void End(string id, object result = null)
            {
                Assert.That(Clips[id].IsPlaying, Is.True, id);
                Clips[id].Stop(result);
                Assert.That(Sequence.Update(1, out _), Is.True);
            }
        }


        // Content --------------------
        // Nesting
        [Test]
        public void SequenceClip_EndsWithTheResultOfItsSequence()
        {
            var story = new Story();
            story.Sequence.Start();
            story.End("intro", "go");
            story.End("talk");
            story.End("hit", "win");
            Assert.That(story.Clips["good"].IsPlaying, Is.False);

            story.Sequence.Update(1);
            Assert.That(story.Clips["fight"].IsPlaying, Is.False);
            Assert.That(story.Clips["good"].IsPlaying, Is.True);
            Assert.That(story.Started, Has.No.Member("bad"));
        }

        [Test]
        public void SequenceClip_PlaysItsSequenceFromTheBeginningWhenReplayed()
        {
            var started = new List<string>();
            var hit = new Clip("hit").OnStarted((_, _) => started.Add("hit"));
            var after = new Clip("after").OnStarted((_, _) => started.Add("after"));
            var fight = new SequenceClip(
                new Sequence().Add(hit).AddAfter(hit, after).AddExit(new TokenCondition(after)));
            var sequence = new Sequence()
                .Add(fight)
                .Add(new PlayCondition(new TokenCondition(fight).WithResult("lose")).SetReplay(), fight);

            sequence.Start();

            for (int i = 0; i < 2; i++)
            {
                hit.Stop();
                sequence.Update(1);
                after.Stop(i == 0 ? "lose" : "win");
                sequence.Update(1);
                Assert.That(sequence.Update(1, out _), Is.True);
            }

            Assert.That(started, Is.EqualTo(new[] { "hit", "after", "hit", "after" }));
            Assert.That(sequence.Update(1, out var succeeded), Is.False);
            Assert.That(succeeded, Is.True);
        }

        [Test]
        public void SequenceClip_PassesOnACheckAndAStop()
        {
            var open = false;
            var inside = new Clip("inside");
            var inner = new Sequence()
                .SetIdlePolicy(IdlePolicy.Wait)
                .Add(new PlayCondition().SetPredicate(() => open), inside);

            var sequence = new Sequence().Add(new SequenceClip(inner));
            sequence.Start();

            open = true;
            sequence.Check();
            Assert.That(inside.IsPlaying, Is.True);

            sequence.Stop();
            Assert.That(inside.IsPlaying, Is.False);
        }

        [Test]
        public void SequenceClip_StoppedFromOutsideEndsWithThatResult()
        {
            var inside = new Clip("inside");
            var skipped = new SequenceClip(new Sequence().Add(inside));
            object result = null;
            var next = new Clip("next").OnStarted((_, befores) => result = befores.Single().Result);
            var sequence = new Sequence().Add(skipped).AddAfter(skipped, next);

            sequence.Start();
            skipped.Stop("skip");
            Assert.That(sequence.Update(1, out _), Is.True);

            Assert.That(inside.IsPlaying, Is.False);
            Assert.That(result, Is.EqualTo("skip"));
        }

        [Test]
        public void SequenceClip_FailureStopsTheOuterSequence([Values("start", "update", "check")] string step)
        {
            var reported = new List<Exception>();
            ExceptionHandler.SetHandler(reported.Add);
            var failure = new ApplicationException("inside");
            var asked = 0;

            var broken = new Clip("broken")
                .OnStarted((_, _) => { if (step == "start") throw failure; })
                .OnUpdated((_, _) => { if (step == "update") throw failure; });

            var inner = new Sequence()
                .Add(broken)
                .Add(new PlayCondition().SetPredicate(() => asked++ > 0 && step == "check" ? throw failure : false),
                    new Clip("never"));

            var other = new Clip("other");
            bool? completed = null;
            var sequence = new Sequence(stopped: success => completed = success)
                .Add(other)
                .Add(new SequenceClip(inner));

            sequence.Start();
            if (step == "check") sequence.Check();
            if (step != "start") sequence.Update(1);

            Assert.That(reported[0], Is.SameAs(failure));
            Assert.That(reported, Has.Count.EqualTo(2));
            Assert.That(completed, Is.False);
            Assert.That(other.IsPlaying, Is.False);
            Assert.That(broken.IsPlaying, Is.False);
        }

        // However deep they are, two clips cannot play the same sequence at the same time.
        [TestCase(false)]
        [TestCase(true)]
        public void SequenceClip_RefusesASequenceThatIsBeingPlayed(bool fromSchema)
        {
            var reported = new List<Exception>();
            ExceptionHandler.SetHandler(reported.Add);
            bool? completed = null;

            var sequence = fromSchema ? CreateFromSchema() : CreateByHand();
            sequence.Stopped += success => completed = success;
            Assert.That(sequence.Start(), Is.False);

            Assert.That(completed, Is.False);
            Assert.That(reported[0].Message, Does.Contain("'second'").And.Contain("being played already"));
            Assert.That(reported[0].Message, fromSchema ? Does.Contain("'scene'") : Does.Contain("its sequence"));

            static Sequence CreateByHand()
            {
                var scene = new Sequence().Add(new Clip("inside"));
                var middle = new Sequence().Add(new SequenceClip("second", scene));

                return new Sequence().Add(new SequenceClip("first", scene)).Add(new SequenceClip("middle", middle));
            }

            static Sequence CreateFromSchema()
            {
                var schema = SequenceSchema.Read(@"{
                    'Sequences': [
                        { 'Id': 'story', 'Conditions': ['start'] },
                        { 'Id': 'around', 'Conditions': ['startAround'] },
                        { 'Id': 'scene', 'Conditions': ['startScene'] }
                    ],
                    'Conditions': [
                        { 'Id': 'start', 'Open': ['first', 'middle'] },
                        { 'Id': 'startAround', 'Open': ['second'] },
                        { 'Id': 'startScene', 'Open': ['inside'] }
                    ],
                    'Clips': [
                        { 'Id': 'first', 'Sequence': 'scene' }, { 'Id': 'middle', 'Sequence': 'around' },
                        { 'Id': 'second', 'Sequence': 'scene' }, { 'Id': 'inside', 'Action': 'wait' }
                    ]
                }".Replace('\'', '"'));

                return new SequenceBuilder(schema).SetAction("inside", _ => { }).Build("story");
            }
        }

        // Export and restore
        [Test]
        public void State_GoesOnInsideTheInnerSequence()
        {
            var story = new Story();
            story.Sequence.Start();
            story.Sequence.Blackboard.Set("name", "Rabbit");
            story.End("intro", "go");
            story.End("talk", "hello");
            var state = story.Sequence.Export();

            Assert.That(state.Tokens.Select(token => token.ClipId), Is.EqualTo(new[] { "intro" }));
            Assert.That(state.RunningClips.Select(clip => clip.ClipId), Is.EqualTo(new[] { "fight" }));
            var inner = (SequenceState)state.RunningClips[0].State;
            Assert.That(inner.Tokens.Select(token => token.ClipId), Is.EqualTo(new[] { "talk" }));
            Assert.That(inner.RunningClips.Select(clip => clip.ClipId), Is.EqualTo(new[] { "hit" }));

            var restored = new Story();
            Assert.That(restored.Sequence.Start(state), Is.True);
            Assert.That(restored.Sequence.Blackboard.Get<string>("name"), Is.EqualTo("Rabbit"));
            Assert.That(restored.Inner.Blackboard, Is.SameAs(restored.Sequence.Blackboard));
            Assert.That(restored.Started, Is.EqualTo(new[] { "hit", "fight" }));
            Assert.That(restored.Befores, Is.EqualTo(new[] { "hello", "go" }));

            restored.End("hit", "lose");
            restored.Sequence.Update(1);
            Assert.That(restored.Started, Is.EqualTo(new[] { "hit", "fight", "bad" }));
        }

        [Test]
        public void State_OpensClipsThatWereAddedLater()
        {
            var story = new Story();
            story.Sequence.Start();
            story.End("intro", "go");
            story.End("talk");
            story.End("hit", "win");
            story.Sequence.Update(1);
            story.End("good");

            var restored = new Story(withNewChapter: true);
            restored.Sequence.Start(story.Sequence.Export());

            Assert.That(restored.Started, Is.EquivalentTo(new[] { "side story", "chapter 2" }));
        }

        [Test]
        public void State_LeavesOutClipsThatAreGone()
        {
            var state = new SequenceState
            {
                Tokens =
                {
                    new TokenState { Id = 7, ClipId = "gone" },
                    new TokenState { Id = 3, ClipId = "intro", Result = "go" },
                },

                RunningClips =
                {
                    new ClipState { ClipId = "gone too", Befores = { 7 } },
                    new ClipState { ClipId = "bad", Befores = { 7, 3 } },
                },
            };

            var story = new Story();
            var output = Console.Out;
            using var log = new StringWriter();
            Console.SetOut(log);

            try
            {
                Assert.That(story.Sequence.Start(state), Is.True);
            }
            finally
            {
                Console.SetOut(output);
            }

            Assert.That(story.Started, Is.EqualTo(new[] { "bad", "talk", "fight" }));
            Assert.That(story.Befores, Is.EqualTo(new[] { "go", "go" }));
            Assert.That(log.ToString(), Does.Contain("'gone'").And.Contain("'gone too'"));

            // No id is given again, not even that of a token which is gone.
            story.End("bad");
            var next = story.Sequence.Export();
            Assert.That(next.Tokens.Select(token => token.Id), Is.EqualTo(new[] { 3, 8 }));
            Assert.That(next.RunningClips.Single().Befores, Is.EqualTo(new[] { 3 }));
        }

        [Test]
        public void State_CountsTokensFromOneInEachRunAndSequence()
        {
            var story = new Story();
            for (int run = 0; run < 2; run++)
            {
                story.Sequence.Start();
                story.End("intro", "go");
                story.End("talk");

                var state = story.Sequence.Export();
                Assert.That(state.Tokens.Single().Id, Is.EqualTo(1));
                Assert.That(((SequenceState)state.RunningClips.Single().State).Tokens.Single().Id, Is.EqualTo(1));
                story.Sequence.Stop();
            }
        }

        // Without an id on one side there is nothing to compare.
        [TestCase("story", "story", true)]
        [TestCase("story", "other", false)]
        [TestCase("story", null, true)]
        [TestCase("story", "", true)]
        [TestCase(null, "other", true)]
        [TestCase("", "other", true)]
        public void State_BelongsToTheSequenceWithItsId(string id, string stateId, bool fits)
        {
            var reported = new List<Exception>();
            ExceptionHandler.SetHandler(reported.Add);

            foreach (var nested in new[] { false, true })
            {
                reported.Clear();
                var clip = new Clip("clip") { Id = "clip" };
                var sequence = new Sequence { Id = id }.Add(clip);
                var state = new SequenceState { SequenceId = stateId };

                if (nested)
                {
                    sequence = new Sequence().Add(new SequenceClip(sequence) { Id = "outer" });
                    state = new SequenceState { RunningClips = { new ClipState { ClipId = "outer", State = state } } };
                }

                Assert.That(sequence.Start(state), Is.EqualTo(fits));
                Assert.That(clip.IsPlaying, Is.EqualTo(fits));
                if (fits) Assert.That(reported, Is.Empty);
                else Assert.That(reported[0].Message, Does.Contain($"'{stateId}'").And.Contain($"'{id}'"));
            }
        }

        // What came first is told by the list, whatever the ids are.
        [TestCase("first", "second", false)]
        [TestCase("second", "first", true)]
        public void State_OrdersTokensByTheListAndNotByTheirIds(string earlier, string later, bool replays)
        {
            var first = new Clip("first") { Id = "first" };
            var second = new Clip("second") { Id = "second" };
            var sequence = new Sequence()
                .SetIdlePolicy(IdlePolicy.Wait)
                .Add(first)
                .Add(new PlayCondition(first).SetReplay(), second);

            var tokens = new List<TokenState> { new() { Id = 5, ClipId = earlier }, new() { Id = 2, ClipId = later } };
            Assert.That(sequence.Start(new SequenceState { Tokens = tokens }), Is.True);

            Assert.That(second.IsPlaying, Is.EqualTo(replays));
            Assert.That(sequence.Export().Tokens.Select(token => token.Id), Is.EqualTo(new[] { 5, 2 }));
        }

        [TestCase(1, "good", 1, "two tokens")]
        [TestCase(1, "gone", 1, "two tokens")]
        [TestCase(0, "good", 1, "not above 0")]
        [TestCase(2, "good", 3, "'fight'")]
        public void State_IsRefusedIfItsTokensContradict(int secondId, string secondClip, int before, string message)
        {
            var reported = new List<Exception>();
            ExceptionHandler.SetHandler(reported.Add);

            var story = new Story();
            var state = new SequenceState
            {
                RunningClips = { new ClipState { ClipId = "fight", Befores = { before } } },
                Tokens = { new() { Id = 1, ClipId = "intro" }, new() { Id = secondId, ClipId = secondClip } },
            };

            Assert.That(story.Sequence.Start(state), Is.False);
            Assert.That(reported.Single().Message, Does.Contain(message));
            Assert.That(story.Started, Is.Empty);
        }

        [Test]
        public void State_IsHandedToClipsThatKeepOne()
        {
            var walk = new Walk("walk");
            var sequence = new Sequence().Add(walk);
            sequence.Start();
            for (int i = 0; i < 3; i++) sequence.Update(1);
            var state = sequence.Export();

            var again = new Walk("walk");
            new Sequence().Add(again).Start(state);
            Assert.That(again.Steps, Is.EqualTo(3));
        }

        [Test]
        public void Export_CountsAClipStoppedFromOutsideAsEnded()
        {
            var story = new Story();
            story.Sequence.Start();
            story.Clips["intro"].Stop("go");
            var state = story.Sequence.Export();

            Assert.That(state.RunningClips, Is.Empty);
            Assert.That(state.Tokens.Single().Result, Is.EqualTo("go"));

            Assert.That(story.Sequence.Update(1, out _), Is.True);
            Assert.That(story.Clips["fight"].IsPlaying, Is.True);
        }

        [Test]
        public void Export_DoesNotEndASequenceWhoseLastClipWasStoppedFromOutside()
        {
            var first = new Clip("first") { Id = "first" };
            var next = new Clip("next") { Id = "next" };
            var sequence = new Sequence().Add(first).AddAfter(first, next);

            sequence.Start();
            first.Stop();
            sequence.Export();

            Assert.That(sequence.Update(1, out _), Is.True);
            Assert.That(next.IsPlaying, Is.True);
        }

        [Test]
        public void Export_IsRefusedWhenInactiveFromAClipOrWithoutIds()
        {
            var sequence = new Sequence();
            Exception inside = null;

            var clip = new Clip("clip").OnUpdated((_, _) =>
                inside = Assert.Throws<InvalidOperationException>(() => sequence.Export()));

            sequence.Add(clip);
            Assert.Throws<InvalidOperationException>(() => sequence.Export());

            sequence.Update(1);
            Assert.That(inside, Is.Not.Null);
            Assert.Throws<InvalidOperationException>(() => sequence.Export());
            Assert.That(clip.IsPlaying, Is.True);
        }

        // Blackboards
        [Test]
        public void Blackboard_IsTheSameForAllClipsOfARunAndNewForTheNext()
        {
            var seen = new List<PropertyBag>();
            var first = new Clip("first").OnStarted((clip, _) => seen.Add(clip.Blackboard));
            var inside = new Clip("inside").OnStarted((clip, _) => seen.Add(clip.Blackboard));
            var sequence = new Sequence();
            sequence.Add(first).AddAfter(first, new SequenceClip(new Sequence().Add(inside)));
            Assert.That(sequence.Blackboard, Is.Null);

            sequence.Start();
            first.Stop();
            sequence.Update(1);
            Assert.That(seen, Has.Count.EqualTo(2));
            Assert.That(seen, Is.All.SameAs(sequence.Blackboard));

            sequence.Stop();
            sequence.Start();
            Assert.That(seen[2], Is.SameAs(sequence.Blackboard).And.Not.SameAs(seen[0]));
        }

        [Test]
        public void Blackboard_CanBeGivenAtTheStart()
        {
            var given = new PropertyBag("name", "Rabbit");
            var sequence = new Sequence().Add(new Clip("clip") { Id = "clip" });
            Assert.That(sequence.Start(blackboard: given), Is.True);
            Assert.That(sequence.Blackboard, Is.SameAs(given));

            // What a state brings along goes before what is given.
            var state = sequence.Export();
            var other = new Sequence().Add(new Clip("clip") { Id = "clip" });
            other.Start(state, new PropertyBag());
            Assert.That(other.Blackboard, Is.SameAs(given));
        }

        [Test]
        public void Blackboard_OfTheOutermostSequenceIsThatOfAllInside()
        {
            var (first, _) = Create();
            first.Start();

            // The states inside still have the blackboard of the first sequence.
            var state = first.Export();
            state.Blackboard = new PropertyBag("name", "Rabbit");

            var (second, insides) = Create();
            Assert.That(second.Start(state), Is.True);
            Assert.That(second.Blackboard, Is.SameAs(state.Blackboard));
            Assert.That(insides.Select(inside => inside.Blackboard), Is.All.SameAs(second.Blackboard));

            static (Sequence, Sequence[]) Create()
            {
                var deep = new Sequence().Add(new Clip("clip") { Id = "clip" });
                var middle = new Sequence().Add(new SequenceClip(deep) { Id = "deep" });

                return (new Sequence().Add(new SequenceClip(middle) { Id = "middle" }), new[] { middle, deep });
            }
        }

        [Test]
        public void Blackboard_IsNeededByAClip() =>
            Assert.Throws<ArgumentNullException>(() => new Clip().Start(null, new ClipToken[0]));

        // Registration
        [Test]
        public void Add_RefusesAnIdOfAnotherClip()
        {
            var clip = new Clip("first") { Id = "id" };
            var sequence = new Sequence().Add(clip).Add(new PlayCondition(clip).SetReplay(), clip);

            Assert.Throws<ArgumentException>(() => sequence.Add(new Clip("second") { Id = "id" }));
            Assert.DoesNotThrow(() => sequence.Add(new Clip("third")).Add(new Clip("fourth")));
        }

        // Support
        [SetUp, TearDown]
        public void Reset() => ExceptionHandler.SetHandler(null);
    }
}
