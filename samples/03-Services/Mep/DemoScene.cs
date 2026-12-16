using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniEngine.Samples.Mep
{
    internal record SceneData(WallData Wall, FrameData Frame, RingData[] Rings);

    // The wall, its window frame, and the rings on the frame. Only the wall is edited; the rest follows.
    internal class DemoScene : IDisposable
    {
        // Front --------------------
        // Layers, which exist only during an edit
        public const float Width = 4f;
        public const float Height = 3f;
        public bool IsEditing => _model != null;
        public Wall Wall { get; private set; }
        public WindowFrame Frame { get; private set; }
        public IReadOnlyList<Ring> Rings => _rings;

        // Result, which stays after the edit
        public MeshBuffer Mesh { get; private set; }

        // Reports of the last edit
        public int WallReports { get; private set; }
        public int FrameReports { get; private set; }
        public int MovedRings => _movedRings.Count;

        // Internal
        private const float Border = 0.15f;
        private readonly List<Ring> _rings = new();
        private readonly HashSet<Ring> _movedRings = new();
        private Model _model;
        private SceneData _saved;


        // Content --------------------
        // Construction
        public DemoScene()
        {
            _model = new Model();
            Wall = new Wall(_model, Width, Height, 0.3f, 0.8f);
            Frame = new WindowFrame(Wall.Sides);
            Watch();
            AddRing(Frame.GetRail(Wall.Sides[3].Edges[0]), 0.5f);
        }

        private void Load(SceneData data)
        {
            _model?.Dispose();
            _rings.Clear();

            _model = new Model();
            Wall = new Wall(_model, data.Wall);
            Frame = new WindowFrame(Wall.Sides, data.Frame);
            Watch();
            foreach (var ring in data.Rings)
                Attach(new Ring(Frame.Element.Polys[0].Edges[ring.Edge], ring.Rate));
            TryWrite();
        }

        public SceneData Save() => new(Wall.Save(), Frame.Save(), _rings.Select(ring => ring.Save()).ToArray());

        private void Watch()
        {
            Wall.Element.EventHub.Updated += _ => WallReports++;
            Frame.Element.EventHub.Updated += _ => FrameReports++;
        }

        private void Attach(Ring ring)
        {
            _rings.Add(ring);
            ring.Element.EventHub.Updated += _ => _movedRings.Add(ring);
            ring.Element.EventHub.Connect(this).OnDisposing(() => _rings.Remove(ring));
        }

        // Editing
        public void FinishEditing()
        {
            _saved = Save();
            Dispose();
        }

        public void ResumeEditing() => Load(_saved);

        public void AddRing(Edge edge, float rate)
        {
            ClearReports();
            Attach(new Ring(edge, rate));
            TryWrite();
        }

        public bool TryAddPoint(Edge edge, float rate) => TryEdit(() => Wall.TryAddPoint(edge, rate));
        public bool TryRemovePoint(Vertex vertex) => TryEdit(() => Wall.TryRemovePoint(vertex));

        // Returns how far the points of the window have really moved.
        public Vector3 Move(IReadOnlyList<Vertex> vertices, Vector3 offset)
        {
            var positions = vertices.Select(vertex => vertex.Position).ToArray();
            var limit = new Vector3(Width - Border, Height - Border, 0f);
            offset = Vector3.Max(offset, new Vector3(Border, Border, 0f) - positions.Aggregate(Vector3.Min));
            offset = Vector3.Min(offset, limit - positions.Aggregate(Vector3.Max));

            ClearReports();
            var restore = Wall.RememberFront();
            if (!Wall.TryPlace(vertices, positions.Select(position => position + offset).ToArray()))
                return Vector3.Zero;
            if (TryWrite()) return offset;

            restore();
            return Vector3.Zero;
        }

        // Goes back to the state before when the wall or the frame has no room for the edit.
        private bool TryEdit(Func<bool> edit)
        {
            var before = Save();
            ClearReports();
            if (edit() && TryWrite()) return true;

            Load(before);
            return false;
        }

        private bool TryWrite()
        {
            if (!Frame.HasRoom) return false;

            Mesh = new MeshBuffer();
            _model.WriteTo(Mesh);
            return true;
        }

        private void ClearReports()
        {
            (WallReports, FrameReports) = (0, 0);
            _movedRings.Clear();
        }

        // The window takes the frame with it, and the frame the rings.
        public void Dispose()
        {
            _model?.Dispose();
            (_model, Wall, Frame) = (null, null, null);
            ClearReports();
        }
    }
}
