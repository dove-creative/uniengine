using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Bends a road, by a handle of its curve or by the Spine itself, which stays under the pointer then. A straight one
    // becomes quadratic. The road follows as far as it fits, and gets its text in the end.
    internal class ModifySpineWork : TdlWork
    {
        // Front
        public Avenue Road { get; private set; }
        // How it lay before.
        public RoadShape Before { get; private set; }
        // How it would lie where the pointer is, and the handle that is dragged for that.
        public RoadShape Shape { get; private set; }
        public int Index { get; private set; }

        // Internal
        // Near an end, the handle would have to go very far.
        private const float LeastRate = 0.2f;
        // The last one that did fit. Null as long as there was none.
        private RoadShape _last;
        // Of the handle at first, and of what is taken compared to that.
        private Vector2 _place;
        private float _weight;
        private Vector2 _start;
        private bool _isHeld;
        private bool _isDragged;


        // Content
        public override bool CheckCondition(object input) => input is TdlSignal.Press
            && (Manipulator.Handle == TdlHandle.Bend || Manipulator.IsBending && Manipulator.HeldRoad != null);

        public override void Start(object input)
        {
            base.Start(input);
            var road = Manipulator.Pointed is { Kind: TdlHandle.Bend } handle
                ? Manipulator.Editor.Network.FindRoad(handle.Avenue) : Manipulator.HeldRoad;
            (Road, Shape, Before, _last) = (road.Avenue, road.Line.Shape, road.Line.Shape, null);
            (Index, _place, _weight) = Manipulator.Pointed is { Kind: TdlHandle.Bend, Index: var index }
                ? (index, Before.Handles[index], 1f)
                : Before.FindHandle(
                    Math.Clamp(Before.FindRate(Manipulator.Held.Position), LeastRate, 1f - LeastRate));
            (_start, _isHeld, _isDragged) = (Manipulator.Position, false, false);
        }

        public override OperationInfo Update(object input)
        {
            // A text or an Undo can have taken it away, or bent it.
            var road = Manipulator.Editor.Network.FindRoad(Road);
            var expected = Manipulator.Preview.IsShown ? _last : Before;
            if (road?.Line.Shape.IsSame(expected) != true) return Failure(ManipulatorResult.Canceled);
            if (input is TdlSignal.Press)
            {
                // The one of another button takes nothing.
                var isFirst = !_isHeld;
                _isHeld = true;
                return Running(isFirst);
            }

            if (input is TdlSignal.Drag) Drag(road);
            if (!(input is TdlSignal.Release)) return Running(input);
            if (Shape.IsSame(Before)) return Success(ManipulatorResult.Clicked);

            // It stays where it did fit. When that was nowhere, the text says why.
            var shape = _last?.IsSame(Before) == false ? _last : Shape;
            var (name, place) = (
                Manipulator.Editor.GetName(road.Line), Manipulator.Editor.Space.Write(shape.Handles[Index]));
            return Manipulator.TryRun(Before.IsStraight
                ? $"APPLY {TdlSpace.Quadratic}({place}) TO {name}" : $"MOVE {name}.handles[{Index}] TO {place}")
                ? Success(ManipulatorResult.Dragged) : Failure(ManipulatorResult.Canceled);
        }

        private void Drag(BrushRoad road)
        {
            var way = Manipulator.Position - _start;
            _isDragged |= way.Length() > Manipulator.Mover.DragDistance;
            if (!_isDragged) return;

            var handle = _place + way / _weight;
            Shape = Before.Bend(Index, Manipulator.Mover.Snap?.Invoke(handle) ?? handle);
            if (Manipulator.Preview.TryBend(road, Shape)) _last = Shape;
        }

        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            (Road, Shape, Before, _last) = (null, null, null, null);
            Manipulator.Preview.PutBack();
        }
    }
}
