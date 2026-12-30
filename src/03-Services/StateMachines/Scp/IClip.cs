using BlackThunder.UniEngine.Core;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    public interface IClip
    {
        /// <summary>
        /// Names the clip in an exported state and in a log. It is unique within a sequence, and may be empty if
        /// neither of them is written.
        /// </summary>
        string Id { get; }
        bool IsPlaying { get; }

        /// <param name="blackboard">The values that all clips of the sequence share.</param>
        /// <param name="befores">The tokens that met the condition of the clip.</param>
        /// <param name="state">What 'Export' gave in an earlier run, or null to start from the beginning.</param>
        void Start(PropertyBag blackboard, IEnumerable<ClipToken> befores, object state = null);
        void Update(float deltaTime);
        /// <summary>Asks a clip with conditions of its own to check them again.</summary>
        void Check();
        /// <summary>
        /// Gives the state from which 'Start' goes on, or null if the clip starts from the beginning again.
        /// </summary>
        object Export();
        bool TryGetToken(out ClipToken token);
        void Stop(object result = null);
    }
}
