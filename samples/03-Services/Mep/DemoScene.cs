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
            Frame = new WindowFrame(Wall.Window);
            Watch();
            AddRing(Frame.GetRail(Wall.Window.Edges[3]), 0.5f);
        }

        private void Load(SceneData data)
        {
            _model?.Dispose();
            _rings.Clear();

            _model = new Model();
            Wall = new Wall(_model, data.Wall);
            Frame = new WindowFrame(Wall.Window, data.Frame);
            Watch();
            foreach (var ring in data.Rings) Attach(new Ring(Frame.Element.Edges[ring.Edge], ring.Rate));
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

        public bool TryAddPoint(Edge edge, float rate) => TryEdit(() => Wall.AddPoint(edge, rate));
        public bool TryRemovePoint(Vertex vertex) => TryEdit(() => Wall.RemovePoint(vertex));

        // Returns how far the window, or a side or a point of it, has really moved.
        public Vector3 Move(MeshPart part, Vector3 offset)
        {
            var vertices = part switch
            {
                Vertex vertex => new[] { vertex },
                Edge edge => new[] { edge.From, edge.To },
                _ => ((Poly)part).Vertices.ToArray(),
            };
            var positions = vertices.Select(vertex => vertex.Position).ToArray();
            var limit = new Vector3(Width - Border, Height - Border, 0f);
            offset = Vector3.Max(offset, new Vector3(Border, Border, 0f) - positions.Aggregate(Vector3.Min));
            offset = Vector3.Min(offset, limit - positions.Aggregate(Vector3.Max));

            ClearReports();
            Place(offset);
            if (TryWrite()) return offset;

            Place(Vector3.Zero);
            return Vector3.Zero;

            void Place(Vector3 distance)
            {
                using (Wall.Element.Edit())
                    for (int i = 0; i < vertices.Length; i++) vertices[i].Position = positions[i] + distance;
            }
        }

        // Goes back to the state before when the wall or the frame has no room for the edit.
        private bool TryEdit(Action edit)
        {
            var before = Save();
            ClearReports();
            edit();
            if (TryWrite()) return true;

            Load(before);
            return false;
        }

        private bool TryWrite()
        {
            // A window that was turned over faces into the wall.
            var mesh = new MeshBuffer();
            if (Wall.Window.Normal.Z >= 0f || !_model.TryWriteTo(mesh)) return false;

            Mesh = mesh;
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
