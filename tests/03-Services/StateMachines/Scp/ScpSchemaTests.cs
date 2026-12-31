using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;
using BlackThunder.UniEngine.StateMachines.Scp;
using BlackThunder.UniEngine.Utilities.Json;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests.StateMachines.Scp
{
    [Category("Scp")]
    public class ScpSchemaTests
    {
        // A fight that is a sequence of its own, is fought again when it is lost, and leads to a feast when it is won.
        private static readonly string Story = @"{
  ""Sequences"": [
    {
      ""Id"": ""story"",
      ""IdlePolicy"": ""Wait"",
      ""Conditions"": [
        ""start"",
        ""introDone"",
        ""lost"",
        ""ready""
      ],
      ""Exits"": [
        ""feastDone""
      ]
    },
    {
      ""Id"": ""arena"",
      ""Conditions"": [
        ""startArena""
      ],
      ""Exits"": [
        ""duelDone""
      ]
    }
  ],
  ""Conditions"": [
    {
      ""Id"": ""start"",
      ""Open"": [
        ""intro""
      ]
    },
    {
      ""Id"": ""introDone"",
      ""Open"": [
        ""fight"",
        ""errand""
      ],
      ""Tokens"": [
        {
          ""Clip"": ""intro""
        }
      ]
    },
    {
      ""Id"": ""lost"",
      ""Open"": [
        ""fight""
      ],
      ""Tokens"": [
        {
          ""Clip"": ""fight"",
          ""Result"": ""패배""
        }
      ],
      ""Replay"": true
    },
    {
      ""Id"": ""ready"",
      ""Open"": [
        ""feast""
      ],
      ""Tokens"": [
        {
          ""Clip"": ""fight"",
          ""Result"": ""승리""
        },
        {
          ""Clip"": ""errand""
        }
      ],
      ""Predicate"": ""당근 >= 3 AND 멘탈 >= 10""
    },
    {
      ""Id"": ""feastDone"",
      ""Tokens"": [
        {
          ""Clip"": ""feast""
        }
      ]
    },
    {
      ""Id"": ""startArena"",
      ""Open"": [
        ""duel""
      ]
    },
    {
      ""Id"": ""duelDone"",
      ""Tokens"": [
        {
          ""Clip"": ""duel""
        }
      ]
    }
  ],
  ""Clips"": [
    {
      ""Id"": ""intro"",
      ""Name"": ""도입"",
      ""Description"": ""플레이어가 마을에 도착한다. \""끝\""은 결과가 아니다."",
      ""Action"": ""WAIT 0.25초""
    },
    {
      ""Id"": ""errand"",
      ""Action"": ""심부름(플레이어)""
    },
    {
      ""Id"": ""feast"",
      ""Action"": ""잔치() \""끝\""""
    },
    {
      ""Id"": ""fight"",
      ""Sequence"": ""arena""
    },
    {
      ""Id"": ""duel"",
      ""Action"": ""싸움(플레이어, 여우) IF 플레이어가 이김 THEN \""승리\"" ELSE \""패배\""""
    }
  ]
}".Replace("\r\n", "\n");

        // Builds the story, and keeps the clips that are made and what they did.
        private class Play
        {
            public int Carrots;
            public List<string> Started { get; } = new();
            public Dictionary<string, Clip> Clips { get; } = new();
            public SequenceBuilder Builder { get; }
            public Sequence Sequence { get; }

            public Play(SequenceState state = null)
            {
                Builder = new SequenceBuilder(SequenceSchema.Read(Story)).SetPredicate("ready", () => Carrots >= 3);
                foreach (var id in new[] { "intro", "errand", "feast", "duel" })
                {
                    Builder.SetAction(id, clip =>
                    {
                        Clips[id] = clip;
                        clip.OnStarted((_, _) => Started.Add(id));
                    });
                }

                Sequence = Builder.Build("story");
                Sequence.Start(state);
            }

            // The end of an inner clip reaches the outer sequence one update later.
            public void End(string id, object result = null)
            {
                Assert.That(Clips[id].IsPlaying, Is.True, id);
                Clips[id].Stop(result);
                Sequence.Update(1);
                Sequence.Update(1);
            }
        }

        private static string Change(string from, string to)
        {
            Assert.That(Story, Does.Contain(from));
            return Story.Replace(from, to);
        }

        private static SequenceSchema Create(PlayConditionData[] conditions, params string[] clips) => new()
        {
            Sequences = { new() { Id = "s", Conditions = conditions.Select(condition => condition.Id).ToList() } },
            Conditions = conditions.ToList(),
            Clips = clips.Select(id => new ClipData { Id = id, Action = "\"yes\" OR \"no\"" }).ToList(),
        };


        // Content --------------------
        // Sequences
        [Test]
        public void Build_MakesTheWholeSequence()
        {
            var play = new Play();
            Assert.That(play.Started, Is.EqualTo(new[] { "intro" }));

            play.End("intro");
            Assert.That(play.Started, Is.EqualTo(new[] { "intro", "duel", "errand" }));

            play.End("duel", "패배");
            play.End("errand");
            Assert.That(play.Started.Skip(3), Is.EqualTo(new[] { "duel" }));

            play.End("duel", "승리");
            Assert.That(play.Clips["feast"].IsPlaying, Is.False);

            // Nothing runs, but the sequence waits.
            for (int i = 0; i < 3; i++) Assert.That(play.Sequence.Update(1, out _), Is.True);

            play.Carrots = 3;
            play.Sequence.Check();
            Assert.That(play.Clips["feast"].IsPlaying, Is.True);

            play.Clips["feast"].Stop("끝");
            Assert.That(play.Sequence.Update(1, out _), Is.True);
            Assert.That(play.Sequence.Update(1, out var succeeded), Is.False);
            Assert.That(succeeded, Is.True);
            Assert.That(play.Sequence.Result, Is.EqualTo("끝"));
        }

        [Test]
        public void Build_MakesASequenceThatGoesOnFromAState()
        {
            var play = new Play();
            play.End("intro");
            play.End("errand");
            var state = play.Sequence.Export();

            var later = new Play(state);
            Assert.That(later.Started, Is.EqualTo(new[] { "duel" }));

            later.Carrots = 3;
            later.End("duel", "승리");
            Assert.That(later.Started, Is.EqualTo(new[] { "duel", "feast" }));
        }

        [Test]
        public void Build_MakesClipsOfTheirOwnEachTime()
        {
            var play = new Play();
            var first = play.Clips["intro"];
            var second = play.Builder.Build("story");
            Assert.That(play.Clips["intro"], Is.Not.SameAs(first));

            second.Start();
            first.Stop();
            play.Sequence.Update(1);
            Assert.That(play.Clips["intro"].IsPlaying, Is.True);
        }

        [Test]
        public void Build_PlaysTheSameSequenceInOneClipAfterAnother()
        {
            var starts = 0;
            Clip inside = null;
            var schema = Create(
                new[]
                {
                    new PlayConditionData { Id = "start", Open = new() { "x" } },
                    new PlayConditionData
                    {
                        Id = "then",
                        Tokens = new() { new() { Clip = "x" } },
                        Open = new() { "y" },
                    },
                },
                "inside");

            schema.Clips.Add(new() { Id = "x", Sequence = "inner" });
            schema.Clips.Add(new() { Id = "y", Sequence = "inner" });
            schema.Conditions.Add(new() { Id = "startInner", Open = new() { "inside" } });
            schema.Sequences.Add(new() { Id = "inner", Conditions = new() { "startInner" } });

            var sequence = new SequenceBuilder(schema)
                .SetAction("inside", clip => inside = clip.OnStarted((_, _) => starts++))
                .Build("s");

            sequence.Start();
            for (int i = 1; i <= 2; i++)
            {
                Assert.That(starts, Is.EqualTo(i));
                Assert.That(inside.IsPlaying, Is.True);

                inside.Stop();
                for (int j = 0; j < 2; j++) Assert.That(sequence.Update(1, out _), Is.True);
            }

            Assert.That(sequence.Update(1, out var succeeded), Is.False);
            Assert.That(succeeded, Is.True);
        }

        [Test]
        public void Build_NamesAClipByItsIdIfItHasNoName()
        {
            var play = new Play();
            Assert.That(play.Clips["intro"].Name, Is.EqualTo("도입"));
            Assert.That(play.Clips["errand"].Name, Is.EqualTo("errand"));
        }

        [Test]
        public void Build_ChecksInTheWrittenOrder()
        {
            var order = new List<string>();
            var schema = Create(
                new[]
                {
                    new PlayConditionData { Id = "2", Open = new() { "c", "a" } },
                    new PlayConditionData { Id = "1", Open = new() { "b" } },
                },
                "a",
                "b",
                "c");

            var builder = new SequenceBuilder(schema);
            foreach (var id in new[] { "a", "b", "c" })
                builder.SetAction(id, clip => clip.OnStarted((_, _) => order.Add(id)));

            builder.Build("s").Start();
            Assert.That(order, Is.EqualTo(new[] { "c", "a", "b" }));
        }

        [Test]
        public void Build_KeepsTheCheckType([Values] CheckType checkType)
        {
            var clips = new Dictionary<string, Clip>();
            var schema = Create(
                new[]
                {
                    new PlayConditionData { Id = "start", Open = new() { "a", "b" } },
                    new PlayConditionData
                    {
                        Id = "next",
                        Tokens = new() { new() { Clip = "a" }, new() { Clip = "b" } },
                        CheckType = checkType,
                        Open = new() { "c" },
                    },
                },
                "a",
                "b",
                "c");

            var builder = new SequenceBuilder(SequenceSchema.Read(schema.Write()));
            foreach (var id in new[] { "a", "b", "c" }) builder.SetAction(id, clip => clips.Add(id, clip));

            var sequence = builder.Build("s");
            sequence.Start();
            clips["b"].Stop();
            sequence.Update(1);
            Assert.That(clips["c"].IsPlaying, Is.EqualTo(checkType == CheckType.Any));
        }

        [Test]
        public void Build_KeepsEveryExitAndItsPredicate()
        {
            var clips = new Dictionary<string, Clip>();
            var open = false;
            var schema = Create(
                new[] { new PlayConditionData { Id = "start", Open = new() { "outer" } } }, "a", "b", "last");

            schema.Clips.Add(new() { Id = "outer", Sequence = "inner" });
            schema.Conditions.Add(new() { Id = "startInner", Open = new() { "a", "b" } });
            schema.Conditions.Add(new() { Id = "e", Tokens = new() { new() { Clip = "a", Result = "yes" } } });
            schema.Conditions.Add(new()
            {
                Id = "f",
                Tokens = new() { new() { Clip = "b", Result = "no" } },
                Predicate = "open",
            });

            var exits = new List<string> { "e", "f" };
            schema.Sequences.Add(new() { Id = "inner", Conditions = new() { "startInner" }, Exits = exits });
            schema.Sequences[0].Conditions.Add("next");
            schema.Conditions.Add(new()
            {
                Id = "next",
                Tokens = new() { new() { Clip = "outer", Result = "no" } },
                Open = new() { "last" },
            });

            var builder = new SequenceBuilder(schema);
            foreach (var id in new[] { "a", "b", "last" }) builder.SetAction(id, clip => clips[id] = clip);
            Assert.That(
                () => builder.Build("s"), Throws.InvalidOperationException.With.Message.Contains("'f': open"));

            var sequence = builder.SetPredicate("f", () => open).Build("s");
            sequence.Start();
            clips["b"].Stop("no");
            for (int i = 0; i < 3; i++) sequence.Update(1);
            Assert.That(clips["a"].IsPlaying, Is.True);

            open = true;
            sequence.Check();
            for (int i = 0; i < 2; i++) sequence.Update(1);
            Assert.That(clips["a"].IsPlaying, Is.False);
            Assert.That(clips["last"].IsPlaying, Is.True);
        }

        [Test]
        public void Build_TellsAllThatHasNoCode()
        {
            var builder = new SequenceBuilder(SequenceSchema.Read(Story)).SetAction("intro", _ => { });
            var message = Assert.Throws<InvalidOperationException>(() => builder.Build("story")).Message;

            Assert.That(message, Does.Contain("'ready': 당근 >= 3 AND 멘탈 >= 10"));
            Assert.That(message, Does.Contain("'errand': 심부름(플레이어)").And.Contain("'feast'"));
            Assert.That(message, Does.Contain("'duel': 싸움(플레이어, 여우)"));
            Assert.That(message, Does.Not.Contain("'intro'").And.Not.Contain("'fight'"));

            // What the sequence does not have is not needed.
            Assert.That(builder.SetAction("duel", _ => { }).Build("arena"), Is.Not.Null);
        }

        [Test]
        public void SetClip_TakesAClipOfAnotherTypeWithTheRightId()
        {
            var play = new Play();
            play.Builder.SetClip("intro", data => new Delay(data.Name, 0.5f) { Id = data.Id });
            var sequence = play.Builder.Build("story");
            sequence.Start();
            sequence.Update(0.25f);
            Assert.That(sequence.Export().RunningClips.Single().ClipId, Is.EqualTo("intro"));

            sequence.Update(0.25f);
            var running = sequence.Export().RunningClips.Select(clip => clip.ClipId);
            Assert.That(running, Is.EquivalentTo(new[] { "fight", "errand" }));

            var wrong = new Func<ClipData, IClip>[] { _ => null, _ => new Clip(), _ => new Clip { Id = "x" } };
            foreach (var create in wrong)
                Assert.Throws<InvalidOperationException>(() => play.Builder.SetClip("intro", create).Build("story"));
        }

        [Test]
        public void SetCode_RefusesWhatHasNoPlaceInTheSchema()
        {
            var builder = new SequenceBuilder(SequenceSchema.Read(Story));

            Assert.Throws<ArgumentException>(() => builder.SetAction("none", _ => { }));
            Assert.Throws<ArgumentException>(() => builder.SetAction("fight", _ => { }));
            Assert.Throws<ArgumentException>(() => builder.SetPredicate("none", () => true));
            Assert.Throws<ArgumentException>(() => builder.SetPredicate("lost", () => true));
            Assert.Throws<ArgumentException>(() => builder.Build("none"));
        }

        // Files
        [Test]
        public void Write_GivesBackWhatWasRead() =>
            Assert.That(SequenceSchema.Read(Story).Write(), Is.EqualTo(Story));

        [Test]
        public void Read_RefusesABrokenText()
        {
            Assert.Throws<ArgumentNullException>(() => SequenceSchema.Read(null));
            foreach (var json in new[]
            {
                "",
                "null",
                "{}",
                Change("\"Predicate\":", "\"Predicat\":"),
                Change("\"Wait\"", "\"Later\""),
                Change("\"Wait\"", "1"),
                Change("\"Replay\": true", "\"CheckType\": 7"),
                Story.Replace("\"Sequences\": [", "\"Sequences\": [ { \"Id\": \"empty\" },"),
                Change("\"Name\": \"도입\"", "\"Id\": \"intro\""),
            })
            {
                Assert.Throws<ArgumentException>(() => SequenceSchema.Read(json), json);
            }
        }

        [TestCase("\"Id\": \"errand\"", "\"Id\": \"intro\"", "Two clips have the Id 'intro'")]
        [TestCase("\"Id\": \"lost\"", "\"Id\": \"start\"", "Two conditions have the Id 'start'")]
        [TestCase("\"Id\": \"arena\"", "\"Id\": \"story\"", "Two sequences have the Id 'story'")]
        [TestCase("\"Id\": \"errand\"", "\"Id\": \" \"", "A clip has no Id")]
        [TestCase("\"Id\": \"errand\"", "\"Id\": null", "A clip has no Id")]
        [TestCase("\"Action\": \"심부름(플레이어)\"", "\"Action\": \"\"", "'errand' needs either")]
        [TestCase("\"Sequence\": \"arena\"", "\"Action\": \"x\", \"Sequence\": \"arena\"", "'fight' needs either")]
        [TestCase("\"당근 >= 3 AND 멘탈 >= 10\"", "\"\"", "The Predicate of the condition 'ready' is empty")]
        [TestCase("\"lost\",\n        ", "\"lots\", ", "in its Conditions 'lots', which is not there")]
        [TestCase("\"lost\",\n        ", "null, ", "in its Conditions '', which is not there")]
        [TestCase("\"lost\",\n        ", "\"start\", ", "in its Conditions 'start' twice")]
        [TestCase("\"errand\"\n      ]", "\"erand\" ]", "The condition 'introDone' opens 'erand', which is not there")]
        [TestCase("\"feastDone\"\n      ]", "\"feastDon\" ]", "in its Exits 'feastDon', which is not there")]
        [TestCase("\"Clip\": \"feast\"", "\"Clip\": \"duel\"", "'duel', which the sequence 'story' never opens")]
        [TestCase("\"Sequence\": \"arena\"", "\"Sequence\": \"arean\"", "'fight' plays 'arean', which is not there")]
        [TestCase("\"Clip\": \"errand\"", "\"Clip\": \"erand\"", "'ready' waits for 'erand', which is not there")]
        [TestCase("\"Clip\": \"errand\"", "\"Clip\": \"duel\"", "'duel', which the sequence 'story' never opens")]
        [TestCase("\"Sequence\": \"arena\"", "\"Sequence\": \"story\"", "A sequence plays itself: story > story")]
        [TestCase("\"Result\": \"승리\"", "\"Result\": \"win\"", "whose results are: \"승리\", \"패배\"")]
        public void Read_TellsWhatContradicts(string from, string to, string message) =>
            Assert.That(
                () => SequenceSchema.Read(Change(from, to)), Throws.ArgumentException.With.Message.Contains(message));

        [Test]
        public void Read_TakesWhatNoSequenceUses()
        {
            var schema = SequenceSchema.Read(Story);
            schema.Conditions.Add(new() { Id = "later", Open = new() { "sequel" } });
            schema.Clips.Add(new() { Id = "sequel", Action = "?" });
            Assert.DoesNotThrow(() => SequenceSchema.Read(schema.Write()));
        }

        [Test]
        public void Read_TellsWhatAnExitCannotDo()
        {
            var schema = SequenceSchema.Read(Story);
            var exit = schema.Conditions.Single(condition => condition.Id == "feastDone");
            (exit.Open, exit.Replay) = (new() { "intro" }, true);
            var error = Assert.Throws<ArgumentException>(() => new SequenceBuilder(schema));
            Assert.That(error.Message, Does.Contain("cannot open clips").And.Contain("cannot have Replay"));

            (exit.Open, exit.Replay) = (null, false);
            schema.Sequences[0].Conditions.Add("feastDone");
            Assert.That(
                () => new SequenceBuilder(schema), Throws.ArgumentException.With.Message.Contains("opens nothing"));

            schema.Sequences[0].Conditions.Remove("feastDone");
            exit.Tokens = null;
            Assert.That(
                () => new SequenceBuilder(schema),
                Throws.ArgumentException.With.Message.Contains("needs Tokens or a Predicate"));
        }

        [Test]
        public void Read_RefusesAReplayWithoutTokens()
        {
            var schema = SequenceSchema.Read(Story);
            schema.Conditions.Single(condition => condition.Id == "lost").Tokens = null;
            Assert.That(
                () => new SequenceBuilder(schema),
                Throws.ArgumentException.With.Message.Contains("has Replay, but no Tokens"));
        }

        [Test]
        public void Read_RefusesSequencesThatPlayEachOther()
        {
            var schema = Create(new[] { new PlayConditionData { Id = "start", Open = new() { "a" } } });
            schema.Clips.Add(new() { Id = "a", Sequence = "t" });
            schema.Clips.Add(new() { Id = "b", Sequence = "s" });
            schema.Conditions.Add(new() { Id = "startInner", Open = new() { "b" } });
            schema.Sequences.Add(new() { Id = "t", Conditions = new() { "startInner" } });
            Assert.That(
                () => new SequenceBuilder(schema), Throws.ArgumentException.With.Message.Contains("s > t > s"));
        }

        [Test]
        public void Read_RefusesAClipInTwoSequences()
        {
            var schema = SequenceSchema.Read(Story);
            schema.Sequences[1].Conditions.Add("start");
            Assert.That(
                () => new SequenceBuilder(schema),
                Throws.ArgumentException.With.Message.Contains("'intro' is in the sequences 'story' and 'arena'"));
        }

        [Test]
        public void Read_RefusesNullsAndMissingLists()
        {
            foreach (var (message, spoil) in new (string, Action<SequenceSchema>)[]
            {
                ("There are no Clips", schema => schema.Clips = null),
                ("Conditions has null in it", schema => schema.Conditions.Add(null)),
                ("'story' has no Conditions", schema => schema.Sequences[0].Conditions = null),
                ("has null among its Tokens", schema => schema.Conditions[1].Tokens.Add(null)),
            })
            {
                var schema = SequenceSchema.Read(Story);
                spoil(schema);
                Assert.That(
                    () => new SequenceBuilder(schema), Throws.ArgumentException.With.Message.Contains(message));
            }
        }

        // The first token of an exit gives the result with All, any of them with Any.
        [TestCase(CheckType.All, "no", false)]
        [TestCase(CheckType.All, "yes", true)]
        [TestCase(CheckType.Any, "no", true)]
        [TestCase(CheckType.Any, "maybe", false)]
        public void Read_KnowsTheResultsOfAnInnerSequence(CheckType checkType, string result, bool possible)
        {
            var schema = Create(
                new[]
                {
                    new PlayConditionData { Id = "start", Open = new() { "outer" } },
                    new PlayConditionData
                    {
                        Id = "next",
                        Tokens = new() { new() { Clip = "outer", Result = result } },
                        Open = new() { "last" },
                    },
                },
                "a",
                "b",
                "last");

            schema.Clips.Add(new() { Id = "outer", Sequence = "inner" });
            schema.Conditions.Add(new() { Id = "startInner", Open = new() { "a", "b" } });
            schema.Conditions.Add(new()
            {
                Id = "exit",
                CheckType = checkType,
                Tokens = new() { new() { Clip = "a", Result = "yes" }, new() { Clip = "b" } },
            });

            schema.Sequences.Add(new() { Id = "inner", Conditions = new() { "startInner" }, Exits = new() { "exit" } });

            if (possible) Assert.DoesNotThrow(() => new SequenceBuilder(schema));
            else Assert.Throws<ArgumentException>(() => new SequenceBuilder(schema));
        }

        // Without it, a build of Unity would lose what only the serializer uses, and read files wrong.
        [Test]
        public void EverythingInAFileIsKeptInBuilds()
        {
            var types = typeof(SequenceSchema).Assembly.GetTypes().Where(type =>
                type.Namespace == typeof(SequenceSchema).Namespace
                && type.GetProperties().Any(property => property.IsDefined(typeof(JsonRequiredAttribute))));

            // Five of the schema, five of the state and one of the log.
            Assert.That(types.Count(), Is.EqualTo(11));
            foreach (var type in types)
            {
                Assert.That(type.IsDefined(typeof(PreserveAttribute), false), type.Name);
                foreach (var property in type.GetProperties().Where(property => property.CanWrite))
                    Assert.That(property.IsDefined(typeof(PreserveAttribute)), $"{type.Name}.{property.Name}");
            }
        }
    }
}
