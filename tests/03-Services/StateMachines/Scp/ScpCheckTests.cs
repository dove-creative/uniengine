using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using BlackThunder.UniEngine.StateMachines.Scp;

namespace BlackThunder.UniEngine.Tests.StateMachines.Scp
{
    [Category("Scp")]
    public class ScpCheckTests
    {
        // Internal
        private readonly List<string> _started = new();


        // Content --------------------
        // Replay
        [Test]
        public void EndedClip_DoesNotStartAgainWithoutReplay()
        {
            var first = Create("first");
            var second = Create("second");
            var next = Create("next");

            var sequence = new Sequence()
                .Add(first)
                .Add(second)
                .Add(new PlayCondition(first, second).SetCheckType(CheckType.Any), next);

            sequence.Start();
            End(sequence, first);
            End(sequence, next);
            End(sequence, second);
            sequence.Check();

            Assert.That(_started, Is.EqualTo(new[] { "first", "second", "next" }));
        }

        [Test]
        public void Replay_StartsAgainWithEveryNewTokenAndEndsAfterSuccess()
        {
            var mission = Create("mission");
            var retry = Create("retry");
            var ending = Create("ending");

            var sequence = new Sequence()
                .Add(mission)
                .Add(new PlayCondition(new TokenCondition(mission).WithResult("fail")).SetReplay(), retry)
                .Add(new PlayCondition(retry).SetReplay(), mission)
                .Add(new TokenCondition(mission).WithResult("win"), ending);

            sequence.Start();

            foreach (var result in new[] { "fail", "fail", "win" })
            {
                End(sequence, mission, result);
                sequence.Check();

                if (result == "win") break;
                End(sequence, retry);
                sequence.Check();
            }

            End(sequence, ending);

            Assert.That(sequence.Update(1, out var succeeded), Is.False);
            Assert.That(succeeded, Is.True);
            Assert.That(_started, Is.EqualTo(new[]
            {
                "mission", "retry", "mission", "retry", "mission", "ending",
            }));
        }

        [Test]
        public void Replay_IgnoresTokensThatArrivedWhileTheClipWasRunning()
        {
            var first = Create("first");
            var second = Create("second");
            var next = Create("next");

            var sequence = new Sequence()
                .SetIdlePolicy(IdlePolicy.Wait)
                .Add(first)
                .Add(second)
                .Add(new PlayCondition(first, second).SetCheckType(CheckType.Any).SetReplay(), next);

            sequence.Start();
            End(sequence, first);
            End(sequence, second);
            End(sequence, next);
            sequence.Check();

            Assert.That(_started, Is.EqualTo(new[] { "first", "second", "next" }));
        }

        [Test]
        public void Replay_CountsTheOwnTokenOfTheClipAsNew()
        {
            var clip = Create("clip");
            var sequence = new Sequence()
                .Add(clip)
                .Add(new PlayCondition(new TokenCondition(clip).WithResult("again")).SetReplay(), clip);

            sequence.Start();
            End(sequence, clip, "again");
            End(sequence, clip, "again");
            End(sequence, clip, "enough");

            Assert.That(_started, Is.EqualTo(new[] { "clip", "clip", "clip" }));
            Assert.That(sequence.Update(1, out var succeeded), Is.False);
            Assert.That(succeeded, Is.True);
        }

        [Test]
        public void Replay_PassesTheLatestResult()
        {
            var results = new List<object>();
            var talk = Create("talk");
            var answer = new Clip("answer").OnStarted((_, befores) => results.Add(befores.Single().Result));

            var sequence = new Sequence()
                .Add(talk)
                .Add(new PlayCondition(talk).SetReplay(), answer)
                .Add(new PlayCondition(answer).SetReplay(), talk);

            sequence.Start();
            End(sequence, talk, 1);
            End(sequence, answer);
            End(sequence, talk, 2);

            Assert.That(results, Is.EqualTo(new object[] { 1, 2 }));
        }

        // Predicate
        [Test]
        public void Predicate_IsAskedAgainOnlyByACheck()
        {
            var carrots = 0;
            var first = Create("first");
            var feast = Create("feast");

            var sequence = new Sequence()
                .SetIdlePolicy(IdlePolicy.Wait)
                .Add(first)
                .Add(new PlayCondition(first).SetPredicate(() => carrots >= 10), feast);

            sequence.Start();
            End(sequence, first);

            carrots = 10;
            Assert.That(sequence.Update(1, out _), Is.True);
            Assert.That(feast.IsPlaying, Is.False);

            sequence.Check();
            Assert.That(feast.IsPlaying, Is.True);
        }

