using System;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.StateMachines.Usm.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm
{
    public class Work : IWork
    {
        public object Owner { get; private set; }
        public PropertyBag Blackboard { get; private set; }
        public event Action Started;
        public event Action Updated;
        public event Action<DetailedOperationStatus> Stopped;


        public Work OnStart(Action action) { Started += action; return this; }
        public Work OnUpdate(Action action) { Updated += action; return this; }
        public Work OnStopped(Action<DetailedOperationStatus> action) { Stopped += action; return this; }

        public virtual void Initialize(object owner, PropertyBag blackboard)
        {
            Owner = owner;
            Blackboard = blackboard;
        }

        public virtual bool CheckCondition(object input) => true;
        public virtual void Start(object input) => Started?.Invoke();

        /// <summary>
        /// Goes on in the middle of the work with what the input tells.
        /// By default a work that is not running starts as usual, and a running one goes on unchanged.
        /// </summary>
        public virtual void Inject(object input, bool isActive)
        {
            if (!isActive) Start(input);
        }

        public virtual OperationInfo Update(object input)
        {
            Updated?.Invoke();
            return new OperationInfo(DetailedOperationStatus.Running, input);
        }

        public virtual void Stop(DetailedOperationStatus reason) => Stopped?.Invoke(reason);
    }
}

