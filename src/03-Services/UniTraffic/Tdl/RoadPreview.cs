using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.UniTraffic
{
    // Lets a road be bent or widened already while that is only dragged. There is no text for it yet, so everything is
    // as before again when one comes, or when the drag has ended.
    internal class RoadPreview : IDisposable
    {
        // Front
        public bool IsShown => _putBack != null;

        // Internal
        private readonly TdlEditor _editor;
        private Action _putBack;
        // What bends the road meanwhile.
        private ShaperEntry<Vector2> _entry;


        // Content --------------------
        // Construction
        public RoadPreview(TdlEditor editor)
        {
            _editor = editor;
            _editor.Preparing += PutBack;
        }

        // Changes --------------------
        // Both return false when it does not fit, and leave the road as it is then. The text says why.
        public bool TryBend(BrushRoad road, RoadShape shape)
        {
            if (IsLocked(road) || !_editor.Network.CanBend(road, shape)) return false;

            var (line, last) = (road.Line, _entry);
            if (!IsShown)
            {
                var (before, entry) = (line.Shape, line.ShaperEntry);
                _putBack = () =>
                {
                    // Someone else can have ended the road, or its line as well.
                    if (IsThere(road)) _editor.Announce(_editor.Network.Bend(road, before, entry));
                    else if (!line.IsDisposed) line.ShaperEntry = entry;
                };
            }

            _entry = shape.CreateEntry();
            try { _editor.Announce(_editor.Network.Bend(road, shape, _entry)); }
            finally { End(last); }

            return true;
        }

        public bool TryWiden(BrushRoad road, float shoulder)
        {
            var template = road.Line.GetTemplate().WithShoulder(shoulder);
            if (IsLocked(road) || !_editor.Network.CanApply(road, template)) return false;

            if (!IsShown)
            {
                var before = road.Avenue.Shoulder;
                _putBack = () =>
                {
                    if (IsThere(road)) _editor.Announce(_editor.Network.Widen(road, before));
                };
            }

            _editor.Announce(_editor.Network.Widen(road, shoulder));
            return true;
        }

        private bool IsThere(BrushRoad road) => _editor.Network.Has(road.Avenue);

        // Only a text can tell what of it still goes.
        private static bool IsLocked(BrushRoad road) => new object[] { road.Line, road.Line.From, road.Line.To }
            .Concat(road.Line.ShaperEntry?.Handles ?? Enumerable.Empty<object>())
            .Any(each => each is IGeoLockable { IsLocked: true });

        // Ending --------------------
        public void PutBack()
        {
            if (!IsShown) return;
            var (putBack, entry) = (_putBack, _entry);
            (_putBack, _entry) = (null, null);

            try { putBack(); }
            finally { End(entry); }
        }

        private static void End(ShaperEntry<Vector2> entry)
        {
            foreach (var handle in entry?.Handles.ToArray() ?? Array.Empty<ControlHandle<Vector2>>()) handle.Dispose();
        }

        public void Dispose()
        {
            _editor.Preparing -= PutBack;
            PutBack();
        }
    }
}
