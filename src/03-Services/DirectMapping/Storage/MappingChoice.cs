namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// What becomes of two objects with the same id and other contents.
    /// </summary>
    public enum MappingChoice
    {
        /// <summary>
        /// The one from the file gets a new id. Nothing looks different, neither here nor in what was loaded.
        /// </summary>
        KeepBoth,
        /// <summary>
        /// What was loaded uses the one that is there, and may look different from before.
        /// </summary>
        KeepPresent,
        /// <summary>
        /// The one that is there gets the contents of the file, and everything here that uses it changes.
        /// </summary>
        TakeLoaded,
    }
}
