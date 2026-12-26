using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Gives a gesture to the Mover, until it has ended. What it does during a drag are states of its own.
    internal class MoveWork : TdlWork
    {
        public override OperationInfo Update(object input)
        {
            var mover = Manipulator.Mover;
            if (input is TdlSignal.Press)
            {
                // The press of another button takes nothing, and what was held stays.
                var isHeld = mover.Press(Manipulator.Position, Manipulator.Held);
                return mover.State != ManipulatorState.Idle ? Running(isHeld) : Failure(isHeld);
            }

            if (input is TdlSignal.Release) return Success(mover.Release());
            if (input is TdlSignal.Drag) mover.Move(Manipulator.Position);
            // What is held can be gone.
            return mover.State != ManipulatorState.Idle ? Running(input) : Failure(input);
        }

        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            Manipulator.Mover.Cancel();
        }
    }
}
