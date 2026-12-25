using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Gives the gestures to the Mover. What it does during a drag are states of its own.
    internal class MoveWork : TdlWork
    {
        public override OperationInfo Update(object input)
        {
            var mover = Manipulator.Mover;
            if (input is TdlSignal.Press) return Running(mover.Press(Manipulator.Position, Manipulator.Held));
            if (input is TdlSignal.Release) return Running(mover.Release());
            if (input is TdlSignal.Drag) mover.Move(Manipulator.Position);

            return Running(input);
        }

        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            Manipulator.Mover.Cancel();
        }
    }
}
