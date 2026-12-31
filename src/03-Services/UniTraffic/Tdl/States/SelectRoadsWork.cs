using System;
using System.Collections.Generic;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Selects the road or the Junction that is clicked, or drags a rectangle over the ground. In the end the roads in it are selected,
    // or taken away while IsDeleting is on. Before that they are only found, so that everybody can see which ones it
    // would be.
    internal class SelectRoadsWork : TdlWork
    {
        // Front
        public bool IsDragged { get; private set; }
        public IReadOnlyList<ColliderHandle> Found { get; private set; } = Array.Empty<ColliderHandle>();

        // Internal
        private RoadSelector Selector => Manipulator.Selector;
        private bool _isHeld;


        // Content
        public override void Start(object input)
        {
            base.Start(input);
            (Selector.Start, Selector.End) = (Manipulator.Position, Manipulator.Position);
            _isHeld = false;
        }

        public override OperationInfo Update(object input)
        {
            if (input is TdlSignal.Click && !_isHeld)
            {
                var isChanging = Manipulator.ChangesSelected;
                Manipulator.Select(Manipulator.ThingThere, Manipulator.SelectType);
                return Success(isChanging ? TdlClick.Selected : TdlClick.None);
            }

            if (input is TdlSignal.Press)
            {
                // The one of another button takes nothing.
                var isFirst = !_isHeld;
                _isHeld = true;
                return Running(isFirst);
            }

            if (input is TdlSignal.Drag) Drag();
            if (!(input is TdlSignal.Release)) return Running(input);
            if (!IsDragged) return Success(ManipulatorResult.Clicked);

            if (!Manipulator.IsDeleting)
            {
                Manipulator.SelectArea();
                return Success(ManipulatorResult.Dragged);
            }

            // A text can have come since the last drag.
            Found = Selector.Select();
            var roads = Manipulator.FindRoads(Found);
            return roads.Count == 0 || Manipulator.TryDrop(roads, Array.Empty<Junction>())
                ? Success(ManipulatorResult.Dragged) : Failure(ManipulatorResult.Canceled);
        }

        private void Drag()
        {
            Selector.End = Manipulator.Position;
            IsDragged |= (Selector.End - Selector.Start).Length() > Manipulator.Mover.DragDistance;
            if (IsDragged) Found = Selector.Select();
        }

        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            (IsDragged, Found) = (false, Array.Empty<ColliderHandle>());
        }
    }
}
