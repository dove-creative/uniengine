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
        /// <summary>A sequence inside a clip has the same one as the sequence around it.</summary>
        public PropertyBag Blackboard { get; set; }
        /// <summary>In the order of their arrival, which decides what may be replayed.</summary>
        public List<TokenState> Tokens { get; set; } = new();
        public List<RunningClipState> RunningClips { get; set; } = new();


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

    public class TokenState
    {
        public string ClipId { get; set; }
        public object Result { get; set; }
    }

    public class RunningClipState
    {
        public string ClipId { get; set; }
        /// <summary>Indices of the tokens that the clip was started with.</summary>
        public List<int> Befores { get; set; } = new();
        /// <summary>
        /// What the clip has exported itself. A sequence clip gives a <see cref="SequenceState"/>. Other clips give a
        /// value that a <see cref="PropertyBag"/> can be written with, or a whole bag, if the state is to be written.
        /// </summary>
        public object State { get; set; }
    }
}
