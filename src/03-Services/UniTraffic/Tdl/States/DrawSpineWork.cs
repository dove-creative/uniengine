using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Finds the two ends of the Spine of the next road. It starts where the last one has ended, at the selected lanes,
    // or else at a first point that is put here. It fails when the start is gone, such as after an Undo.
    internal class DrawSpineWork : TdlWork
    {
        // Internal
        private bool HasStart => Brush.Lanes != null || Brush.Creator.AnchorNode != null;
        private bool _hadStart;
        // The first point, and the number of sentences when it was put.
        private (INode<Vector2> Point, int Count) _first;


        // Content
        public override void Start(object input)
        {
            base.Start(input);
            _hadStart = HasStart;
        }

        public override OperationInfo Update(object input)
        {
            if (_hadStart && !HasStart)
            {
                // Create comes back here, and would only do so with the next signal otherwise.
                Manipulator.Root.ReframeOption = ReframeOption.Update;
                return Failure(input);
            }

            if (!(input is TdlSignal.Click)) return Running(input);
            if (!Brush.CanDraw) return Running(TdlClick.Refused);
            if (HasStart) return Success(input);

            if (!Brush.Creator.TryConfirm(out var creation)) return Running(TdlClick.Refused);
            _hadStart = true;
            _first = creation.IsNewNode ? (creation.Node, Manipulator.Editor.Sentences.Count) : default;

            return Running(TdlClick.Started);
        }

        // A first point that nothing came of is taken back, as if nobody had clicked. Its text is the last one then.
        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            if (reason == DetailedOperationStatus.Success || reason == DetailedOperationStatus.Failure) return;

            var editor = Manipulator.Editor;
            var (point, count) = _first;
            _first = default;
            if (point != null && point == Brush.Creator.AnchorNode && !editor.IsDisposed
                && editor.Sentences.Count == count) editor.Undo();
        }
    }
}
