using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Drags the edge of a shoulder. The road follows as far as it fits, and gets its text in the end.
    internal class ModifyShoulderWork : TdlWork
    {
        // Front
        public Avenue Road { get; private set; }
        // How wide both shoulders would be where the pointer is.
        public float Width { get; private set; }

        // Internal
        private float _before;
        // The last width that did fit.
        private float _last;
        // A place on the Spine, and the way from there to that side. The road starts somewhere else as it gets wider.
        private (Vector2 Place, Vector2 Way) _axis;
        // From the Spine to the pointer when the edge was taken.
        private float _start;
        private bool _isHeld;


        // Content
        public override bool CheckCondition(object input) =>
            input is TdlSignal.Press && Manipulator.Handle == TdlHandle.Shoulder;

        public override void Start(object input)
        {
            base.Start(input);
            var handle = Manipulator.Pointed;
            Road = handle.Avenue;
            (Width, _before, _last) = (Road.Shoulder, Road.Shoulder, Road.Shoulder);
            var way = Road.Spine.GetDirection(0f);
            _axis = (Road.Spine.GetPosition((0f, 0f)), new Vector2(way.Y, -way.X) * (handle.IsRight ? 1f : -1f));
            (_start, _isHeld) = (Measure(), false);
        }

        public override OperationInfo Update(object input)
        {
            // A text or an Undo can have taken it away.
            if (Manipulator.Editor.Network.FindRoad(Road) is not { } road)
                return Failure(ManipulatorResult.Canceled);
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
                Width = Math.Clamp(_before + way, 0f, Math.Max(Manipulator.MostShoulder, _before));
                if (Manipulator.Preview.TryWiden(road, Width)) _last = Width;
            }

            if (!(input is TdlSignal.Release)) return Running(input);
            if (Width == _before) return Success(ManipulatorResult.Clicked);
            // It stays where it did fit. When that was nowhere, the text says why.
            var width = _last != _before ? _last : Width;
            return Manipulator.TryApply(Road, road.Line.GetTemplate().WithShoulder(width))
                ? Success(ManipulatorResult.Dragged) : Failure(ManipulatorResult.Canceled);
        }

        private float Measure() => Vector2.Dot(Manipulator.Position - _axis.Place, _axis.Way);

        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            Road = null;
            Manipulator.Preview.PutBack();
        }
    }
}
