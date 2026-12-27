using System.Text.Json;
using System.Text.Json.Serialization;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// The file of a space beside those with its objects. It only has what cannot be in one of them.
    /// </summary>
    [Preserve]
    internal class SpaceFile
    {
        [Preserve, JsonRequired] public int Version { get; set; }
        [Preserve] public string Assets { get; set; } = DirectMappingSpace.OwnFolder;
        [Preserve] public JsonElement? Editor { get; set; }
    }
}
