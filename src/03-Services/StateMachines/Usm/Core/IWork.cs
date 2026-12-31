using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.StateMachines.Usm.Core
{
    public interface IWork
    {
        void Initialize(object owner, PropertyBag blackboard);
        bool CheckCondition(object input);
        void Start(object input);
        /// <summary>
        /// Enters the node through the path of a context instead of Start.
        /// </summary>
        /// <param name="input">The payload of the path, or the output of the parent if the path has none.</param>
        /// <param name="isActive">
        /// Whether the work is already running and goes on, or enters now without a Start.
        /// </param>
        void Inject(object input, bool isActive);
        OperationInfo Update(object input);
        void Stop(DetailedOperationStatus reason);
    }
}

