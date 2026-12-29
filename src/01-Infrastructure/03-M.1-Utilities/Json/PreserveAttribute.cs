using System;

namespace BlackThunder.UniEngine.Utilities.Json
{
    /// <summary>
    /// Keeps what only the JSON serializer uses. Unity strips code that nobody seems to call from its builds, and goes
    /// by the name of this attribute in every library.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Property)]
    internal class PreserveAttribute : Attribute { }
}
