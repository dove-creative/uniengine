using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Takes away the road or the Junction that is clicked.
    internal class DeleteWork : TdlWork
    {
        public override OperationInfo Update(object input)
        {
            var text = Manipulator.Marked is Junction junction ? Write(junction) : Write((Avenue)Manipulator.Marked);
            return Manipulator.TryRun(text) ? Success(TdlClick.Dropped) : Failure(TdlClick.Refused);
        }

        // A Junction goes alone, and its roads end where it has begun.
        private string Write(Junction junction)
        {
            var editor = Manipulator.Editor;
            return $"SINGLE DROP {string.Join(", ", editor.FindPoints(junction).Select(editor.GetName))}";
        }

        // A road goes with the points that no other line needs. Those that have branched off it stay.
        private string Write(Avenue road)
        {
            var editor = Manipulator.Editor;
            var line = editor.Network.FindRoad(road).Line;
            var ends = new INode<Vector2>[] { line.From, line.To }
                .Where(point => point is not ISegmentPin { AnchorSegment: not RoadLine });
            var attached = editor.FindAttached(line);
            var things = ends.Concat(attached).Where(point => point.Segments.All(other => other == line))
                .Prepend<object>(line);
            var isSingle = attached.Any(point => point.Segments.Any());

            return $"{(isSingle ? "SINGLE " : "")}DROP {string.Join(", ", things.Select(editor.GetName))}";
        }
    }
}
