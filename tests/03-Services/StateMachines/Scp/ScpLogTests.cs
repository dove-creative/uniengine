using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Infrastructure;
using BlackThunder.UniEngine.StateMachines.Scp;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests.StateMachines.Scp
{
    [Category("Scp")]
    [NonParallelizable]
    public class ScpLogTests
    {
        // A fight that is a sequence of its own, is fought again when it is lost, and leads to a feast when it is won.
        private const string Schema = @"{
            ""Sequences"": [
                {
                    ""Id"": ""story"",
                    ""IdlePolicy"": ""Wait"",
                    ""Conditions"": [""start"", ""lost"", ""won""],
                    ""Exits"": [""done""]
                },
                { ""Id"": ""arena"", ""Conditions"": [""enter""], ""Exits"": [""over""] }
            ],
            ""Conditions"": [
                { ""Id"": ""start"", ""Open"": [""fight"", ""errand""] },
                {
                    ""Id"": ""lost"",
                    ""Open"": [""fight""],
                    ""Tokens"": [{ ""Clip"": ""fight"", ""Result"": ""패배"" }],
                    ""Replay"": true
                },
                { ""Id"": ""won"", ""Open"": [""feast""], ""Tokens"": [{ ""Clip"": ""fight"", ""Result"": ""승리"" }] },
                { ""Id"": ""done"", ""Tokens"": [{ ""Clip"": ""feast"" }] },
                { ""Id"": ""enter"", ""Open"": [""duel"", ""crowd""] },
                { ""Id"": ""over"", ""Tokens"": [{ ""Clip"": ""duel"" }] }
            ],
            ""Clips"": [
                { ""Id"": ""fight"", ""Sequence"": ""arena"" },
                { ""Id"": ""errand"", ""Action"": ""심부름"" },
                { ""Id"": ""feast"", ""Action"": ""잔치"" },
                { ""Id"": ""duel"", ""Action"": ""대결 \""승리\"" \""패배\"""" },
                { ""Id"": ""crowd"", ""Action"": ""응원"" }
            ]
        }";

        // Plays the story and writes its log down as a program would.
        private class Story
        {
            public Sequence Sequence { get; }
            public Dictionary<string, Clip> Clips { get; } = new();
            public string Text { get; private set; } = "";
            public string[] Lines => SequenceLog.Read(Text).Events.Select(Describe).ToArray();

            public Story(string text = "")
            {
                Text = text;
                var builder = new SequenceBuilder(SequenceSchema.Read(Schema));
                foreach (var id in new[] { "errand", "feast", "duel", "crowd" })
                    builder.SetAction(id, clip => Clips[id] = clip);

                Sequence = builder.Build("story");
                Sequence.Occurred += each => Text += each.Write();
            }

            public void End(string clip, string result = null)
            {
                Clips[clip].Stop(result);
                Sequence.Update(0.1f);
            }

            // The end of the arena is told by its next update.
            public void Fight(string result)
            {
                End("duel", result);
                Sequence.Update(0.1f);
            }
        }

        private static string Describe(SequenceEvent each) => string.Join(" ", new[]
        {
            each.No.ToString(), each.SequenceId, each.Kind.ToString(), each.ClipId,
            each.ConditionId == null ? null : $"by {each.ConditionId}",
            each.Result == null ? null : $"as {each.Result}",
        }.Where(part => part != null));

        private static List<SequenceEvent> Listen(Sequence sequence)
        {
            var events = new List<SequenceEvent>();
            sequence.Occurred += events.Add;

            return events;
        }

        [SetUp, TearDown]
        public void Reset() => ExceptionHandler.SetHandler(null);

        // Order
        [Test]
        public void Log_TellsAllThatHappensInTheOrderOfTime()
        {
            var story = new Story();
            story.Sequence.Start();
            story.Fight("패배");
            story.End("errand");
            story.Fight("승리");
            story.End("feast");
            story.Sequence.Update(0.1f, out var succeeded);

            Assert.That(succeeded, Is.True);
            Assert.That(story.Lines, Is.EqualTo(new[]
            {
                "1 story Opened fight by start",
                "2 arena Opened duel by enter",
                "3 arena Opened crowd by enter",
                "4 story Opened errand by start",
                "5 arena Ended duel as 패배",
                "6 arena Stopped crowd",
                "7 arena Exited by over as 패배",
                "8 story Ended fight as 패배",
                "9 story Opened fight by lost",
                "10 arena Opened duel by enter",
                "11 arena Opened crowd by enter",
                "12 story Ended errand",
                "13 arena Ended duel as 승리",
                "14 arena Stopped crowd",
                "15 arena Exited by over as 승리",
                "16 story Ended fight as 승리",
                "17 story Opened feast by won",
                "18 story Ended feast",
                "19 story Exited by done",
            }));
        }

        [Test]
        public void Log_TellsTheEndOfASequenceWithNothingLeftToDo()
        {
            var sequence = new Sequence { Id = "short" }.Add(new Delay("wait", 0.1f) { Id = "wait" });
            var events = Listen(sequence);
            sequence.Update(0.1f);
            sequence.Update(0.1f);

            Assert.That(events.Select(Describe), Is.EqualTo(new[]
            {
                "1 short Opened wait", "2 short Ended wait", "3 short Exited",
            }));

            // Another run is another log.
            sequence.Start();
            Assert.That(events[^1].No, Is.EqualTo(1));
        }

        [Test]
        public void Log_TellsWhatIsStoppedFromTheInside()
        {
            var story = new Story();
            story.Sequence.Start();
            story.Sequence.Stop();

            Assert.That(story.Lines.Skip(4), Is.EqualTo(new[]
            {
                "5 arena Stopped duel", "6 arena Stopped crowd", "7 story Stopped fight", "8 story Stopped errand",
            }));
        }

        [Test]
        public void Log_TellsAClipThatEndsTogetherWithAnExitAsEnded()
        {
            var story = new Story();
            story.Sequence.Start();
            story.Clips["crowd"].Stop("환호");
            story.End("duel", "승리");

            Assert.That(story.Lines.Skip(4), Is.EqualTo(new[]
            {
                "5 arena Ended duel as 승리", "6 arena Ended crowd as 환호",
            }));
        }

        [Test]
        public void Log_StopsAClipThatFailsAtItsStart()
        {
            Exception reported = null;
            ExceptionHandler.SetHandler(error => reported = error);
            var broken = new Clip { Id = "broken" }.OnStarted((_, _) => throw new InvalidOperationException("no"));
            var sequence = new Sequence { Id = "short" }.Add(broken);
            var events = Listen(sequence);

            Assert.That(sequence.Start(), Is.False);
            Assert.That(reported, Is.Not.Null);
            Assert.That(events.Select(Describe), Is.EqualTo(new[]
            {
                "1 short Opened broken", "2 short Stopped broken",
            }));
        }

        [Test]
        public void Log_TellsAClipThatEndedBeforeTheStopAsEnded()
        {
            var clip = new Clip { Id = "duel" };
            var sequence = new Sequence { Id = "short" }.Add(clip);
            var events = Listen(sequence);
            sequence.Start();
            clip.Stop("win");
            sequence.Stop();

            Assert.That(events.Select(Describe), Is.EqualTo(new[]
            {
                "1 short Opened duel", "2 short Ended duel as win",
            }));
        }

        [Test]
        public void Log_TellsNoEndOfASequenceThatIsStoppedAfterItsExitWasMet()
        {
            var clip = new Clip { Id = "duel" };
            var sequence = new Sequence { Id = "short" }.Add(clip).AddExit(new TokenCondition(clip));
            var events = Listen(sequence);
            sequence.Start();
            clip.Stop("win");
            sequence.Update(0.1f);
            sequence.Stop();

            Assert.That(events.Select(Describe), Is.EqualTo(new[]
            {
                "1 short Opened duel", "2 short Ended duel as win",
            }));
        }

        [Test]
        public void Log_OfTheNextRunBeginsAfterTheEndOfTheLast()
        {
            var clip = new Clip { Id = "duel" };
            var exit = new PlayCondition(new TokenCondition(clip).WithResult("win")) { Id = "won" };
            var sequence = new Sequence { Id = "short" }.Add(clip).AddExit(exit);
            var events = Listen(sequence);
            var runs = 0;
            sequence.Stopped += _ =>
            {
                if (++runs == 1) sequence.Start();
            };

            sequence.Start();
            End("win");
            // The exit of the last run is forgotten.
            End("lose");

            Assert.That(events.Select(Describe), Is.EqualTo(new[]
            {
                "1 short Opened duel", "2 short Ended duel as win", "3 short Exited by won as win",
                "1 short Opened duel", "2 short Ended duel as lose", "3 short Exited",
            }));

            void End(string result)
            {
                clip.Stop(result);
                sequence.Update(0.1f);
                sequence.Update(0.1f);
            }
        }

        [Test]
        public void Log_ClosesAllClipsWhenOneFailsToStop()
        {
            var reported = new List<Exception>();
            ExceptionHandler.SetHandler(reported.Add);
            var (first, last) = (new Clip { Id = "first" }, new Clip { Id = "last" });
            var broken = new Broken { Id = "broken" };
            var sequence = new Sequence { Id = "short" }
                .Add(first).Add(broken).Add(last).AddExit(new TokenCondition(first));
            var events = Listen(sequence);
            sequence.Start();
            first.Stop();
            sequence.Update(0.1f);

            Assert.That(last.IsPlaying, Is.False);
            Assert.That(reported, Has.Count.EqualTo(1));
            Assert.That(events.Skip(3).Select(Describe), Is.EqualTo(new[]
            {
                "4 short Ended first", "5 short Stopped broken", "6 short Stopped last",
            }));
        }

        private class Broken : Clip
        {
            protected override void OnStop() => throw new InvalidOperationException("It cannot be stopped.");
        }

        // Listening
        [Test]
        public void Occurred_IsToldByEverySequenceAround()
        {
            var inner = new Sequence { Id = "i" }.Add(new Clip { Id = "a" });
            var middle = new Sequence { Id = "m" }.Add(new SequenceClip(inner) { Id = "b" });
            var outer = new Sequence { Id = "o" }.Add(new SequenceClip(middle) { Id = "c" });
            var (own, half, all) = (Listen(inner), Listen(middle), Listen(outer));
            outer.Start();

            var expected = new[] { "1 o Opened c", "2 m Opened b", "3 i Opened a" };
            Assert.That(all.Select(Describe), Is.EqualTo(expected));
            Assert.That(half.Select(Describe), Is.EqualTo(expected.Skip(1)));
            Assert.That(own.Select(Describe), Is.EqualTo(expected.Skip(2)));
        }

        [Test]
        public void Occurred_ReachesAllListenersInOrderWhenOneOfThemStopsTheSequence()
        {
            // The clip says that its sequence failed to start.
            ExceptionHandler.SetHandler(_ => { });
            var inner = new Sequence { Id = "inner" }.Add(new Clip { Id = "duel" });
            var outer = new Sequence { Id = "outer" }.Add(new SequenceClip(inner) { Id = "fight" });
            inner.Occurred += each =>
            {
                if (each.Kind == SequenceEventKind.Opened) outer.Stop();
            };
            var events = Listen(outer);

            // In the second run, the clip has a token of the first one, which is not its end.
            for (int run = 0; run < 2; run++)
            {
                events.Clear();
                outer.Start();
                Assert.That(events.Select(Describe), Is.EqualTo(new[]
                {
                    "1 outer Opened fight", "2 inner Opened duel", "3 inner Stopped duel", "4 outer Stopped fight",
                }));
            }
        }

        [Test]
        public void Occurred_ThatStartsTheSequenceWhileItEndsIsRefused()
        {
            var sequence = new Sequence { Id = "short" }.Add(new Delay("wait", 0.1f) { Id = "wait" });
            var started = new List<bool>();
            var ends = new List<bool>();
            sequence.Occurred += each =>
            {
                if (each.Kind == SequenceEventKind.Exited) started.Add(sequence.Start());
            };
            sequence.Stopped += ends.Add;
            for (int i = 0; i < 2; i++) sequence.Update(0.1f);

            Assert.That(started, Is.EqualTo(new[] { false }));
            Assert.That(ends, Is.EqualTo(new[] { true }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Sequence_StartsAgainWhileAnInnerOneIsStopping(bool withIntro)
        {
            var (intro, duel, crowd) = (new Clip { Id = "intro" }, new Clip { Id = "duel" }, new Clip { Id = "crowd" });
            var inner = new Sequence { Id = "inner" }.Add(crowd).Add(duel);
            var fight = new SequenceClip(inner) { Id = "fight" };
            var outer = new Sequence { Id = "outer" }.SetIdlePolicy(IdlePolicy.Wait);
            if (withIntro) outer.Add(intro).AddAfter(intro, fight);
            else outer.Add(fight);
            var events = Listen(outer);
            duel.OnStopped(_ => outer.Stop());
            var ends = new List<bool>();
            outer.Stopped += succeeded =>
            {
                ends.Add(succeeded);
                if (ends.Count == 1) outer.Start();
            };

            outer.Start();
            if (withIntro)
            {
                intro.Stop();
                outer.Update(0.1f);
            }

            events.RemoveRange(0, events.Count - 3);
            var first = events[0].No;
            fight.Stop("skip");

            // The first run has told everything, and only then the next one begins.
            var expected = new List<string>
            {
                $"{first} outer Opened fight", $"{first + 1} inner Opened crowd", $"{first + 2} inner Opened duel",
                $"{first + 3} inner Stopped crowd", $"{first + 4} inner Stopped duel",
                $"{first + 5} outer Ended fight as skip",
            };
            if (withIntro) expected.Add("1 outer Opened intro");
            else expected.AddRange(new[] { "1 outer Opened fight", "2 inner Opened crowd", "3 inner Opened duel" });
            Assert.That(events.Select(Describe), Is.EqualTo(expected));
            Assert.That(ends, Is.EqualTo(new[] { false }));
            Assert.That(withIntro ? intro.IsPlaying : duel.IsPlaying, Is.True);
        }

        // Without a handler, errors are thrown again where they are reported.
        [Test]
        public void Occurred_ThatFailsWithoutAHandlerDoesNotDisturbTheSequence()
        {
            var story = new Story();
            var heard = 0;
            story.Sequence.Occurred += _ => throw new InvalidOperationException("The disk is full.");
            story.Sequence.Occurred += _ => heard++;
            story.Sequence.Start();
            story.Fight("승리");
            story.Clips["errand"].Stop();
            story.Sequence.Export();

            Assert.That(heard, Is.EqualTo(story.Lines.Length));
            Assert.That(story.Clips["feast"].IsPlaying, Is.True);
            story.Sequence.Stop();
            Assert.That(story.Clips.Values.Any(each => each.IsPlaying), Is.False);
            Assert.That(heard, Is.EqualTo(story.Lines.Length));
        }

        [Test]
        public void Occurred_GoesOnAfterTheLogOfTheProgramFailedToo()
        {
            var sequence = new Sequence { Id = "short" }.Add(new Clip { Id = "duel" });
            var isFull = true;
            sequence.Occurred += _ =>
            {
                if (isFull) throw new InvalidOperationException("The disk is full.");
            };
            var events = Listen(sequence);
            var console = Console.Out;
            Console.SetOut(new FullWriter());
            try
            {
                Assert.That(sequence.Start(), Is.True);
            }
            finally
            {
                Console.SetOut(console);
            }

            isFull = false;
            sequence.Stop();
            Assert.That(events.Select(Describe), Is.EqualTo(new[] { "1 short Opened duel", "2 short Stopped duel" }));
        }

        private class FullWriter : System.IO.StringWriter
        {
            public override void Write(char value) => throw new System.IO.IOException("The disk is full.");
            public override void Write(string value) => throw new System.IO.IOException("The disk is full.");
            public override void WriteLine(string value) => throw new System.IO.IOException("The disk is full.");
        }

        [Test]
        public void Events_AreCountedWhenNobodyListens()
        {
            var inner = new Sequence { Id = "inner" }.Add(new Clip { Id = "duel" });
            var outer = new Sequence { Id = "outer" }.Add(new SequenceClip(inner) { Id = "fight" });
            outer.Start();
            Assert.That(outer.Export().EventCount, Is.EqualTo(2));
            outer.Stop();

            var own = Listen(inner);
            outer.Start();
            Assert.That(own.Select(Describe), Is.EqualTo(new[] { "2 inner Opened duel" }));
        }

        [Test]
        public void Occurred_OfAnInnerSequenceTellsItsOwnEventsWithTheSameNumbers()
        {
            var duel = new Clip { Id = "duel" };
            var inner = new Sequence { Id = "inner" }.Add(duel);
            var outer = new Sequence { Id = "outer" }.Add(new SequenceClip(inner) { Id = "fight" });
            var (own, all) = (Listen(inner), Listen(outer));

            outer.Start();
            Assert.That(own.Select(Describe), Is.EqualTo(new[] { "2 inner Opened duel" }));
            Assert.That(own[0], Is.SameAs(all[1]));
            outer.Stop();

            // By itself, it counts for itself and tells nobody else.
            all.Clear();
            inner.Start();
            Assert.That(own[^1].No, Is.EqualTo(1));
            Assert.That(all, Is.Empty);
        }

        [Test]
        public void Occurred_MayStopTheSequenceBeforeTheClipStarts()
        {
            var (first, second) = (new Clip { Id = "first" }, new Clip { Id = "second" });
            var sequence = new Sequence { Id = "short" }.Add(first).Add(second);
            var events = Listen(sequence);
            sequence.Occurred += each =>
            {
                if (each.Kind == SequenceEventKind.Opened) sequence.Stop();
            };

            Assert.That(sequence.Start(), Is.False);
            Assert.That(first.IsPlaying || second.IsPlaying, Is.False);
            Assert.That(events.Select(Describe), Is.EqualTo(new[] { "1 short Opened first", "2 short Stopped first" }));
        }

        [Test]
        public void Occurred_ThatFailsIsReportedAndTheSequenceGoesOn()
        {
            var reported = new List<Exception>();
            ExceptionHandler.SetHandler(reported.Add);
            var story = new Story();
            story.Sequence.Occurred += _ => throw new InvalidOperationException("The disk is full.");
            story.Sequence.Start();
            story.Fight("승리");

            Assert.That(reported, Has.Count.EqualTo(story.Lines.Length));
            Assert.That(story.Clips["feast"].IsPlaying, Is.True);
        }

        // Going on
        [Test]
        public void Log_GoesOnWithTheState()
        {
            var story = new Story();
            story.Sequence.Start();
            story.Fight("패배");
            var state = story.Sequence.Export().Write();
            var saved = story.Text;
            // This is lost with the program, but the log has it already.
            story.Fight("승리");
            story.Sequence.Stop();

            var read = SequenceState.Read(state);
            Assert.That(read.EventCount, Is.EqualTo(11));
            var log = SequenceLog.Read(story.Text);
            log.CutAfter(read.EventCount);
            Assert.That(log.Write(), Is.EqualTo(saved));

            var restored = new Story(log.Write());
            restored.Sequence.Start(read);
            Assert.That(restored.Text, Is.EqualTo(saved));
            restored.Fight("승리");

            Assert.That(restored.Lines.Skip(11), Is.EqualTo(new[]
            {
                "12 arena Ended duel as 승리",
                "13 arena Stopped crowd",
                "14 arena Exited by over as 승리",
                "15 story Ended fight as 승리",
                "16 story Opened feast by won",
            }));
        }

        [Test]
        public void Export_CountsWhatItCollects()
        {
            var story = new Story();
            story.Sequence.Start();
            story.Clips["errand"].Stop();
            story.Clips["crowd"].Stop();

            var state = story.Sequence.Export();
            Assert.That(story.Lines.Skip(4), Is.EqualTo(new[] { "5 story Ended errand", "6 arena Ended crowd" }));
            Assert.That(state.EventCount, Is.EqualTo(6));
            var inner = (SequenceState)state.RunningClips.Single().State;
            Assert.That(inner.EventCount, Is.Zero);
        }

        [Test]
        public void Export_LeavesACheckOfAListenerForLater()
        {
            var story = new Story();
            story.Sequence.Start();
            // The check would open what the state does not have yet.
            story.Sequence.Occurred += _ => story.Sequence.Check();
            story.Clips["duel"].Stop("승리");
            var state = story.Sequence.Export();

            Assert.That(state.EventCount, Is.EqualTo(5));
            Assert.That(story.Lines[^1], Is.EqualTo("5 arena Ended duel as 승리"));
            Assert.That(story.Clips["crowd"].IsPlaying, Is.True);
        }

        [Test]
        public void Export_RefusesASequenceThatAListenerStops()
        {
            var story = new Story();
            story.Sequence.Start();
            story.Sequence.Occurred += each =>
            {
                if (each.Kind == SequenceEventKind.Ended) story.Sequence.Stop();
            };
            story.Clips["crowd"].Stop();

            Assert.That(() => story.Sequence.Export(), Throws.InvalidOperationException);
        }

        [Test]
        public void Restore_StopsWhatIsNoLongerInTheSequence()
        {
            var story = new Story();
            story.Sequence.Start();
            var state = story.Sequence.Export();
            var changed = new Sequence { Id = "story" }.Add(new Clip { Id = "errand" });
            var events = Listen(changed);
            changed.Start(state);

            Assert.That(events.Select(Describe), Is.EqualTo(new[]
            {
                "5 arena Stopped duel", "6 arena Stopped crowd", "7 story Stopped fight",
            }));
        }

        [Test]
        public void Restore_StopsWhatAClipNoLongerPlays()
        {
            var story = new Story();
            story.Sequence.Start();
            var state = story.Sequence.Export();
            var fight = new Clip { Id = "fight" };
            var changed = new Sequence { Id = "story" }.Add(fight).Add(new Clip { Id = "errand" });
            var events = Listen(changed);
            changed.Start(state);

            var expected = new[] { "5 arena Stopped duel", "6 arena Stopped crowd" };
            Assert.That(events.Select(Describe), Is.EqualTo(expected));
            Assert.That(fight.IsPlaying, Is.True);

            // A sequence that was not inside this one has told nothing in its log.
            events.Clear();
            changed.Stop();
            events.Clear();
            ((SequenceState)state.RunningClips.Single(each => each.ClipId == "fight").State).EventCount = 2;
            changed.Start(state);
            Assert.That(events, Is.Empty);
        }

        [Test]
        public void Exit_ThatIsMetAgainAfterAStateIsToldOnce()
        {
            var story = new Story();
            story.Sequence.Start();
            story.End("duel", "승리");
            var restored = new Story(story.Text);
            restored.Sequence.Start(SequenceState.Read(story.Sequence.Export().Write()));
            restored.Sequence.Update(0.1f);

            Assert.That(restored.Lines.Skip(4), Is.EqualTo(new[]
            {
                "5 arena Ended duel as 승리",
                "6 arena Stopped crowd",
                "7 arena Exited by over as 승리",
                "8 story Ended fight as 승리",
                "9 story Opened feast by won",
            }));
        }

        [Test]
        public void Start_RefusesAStateWithLessThanNoEvents()
        {
            Exception reported = null;
            ExceptionHandler.SetHandler(error => reported = error);
            var story = new Story();

            Assert.That(story.Sequence.Start(new SequenceState { EventCount = -1 }), Is.False);
            Assert.That(reported, Is.InstanceOf<ArgumentException>());
            Assert.That(
                () => SequenceState.Read(
                    @"{ ""Sequence"": { ""RunningClips"": [], ""Tokens"": [], ""EventCount"": -1 } }"),
                Throws.ArgumentException);
        }

        // Whatever happens, the log tells the same as the state, also over many programs.
        [Test]
        public void Log_AgreesWithTheState([Values(0, 1, 2, 3, 4)] int seed)
        {
            var random = new Random(seed);
            var story = new Story();
            story.Sequence.Start();
            var runs = 0;

            for (int step = 0; step < 300; step++)
            {
                var playing = story.Clips.Where(each => each.Value.IsPlaying).Select(each => each.Key).ToArray();
                switch (random.Next(6))
                {
                    case 0:
                        story.Sequence.Check();
                        break;
                    case 1:
                        var state = SequenceState.Read(story.Sequence.Export().Write());
                        // One update never ends the story and begins it again.
                        if (random.Next(2) == 0) story.Sequence.Update(0.1f);
                        var log = SequenceLog.Read(story.Text);
                        log.CutAfter(state.EventCount);
                        story = new Story(log.Write());
                        story.Sequence.Start(state);
                        break;
                    case 2:
                        story.Sequence.Update(0.1f);
                        break;
                    default:
                        if (playing.Length == 0) goto case 2;
                        var ended = playing[random.Next(playing.Length)];
                        story.Clips[ended].Stop(ended != "duel" ? null : random.Next(3) == 0 ? "승리" : "패배");
                        break;
                }

                // A run that is over has told its end. The next one has a log of its own.
                if (SequenceLog.Read(story.Text).Events[^1] is { Kind: SequenceEventKind.Exited, SequenceId: "story" })
                {
                    runs++;
                    Assert.That(FindOpen(story.Text), Is.Empty);
                    story = new Story();
                    story.Sequence.Start();
                }

                var exported = story.Sequence.Export();
                var events = SequenceLog.Read(story.Text).Events;
                Assert.That(events.Select(each => each.No), Is.EqualTo(Enumerable.Range(1, exported.EventCount)));
                Assert.That(FindOpen(story.Text), Is.EquivalentTo(FindRunning(exported)));
            }

            Assert.That(runs, Is.GreaterThan(1));

            static List<string> FindOpen(string text)
            {
                var open = new List<string>();
                foreach (var each in SequenceLog.Read(text).Events)
                {
                    if (each.Kind == SequenceEventKind.Opened) open.Add(each.ClipId);
                    else if (each.ClipId != null) Assert.That(open.Remove(each.ClipId), Is.True, Describe(each));
                }

                return open;
            }

            static IEnumerable<string> FindRunning(SequenceState state) => state.RunningClips.SelectMany(each =>
                each.State is SequenceState inner ? FindRunning(inner).Prepend(each.ClipId) : new[] { each.ClipId });
        }

        // File
        [Test]
        public void Write_GivesALineForEachEvent()
        {
            var opened = new SequenceEvent
            {
                No = 1, Kind = SequenceEventKind.Opened, SequenceId = "story", ClipId = "싸움", ConditionId = "start",
            };
            var exited = new SequenceEvent { No = 2, Kind = SequenceEventKind.Exited, Result = "승리\n<1>" };

            var text = opened.Write() + exited.Write();
            Assert.That(text, Is.EqualTo(
                "{\"No\":1,\"Kind\":\"Opened\",\"SequenceId\":\"story\",\"ClipId\":\"싸움\",\"ConditionId\":\"start\"}\n"
                + "{\"No\":2,\"Kind\":\"Exited\",\"Result\":\"승리\\n<1>\"}\n"));

            var log = SequenceLog.Read(text);
            Assert.That(log.Events.Select(Describe), Is.EqualTo(new[] { Describe(opened), Describe(exited) }));
            Assert.That(log.Write(), Is.EqualTo(text));
            // An editor may have changed the line breaks.
            Assert.That(SequenceLog.Read(text.Replace("\n", "\r\n") + "\r\n").Write(), Is.EqualTo(text));
        }

        [Test]
        public void Write_RefusesWhatCannotBeRead()
        {
            var nameless = new SequenceEvent { No = 1, Kind = SequenceEventKind.Ended };
            var empty = new SequenceEvent { No = 1, Kind = SequenceEventKind.Ended, ClipId = "" };
            var number = new SequenceEvent { No = 1, Kind = SequenceEventKind.Ended, ClipId = "duel", Result = 3 };

            Assert.That(nameless.Write, Throws.InvalidOperationException.With.Message.Contains("no id"));
            Assert.That(empty.Write, Throws.InvalidOperationException.With.Message.Contains("no id"));
            Assert.That(number.Write, Throws.InvalidOperationException.With.Message.Contains("Int32"));
        }

        [Test]
        public void Read_LeavesOutALastLineThatWasCutOff()
        {
            var story = new Story();
            story.Sequence.Start();
            var last = story.Text.LastIndexOf('\n', story.Text.Length - 2) + 1;

            for (int end = last; end < story.Text.Length - 1; end++)
                Assert.That(SequenceLog.Read(story.Text[..end]).Events, Has.Count.EqualTo(3), story.Text[last..end]);

            // Only the line break is missing.
            Assert.That(SequenceLog.Read(story.Text[..^1]).Events, Has.Count.EqualTo(4));
            Assert.That(SequenceLog.Read("").Events, Is.Empty);
        }

        [Test]
        public void Read_AllowsEventsThatAreMissing()
        {
            var log = SequenceLog.Read("{\"No\":1,\"Kind\":\"Exited\"}\n{\"No\":5,\"Kind\":\"Exited\"}\n");
            Assert.That(log.Events.Select(each => each.No), Is.EqualTo(new[] { 1, 5 }));
        }

        [Test]
        public void Read_TellsWhichLineIsBroken()
        {
            const string Line = "{\"No\":1,\"Kind\":\"Exited\"}\n";
            Assert.That(() => SequenceLog.Read(Line + "x\n" + Line),
                Throws.ArgumentException.With.Message.Contains("line 2 "));
        }

        [TestCase("{\"No\":1,\"No\":2,\"Kind\":\"Exited\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Opened\",\"ClipId\":\"\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Stopped\",\"ClipId\":\"duel\",\"ConditionId\":\"over\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Op\n{\"No\":2,\"Kind\":\"Exited\"}\n")]
        [TestCase("null\n")]
        [TestCase("{\"Kind\":\"Exited\"}\n")]
        [TestCase("{\"No\":1}\n")]
        [TestCase("{\"No\":0,\"Kind\":\"Exited\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Closed\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":3}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Exited\",\"When\":\"now\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Exited\",\"ClipId\":\"duel\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Opened\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Opened\",\"ClipId\":\"duel\",\"Result\":\"win\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Stopped\",\"ClipId\":\"duel\",\"Result\":\"win\"}\n")]
        [TestCase("{\"No\":1,\"Kind\":\"Ended\",\"ClipId\":\"duel\",\"ConditionId\":\"over\"}\n")]
        [TestCase("{\"No\":2,\"Kind\":\"Exited\"}\n{\"No\":2,\"Kind\":\"Exited\"}\n")]
        [TestCase("{\"No\":2,\"Kind\":\"Exited\"}\n{\"No\":1,\"Kind\":\"Exited\"}")]
        public void Read_RefusesALineThatIsNoEvent(string text) =>
            Assert.That(() => SequenceLog.Read(text), Throws.ArgumentException.With.Message.Contains("line"));
    }
}
