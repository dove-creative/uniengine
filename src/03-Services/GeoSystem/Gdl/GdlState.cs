using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.Gdl
{
    // How an object was at some time, as far as sentences can change it. It is put back in steps, each of them for all
    // objects before the next one, so that nothing is connected with what is not there any more or not yet.
    internal class GdlState<TPosition>
    {
        // Internal --------------------
        private readonly object _target;

        // Lines
        private readonly INavNode _from;
        private readonly INavNode _to;
        private readonly ShaperEntry<TPosition> _entry;

        // Points and handles
        private readonly INavSegment[] _segments;
        private readonly TPosition _position;
        private readonly Geometry.IReadOnlySegment _anchor;
        private readonly Location _location;


        // Content --------------------
        // Construction
        public GdlState(object target)
        {
            _target = target;
            if (target is NavSegment line) (_from, _to) = (line.From, line.To);
            if (target is IShapedSegment<TPosition> shaped) _entry = shaped.ShaperEntry;
            if (target is NavNode node) _segments = node.Segments.ToArray();
            if (target is IMovable<TPosition> movable) _position = movable.Position;
            if (target is ISegmentPin pin) (_anchor, _location) = (pin.AnchorSegment, pin.Location);
        }

        // Query
        // Whether the object is still connected like this and can be changed. A point must not have got more lines
        // either when it is about to go.
        public bool HoldsStill(bool isGoing)
        {
            if (_target is ILifecycleSubject { IsDisposed: true } || GeoLock.IsLocked(_target)) return false;

            return (_target is not NavSegment line || (line.From == _from && line.To == _to))
                && (_target is not ISegmentPin pin || pin.AnchorSegment == _anchor)
                && (!isGoing || _target is not NavNode node || node.Segments.SequenceEqual(_segments));
        }

        // Steps --------------------
        public void Disconnect()
        {
            if (_target is not NavSegment line) return;
            if (line.From != _from) line.DisconnectNode(ConnectionSide.From);
            if (line.To != _to) line.DisconnectNode(ConnectionSide.To);
        }

        // Puts back what has become different by the given state. Whatever else is different now was changed by someone
        // else since then, and stays. Without the state everything is put back.
        public void Restore(GdlState<TPosition> after)
        {
            after ??= new GdlState<TPosition>(_target);
            if (_target is IShapedSegment<TPosition> line && after._entry != _entry) line.ShaperEntry = _entry;
            if (_target is IMovable<TPosition> movable
                && !EqualityComparer<TPosition>.Default.Equals(after._position, _position))
                movable.Position = _position;
            if (_target is ISegmentPin pin && (after._anchor != _anchor || after._location != _location))
                pin.Connect(_anchor, _location);
        }

        public void Connect()
        {
            if (_target is not NavSegment line) return;
            if (line.From != _from) line.ConnectNode(ConnectionSide.From, _from);
            if (line.To != _to) line.ConnectNode(ConnectionSide.To, _to);
        }

        public void Sort()
        {
            if (_target is not NavNode node || node.Segments.SequenceEqual(_segments)) return;
            node.SortSegments(segment =>
            {
                var index = Array.IndexOf(_segments, segment);
                return index < 0 ? int.MaxValue : index;
            });
        }
    }
}
