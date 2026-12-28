using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.GeoSystem.Gdl
{
    // A curve of the space as it stands in a sentence, such as quadratic((2, 3)).
    internal class GdlCurve<TPosition>
    {
        // Front
        public string Name { get; }
        public IReadOnlyList<TPosition> Handles { get; }


        // Content
        public GdlCurve(string name, IReadOnlyList<TPosition> handles) => (Name, Handles) = (name, handles);

        public void Bend(GdlChange<TPosition> change, IReadOnlySegment<TPosition> line)
        {
            var shaped = line as IShapedSegment<TPosition> ?? throw change.Fail("This line cannot be curved.");
            var space = change.Network.Space;
            var entry = space.Curves[Name].Shaper.CreateEntry();
            foreach (var handle in Handles) entry.Handles.Add(space.CreateHandle(handle));
            change.SetShape(shaped, entry);
        }

        public string Write(GdlSpace<TPosition> space) =>
            $"{Name}({string.Join(", ", Handles.Select(space.Write))})";
    }
}
