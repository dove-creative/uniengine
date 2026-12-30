using BlackThunder.UniEngine.Core;
using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// What a sequence needs to go on later: the values that its clips share, the tokens of the clips that have ended,
    /// and the clips that are running.
    /// </summary>
    /// <remarks>
    /// The blackboard and the results are the objects themselves, so a state changes with the sequence that goes on
    /// after the export. What 'Write' gives does not.
    /// </remarks>
    public class SequenceState
    {
        // Front
        /// <summary>
        /// The id of the sequence, or null if it has none. A sequence with another id does not go on from the state.
        /// </summary>
        public string SequenceId { get; set; }
        /// <summary>A sequence inside a clip has the same one as the sequence around it.</summary>
        public PropertyBag Blackboard { get; set; }
        public List<ClipState> RunningClips { get; set; } = new();
        /// <summary>In the order of their arrival, which decides what may be replayed.</summary>
        public List<TokenState> Tokens { get; set; } = new();
        /// <summary>
        /// How many events the sequence has told until the export, with those of the sequences inside its clips. A
        /// <see cref="SequenceLog"/> belongs to the state up to this number. It is 0 for a sequence inside a clip.
        /// </summary>
        public int EventCount { get; set; }


        // Content
        /// <param name="json">What 'Write' gave.</param>
        /// <param name="converter">
        /// Reads the values of the blackboard and the states of clips. Null if none of them was written by its id.
        /// </param>
        /// <exception cref="ArgumentException">The text is not a state, or the state contradicts itself.</exception>
        public static SequenceState Read(string json, PropertyBagJsonConverter converter = null) =>
            new SequenceStateFormat(converter).Read(json);

        /// <summary>
        /// Gives the state as JSON, which has the blackboard only once.
        /// </summary>
        /// <param name="converter">
        /// Writes the values of the blackboard and the states of clips. Null if none of them needs an id.
        /// </param>
        /// <exception cref="InvalidOperationException">
        /// Something cannot be written: a result that is not a string, a value that the converter refuses, or a
        /// sequence inside a clip whose blackboard is not that of the state.
        /// </exception>
        public string Write(PropertyBagJsonConverter converter = null) =>
            new SequenceStateFormat(converter).Write(this);
    }

    /// <summary>
    /// A clip that is running. Those that have ended are left with their tokens only.
    /// </summary>
    public class ClipState
    {
        public string ClipId { get; set; }
        /// <summary>The ids of the tokens that the clip was started with.</summary>
        public List<int> Befores { get; set; } = new();
        /// <summary>
        /// What the clip has exported itself. A sequence clip gives a <see cref="SequenceState"/>. Other clips give a
        /// value that a <see cref="PropertyBag"/> can be written with, or a whole bag, if the state is to be written.
        /// </summary>
        public object State { get; set; }
    }

    public class TokenState
    {
        /// <summary>
        /// Counted from 1 as the tokens arrive, and kept when the sequence goes on. It is unique within the state of
        /// one sequence, and only names the token. What came first is told by the place in the list.
        /// </summary>
        public int Id { get; set; }
        public string ClipId { get; set; }
        public object Result { get; set; }
    }
}
