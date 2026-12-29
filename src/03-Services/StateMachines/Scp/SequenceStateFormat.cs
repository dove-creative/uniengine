using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Utilities.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// The JSON of a <see cref="SequenceState"/>. All blackboards stand in one list, and sequences refer to them by ids
    /// that exist only in the text.
    /// </summary>
    /// <remarks>
    /// The state of a running clip shows by its shape what it is: a sequence state has tokens, a whole bag has nothing
    /// but 'Values', and everything else is written like a value in a bag.
    /// </remarks>
    internal class SequenceStateFormat
    {
        // Internal --------------------
        // Settings
        private readonly JsonSerializerOptions _options;

        // Data
        [Preserve]
        private class FileData
        {
            [Preserve, JsonRequired] public List<BlackboardData> Blackboards { get; set; } = new();
            [Preserve, JsonRequired] public StateData Sequence { get; set; }
        }

        [Preserve]
        private class BlackboardData
        {
            [Preserve, JsonRequired] public string Id { get; set; }
            [Preserve, JsonRequired] public JsonElement Values { get; set; }
        }

        [Preserve]
        private class StateData
        {
            [Preserve] public string Blackboard { get; set; }
            [Preserve, JsonRequired] public List<TokenData> Tokens { get; set; }
            [Preserve, JsonRequired] public List<RunningClipData> RunningClips { get; set; }
        }

        [Preserve]
        private class TokenData
        {
            [Preserve, JsonRequired] public string ClipId { get; set; }
            [Preserve] public string Result { get; set; }
        }

        [Preserve]
        private class RunningClipData
        {
            [Preserve, JsonRequired] public string ClipId { get; set; }
            [Preserve] public List<int> Befores { get; set; }
            [Preserve] public JsonElement? State { get; set; }
        }

        [Preserve]
        private class BagData
        {
            [Preserve, JsonRequired] public PropertyBag Values { get; set; }
        }


        // Content
        public SequenceStateFormat(PropertyBagJsonConverter converter)
        {
            _options = new JsonSerializerOptions
            {
                // Every sequence inside a clip adds three levels.
                MaxDepth = 1000,
                WriteIndented = true,
                NewLine = "\n",
                // Names and values stay readable in every language.
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
                AllowDuplicateProperties = false,
                Converters = { converter ?? new PropertyBagJsonConverter() },
            };
        }

        /// <exception cref="InvalidOperationException">A result or a value cannot be written.</exception>
        public string Write(SequenceState state)
        {
            var file = new FileData();
            var ids = new Dictionary<PropertyBag, string>();
            file.Sequence = CreateData(state);

            return JsonSerializer.Serialize(file, _options);

            StateData CreateData(SequenceState level) => new()
            {
                Blackboard = GetId(level.Blackboard),
                Tokens = level.Tokens.Select(CreateTokenData).ToList(),
                RunningClips = level.RunningClips.Select(CreateClipData).ToList(),
            };

            // An empty blackboard is left out, since a sequence without one gets an empty one as well.
            string GetId(PropertyBag blackboard)
            {
                if (blackboard == null || !blackboard.HasValue) return null;
                if (ids.TryGetValue(blackboard, out var id)) return id;

                id = (ids.Count + 1).ToString(CultureInfo.InvariantCulture);
                ids.Add(blackboard, id);
                file.Blackboards.Add(new BlackboardData { Id = id, Values = Serialize("A blackboard", blackboard) });

                return id;
            }

            TokenData CreateTokenData(TokenState token)
            {
                if (token.Result != null && !(token.Result is string))
                    throw new InvalidOperationException(
                        $"The result of the clip '{token.ClipId}' is a {token.Result.GetType().Name}. Only strings can "
                        + "be written.");

                return new TokenData { ClipId = token.ClipId, Result = (string)token.Result };
            }

            RunningClipData CreateClipData(RunningClipState clip) => new()
            {
                ClipId = clip.ClipId,
                Befores = clip.Befores.Count > 0 ? clip.Befores : null,
                State = CreateClipState(clip),
            };

            JsonElement? CreateClipState(RunningClipState clip)
            {
                var name = $"The state of the clip '{clip.ClipId}'";
                return clip.State switch
                {
                    null => (JsonElement?)null,
                    SequenceState inner => Serialize(name, CreateData(inner)),
                    PropertyBag bag => Serialize(name, new BagData { Values = bag }),
                    var value => Serialize(name, new PropertyBag(nameof(clip.State), value))
                        .GetProperty(nameof(clip.State)),
                };
            }

            JsonElement Serialize<T>(string name, T data)
            {
                try
                {
                    return JsonSerializer.SerializeToElement(data, _options);
                }
                catch (JsonException error)
                {
                    throw new InvalidOperationException($"{name} cannot be written. {error.Message}", error);
                }
            }
        }

        /// <exception cref="ArgumentException">
        /// The text is not the JSON of a state, or it contradicts itself.
        /// </exception>
        public SequenceState Read(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));

            var blackboards = new Dictionary<string, PropertyBag>();
            try
            {
                var file = JsonSerializer.Deserialize<FileData>(json, _options);
                if (file?.Blackboards == null) throw new JsonException("The blackboards are missing.");

                foreach (var blackboard in file.Blackboards)
                {
                    if (string.IsNullOrEmpty(blackboard?.Id)) throw new JsonException("A blackboard has no id.");

                    var values = Name($"The blackboard '{blackboard.Id}'", () =>
                        blackboard.Values.Deserialize<PropertyBag>(_options)
                            ?? throw new JsonException("It has no values."));

                    if (!blackboards.TryAdd(blackboard.Id, values))
                        throw new JsonException($"The id '{blackboard.Id}' belongs to several blackboards.");
                }

                return CreateState(file.Sequence);
            }
            catch (JsonException error)
            {
                throw new ArgumentException($"The JSON is broken. {error.Message}", nameof(json), error);
            }

            SequenceState CreateState(StateData level)
            {
                if (level?.Tokens == null || level.RunningClips == null)
                    throw new JsonException("The state of a sequence is missing, or its tokens or running clips are.");

                var clips = level.RunningClips.Select(clip => CreateClip(clip, level.Tokens.Count)).ToList();
                var ids = new HashSet<string>();
                foreach (var clip in clips)
                {
                    if (!ids.Add(clip.ClipId)) throw new JsonException($"The clip '{clip.ClipId}' is running twice.");
                }

                return new SequenceState
                {
                    Blackboard = level.Blackboard == null ? null : FindBlackboard(level.Blackboard),
                    Tokens = level.Tokens.Select(CreateToken).ToList(),
                    RunningClips = clips,
                };
            }

            PropertyBag FindBlackboard(string id) => blackboards.TryGetValue(id, out var blackboard)
                ? blackboard
                : throw new JsonException($"There is no blackboard with the id '{id}'.");

            TokenState CreateToken(TokenData token)
            {
                if (string.IsNullOrEmpty(token?.ClipId)) throw new JsonException("A token has no clip.");

                return new TokenState { ClipId = token.ClipId, Result = token.Result };
            }

            RunningClipState CreateClip(RunningClipData clip, int tokenCount)
            {
                if (string.IsNullOrEmpty(clip?.ClipId)) throw new JsonException("A running clip has no id.");

                var befores = clip.Befores ?? new List<int>();
                if (befores.Exists(index => index < 0 || index >= tokenCount))
                    throw new JsonException($"The clip '{clip.ClipId}' was started with a token that is not there.");

                return new RunningClipState
                {
                    ClipId = clip.ClipId,
                    Befores = befores,

                    State = clip.State is JsonElement state
                        ? Name($"The state of the clip '{clip.ClipId}'", () => CreateClipState(state))
                        : null,
                };
            }

            object CreateClipState(JsonElement state)
            {
                if (Has(nameof(StateData.Tokens)) || Has(nameof(StateData.RunningClips)))
                    return CreateState(state.Deserialize<StateData>(_options));

                if (Has(nameof(BagData.Values)))
                    return state.Deserialize<BagData>(_options).Values
                        ?? throw new JsonException("It has no values.");

                const string name = nameof(RunningClipData.State);
                return JsonSerializer.Deserialize<PropertyBag>($"{{\"{name}\":{state.GetRawText()}}}", _options)[name];

                bool Has(string property) =>
                    state.ValueKind == JsonValueKind.Object && state.TryGetProperty(property, out _);
            }

            // Places in an exception are counted from the part that was read, so it has to tell which one it was.
            T Name<T>(string name, Func<T> read)
            {
                try
                {
                    return read();
                }
                catch (JsonException error)
                {
                    throw new JsonException($"{name} is broken. {error.Message}", error);
                }
            }
        }
    }
}
