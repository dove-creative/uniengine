using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// Two files of a space have an object with the same id, as it is when someone copies a file. Only people know
    /// which of them is the copy. Opening the space with its name among the copies gives new ids to it.
    /// </summary>
    public class SameIdException : ArgumentException
    {
        // Front
        public Guid Id { get; }
        /// <summary>
        /// The file that was read first.
        /// </summary>
        public string File { get; }
        public string OtherFile { get; }


        // Content
        internal SameIdException(Guid id, string file, string otherFile, string parameter)
            : base($"The files '{file}' and '{otherFile}' both have the id {id}.", parameter) =>
            (Id, File, OtherFile) = (id, file, otherFile);
    }
}