        [Test]
        public void Predicate_AloneOpensAClipOnce([Values] CheckType checkType)
        {
            var open = true;
            var clip = Create("clip");
            var condition = new PlayCondition().SetCheckType(checkType).SetPredicate(() => open).SetReplay();
            var sequence = new Sequence().SetIdlePolicy(IdlePolicy.Wait).Add(condition, clip);

            sequence.Start();
            End(sequence, clip);
            sequence.Check();

            Assert.That(_started, Is.EqualTo(new[] { "clip" }));
        }

        [Test]
        public void Predicate_HoldsBackAConditionOfAnyToken()
        {
            var open = false;
            var first = Create("first");
            var next = Create("next");
            var condition = new PlayCondition(first).SetCheckType(CheckType.Any).SetPredicate(() => open);
            var sequence = new Sequence().SetIdlePolicy(IdlePolicy.Wait).Add(first).Add(condition, next);

            sequence.Start();
            End(sequence, first);
            Assert.That(next.IsPlaying, Is.False);

            open = true;
            sequence.Check();
            Assert.That(next.IsPlaying, Is.True);
        }

        // Check
        [Test]
        public void Check_FromAClipIsCarriedOutAtTheEndOfTheUpdate()
        {
            var open = false;
            Sequence<object> sequence = null;
            var later = Create("later");
            var seen = true;

            var first = new Clip("first").OnUpdated((_, _) =>
            {
                open = true;
                sequence.Check();
                seen = later.IsPlaying;
            });

            sequence = new Sequence().Add(first).Add(new PlayCondition().SetPredicate(() => open), later);
            sequence.Update(1);

            Assert.That(seen, Is.False);
            Assert.That(later.IsPlaying, Is.True);
        }

        [Test]
        public void Check_DoesNothingWhileInactive()
        {
            var clip = Create("clip");
            var sequence = new Sequence().Add(clip);
            sequence.Check();

            Assert.That(clip.IsPlaying, Is.False);
        }

        // End
        [Test]
        public void IdlePolicy_DecidesWhetherASequenceWithoutRunningClipsEnds([Values] IdlePolicy idlePolicy)
        {
            var clip = Create("clip");
            var sequence = new Sequence().SetIdlePolicy(idlePolicy).Add(clip);

            sequence.Start();
            End(sequence, clip);
            var goesOn = sequence.Update(1, out var succeeded);

            Assert.That(goesOn, Is.EqualTo(idlePolicy == IdlePolicy.Wait));
            Assert.That(succeeded, Is.EqualTo(idlePolicy == IdlePolicy.Complete));
            Assert.That(sequence.Result, Is.Null);
        }

        [Test]
        public void Exit_StopsTheRestAndGivesTheFirstResult()
        {
            object result = null;
            bool? completed = null;
            var boss = Create("boss");
            var time = Create("time");
            var other = Create("other");
            var next = Create("next");

            var sequence = new Sequence()
                .Add(boss)
                .Add(time)
                .Add(other)
                .AddAfter(boss, next)
                .AddExit(new PlayCondition(boss, time));

            sequence.Stopped += success => (completed, result) = (success, sequence.Result);

            sequence.Start();
            End(sequence, time, "late");
            End(sequence, boss, "win");

            Assert.That(other.IsPlaying, Is.False);
            Assert.That(completed, Is.Null);
            Assert.That(_started, Has.No.Member("next"));

            Assert.That(sequence.Update(1, out var succeeded), Is.False);
            Assert.That(succeeded, Is.True);
            Assert.That(completed, Is.True);
            Assert.That(result, Is.EqualTo("win"));

            sequence.Start();
            Assert.That(sequence.Result, Is.Null);
        }

        [Test]
        public void Exit_LeavesNoResultWhenTheSequenceIsStoppedFirst()
        {
            var clip = Create("clip");
            var sequence = new Sequence().Add(clip).AddExit(new TokenCondition(clip));

            sequence.Start();
            End(sequence, clip, "win");
            sequence.Stop();

            Assert.That(sequence.Result, Is.Null);
        }

        // Support
        private Clip<object> Create(string name) => new Clip(name).OnStarted((_, _) => _started.Add(name));

        // Ends a clip and lets the sequence collect its token.
        private static void End(Sequence<object> sequence, Clip<object> clip, object result = null)
        {
            Assert.That(clip.IsPlaying, Is.True, clip.Name);
            clip.Stop(result);
            Assert.That(sequence.Update(1, out _), Is.True);
        }

        [SetUp]
        public void SetUp() => _started.Clear();
    }
}
