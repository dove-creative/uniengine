using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Takes one lane away. The others stay where they are, and a gap between two of them is hatched, or they close up.
    internal class DeleteLaneWork : TdlWork
    {
        private readonly bool _isClosing;


        // Content
        public DeleteLaneWork(bool isClosing) => _isClosing = isClosing;

        public override bool CheckCondition(object input) =>
            input is TdlSignal.Click && Manipulator.Marked is Lane && Manipulator.IsClosing == _isClosing;

        public override OperationInfo Update(object input) =>
            Manipulator.Change is { } change && Manipulator.TryApply(change.Road, change.Template)
                ? Success(TdlClick.Dropped) : Failure(TdlClick.Refused);
    }
}
