using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.StateMachines.Scp;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests.StateMachines.Scp
{
    [Category("Scp")]
    public class ScpStateFileTests
    {
        private class Fox
        {
            public string Name;
        }

        // Keeps whatever it is given as its state.
        private class Keeper : Clip
        {
            public object Kept { get; set; }

            public Keeper(string id) : base(id) => Id = id;

            protected override void OnRestore(IEnumerable<ClipToken> befores, object state) => Kept = state;
            protected override object OnExport() => Kept;
        }

        private static readonly string Story = @"{
  ""Blackboards"": [
    {
      ""Id"": ""1"",
      ""Values"": {
        ""라이벌"": ""여우"",
        ""진 횟수"": 2,
        ""거리"": 2.0
      }
    }
  ],
  ""Sequence"": {
    ""Blackboard"": ""1"",
    ""Tokens"": [
      {
        ""ClipId"": ""intro"",
        ""Result"": ""시작""
      },
      {
        ""ClipId"": ""errand""
      }
    ],
    ""RunningClips"": [
      {
        ""ClipId"": ""fight"",
        ""Befores"": [
          0
        ],
        ""State"": {
          ""Blackboard"": ""1"",
          ""Tokens"": [],
          ""RunningClips"": [
            {
              ""ClipId"": ""duel""
            }
          ]
        }
      },
      {
        ""ClipId"": ""walk"",
        ""State"": 3
      }
    ]
  }
}".Replace("\r\n", "\n");

        private static SequenceState CreateStory()
        {
            var blackboard = new PropertyBag("라이벌", "여우");
            blackboard.Set("진 횟수", 2);
            blackboard.Set("거리", 2f);

            var inner = new SequenceState
            {
                Blackboard = blackboard,
                RunningClips = { new RunningClipState { ClipId = "duel" } },
            };

            return new SequenceState
            {
                Blackboard = blackboard,
                Tokens = { new() { ClipId = "intro", Result = "시작" }, new() { ClipId = "errand" } },

                RunningClips =
                {
                    new RunningClipState { ClipId = "fight", Befores = { 0 }, State = inner },
                    new RunningClipState { ClipId = "walk", State = 3 },
                },
            };
        }

        private static SequenceState CreateWith(object clipState) => new()
        {
            RunningClips = { new RunningClipState { ClipId = "clip", State = clipState } },
        };

        private static object Reload(object clipState, PropertyBagJsonConverter converter = null) =>
            SequenceState.Read(CreateWith(clipState).Write(converter), converter).RunningClips.Single().State;


        // Content --------------------
        // Text
        [Test]
        public void Write_GivesReadableJson() => Assert.That(CreateStory().Write(), Is.EqualTo(Story));

        [Test]
        public void Read_GivesWhatWasWritten()
        {
            var state = SequenceState.Read(Story);
            Assert.That(state.Write(), Is.EqualTo(Story));

            Assert.That(state.Blackboard.Get<int>("진 횟수"), Is.EqualTo(2));
            Assert.That(state.Blackboard.Get<float>("거리"), Is.EqualTo(2f));
            Assert.That(state.Tokens.Select(token => token.Result), Is.EqualTo(new[] { "시작", null }));
            Assert.That(state.RunningClips[0].Befores, Is.EqualTo(new[] { 0 }));
            Assert.That(state.RunningClips[1].Befores, Is.Empty);

            var inner = (SequenceState)state.RunningClips[0].State;
            Assert.That(inner.Blackboard, Is.SameAs(state.Blackboard));
            Assert.That(inner.RunningClips.Single().ClipId, Is.EqualTo("duel"));
            Assert.That(inner.RunningClips.Single().State, Is.Null);
        }

        [Test]
        public void Write_KeepsBlackboardsApartOnlyIfTheyAre()
        {
            var state = CreateStory();
            var inner = (SequenceState)state.RunningClips[0].State;
            inner.Blackboard = new PropertyBag("라이벌", "늑대");
            state.RunningClips.Add(new RunningClipState { ClipId = "third", State = new SequenceState() });

            var again = SequenceState.Read(state.Write());
            Assert.That(again.Blackboard.Get<string>("라이벌"), Is.EqualTo("여우"));
            var others = again.RunningClips.Select(clip => clip.State).OfType<SequenceState>().ToArray();
            Assert.That(others[0].Blackboard.Get<string>("라이벌"), Is.EqualTo("늑대"));
            Assert.That(others[1].Blackboard, Is.Null);
        }

        [Test]
        public void Write_LeavesOutAnEmptyBlackboard()
        {
            var text = new SequenceState { Blackboard = new PropertyBag() }.Write();
            Assert.That(text, Does.Contain("\"Blackboards\": []").And.Not.Contain("\"Blackboard\":"));
            Assert.That(SequenceState.Read(text).Blackboard, Is.Null);
        }

        [Test]
        public void Write_DoesNotChangeWithTheSequence()
        {
            var sequence = new Sequence().Add(new Clip("clip") { Id = "clip" });
            sequence.Start();
            sequence.Blackboard.Set("count", 1);
            var text = sequence.Export().Write();

            sequence.Blackboard.Set("count", 2);
            Assert.That(SequenceState.Read(text).Blackboard.Get<int>("count"), Is.EqualTo(1));
        }

        [Test]
        public void SequencesCanBeNestedDeeply()
        {
            object state = 1;
            for (int i = 0; i < 100; i++) state = CreateWith(state);
            var text = ((SequenceState)state).Write();
            Assert.That(SequenceState.Read(text).Write(), Is.EqualTo(text));
        }

        // States of clips
        [TestCase("text")]
        [TestCase(0)]
        [TestCase(4f)]
        [TestCase(false)]
        [TestCase(null)]
        public void ClipState_CanBeAPlainValue(object value)
        {
            var again = Reload(value);
            Assert.That(again, Is.EqualTo(value));
            Assert.That(again?.GetType(), Is.EqualTo(value?.GetType()));
        }

        // Even with names that look like those of the format.
        [Test]
        public void ClipState_CanBeAWholeBag()
        {
            var bag = new PropertyBag("Tokens", 1);
            bag.Add("Values", "한글");
            bag.Add("Id", 2f);

            var again = (PropertyBag)Reload(bag);
            Assert.That(again.Count, Is.EqualTo(3));
            Assert.That(again.Get<int>("Tokens"), Is.EqualTo(1));
            Assert.That(again.Get<string>("Values"), Is.EqualTo("한글"));
            Assert.That(again.Get<float>("Id"), Is.EqualTo(2f));
            Assert.That(((PropertyBag)Reload(new PropertyBag())).Count, Is.Zero);
        }

        [Test]
        public void ReferencesGoThroughTheConverterEverywhere()
        {
            var fox = new Fox { Name = "fox" };
            var converter = new PropertyBagJsonConverter(
                value => (value as Fox)?.Name, id => id == fox.Name ? fox : null);

            Assert.That(Reload(fox, converter), Is.SameAs(fox));

            var bag = (PropertyBag)Reload(new PropertyBag("rival", fox), converter);
            Assert.That(bag.Get<Fox>("rival"), Is.SameAs(fox));

            var state = new SequenceState { Blackboard = new PropertyBag("rival", fox) };
            var again = SequenceState.Read(state.Write(converter), converter);
            Assert.That(again.Blackboard.Get<Fox>("rival"), Is.SameAs(fox));
        }

        // Going on
        [Test]
        public void ASequenceGoesOnFromTheText()
        {
            var (first, _, keeper) = Create();
            first.Start();
            first.Blackboard.Set("name", "Rabbit");
            keeper.Kept = 5;
            var text = first.Export().Write();

            var (second, inner, restored) = Create();
            Assert.That(second.Start(SequenceState.Read(text)), Is.True);
            Assert.That(restored.Kept, Is.EqualTo(5));
            Assert.That(restored.Blackboard.Get<string>("name"), Is.EqualTo("Rabbit"));
            Assert.That(inner.Blackboard, Is.SameAs(second.Blackboard));

            static (Sequence, Sequence, Keeper) Create()
            {
                var keeper = new Keeper("keeper");
                var inner = new Sequence().Add(keeper);

                return (new Sequence().Add(new SequenceClip(inner) { Id = "inner" }), inner, keeper);
            }
        }

        // Sharing does not get lost because there was nothing to share yet.
        [TestCase(true)]
        [TestCase(false)]
        public void AnEmptyBlackboardIsSharedAgainOrNot(bool shares)
        {
            var (first, _) = Create();
            first.Start();
            var (second, inner) = Create();
            second.Start(SequenceState.Read(first.Export().Write()));

            Assert.That(ReferenceEquals(second.Blackboard, inner.Blackboard), Is.EqualTo(shares));

            (Sequence, Sequence) Create()
            {
                var inner = new Sequence().Add(new Clip("clip") { Id = "clip" });
                var clip = new SequenceClip(inner) { Id = "inner", SharesBlackboard = shares };

                return (new Sequence().Add(clip), inner);
            }
        }

        // Refusals
        [Test]
        public void Write_RefusesWhatCannotBeRead()
        {
            var fox = new Fox { Name = "fox" };
            Assert.That(
                () => new SequenceState { Tokens = { new TokenState { ClipId = "clip", Result = 1 } } }.Write(),
                Throws.InvalidOperationException.With.Message.Contains("'clip'").And.Message.Contains("Int32"));
            Assert.That(
                () => new SequenceState { Blackboard = new PropertyBag("rival", fox) }.Write(),
                Throws.InvalidOperationException.With.Message.Contains("'rival'").And.Message.Contains("Fox"));
            Assert.That(
                () => CreateWith(fox).Write(),
                Throws.InvalidOperationException.With.Message.Contains("'clip'").And.Message.Contains("Fox"));
            Assert.That(
                () => CreateWith(new PropertyBag("rival", fox)).Write(),
                Throws.InvalidOperationException.With.Message.Contains("'clip'").And.Message.Contains("'rival'"));
        }

        [TestCase("\"Id\": \"1\",", "\"Id\": \"2\",", "'1'")]
        [TestCase("\"Id\": \"1\",", "\"Id\": null,", "no id")]
        [TestCase("\"Id\": \"1\",", "", "Id")]
        [TestCase("\"진 횟수\": 2", "\"라이벌\": 2", "라이벌")]
        [TestCase("\"진 횟수\": 2", "\"진 횟수\": [2]", "The blackboard '1' is broken. The value '진 횟수'")]
        [TestCase("\"진 횟수\": 2", "\"진 횟수\": { \"Id\": \"wolf\" }", "wolf")]
        [TestCase("\"ClipId\": \"intro\"", "\"ClipId\": null", "token")]
        [TestCase("\"ClipId\": \"duel\"", "\"ClipId\": \"\"", "running clip")]
        [TestCase("\"Result\": \"시작\"", "\"Result\": 1", "Result")]
        [TestCase("\"Result\": \"시작\"", "\"Results\": \"시작\"", "Results")]
        [TestCase("          0\n", "          2\n", "'fight'")]
        [TestCase("          0\n", "          -1\n", "'fight'")]
        [TestCase("\"Tokens\": [],", "", "Tokens")]
        [TestCase("\"Tokens\": [],", "\"Tokens\": null,", "tokens")]
        [TestCase("\"Tokens\": [],", "\"Tokens\": [], \"Tokens\": [],", "Tokens")]
        [TestCase("\"ClipId\": \"walk\"", "\"ClipId\": \"fight\"", "'fight' is running twice")]
        [TestCase("\"State\": 3", "\"State\": [3]", "'walk'")]
        [TestCase("\"State\": 3", "\"State\": 99999999999", "'walk'")]
        [TestCase("\"State\": 3", "\"State\": \"\\uD800\"", "'walk'")]
        [TestCase("\"State\": 3", "\"State\": { \"Id\": \"\\uD800\" }", "'walk'")]
        [TestCase("\"State\": 3", "\"State\": { \"Tokens\": [], \"RunningClips\": null }", "running clips")]
        [TestCase("\"State\": 3", "\"State\": { \"Values\": null }", "values")]
        [TestCase("\"State\": 3", "\"State\": { \"Values\": {}, \"Id\": \"1\" }", "Id")]
        [TestCase("\"Sequence\": {", "\"Sequences\": {", "Sequence")]
        [TestCase("\"Blackboards\": [", "\"Blackboards\": [ null,", "no id")]
        public void Read_RefusesABrokenText(string from, string to, string message)
        {
            Assert.That(Story, Does.Contain(from));
            Assert.That(
                () => SequenceState.Read(Story.Replace(from, to)),
                Throws.TypeOf<ArgumentException>().With.Message.Contains(message));
        }

        [Test]
        public void Read_RefusesBlackboardsWithTheSameId()
        {
            var twice = Story.Replace("\"Blackboards\": [", "\"Blackboards\": [ { \"Id\": \"1\", \"Values\": {} },");
            Assert.That(() => SequenceState.Read(twice), Throws.ArgumentException.With.Message.Contains("several"));
        }

        [Test]
        public void Read_RefusesABlackboardWithoutValues()
        {
            const string json = @"{
                ""Blackboards"": [{ ""Id"": ""1"", ""Values"": null }],
                ""Sequence"": { ""Tokens"": [], ""RunningClips"": [] }
            }";

            Assert.That(() => SequenceState.Read(json), Throws.ArgumentException.With.Message.Contains("no values"));
        }

        [TestCase("")]
        [TestCase("null")]
        [TestCase("[]")]
        [TestCase("{}")]
        public void Read_RefusesWhatIsNoState(string json) =>
            Assert.Throws<ArgumentException>(() => SequenceState.Read(json));

        [Test]
        public void Read_NeedsAText() => Assert.Throws<ArgumentNullException>(() => SequenceState.Read(null));
    }
}
