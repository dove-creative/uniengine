namespace BlackThunder.LineCraft
{
    /// <summary>
    /// Decides what a Blueprint makes of its Base Lines. A Rule keeps nothing about the Blueprint, so that any number of
    /// them can share it.
    /// </summary>
    public abstract class Rule
    {
        /// <summary>
        /// Runs once for a Blueprint. What it makes follows the lines from then on, so it does not run again when they
        /// change.
        /// </summary>
        protected internal abstract void Build(Blueprint blueprint);
    }
}
