using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// An object that others can receive something from, with what tells it apart in a file.
    /// </summary>
    public interface IProvider : IDisposable
    {
        /// <summary>
        /// Where the object belongs for its whole life.
        /// </summary>
        DirectMappingSpace Space { get; }

        /// <summary>
        /// The only one in its space, and the same in files and on other computers.
        /// </summary>
        Guid Id { get; }

        /// <summary>
        /// Only for people. It may be empty, and several objects may have the same one.
        /// </summary>
        string Name { get; set; }

        /// <summary>
        /// Takes another id, for example when someone else has published an object with this one. All connections and
        /// the picks of the groups stay as they are. Files that only name the old id do not find the object any more,
        /// so save them again.
        /// </summary>
        void RenewId();
    }
}
