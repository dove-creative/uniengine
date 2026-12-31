using System;
using System.Collections.Generic;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlackThunder.UniEngine.Utilities.Json;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// What sequences are made of, written apart from the code: which condition opens which clips. A 'SequenceBuilder'
    /// makes the sequences.
    /// </summary>
    /// <remarks>
    /// Objects point to each other by their ids, which are unique among all objects of the same kind. How far a
    /// sequence has got is not in here, but in a <see cref="SequenceState"/>.
    /// </remarks>
    [Preserve]
    public class SequenceSchema
    {
        // Front
        [Preserve, JsonRequired] public List<SequenceData> Sequences { get; set; } = new();
        [Preserve, JsonRequired] public List<PlayConditionData> Conditions { get; set; } = new();
        [Preserve, JsonRequired] public List<ClipData> Clips { get; set; } = new();

        // Internal
        private static readonly JsonSerializerOptions _options = new()
        {
            WriteIndented = true,
            NewLine = "\n",
            // Names and expressions stay readable in every language.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            Converters =
            {
                new JsonStringEnumConverter<IdlePolicy>(null, false),
                new JsonStringEnumConverter<CheckType>(null, false),
            },
        };


        // Content
        /// <exception cref="ArgumentException">
        /// The text is not a schema, or the schema contradicts itself. The message tells all problems that were found.
        /// </exception>
        public static SequenceSchema Read(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));

            SequenceSchema schema;
            try
            {
                schema = JsonSerializer.Deserialize<SequenceSchema>(json, _options)
                    ?? throw new JsonException("It is null.");
            }
            catch (JsonException error)
            {
                throw new ArgumentException($"The JSON is broken. {error.Message}", nameof(json), error);
            }

            schema.ThrowIfInvalid(nameof(json));
            return schema;
        }

        public string Write() => JsonSerializer.Serialize(this, _options);

        internal void ThrowIfInvalid(string parameter)
        {
            var problems = new SchemaValidator(this).FindProblems();
            if (problems.Count == 0) return;

            throw new ArgumentException(
                $"The schema has {problems.Count} problem(s).\n- {string.Join("\n- ", problems)}", parameter);
        }
    }

    [Preserve]
    public class SequenceData
    {
        [Preserve, JsonRequired] public string Id { get; set; }
        [Preserve] public IdlePolicy IdlePolicy { get; set; }
        /// <summary>Ids of the conditions that open clips, in the order in which they are checked.</summary>
        [Preserve, JsonRequired] public List<string> Conditions { get; set; } = new();
        /// <summary>Ids of the conditions that end the sequence. They are checked before the others.</summary>
        [Preserve] public List<string> Exits { get; set; }
    }

    [Preserve]
    public class PlayConditionData
    {
        /// <summary>
        /// Also names the condition in a <see cref="SequenceLog"/>, so it stays the same once one is saved.
        /// </summary>
        [Preserve, JsonRequired] public string Id { get; set; }
        /// <summary>Ids of the clips that start when the condition is met. An exit opens none.</summary>
        [Preserve] public List<string> Open { get; set; }
        /// <summary>
        /// The clips that have to end first, all or any of them by the CheckType. Without tokens and a predicate, the
        /// condition is met at the start of the sequence.
        /// </summary>
        [Preserve] public List<TokenConditionData> Tokens { get; set; }
        [Preserve] public CheckType CheckType { get; set; }
        /// <summary>
        /// A condition apart from the tokens, for those who write its code. For example
        /// 'carrots >= 3 AND mental >= 10'.
        /// </summary>
        [Preserve] public string Predicate { get; set; }
        /// <summary>Whether clips that have ended may start again with each new token of this condition.</summary>
        [Preserve] public bool Replay { get; set; }
    }

    [Preserve]
    public class TokenConditionData
    {
        /// <summary>The id of the clip that has to end.</summary>
        [Preserve, JsonRequired] public string Clip { get; set; }
        /// <summary>The result with which the clip has to end, or null if any will do.</summary>
        [Preserve] public string Result { get; set; }
    }

    /// <summary>
    /// A clip has either an action or a sequence.
    /// </summary>
    [Preserve]
    public class ClipData
    {
        /// <summary>
        /// Also names the clip in a <see cref="SequenceState"/> and a <see cref="SequenceLog"/>, so it stays the same
        /// once one is saved.
        /// </summary>
        [Preserve, JsonRequired] public string Id { get; set; }
        [Preserve] public string Name { get; set; }
        /// <summary>What the clip is about, for people only. It is never read by the Scp.</summary>
        [Preserve] public string Description { get; set; }
        /// <summary>
        /// What the clip does and how it ends, for those who write its code. Its results stand in quotes, for example
        /// 'fight(player, fox) IF player wins THEN "win" ELSE "lose"'.
        /// </summary>
        [Preserve] public string Action { get; set; }
        /// <summary>
        /// The id of the sequence that the clip plays. Several clips may name the same one, but only one of them can
        /// play it at a time.
        /// </summary>
        [Preserve] public string Sequence { get; set; }
    }
}
