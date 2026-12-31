using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Takes away the road or the Junction that is clicked, or all that is selected.
    internal class DeleteWork : TdlWork
    {
        public override OperationInfo Update(object input)
        {
            var isDone = input is TdlSignal.Drop
                ? Manipulator.TryDrop(Manipulator.Selected, Manipulator.SelectedJunctions)
                : Manipulator.TryDrop(Manipulator.MarkedRoads, Manipulator.MarkedJunctions);
            return isDone ? Success(TdlClick.Dropped) : Failure(TdlClick.Refused);
        }
    }
}
