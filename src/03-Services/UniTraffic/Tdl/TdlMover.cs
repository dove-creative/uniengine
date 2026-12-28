using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Selects and moves the points and roads of an editor. While something is dragged, the roads already follow, and
    /// it only goes where all of them fit. All of the way is one sentence in the end, and nothing is left of it when
    /// the drag is canceled. What cannot move at all stays, and is refused when the drag has ended.
    /// </summary>
    public class TdlMover : GdlManipulator<Vector2>
    {
        // Front
        /// <summary>
        /// Whether what is dragged lies at the Target already. Otherwise it is one of those that cannot move.
        /// </summary>
        public bool IsFollowing => _places?.Count > 0;

        // Internal
        private readonly TdlEditor _editor;
        // Where the points and handles belong that are on their way, as long as no sentence has moved them. Null while
        // all of them are there.
        private Dictionary<object, Vector2> _places;
        // Nobody moves a road more exactly than this. The difference of two places on a grid is a little off it.
        private const int Digits = 4;
        // The last place where the roads did fit, and how far it was to there.
        private (Vector2 Target, Vector2 Way) _last;


        // Content --------------------
        // Construction
        public TdlMover(TdlEditor editor) : base(editor)
        {
            _editor = editor;
            // A text finds the roads as the one before it has left them, also when it comes during a drag.
            _editor.Preparing += PutBack;
        }

        // Dragging
        protected override void Drag()
        {
            base.Drag();
            // One that is alone goes to a place, wherever it is now.
            var single = Dragged.Count == 1 ? Dragged.First() as IPositioned<Vector2> : null;
            if (single == null)
            {
                Way = new Vector2(MathF.Round(Way.X, Digits), MathF.Round(Way.Y, Digits));
                Target = Origin + Way;
            }

            if (_places == null)
            {
                _places = FindMoving()?.ToDictionary(each => each, each => ((IPositioned<Vector2>)each).Position);
                _last = single != null ? (single.Position, single.Position - Origin) : (Origin, default);
            }

            if (_places == null || _places.Count == 0) return;
            if (_editor.TryMove(_places.ToDictionary(
                each => each.Key, each => single != null ? Target : each.Value + Way))) _last = (Target, Way);
            else (Target, Way) = _last;
        }

        protected override void TakeBack()
        {
            try { PutBack(); }
            finally { base.TakeBack(); }
        }

        private void PutBack()
        {
            if (_places is not { } places) return;
            _places = null;

            _editor.PutBack(places.Where(each => each.Key is not ILifecycleSubject { IsDisposed: true })
                .ToDictionary(each => each.Key, each => each.Value));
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
