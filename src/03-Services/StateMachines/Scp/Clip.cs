using BlackThunder.UniEngine.Core;
using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    public class Clip : IClip
    {
        public string Id { get; init; }
        public string Name { get; init; } = "Clip";
        public bool IsPlaying { get; private set; } = false;

        public event Action<Clip, IEnumerable<ClipToken>> Started;
        public event Action<Clip, float> Updated;
        public event Action<Clip> Stopped;

        /// <summary>The values that all clips of the sequence share, once the clip has started.</summary>
        public PropertyBag Blackboard { get; private set; }
        private ClipToken _token;

        public Clip() { }
        public Clip(string name) => Name = name;

        public Clip OnStarted(Action<Clip, IEnumerable<ClipToken>> started)
        {
            Started += started;
            return this;
        }
        public Clip OnUpdated(Action<Clip, float> updated)
        {
            Updated += updated;
            return this;
        }
        public Clip OnStopped(Action<Clip> stopped)
        {
            Stopped += stopped;
            return this;
        }
        public Clip AssignTo(out Clip self)
        {
            self = this;
            return this;
        }


        public void Start(PropertyBag blackboard, IEnumerable<ClipToken> befores, object state = null)
        {
            Blackboard = blackboard ?? throw new ArgumentNullException(nameof(blackboard));

            // A token that nobody has collected in the last run would end this one at once.
            _token = null;
            IsPlaying = true;

            if (state == null) OnStart(befores);
            else OnRestore(befores, state);

            Started?.Invoke(this, befores);
        }
        protected virtual void OnStart(IEnumerable<ClipToken> befores) { }
        /// <summary>Goes on from what 'OnExport' gave. A clip that exports nothing starts from the beginning.</summary>
        protected virtual void OnRestore(IEnumerable<ClipToken> befores, object state) => OnStart(befores);

        public void Update(float deltaTime)
        {
            OnUpdate(deltaTime);
            Updated?.Invoke(this, deltaTime);
        }
        protected virtual void OnUpdate(float deltaTime) { }

        public void Check() => OnCheck();
        protected virtual void OnCheck() { }

        public object Export() => OnExport();
        protected virtual object OnExport() => null;

        public void Stop(object result = null)
        {
            IsPlaying = false;
            _token = new(this, result);

            OnStop();
            Stopped?.Invoke(this);
        }
        protected virtual void OnStop() { }

        public bool TryGetToken(out ClipToken token)
        {
            if (_token == null)
            {
                token = null;
                return false;
            }

            token = _token;
            _token = null;
            return true;
        }
    }
}
