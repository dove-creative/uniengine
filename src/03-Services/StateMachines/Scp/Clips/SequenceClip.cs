using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    /// <summary>
    /// Plays a whole sequence as one clip of another sequence, and ends with its result.
    /// </summary>
    /// <remarks>
    /// The inner sequence has a blackboard and tokens of its own, so the ids of its clips have to be unique only among
    /// themselves.
    /// </remarks>
    public class SequenceClip<TBlackboard, TInner> : Clip<TBlackboard>
        where TBlackboard : class
        where TInner : class, new()
    {
        public Sequence<TInner> Sequence { get; }


        public SequenceClip(Sequence<TInner> sequence) : this("Sequence", sequence) { }
        public SequenceClip(string name, Sequence<TInner> sequence) : base(name) =>
            Sequence = sequence ?? throw new ArgumentNullException(nameof(sequence));

        protected override void OnStart(IEnumerable<ClipToken> _) => StartSequence(null);
        protected override void OnRestore(IEnumerable<ClipToken> _, object state) =>
            StartSequence(state as SequenceState ?? throw new ArgumentException(
                $"The state of a sequence clip must be a {nameof(SequenceState)}.", nameof(state)));

        private void StartSequence(SequenceState state)
        {
            if (!Sequence.Start(state)) ThrowFailure();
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

    public class SequenceClip : SequenceClip<object, object>
    {
        public SequenceClip(Sequence<object> sequence) : base(sequence) { }
        public SequenceClip(string name, Sequence<object> sequence) : base(name, sequence) { }
    }
}
