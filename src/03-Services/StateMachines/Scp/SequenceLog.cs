using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlackThunder.UniEngine.Utilities.Json;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    public enum SequenceEventKind
    {
        /// <summary>A clip has been opened by a condition.</summary>
        Opened,
        /// <summary>A clip has ended by itself, or was given a result from outside.</summary>
        Ended,
        /// <summary>A clip has been stopped before its end, by an exit or with its sequence.</summary>
        Stopped,
        /// <summary>A sequence has come to its end.</summary>
        Exited,
    }

    /// <summary>
    /// What has happened in a sequence at one time, told by the ids of the schema.
    /// </summary>
    /// <remarks>
    /// Every clip that is opened ends or is stopped later, once each time. A clip that goes on from a state is not
    /// opened again.
    /// </remarks>
    public class SequenceEvent
    {
        // Front
        /// <summary>
        /// Counted from 1 by the outermost sequence, together with the events of the sequences inside its clips.
        /// </summary>
        public int No { get; init; }
        public SequenceEventKind Kind { get; init; }
        /// <summary>The sequence in which it happened, or null if it has no id.</summary>
        public string SequenceId { get; init; }
        /// <summary>Null for the end of a sequence, or if the clip has no id.</summary>
        public string ClipId { get; init; }
        /// <summary>
        /// The condition that opened the clip or ended the sequence. Null if it has no id, or if the sequence ended
        /// because nothing was left to do.
        /// </summary>
        public string ConditionId { get; init; }
        /// <summary>With what the clip or the sequence ended, or null.</summary>
        public object Result { get; init; }

        // Internal
        private static readonly JsonSerializerOptions _options = new()
        {
            // Names and results stay readable in every language.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            Converters = { new JsonStringEnumConverter<SequenceEventKind>(null, false) },
        };

        [Preserve]
        private class EventData
        {
            [Preserve, JsonRequired] public int No { get; set; }
            [Preserve, JsonRequired] public SequenceEventKind Kind { get; set; }
            [Preserve] public string SequenceId { get; set; }
            [Preserve] public string ClipId { get; set; }
            [Preserve] public string ConditionId { get; set; }
            [Preserve] public string Result { get; set; }
        }


        // Content
        /// <summary>
        /// Gives the event as one line of a log, with the line break at its end. It can be added to a file as it is.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// The clip has no id, or the result is not a string.
        /// </exception>
        public string Write()
        {
            if (Kind != SequenceEventKind.Exited && string.IsNullOrEmpty(ClipId))
                throw new InvalidOperationException($"The event {No} cannot be written, since its clip has no id.");

            if (Result != null && !(Result is string))
                throw new InvalidOperationException(
                    $"The result in the event {No} is a {Result.GetType().Name}. Only strings can be written.");

            var data = new EventData
            {
                No = No,
                Kind = Kind,
                SequenceId = SequenceId,
                ClipId = ClipId,
                ConditionId = ConditionId,
                Result = (string)Result,
            };

            return JsonSerializer.Serialize(data, _options) + "\n";
        }

        /// <exception cref="JsonException">The line is not an event, or the event contradicts itself.</exception>
        internal static SequenceEvent Read(string line)
        {
            var data = JsonSerializer.Deserialize<EventData>(line, _options) ?? throw new JsonException("It is null.");

            var isClip = data.Kind != SequenceEventKind.Exited;
            var isStart = data.Kind == SequenceEventKind.Opened;
            var isStop = data.Kind == SequenceEventKind.Stopped;

            if (data.No < 1) throw new JsonException("Its No is not above 0.");
            if (isClip == string.IsNullOrEmpty(data.ClipId))
                throw new JsonException(isClip ? "It has no clip." : "The end of a sequence cannot have a clip.");
            if (data.ConditionId != null && isClip && !isStart)
                throw new JsonException("Only what opens a clip or ends a sequence can have a condition.");
            if (data.Result != null && (isStart || isStop))
                throw new JsonException("Only what has ended can have a result.");

            return new SequenceEvent
            {
                No = data.No,
                Kind = data.Kind,
                SequenceId = data.SequenceId,
                ClipId = data.ClipId,
                ConditionId = data.ConditionId,
                Result = data.Result,
            };
        }
    }

    /// <summary>
    /// All that has happened in one run of a sequence, in the order of time.
    /// </summary>
    /// <remarks>
    /// It only tells what was. A sequence goes on from its <see cref="SequenceState"/> alone, so nothing is lost for it
    /// if a log is missing or has gaps.
    /// </remarks>
    public class SequenceLog
    {
        // Front
        /// <summary>By their No, which gets higher from each to the next.</summary>
        public List<SequenceEvent> Events { get; } = new();


        // Content
        /// <summary>
        /// Reads the lines of a log. A last line that was cut off while it was written is left out.
        /// </summary>
        /// <exception cref="ArgumentException">A line is not an event, or the events are not in order.</exception>
        public static SequenceLog Read(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));

            var log = new SequenceLog();
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                if (i == lines.Length - 1 && !IsWhole(lines[i])) break;

                try
                {
                    log.Add(SequenceEvent.Read(lines[i]));
                }
                catch (JsonException error)
                {
                    throw new ArgumentException($"The line {i + 1} is broken. {error.Message}", nameof(text), error);
                }
            }

            return log;

            // No part of an object is JSON before its last brace is there.
            static bool IsWhole(string line)
            {
                try
                {
                    using var _ = JsonDocument.Parse(line);
                    return true;
                }
                catch (JsonException)
                {
                    return false;
                }
            }
        }

        private void Add(SequenceEvent added)
        {
            if (Events.Count > 0 && added.No <= Events[^1].No)
                throw new JsonException($"The event {added.No} stands behind the event {Events[^1].No}.");

            Events.Add(added);
        }

        /// <exception cref="InvalidOperationException">
        /// The clip of an event has no id, or a result is not a string.
        /// </exception>
        public string Write() => string.Concat(Events.Select(each => each.Write()));

        /// <summary>
        /// Drops what happened after a state was exported. Call it before a sequence goes on from the state, since the
        /// sequence uses the same numbers again.
        /// </summary>
        /// <param name="count">The 'EventCount' of the state.</param>
        public void CutAfter(int count) => Events.RemoveAll(each => each.No > count);
    }
}
