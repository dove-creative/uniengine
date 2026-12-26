using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Draws the road to one that is there already, where it ends.
    internal class JointWork : NormalWork
    {
        public override bool CheckCondition(object input) => Manipulator.IsOnRoad;

        public override OperationInfo Update(object input)
        {
            var result = base.Update(input);
            if (!result.IsSuccess) return result;
            if (Brush.Creator.AnchorNode != null) Brush.Creator.Cancel();

            return Success(TdlClick.Joined);
        }
    }
}
