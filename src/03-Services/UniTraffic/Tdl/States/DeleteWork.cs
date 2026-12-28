using System.Linq;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Takes away the road or the Junction that is clicked, or all roads that are selected.
    internal class DeleteWork : TdlWork
    {
        public override OperationInfo Update(object input)
        {
            var isDone = input is TdlSignal.Drop ? Manipulator.TryDrop(Manipulator.Selected)
                : Manipulator.Marked is Junction junction ? Manipulator.TryRun(Write(junction))
                : Manipulator.TryDrop(Manipulator.MarkedRoads);
            return isDone ? Success(TdlClick.Dropped) : Failure(TdlClick.Refused);
        }

        // A Junction goes alone, and its roads end where it has begun.
        private string Write(Junction junction)
        {
            var editor = Manipulator.Editor;
            return $"SINGLE DROP {string.Join(", ", editor.FindPoints(junction).Select(editor.GetName))}";
        }
    }
}
