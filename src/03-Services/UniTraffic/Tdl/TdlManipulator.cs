using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Selects and moves the points and roads of an editor. While a single point is dragged, its roads already follow,
    /// and it only goes where they fit. All of the way is one sentence in the end, and nothing is left of it when the
    /// drag is canceled. A road, or several things together, move when the drag has ended.
    /// </summary>
    public class TdlManipulator : GdlManipulator<Vector2>
    {
        // Internal
        private readonly TdlEditor _editor;
        // The one that is dragged, unless it cannot move before the drag has ended.
        private Node _point;
        // Where it belongs as long as no sentence has moved it. Null while it is there.
        private Vector2? _place;


        // Content --------------------
        // Construction
        public TdlManipulator(TdlEditor editor) : base(editor)
        {
            _editor = editor;
            // A text finds the roads as the one before it has left them, also when it comes during a drag.
            _editor.Preparing += PutBack;
        }

        // Dragging
        protected override void BeginDrag()
        {
            base.BeginDrag();
            // A locked one is refused in the end.
            _point = Dragged.Count == 1 && Dragged.First() is Node { IsLocked: false } point ? point : null;
        }

        protected override void Drag()
        {
            base.Drag();
            if (_point == null) return;

            _place ??= _point.Position;
            if (_editor.Network.HasRoadAt(_point)) _editor.TryMove(_point, Target);
            else _point.Position = Target;
            Target = _point.Position;
        }

        protected override void TakeBack()
        {
            try { PutBack(); }
            finally { base.TakeBack(); }
        }

        private void PutBack()
        {
            if (_place is not { } place) return;
            _place = null;

            if (!_point.IsDisposed) _editor.PutBack(_point, place);
        }

        // Lifetime
        public override void Dispose()
        {
            if (IsDisposed) return;

            try { base.Dispose(); }
            finally
            {
                if (IsDisposed) _editor.Preparing -= PutBack;
            }
        }
    }
}
