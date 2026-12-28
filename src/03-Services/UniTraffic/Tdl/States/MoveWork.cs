using System;
using System.Linq;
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
                if (mover.State == ManipulatorState.Idle) mover.Select(FindTogether());
                // The press of another button takes nothing, and what was held stays.
                var isHeld = mover.Press(Manipulator.Position, Manipulator.Held);
                return mover.State != ManipulatorState.Idle ? Running(isHeld) : Failure(isHeld);
            }

            if (input is TdlSignal.Release) return Success(mover.Release());
            if (input is TdlSignal.Drag)
            {
                mover.Move(Manipulator.Position);
                // Another road than the selected ones goes alone, and is the selected one from then on.
                if (Manipulator.Mode == TdlMode.Selection && mover.State == ManipulatorState.Dragging
                    && !Manipulator.HoldsSelected) Manipulator.Select(Manipulator.HeldRoad.Avenue);
            }

            // What is held can be gone.
            return mover.State != ManipulatorState.Idle ? Running(input) : Failure(input);
        }

        // A selected road takes all others along that are selected.
        private object[] FindTogether() => Manipulator.HoldsSelected
            ? Manipulator.Selected.Select(road => (object)Manipulator.Editor.Network.FindRoad(road).Line).ToArray()
            : Array.Empty<object>();

        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            Manipulator.Mover.Cancel();
        }
    }
}
