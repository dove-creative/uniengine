namespace BlackThunder.UniEngine.Core
{
    /// <summary>
    /// Represents an object that can be used again after its last use has been cleared.
    /// </summary>
    /// <remarks>
    /// Implement this only for objects that nobody keeps a reference to once their use is over.
    /// </remarks>
    public interface IReusable
    {
        /// <summary>
        /// Clears the values and references of the last use, so the object matches a new one.
        /// Settings given at construction and buffers worth keeping remain; repeated calls change nothing further.
        /// </summary>
        void Reset();
    }
}
