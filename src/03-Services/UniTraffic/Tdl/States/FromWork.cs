using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Where a road is drawn from. Which of them it is depends on what the click has taken hold of, and all of them go
    // on with Create.
    internal class FromWork : TdlWork
    {
        private readonly TdlHandle _handle;


        public FromWork(TdlHandle handle) => _handle = handle;

        public override bool CheckCondition(object input) =>
            input is TdlSignal.Click && Manipulator.Handle == _handle && Manipulator.CanClick;

        // Lanes that a text has taken away would be selected again as soon as an Undo brings them back.
        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            Brush.Lanes = null;
        }
    }
}
