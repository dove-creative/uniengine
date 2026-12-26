using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Gives a road one lane more, outside of the others.
    internal class AddLaneWork : TdlWork
    {
        public override bool CheckCondition(object input) =>
            input is TdlSignal.Click && !Manipulator.TakesAway && Manipulator.Handle == TdlHandle.NewLane;

        public override OperationInfo Update(object input)
        {
            if (Manipulator.Change is not { } change)
            {
                Manipulator.Refusal = $"A road gets no more than {Manipulator.MostLanes} lanes.";
                return Failure(TdlClick.Refused);
            }

            return Manipulator.TryApply(change.Road, change.Template)
                ? Success(TdlClick.Added) : Failure(TdlClick.Refused);
        }
    }
}
