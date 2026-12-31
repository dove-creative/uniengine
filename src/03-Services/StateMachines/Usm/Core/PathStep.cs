namespace BlackThunder.UniEngine.StateMachines.Usm.Core
{
    /// <summary>
    /// A child that the path of a context leads to.
    /// </summary>
    public readonly struct PathStep
    {
        public string Id { get; }
        /// <summary>
        /// The input of the child, or null for the output of its parent.
        /// </summary>
        public object Payload { get; }
        public ConditionOption Condition { get; }


        internal PathStep(string id, object payload, ConditionOption condition) =>
            (Id, Payload, Condition) = (id, payload, condition);
    }
}
