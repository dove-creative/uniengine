using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// Looks for everything in a schema from which no sequence can be made, or that can never happen.
    /// </summary>
    internal class SchemaValidator
    {
        // Internal
        private static readonly Regex _quoted = new("\"([^\"]*)\"");

        private readonly SequenceSchema _schema;
        private readonly List<string> _problems = new();

        private readonly Dictionary<string, SequenceData> _sequences = new();
        private readonly Dictionary<string, PlayConditionData> _conditions = new();
        private readonly Dictionary<string, ClipData> _clips = new();
        // By the ids of the clips, those of the sequences that open them.
        private readonly Dictionary<string, string> _owners = new();
        private readonly Dictionary<string, HashSet<string>> _results = new();


        // Content
        public SchemaValidator(SequenceSchema schema) => _schema = schema;

        /// <summary>
        /// Every step relies on those before it, so the problems of later steps show up once the earlier are solved.
        /// </summary>
        public IReadOnlyList<string> FindProblems()
        {
            CheckObjects();
            if (_problems.Count == 0) CheckReferences();
            if (_problems.Count == 0) CheckOwners();
            if (_problems.Count == 0) CheckNesting();
            if (_problems.Count == 0) CheckResults();

            return _problems;
        }

        private void CheckObjects()
        {
            Collect(_schema.Sequences, _sequences, nameof(_schema.Sequences), "sequence", each => each.Id);
            Collect(_schema.Conditions, _conditions, nameof(_schema.Conditions), "condition", each => each.Id);
            Collect(_schema.Clips, _clips, nameof(_schema.Clips), "clip", each => each.Id);

            foreach (var sequence in _sequences.Values)
            {
                if (sequence.Conditions == null) Add($"The sequence '{sequence.Id}' has no Conditions.");
            }

            foreach (var condition in _conditions.Values)
            {
                if (condition.Tokens?.Any(token => token == null) == true)
                    Add($"The condition '{condition.Id}' has null among its Tokens.");

                if (condition.Predicate != null && string.IsNullOrWhiteSpace(condition.Predicate))
                    Add($"The Predicate of the condition '{condition.Id}' is empty.");
            }

            foreach (var clip in _clips.Values)
            {
                if (string.IsNullOrWhiteSpace(clip.Action) == (clip.Sequence == null))
                    Add($"The clip '{clip.Id}' needs either an Action or a Sequence.");
            }

            void Collect<T>(
                List<T> objects,
                Dictionary<string, T> byId,
                string list,
                string kind,
                Func<T, string> getId) where T : class
            {
                if (objects == null)
                {
                    Add($"There are no {list}.");
                    return;
                }

                foreach (var each in objects)
                {
                    if (each == null) Add($"{list} has null in it.");
                    else if (string.IsNullOrWhiteSpace(getId(each))) Add($"A {kind} has no Id.");
                    else if (!byId.TryAdd(getId(each), each)) Add($"Two {kind}s have the Id '{getId(each)}'.");
                }
            }
        }

        private void CheckReferences()
        {
            foreach (var sequence in _sequences.Values)
            {
                var user = $"The sequence '{sequence.Id}'";
                CheckIds(sequence.Conditions, _conditions, $"{user} has in its Conditions");
                CheckIds(sequence.Exits, _conditions, $"{user} has in its Exits");
            }

            foreach (var condition in _conditions.Values)
            {
                var user = $"The condition '{condition.Id}'";
                CheckIds(condition.Open, _clips, $"{user} opens");

                foreach (var token in condition.Tokens ?? Enumerable.Empty<TokenConditionData>())
                    if (!Has(_clips, token.Clip)) Add($"{user} waits for '{token.Clip}', which is not there.");
            }

            foreach (var clip in _clips.Values)
                if (clip.Sequence != null && !Has(_sequences, clip.Sequence))
                    Add($"The clip '{clip.Id}' plays '{clip.Sequence}', which is not there.");

            void CheckIds<T>(List<string> ids, Dictionary<string, T> objects, string user)
            {
                var known = new HashSet<string>();
                foreach (var id in ids ?? Enumerable.Empty<string>())
                {
                    if (!Has(objects, id)) Add($"{user} '{id}', which is not there.");
                    else if (!known.Add(id)) Add($"{user} '{id}' twice.");
                }
            }

            bool Has<T>(Dictionary<string, T> objects, string id) => id != null && objects.ContainsKey(id);
        }

        private void CheckOwners()
        {
            foreach (var sequence in _sequences.Values)
            {
                foreach (var condition in GetConditions(sequence.Conditions))
                {
                    if (!(condition.Open?.Count > 0))
                        Add($"The condition '{condition.Id}' of the sequence '{sequence.Id}' opens nothing.");

                    // Only a new token lets a clip that has ended start again.
                    if (condition.Replay && !(condition.Tokens?.Count > 0))
                        Add($"The condition '{condition.Id}' has Replay, but no Tokens by which it could replay.");

                    foreach (var clip in condition.Open ?? Enumerable.Empty<string>())
                        if (!_owners.TryAdd(clip, sequence.Id) && _owners[clip] != sequence.Id)
                            Add($"The clip '{clip}' is in the sequences '{_owners[clip]}' and '{sequence.Id}'.");
                }

                foreach (var condition in GetConditions(sequence.Exits))
                {
                    var user = $"The condition '{condition.Id}' is an exit of the sequence '{sequence.Id}'";
                    if (condition.Open?.Count > 0) Add($"{user}, so it cannot open clips.");
                    if (condition.Replay) Add($"{user}, so it cannot have Replay.");
                    if (!(condition.Tokens?.Count > 0) && condition.Predicate == null)
                        Add($"{user}, so it needs Tokens or a Predicate.");
                }
            }

            if (_problems.Count > 0) return;

            foreach (var sequence in _sequences.Values)
                foreach (var condition in GetConditions(sequence.Conditions).Concat(GetConditions(sequence.Exits)))
                    foreach (var token in condition.Tokens ?? Enumerable.Empty<TokenConditionData>())
                        if (!_owners.TryGetValue(token.Clip, out var owner) || owner != sequence.Id)
                            Add($"The condition '{condition.Id}' waits for the clip '{token.Clip}', "
                                + $"which the sequence '{sequence.Id}' never opens.");
        }

        private void CheckNesting()
        {
            var done = new HashSet<string>();
            var path = new List<string>();
            foreach (var sequence in _sequences.Values) Visit(sequence.Id);

            void Visit(string id)
            {
                if (done.Contains(id)) return;

                var start = path.IndexOf(id);
                if (start >= 0)
                {
                    Add($"A sequence plays itself: {string.Join(" > ", path.Skip(start).Append(id))}.");
                    return;
                }

                path.Add(id);
                foreach (var clip in _clips.Values)
                    if (clip.Sequence != null && _owners.TryGetValue(clip.Id, out var owner) && owner == id)
                        Visit(clip.Sequence);

                path.RemoveAt(path.Count - 1);
                done.Add(id);
            }
        }

        private void CheckResults()
        {
            foreach (var condition in _conditions.Values)
            {
                foreach (var token in condition.Tokens ?? Enumerable.Empty<TokenConditionData>())
                {
                    if (token.Result == null) continue;

                    var results = GetResults(_clips[token.Clip]);
                    if (results.Contains(token.Result)) continue;

                    var known = results.Count > 0 ? string.Join(", ", results.Select(each => $"\"{each}\"")) : "none";
                    Add($"The condition '{condition.Id}' waits for the result \"{token.Result}\" of the clip "
                        + $"'{token.Clip}', whose results are: {known}.");
                }
            }
        }

        /// <summary>
        /// The results that a clip may end with: those in the quotes of its action, or those of its sequence.
        /// </summary>
        private HashSet<string> GetResults(ClipData clip)
        {
            if (clip.Sequence == null)
                return new HashSet<string>(_quoted.Matches(clip.Action).Cast<Match>().Select(m => m.Groups[1].Value));

            if (_results.TryGetValue(clip.Sequence, out var results)) return results;
            results = new HashSet<string>();

            foreach (var exit in GetConditions(_sequences[clip.Sequence].Exits))
            {
                // Only the first token that meets an exit gives the result.
                var tokens = exit.Tokens ?? Enumerable.Empty<TokenConditionData>();
                foreach (var token in exit.CheckType == CheckType.All ? tokens.Take(1) : tokens)
                {
                    if (token.Result != null) results.Add(token.Result);
                    else results.UnionWith(GetResults(_clips[token.Clip]));
                }
            }

            _results.Add(clip.Sequence, results);
            return results;
        }

        private IEnumerable<PlayConditionData> GetConditions(List<string> ids) =>
            (ids ?? Enumerable.Empty<string>()).Select(id => _conditions[id]);

        private void Add(string problem) => _problems.Add(problem);
    }
}
