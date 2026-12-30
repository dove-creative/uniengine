using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// Makes sequences from a schema and the code of the domain. The schema tells what the actions and predicates mean,
    /// and the code is joined to them by the ids of the clips and conditions.
    /// </summary>
    /// <remarks>
    /// Every sequence that is made has clips of its own. The sequences inside its clips use the same blackboard. Clips
    /// inside it that name the same sequence share it, so that it cannot be played twice at the same time.
    /// </remarks>
    public class SequenceBuilder
    {
        // Internal
        private readonly Dictionary<string, SequenceData> _sequences;
        private readonly Dictionary<string, PlayConditionData> _conditions;
        private readonly Dictionary<string, ClipData> _clips;

        private readonly Dictionary<string, Func<ClipData, IClip>> _factories = new();
        private readonly Dictionary<string, Func<bool>> _predicates = new();


        // Content
        /// <exception cref="ArgumentException">
        /// The schema contradicts itself. The message tells all problems that were found.
        /// </exception>
        public SequenceBuilder(SequenceSchema schema)
        {
            if (schema == null) throw new ArgumentNullException(nameof(schema));
            schema.ThrowIfInvalid(nameof(schema));

            _sequences = schema.Sequences.ToDictionary(sequence => sequence.Id);
            _conditions = schema.Conditions.ToDictionary(condition => condition.Id);
            _clips = schema.Clips.ToDictionary(clip => clip.Id);
        }

        /// <summary>
        /// Gives a clip the code of its action.
        /// </summary>
        /// <param name="clipId">A clip with an action.</param>
        /// <param name="setUp">Gets each clip that is made, to add what it does when it starts, updates and stops.
        /// </param>
        public SequenceBuilder SetAction(string clipId, Action<Clip> setUp)
        {
            if (setUp == null) throw new ArgumentNullException(nameof(setUp));

            return SetClip(clipId, data =>
            {
                var clip = new Clip(data.Name ?? data.Id) { Id = data.Id };
                setUp(clip);

                return clip;
            });
        }

        /// <summary>
        /// Gives a clip the code of its action as a clip of a type of its own.
        /// </summary>
        /// <param name="clipId">A clip with an action.</param>
        /// <param name="create">Makes a new clip with the id of the data each time.</param>
        public SequenceBuilder SetClip(string clipId, Func<ClipData, IClip> create)
        {
            if (create == null) throw new ArgumentNullException(nameof(create));
            if (clipId == null) throw new ArgumentNullException(nameof(clipId));
            if (!_clips.TryGetValue(clipId, out var clip))
                throw new ArgumentException($"The clip '{clipId}' is not in the schema.", nameof(clipId));
            if (clip.Sequence != null)
                throw new ArgumentException($"The clip '{clipId}' plays a sequence and has no action.", nameof(clipId));

            _factories[clipId] = create;
            return this;
        }

        /// <summary>
        /// Gives a condition the code of its predicate.
        /// </summary>
        /// <param name="conditionId">A condition with a predicate.</param>
        /// <param name="predicate">
        /// Asked at every check of the sequence. Call 'Check' of the sequence when its answer may have changed.
        /// </param>
        public SequenceBuilder SetPredicate(string conditionId, Func<bool> predicate)
        {
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            if (conditionId == null) throw new ArgumentNullException(nameof(conditionId));
            if (!_conditions.TryGetValue(conditionId, out var condition))
                throw new ArgumentException(
                    $"The condition '{conditionId}' is not in the schema.", nameof(conditionId));
            if (condition.Predicate == null)
                throw new ArgumentException($"The condition '{conditionId}' has no predicate.", nameof(conditionId));

            _predicates[conditionId] = predicate;
            return this;
        }

        /// <summary>
        /// Makes a new sequence with all that is inside its clips.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Actions or predicates of the sequence have no code yet. The message tells all of them.
        /// </exception>
        public Sequence Build(string sequenceId)
        {
            if (sequenceId == null) throw new ArgumentNullException(nameof(sequenceId));
            if (!_sequences.ContainsKey(sequenceId))
                throw new ArgumentException($"The sequence '{sequenceId}' is not in the schema.", nameof(sequenceId));

            var missing = FindMissing(sequenceId);
            if (missing.Count > 0)
            {
                throw new InvalidOperationException(
                    $"The sequence '{sequenceId}' needs code for:\n- {string.Join("\n- ", missing)}");
            }

            return Create(sequenceId, new Dictionary<string, Sequence>());
        }

        private List<string> FindMissing(string sequenceId)
        {
            var missing = new List<string>();
            var visited = new HashSet<string>();
            Visit(sequenceId);

            return missing;

            void Visit(string id)
            {
                if (!visited.Add(id)) return;

                var sequence = _sequences[id];
                foreach (var condition in GetConditions(sequence.Conditions).Concat(GetConditions(sequence.Exits)))
                {
                    if (condition.Predicate != null && !_predicates.ContainsKey(condition.Id))
                        missing.Add($"the condition '{condition.Id}': {condition.Predicate}");
                }

                foreach (var clip in GetClips(sequence))
                {
                    if (clip.Sequence != null) Visit(clip.Sequence);
                    else if (!_factories.ContainsKey(clip.Id)) missing.Add($"the clip '{clip.Id}': {clip.Action}");
                }
            }
        }

        private Sequence Create(string sequenceId, Dictionary<string, Sequence> made)
        {
            if (made.TryGetValue(sequenceId, out var existing)) return existing;

            var data = _sequences[sequenceId];
            var sequence = new Sequence { Id = sequenceId }.SetIdlePolicy(data.IdlePolicy);
            made.Add(sequenceId, sequence);

            var clips = GetClips(data).ToDictionary(clip => clip.Id, clip => CreateClip(clip, made));

            foreach (var condition in GetConditions(data.Conditions))
            {
                var playCondition = CreateCondition(condition);
                foreach (var id in condition.Open) sequence.Add(playCondition, clips[id]);
            }

            foreach (var exit in GetConditions(data.Exits)) sequence.AddExit(CreateCondition(exit));

            return sequence;

            PlayCondition CreateCondition(PlayConditionData condition)
            {
                var tokens = (condition.Tokens ?? Enumerable.Empty<TokenConditionData>()).Select(token =>
                {
                    var created = new TokenCondition(clips[token.Clip]);
                    return token.Result != null ? created.WithResult(token.Result) : created;
                });

                return new PlayCondition(tokens.ToArray()) { Id = condition.Id }
                    .SetCheckType(condition.CheckType)
                    .SetPredicate(condition.Predicate != null ? _predicates[condition.Id] : null)
                    .SetReplay(condition.Replay);
            }
        }

        private IClip CreateClip(ClipData data, Dictionary<string, Sequence> made)
        {
            if (data.Sequence != null)
            {
                return new SequenceClip(data.Name ?? data.Id, Create(data.Sequence, made))
                {
                    Id = data.Id,
                };
            }

            var clip = _factories[data.Id](data);
            if (clip?.Id != data.Id)
                throw new InvalidOperationException($"The code of the clip '{data.Id}' made no clip with this id.");

            return clip;
        }

        private IEnumerable<PlayConditionData> GetConditions(List<string> ids) =>
            (ids ?? Enumerable.Empty<string>()).Select(id => _conditions[id]);

        private IEnumerable<ClipData> GetClips(SequenceData sequence) =>
            GetConditions(sequence.Conditions)
                .SelectMany(condition => condition.Open)
                .Distinct()
                .Select(id => _clips[id]);
    }
}
