using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Drags the edge of a shoulder. The road only follows in the end, so nothing has to be put back before.
    internal class ModifyShoulderWork : TdlWork
    {
        // Front
        public Avenue Road { get; private set; }
        // How wide both shoulders would be.
        public float Width { get; private set; }

        // Internal
        private bool _isRight;
        // From the Spine to the pointer when the edge was taken, to that side.
        private float _start;
        private bool _isHeld;


        // Content
        public override bool CheckCondition(object input) =>
            input is TdlSignal.Press && Manipulator.Handle == TdlHandle.Shoulder;

        public override void Start(object input)
        {
            base.Start(input);
            var handle = Manipulator.Pointed;
            (Road, _isRight, Width) = (handle.Avenue, handle.IsRight, handle.Avenue.Shoulder);
            (_start, _isHeld) = (Measure(), false);
        }

        public override OperationInfo Update(object input)
        {
            // A text or an Undo can have taken it away.
            if (!Manipulator.Editor.Network.Has(Road)) return Failure(ManipulatorResult.Canceled);
            if (input is TdlSignal.Press)
            {
                // The one of another button takes nothing.
                var isFirst = !_isHeld;
                _isHeld = true;
                return Running(isFirst);
            }

            if (input is TdlSignal.Drag)
            {
                var (step, way) = (Manipulator.ShoulderStep, Measure() - _start);
                if (step > 0f) way = MathF.Round(way / step) * step;
                Width = Math.Clamp(Road.Shoulder + way, 0f, Math.Max(Manipulator.MostShoulder, Road.Shoulder));
            }

            if (!(input is TdlSignal.Release)) return Running(input);
            if (Width == Road.Shoulder) return Success(ManipulatorResult.Clicked);
            return Manipulator.Change is { } change && Manipulator.TryApply(change.Road, change.Template)
                ? Success(ManipulatorResult.Dragged) : Failure(ManipulatorResult.Canceled);
        }

        private float Measure()
        {
            var way = Road.Spine.GetDirection(0f);
            var side = Vector2.Dot(
                Manipulator.Position - Road.Spine.GetPosition((0f, 0f)), new Vector2(way.Y, -way.X));
            return _isRight ? side : -side;
        }

        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            Road = null;
        }
    }
}
