using System.Collections.Generic;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// What a sequence needs to go on later: the tokens of the clips that have ended, and the clips that are running.
    /// </summary>
    /// <remarks>
    /// Payloads and the blackboard are the objects themselves. How they are written to a file and read again is up to
    /// the domain code.
    /// </remarks>
    public class SequenceState
    {
        public object Blackboard { get; set; }
        /// <summary>In the order of their arrival, which decides what may be replayed.</summary>
        public List<TokenState> Tokens { get; set; } = new();
        public List<RunningClipState> RunningClips { get; set; } = new();
    }

    public class TokenState
    {
        public string ClipId { get; set; }
        public object Payload { get; set; }
    }

    public class RunningClipState
    {
        public string ClipId { get; set; }
        /// <summary>Indices of the tokens that the clip was started with.</summary>
        public List<int> Befores { get; set; } = new();
        /// <summary>What the clip has exported itself. A sequence clip gives a <see cref="SequenceState"/>.</summary>
        public object State { get; set; }
    }
}
