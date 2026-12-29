using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// Plays a whole sequence as one clip of another sequence, and ends with its result.
    /// </summary>
    /// <remarks>
    /// The inner sequence has tokens of its own, so the ids of its clips have to be unique only among themselves.
    /// </remarks>
    public class SequenceClip : Clip
    {
        public Sequence Sequence { get; }
        /// <summary>
        /// Whether the inner sequence uses the blackboard of the outer one. Otherwise it gets a new one for each run,
        /// which keeps clips apart that play the same kind of sequence at the same time.
        /// </summary>
        public bool SharesBlackboard { get; init; } = true;


        public SequenceClip(Sequence sequence) : this("Sequence", sequence) { }
        public SequenceClip(string name, Sequence sequence) : base(name) =>
            Sequence = sequence ?? throw new ArgumentNullException(nameof(sequence));

        protected override void OnStart(IEnumerable<ClipToken> _) => StartSequence(null);
        protected override void OnRestore(IEnumerable<ClipToken> _, object state) =>
            StartSequence(state as SequenceState ?? throw new ArgumentException(
                $"The state of a sequence clip must be a {nameof(SequenceState)}.", nameof(state)));

        private void StartSequence(SequenceState state)
        {
            if (!Sequence.Start(state, SharesBlackboard ? Blackboard : null)) ThrowFailure();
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
