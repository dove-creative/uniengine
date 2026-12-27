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
        /// The file of the space that the object is saved in, without its extension. Another one moves the object
        /// there, and is made when the space has none with this name. Connections go across files, so nothing else
        /// changes.
        /// </summary>
        string File { get; set; }

        /// <summary>
        /// Takes another id, for example when someone else has published an object with this one. All connections and
        /// the picks of the groups stay as they are. Whoever keeps the old id outside of the space does not find the
        /// object any more.
        /// </summary>
        void RenewId();
    }
}
