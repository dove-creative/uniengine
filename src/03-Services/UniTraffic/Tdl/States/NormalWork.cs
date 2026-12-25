using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Draws the road, and the next one goes on from its end.
    internal class NormalWork : TdlWork
    {
        public override OperationInfo Update(object input) =>
            Brush.Creator.TryConfirm(out _) ? Success(TdlClick.Drawn) : Failure(TdlClick.Refused);
    }
}
