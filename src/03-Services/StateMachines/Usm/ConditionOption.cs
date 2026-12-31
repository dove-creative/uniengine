namespace BlackThunder.UniEngine.StateMachines.Usm
{
    /// <summary>
    /// Decides whether a child is entered only if its condition accepts the input.
    /// Default follows the rule of the transitioner, which is what its own transitions do.
    /// </summary>
    public enum ConditionOption { Default, Check, Skip }
}
