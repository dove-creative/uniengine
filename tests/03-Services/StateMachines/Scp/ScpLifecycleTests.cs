using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using BlackThunder.UniEngine.Infrastructure;
using BlackThunder.UniEngine.StateMachines.Scp;

namespace BlackThunder.UniEngine.Tests.StateMachines.Scp
{
    [Category("Scp")]
    public class ScpLifecycleTests
    {
        [Test]
        public void Sequence_ExecutesSuccessorsAndReportsCompletion()
        {
            var events = new List<string>();
            var first = new Clip("first").OnUpdated((clip, _) => { events.Add("first"); clip.Stop("value"); });
            var next = new Clip("next").OnUpdated((clip, _) => { events.Add("next"); clip.Stop(); });
            var sequence = new Sequence().Add(first).AddAfter(first, next);
            bool? completed = null;
            sequence.Stopped += success => completed = success;

            sequence.Update(0.5f);
            sequence.Update(0.5f);
            Assert.That(sequence.Update(0.5f, out var succeeded), Is.False);

            Assert.That(succeeded, Is.True);
            Assert.That(completed, Is.True);
            Assert.That(events, Is.EqualTo(new[] { "first", "next" }));
        }

        [Test]
        public void Sequence_StopIsIdempotentAndDisallowsMutationWhileActive()
        {
            var clip = new Clip();
            var stops = 0;
            var sequence = new Sequence(stopped: _ => stops++).Add(clip);
            sequence.Start();
            Assert.Throws<InvalidOperationException>(() => sequence.Add(new Clip()));
            sequence.Stop();
            sequence.Stop();

            Assert.That(clip.IsPlaying, Is.False);
            Assert.That(stops, Is.EqualTo(1));
            Assert.That(sequence.Start(), Is.True);
            sequence.Stop();
        }

        [Test]
        public void Sequence_FailingClipStopsOthersAndReportsException()
        {
            var failure = new InvalidOperationException("clip failure");
            Exception reported = null;
            ExceptionHandler.SetHandler(error => reported = error);
            var clip = new Clip().OnUpdated((_, _) => throw failure);
            var other = new Clip();
            var sequence = new Sequence().Add(clip).Add(other);
            try
            {
                Assert.That(sequence.Update(0.1f, out var succeeded), Is.False);
                Assert.That(succeeded, Is.False);
                Assert.That(reported, Is.SameAs(failure));
                Assert.That(clip.IsPlaying, Is.False);
                Assert.That(other.IsPlaying, Is.False);
            }
            finally
            {
                ExceptionHandler.SetHandler(null);
            }
        }

        [Test]
        public void Sequence_RestartIgnoresTokensLeftFromTheLastRun()
        {
            var clip = new Delay("wait", 3);
            var sequence = new Sequence().Add(clip);
            sequence.Update(1);
            sequence.Stop();

            sequence.Start();
            sequence.Update(1);
            Assert.That(sequence.Update(1, out _), Is.True);
            Assert.That(clip.IsPlaying, Is.True);
        }

        [Test]
        public void Sequence_FailingStartStopsTheClipSoThatItCanStartAgain()
        {
            var fails = true;
            var clip = new Clip().OnStarted((_, _) => { if (fails) throw new ApplicationException("start"); });
            var sequence = new Sequence().Add(clip);
            Assert.Throws<ApplicationException>(() => sequence.Start());
            Assert.That(clip.IsPlaying, Is.False);

            fails = false;
            Assert.That(sequence.Start(), Is.True);
            Assert.That(clip.IsPlaying, Is.True);
        }

        [Test]
        public void Sequence_StoppedByItsClipEndsQuietly([Values] bool startAgain)
        {
            var sequence = new Sequence();
            var starts = 0;
            var stops = new List<bool>();
            sequence.Stopped += stops.Add;

            var first = new Clip().OnStarted((_, _) => starts++).OnUpdated((_, _) =>
            {
                sequence.Stop();
                if (startAgain) Assert.That(sequence.Start(), Is.False);
            });

            var second = new Clip().OnUpdated((_, _) => Assert.Fail("The sequence has stopped."));
            sequence.Add(first).Add(second);

            Assert.That(sequence.Update(1, out var succeeded), Is.False);
            Assert.That(succeeded, Is.False);
            Assert.That(stops, Is.EqualTo(new[] { false }));
            Assert.That(first.IsPlaying || second.IsPlaying, Is.False);

            Assert.That(sequence.Start(), Is.True);
            Assert.That(starts, Is.EqualTo(2));
        }

        [Test]
        public void Sequence_CanStartAgainWhenItReportsItsEnd()
        {
            var starts = 0;
            var clip = new Clip().OnStarted((_, _) => starts++).OnUpdated((self, _) => self.Stop());
            Sequence<object> sequence = null;
            sequence = new Sequence(stopped: _ => sequence.Start()).Add(clip);

            for (int i = 0; i < 4; i++) sequence.Update(1);
            Assert.That(starts, Is.EqualTo(3));
        }

        [Test]
        public void Sequence_RefusesAnUpdateFromItsClips()
        {
            Sequence<object> sequence = null;
            var clip = new Clip().OnUpdated((_, _) => sequence.Update(1));
            sequence = new Sequence().Add(clip);

            Assert.Throws<InvalidOperationException>(() => sequence.Update(1));
            Assert.That(clip.IsPlaying, Is.False);
        }

        [Test]
        public void Sequence_CollectsAClipStoppedFromOutsideWithoutUpdatingIt()
        {
            object payload = null;
            var first = new Clip().OnUpdated((clip, _) => clip.Stop("inside"));
            var next = new Clip().OnStarted((_, befores) => payload = befores.Single().Payload);
            var sequence = new Sequence().Add(first).AddAfter(first, next);

            sequence.Start();
            first.Stop("outside");
            sequence.Update(1);

            Assert.That(payload, Is.EqualTo("outside"));
        }

        [Test]
        public void Delay_EndsWhenItsTimeHasPassed()
        {
            var sequence = new Sequence().Add(new Delay(1));

            Assert.That(sequence.Update(0.5f, out _), Is.True);
            Assert.That(sequence.Update(0.5f, out _), Is.True);
            Assert.That(sequence.Update(0.5f, out var succeeded), Is.False);
            Assert.That(succeeded, Is.True);
        }
    }
}
