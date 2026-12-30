using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// Plays a whole sequence as one clip of another sequence, and ends with its result.
    /// </summary>
    /// <remarks>
    /// The inner sequence has tokens of its own, so the ids of its clips have to be unique only among themselves. The
    /// blackboard is always that of the outer one. Several clips may have the same sequence, but only one of them can
    /// play it at a time.
    /// </remarks>
    public class SequenceClip : Clip
    {
        public Sequence Sequence { get; }
        /// <summary>The sequence that plays the clip, set before each start.</summary>
        internal Sequence Outer { private get; set; }


        public SequenceClip(Sequence sequence) : this("Sequence", sequence) { }
        public SequenceClip(string name, Sequence sequence) : base(name) =>
            Sequence = sequence ?? throw new ArgumentNullException(nameof(sequence));

        protected override void OnStart(IEnumerable<ClipToken> _) => StartSequence(null);
        protected override void OnRestore(IEnumerable<ClipToken> _, object state) =>
            StartSequence(state as SequenceState ?? throw new ArgumentException(
                $"The state of a sequence clip must be a {nameof(SequenceState)}.", nameof(state)));

        private void StartSequence(SequenceState state)
        {
            if (Sequence.IsActive)
            {
                var sequence = Sequence.Id == null ? "its sequence" : $"the sequence '{Sequence.Id}'";
                throw new InvalidOperationException(
                    $"The clip '{Name}' cannot play {sequence}, which is being played already.");
            }

            if (!Sequence.StartWith(Blackboard, state, Outer)) ThrowFailure();
        }

        protected override void OnUpdate(float deltaTime)
        {
            // An inactive sequence would start all over with the update.
            if (!Sequence.IsActive) ThrowFailure();
            if (Sequence.Update(deltaTime, out var succeeded)) return;

            if (succeeded) Stop(Sequence.Result);
            else ThrowFailure();
        }

        protected override void OnCheck() => Sequence.Check();
        protected override object OnExport() => Sequence.Export();
        protected override void OnStop() => Sequence.Stop();

        private void ThrowFailure() =>
            throw new InvalidOperationException($"The sequence of the clip '{Name}' failed.");
    }
}
