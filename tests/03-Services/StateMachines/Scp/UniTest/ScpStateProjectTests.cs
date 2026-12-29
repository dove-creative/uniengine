using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlackThunder.UniTest;
using BlackThunder.UniEngine.StateMachines.Scp;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests.StateMachines.Scp
{
    [Category("Scp")]
    public class ScpStateProjectTests
    {
        // Internal --------------------
        private static readonly string[] _fixedPath =
        {
            "Update", "Check", "Note", "End a fail", "End b", "End r", "End a fail", "Restore", "End r", "Reload",
            "End a win", "Toggle", "End c", "End d", "Restore", "Update", "End e", "Toggle", "Toggle", "End i",
            "End j lose", "End i", "Restore", "End j lose", "End i", "Note", "Reload", "End j win", "Restart",
            "End a win", "End b", "End c", "Restore", "End i", "Restore", "End j win", "Update", "Finish", "Restart",
        };

        // The sequence of 'CreateByHand' once more. The results of 'j' have 'end', for which an exit waits in vain.
        private static readonly SequenceSchema _schema = SequenceSchema.Read(@"{
            'Sequences': [
                { 'Id': 'outer', 'IdlePolicy': 'Wait', 'Exits': ['never'], 'Conditions': [
                    'start', 'afterA', 'failed', 'afterR', 'won', 'afterBOrC', 'flagged', 'afterC', 'lost'] },
                { 'Id': 'inner', 'IdlePolicy': 'Wait', 'Conditions': ['startInner', 'afterI'], 'Exits': ['afterJ'] }
            ],
            'Conditions': [
                { 'Id': 'start', 'Open': ['a'] },
                { 'Id': 'afterA', 'Tokens': [{ 'Clip': 'a' }], 'Open': ['b'] },
                { 'Id': 'failed', 'Tokens': [{ 'Clip': 'a', 'Result': 'fail' }], 'Replay': true, 'Open': ['r'] },
                { 'Id': 'afterR', 'Tokens': [{ 'Clip': 'r' }], 'Replay': true, 'Open': ['a'] },
                { 'Id': 'won', 'Tokens': [{ 'Clip': 'a', 'Result': 'win' }, { 'Clip': 'b' }], 'Open': ['c'] },
                { 'Id': 'afterBOrC', 'Tokens': [{ 'Clip': 'b' }, { 'Clip': 'c' }], 'CheckType': 'Any',
                    'Replay': true, 'Open': ['d'] },
                { 'Id': 'flagged', 'Tokens': [{ 'Clip': 'a' }], 'Predicate': 'flag', 'Open': ['e'] },
                { 'Id': 'afterC', 'Tokens': [{ 'Clip': 'c' }], 'Open': ['n'] },
                { 'Id': 'lost', 'Tokens': [{ 'Clip': 'n', 'Result': 'lose' }], 'Replay': true, 'Open': ['n'] },
                { 'Id': 'never', 'Tokens': [{ 'Clip': 'd' }, { 'Clip': 'n', 'Result': 'end' }] },
                { 'Id': 'startInner', 'Open': ['i'] },
                { 'Id': 'afterI', 'Tokens': [{ 'Clip': 'i' }], 'Open': ['j'] },
                { 'Id': 'afterJ', 'Tokens': [{ 'Clip': 'j' }] }
            ],
            'Clips': [
                { 'Id': 'a', 'Action': 'IF good THEN ~win~ ELSE ~fail~' }, { 'Id': 'b', 'Action': 'b' },
                { 'Id': 'c', 'Action': 'c' }, { 'Id': 'd', 'Action': 'd' }, { 'Id': 'e', 'Action': 'e' },
                { 'Id': 'r', 'Action': 'r' }, { 'Id': 'n', 'Sequence': 'inner' }, { 'Id': 'i', 'Action': 'i' },
                { 'Id': 'j', 'Action': 'IF good THEN ~win~ ELSE ~lose~ OR ~end~' }
            ]
        }".Replace('\'', '"').Replace("~", "\\\""));

        // One condition of a clip, written down apart from the sequence. 'Any' needs one of the tokens, otherwise all.
        private class Rule
        {
            public string Clip;
            public (string Clip, object Result)[] Tokens = Array.Empty<(string, object)>();
            public bool Any;
            public bool Replay;
            public bool AsksFlag;
        }

        // 'n' is a sequence of its own, with the clips 'i' and 'j' and an exit after 'j'.
        private static readonly Rule[] _outerRules =
        {
            new() { Clip = "a" },
            new() { Clip = "b", Tokens = new[] { ("a", (object)null) } },
            new() { Clip = "r", Tokens = new[] { ("a", (object)"fail") }, Replay = true },
            new() { Clip = "a", Tokens = new[] { ("r", (object)null) }, Replay = true },
            new() { Clip = "c", Tokens = new[] { ("a", (object)"win"), ("b", null) } },
            new() { Clip = "d", Tokens = new[] { ("b", (object)null), ("c", null) }, Any = true, Replay = true },
            new() { Clip = "e", Tokens = new[] { ("a", (object)null) }, AsksFlag = true },
            new() { Clip = "n", Tokens = new[] { ("c", (object)null) } },
            new() { Clip = "n", Tokens = new[] { ("n", (object)"lose") }, Replay = true },
        };

        private static readonly Rule[] _innerRules =
        {
            new() { Clip = "i" },
            new() { Clip = "j", Tokens = new[] { ("i", (object)null) } },
        };

        // What has ended is kept with the time of its end. The expected state follows from the rules alone.
        private class Level
        {
            public List<(string Clip, object Result)> Ended = new();
            public HashSet<string> Running = new();

            public void Open(Rule[] rules, bool flag)
            {
                foreach (var rule in rules)
                {
                    if (Running.Contains(rule.Clip) || rule.AsksFlag && !flag) continue;

                    var times = rule.Tokens
                        .Select(token => Ended.FindLastIndex(ended =>
                            ended.Clip == token.Clip
                            && (token.Result == null || Equals(token.Result, ended.Result))))
                        .ToArray();

                    if (times.Length > 0 && (rule.Any ? times.All(time => time < 0) : times.Any(time => time < 0)))
                        continue;

                    if (rule.Any) times = times.Where(time => time >= 0).Take(1).ToArray();
                    var last = Ended.FindLastIndex(ended => ended.Clip == rule.Clip);
                    if (last >= 0 && !(rule.Replay && times.Any(time => time >= last))) continue;

                    Running.Add(rule.Clip);
                }
            }
        }

        private class ScpModel : Model
        {
            public Sequence Sequence => (Sequence)Subject;
            public Dictionary<string, Clip> Clips { get; } = new();
            public bool Flag { get; set; }
            public Level Outer { get; set; }
            public Level Inner { get; set; }
            public object Result { get; set; }
            public bool Finished { get; set; }
            public int Notes { get; set; }
        }

        private class ScpProject : CompactProject<ScpModel>
        {
            private readonly bool _continuous;
            private readonly bool _fromSchema;

            public ScpProject(bool fromSchema, bool continuous = false) : base(ExecutionMode.Inline) =>
                (_fromSchema, _continuous) = (fromSchema, continuous);

            public override IEnumerable<CompactLab<ScpModel>> CreateCompactLabs(ScpModel model)
            {
                if (model.ExecutionCount == 0)
                {
                    yield return Checked("Create", model => Create(model, null));
                    yield break;
                }

                if (!_continuous && model.ExecutionCount > _fixedPath.Length) yield break;

                foreach (var lab in Operations(model))
                {
                    if (_continuous || lab.Id == _fixedPath[model.ExecutionCount - 1]) yield return lab;
                }
            }

            private IEnumerable<CompactLab<ScpModel>> Operations(ScpModel model)
            {
                yield return Checked("Restart", state => Create(state, null));
                if (model.Finished) yield break;

                yield return Checked("Update", state => Assert.That(state.Sequence.Update(1, out _), Is.True));
                yield return Checked("Check", state => state.Sequence.Check());
                yield return Checked("Restore", state => Create(state, state.Sequence.Export()));
                yield return Checked("Reload", state => Create(state, Reload(state.Sequence.Export())));
                yield return Checked("Note", Note);
                yield return Checked("Finish", Finish);

                yield return Checked("Toggle", state =>
                {
                    state.Flag = !state.Flag;
                    state.Outer.Open(_outerRules, state.Flag);
                    state.Sequence.Check();
                });

                var clips = model.Outer.Running.Where(clip => clip != "n");
                if (model.Outer.Running.Contains("n")) clips = clips.Concat(model.Inner.Running);

                foreach (var clip in clips.OrderBy(clip => clip).ToArray())
                {
                    if (clip == "a" || clip == "j")
                    {
                        yield return Checked($"End {clip} win", state => End(state, clip, "win"));
                        var bad = clip == "a" ? "fail" : "lose";
                        yield return Checked($"End {clip} {bad}", state => End(state, clip, bad));
                    }
                    else yield return Checked($"End {clip}", state => End(state, clip, null));
                }
            }

            private static CompactLab<ScpModel> Checked(string id, Action<ScpModel> actor) =>
                new(id, actor: actor, asserter: AssertState);

            private static SequenceState Reload(SequenceState state) => SequenceState.Read(state.Write());

            // Whichever sequence takes a note, both have it.
            private static void Note(ScpModel model)
            {
                var clip = model.Clips.Values.FirstOrDefault(clip => clip.IsPlaying);
                (clip?.Blackboard ?? model.Sequence.Blackboard).Set("notes", ++model.Notes);
            }

            private void Create(ScpModel model, SequenceState state)
            {
                model.Clips.Clear();
                model.Subject = _fromSchema ? CreateFromSchema(model) : CreateByHand(model);

                if (state == null)
                {
                    model.Outer = new Level();
                    model.Inner = new Level();
                    model.Outer.Open(_outerRules, model.Flag);
                    model.Finished = false;
                    model.Notes = 0;
                }

                Assert.That(model.Sequence.Start(state), Is.True);
            }

            private static Sequence CreateFromSchema(ScpModel model)
            {
                var builder = new SequenceBuilder(_schema).SetPredicate("flagged", () => model.Flag);
                foreach (var clip in _schema.Clips.Where(clip => clip.Action != null))
                    builder.SetAction(clip.Id, self => model.Clips.Add(self.Id, self));

                return builder.Build("outer");
            }

            private static Sequence CreateByHand(ScpModel model)
            {
                var i = Clip("i");
                var j = Clip("j");
                var inner = new Sequence { Id = "inner" }
                    .SetIdlePolicy(IdlePolicy.Wait)
                    .Add(i)
                    .AddAfter(i, j)
                    .AddExit(new TokenCondition(j));

                var (a, b, c, d) = (Clip("a"), Clip("b"), Clip("c"), Clip("d"));
                var (r, e) = (Clip("r"), Clip("e"));
                var n = Watch(new SequenceClip("n", inner) { Id = "n" });

                return new Sequence { Id = "outer" }
                    .SetIdlePolicy(IdlePolicy.Wait)
                    .Add(a)
                    .AddAfter(a, b)
                    .Add(new PlayCondition(new TokenCondition(a).WithResult("fail")).SetReplay(), r)
                    .Add(new PlayCondition(r).SetReplay(), a)
                    .Add(new PlayCondition(new TokenCondition(a).WithResult("win"), new TokenCondition(b)), c)
                    .Add(new PlayCondition(b, c).SetCheckType(CheckType.Any).SetReplay(), d)
                    .Add(new PlayCondition(a).SetPredicate(() => model.Flag), e)
                    .AddAfter(c, n)
                    .Add(new PlayCondition(new TokenCondition(n).WithResult("lose")).SetReplay(), n)
                    .AddExit(new PlayCondition(new TokenCondition(d), new TokenCondition(n).WithResult("end")));

                Clip Clip(string id) => Watch(new Clip(id) { Id = id });
                Clip Watch(Clip clip) => model.Clips[clip.Id] = clip;
            }

            // An end inside 'n' may end 'n' as well, which the outer sequence learns with the update after it.
            private static void End(ScpModel model, string clip, object result)
            {
                var level = model.Outer.Running.Contains(clip) ? model.Outer : model.Inner;
                model.Clips[clip].Stop(result);
                Assert.That(model.Sequence.Update(1, out _), Is.True);
                Assert.That(model.Sequence.Update(1, out _), Is.True);

                level.Running.Remove(clip);
                level.Ended.Add((clip, result));

                if (level == model.Inner) level.Open(_innerRules, model.Flag);

                if (clip == "j")
                {
                    model.Outer.Running.Remove("n");
                    model.Outer.Ended.Add(("n", result));
                    model.Inner = new Level();
                }

                // Every run of 'n' starts from the beginning.
                var nested = model.Outer.Running.Contains("n");
                model.Outer.Open(_outerRules, model.Flag);
                if (!nested && model.Outer.Running.Contains("n")) model.Inner.Open(_innerRules, model.Flag);
            }

            private static void Finish(ScpModel model)
            {
                bool? succeeded = null;
                model.Sequence.Stopped += success => succeeded = success;
                model.Sequence.Stop();

                Assert.That(succeeded, Is.False);
                Assert.Throws<InvalidOperationException>(() => model.Sequence.Export());
                model.Finished = true;
                model.Outer = new Level();
                model.Inner = new Level();
            }

            private static void AssertState(ScpModel model)
            {
                var running = model.Clips.Values.Where(clip => clip.IsPlaying).Select(clip => clip.Id);
                // A builder does not hand out 'n'. The exported state below has it in any case.
                var expected = model.Outer.Running.Concat(model.Inner.Running).Where(model.Clips.ContainsKey);
                Assert.That(running, Is.EquivalentTo(expected));
                if (model.Finished) return;

                var state = model.Sequence.Export();
                AssertLevel(state, model.Outer, "outer");
                Assert.That(state.Blackboard.TryGet("notes", out int notes), Is.EqualTo(model.Notes > 0));
                Assert.That(notes, Is.EqualTo(model.Notes));
                var nested = state.RunningClips.SingleOrDefault(clip => clip.ClipId == "n");
                if (nested == null) return;

                var inner = (SequenceState)nested.State;
                AssertLevel(inner, model.Inner, "inner");
                Assert.That(inner.Blackboard, Is.SameAs(state.Blackboard));
            }

            private static void AssertLevel(SequenceState state, Level level, string id)
            {
                Assert.That(state.SequenceId, Is.EqualTo(id));
                Assert.That(state.Tokens.Select(token => token.Id), Is.EqualTo(Enumerable.Range(1, level.Ended.Count)));
                var tokens = state.Tokens.Select(token => (token.ClipId, token.Result)).ToArray();
                Assert.That(tokens, Is.EqualTo(level.Ended));
                Assert.That(state.RunningClips.Select(clip => clip.ClipId), Is.EquivalentTo(level.Running));
            }
        }


        // Content --------------------
        [TestCase(false)]
        [TestCase(true)]
        public async Task FixedPathReplaysNestsAndRestores(bool fromSchema)
        {
            var result = await new ScpProject(fromSchema).Execute(_fixedPath.Length + 1);
            Assert.That(result.AllSucceed(out var cancelled), Is.True, result.GetReport().ToJson());
            Assert.That(cancelled, Is.False);
            Assert.That(result.GetLastNode().Model.ExecutionCount, Is.EqualTo(_fixedPath.Length + 1));
        }

        [Category("RandomContinuous")]
        [TestCase(0, false)]
        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(0, true)]
        [TestCase(1, true)]
        [TestCase(2, true)]
        public Task RandomContinuousPlay(int seed, bool fromSchema) =>
            RandomContinuousTest.RunAsync(new ScpProject(fromSchema, continuous: true), seed);
    }
}
