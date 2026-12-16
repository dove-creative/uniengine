using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Simplex;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Simplex;

namespace BlackThunder.UniEngine.Mep
{
    // Finds the parts of a Model by where they are. Every Vertex, Edge, and Face is a collider of its own. A kind of
    // part is registered when it is searched for the first time. From then on edits only leave a note of what they
    // changed, and the next search for that kind catches up with it.
    internal class PartSpace : IDisposable
    {
        // Internal
        private readonly Model _model;
        private readonly CollisionAgency3DSimplex _agency = new();
        private readonly CollisionSpace3D _space = new();
        private readonly Dictionary<PolyPart, (ColliderObject3DSimplex Source, ColliderHandle<Vector3> Handle)>
            _colliders = new();
        private readonly Dictionary<Type, HashSet<PolyPart>> _changes = new();


        // Content --------------------
        // Construction
        public PartSpace(Model model)
        {
            _model = model;
            _space.Connect(_agency);
        }

        // Follow
        public void Follow(Element element)
        {
            foreach (var part in element.Polys.SelectMany(poly => poly.Parts)) Follow(part);
        }

        /// <summary>
        /// Takes note of a part that is new, has changed, or was disposed.
        /// </summary>
        public void Follow(MeshPart part)
        {
            if (!(part is PolyPart own)) return;

            if (part.IsDisposed)
            {
                if (_changes.TryGetValue(part.GetType(), out var changes)) changes.Remove(own);
                if (_colliders.Remove(own, out var collider)) Release(collider.Source, collider.Handle);
                return;
            }

            Note(own);
            if (!(part is Vertex vertex)) return;

            foreach (var edge in vertex.EdgeList)
            {
                Note(edge);
                if (edge.Forward != null) Note(edge.Forward);
                if (edge.Backward != null) Note(edge.Backward);
            }

            void Note(PolyPart each)
            {
                if (_changes.TryGetValue(each.GetType(), out var changes)) changes.Add(each);
            }
        }

        private void CatchUp<T>() where T : PolyPart
        {
            if (!_changes.TryGetValue(typeof(T), out var changes))
            {
                changes = new HashSet<PolyPart>(
                    _model.Elements.SelectMany(element => element.Polys).SelectMany(poly => poly.Parts).OfType<T>());
                _changes.Add(typeof(T), changes);
            }

            foreach (var part in changes)
            {
                var shape = GetShape(part);
                if (_colliders.TryGetValue(part, out var collider)) collider.Source.Shape = shape;
                else _colliders.Add(part, Register(part, shape));
            }

            changes.Clear();
        }

        private static Simplex3D GetShape(PolyPart part) => part switch
        {
            Vertex vertex => new Simplex3D(vertex.Position),
            Edge edge => new Simplex3D(edge.From.Position, edge.To.Position),
            Face { VertexArray: var corners } =>
                new Simplex3D(corners[0].Position, corners[1].Position, corners[2].Position),
            _ => throw new ArgumentException("The part has no shape of its own.", nameof(part)),
        };

        // Every kind has its own layer. Only Faces have an area, so nothing else meets.
        private (ColliderObject3DSimplex, ColliderHandle<Vector3>) Register(PolyPart part, Simplex3D shape)
        {
            var source = _agency.CreateSimplexCollider(shape);
            var layer = GetLayer(part.GetType());
            return (source, _space.BindCollider(source, part, null, layer, layer));
        }

        private static void Release(ColliderObject3DSimplex source, ColliderHandle<Vector3> handle)
        {
            handle.Dispose();
            source.Dispose();
        }

        private static uint GetLayer(Type type) => type == typeof(Vertex) ? 1U : type == typeof(Edge) ? 2U : 4U;

        // Search
        public T[] Find<T>(Vector3 position, float radius) where T : PolyPart
        {
            CatchUp<T>();

            return _space.OverlapSphere(position, radius, new SpatialQueryFilter(GetLayer(typeof(T))))
                .Select(handle => (T)handle.Subject)
                .OrderBy(part => _colliders[part].Source.Shape.GetDistance(position))
                .ToArray();
        }

        public FaceCollision[] FindCollisions(IEnumerable<Face> faces, Predicate<Face> isWanted)
        {
            CatchUp<Face>();

            // Nothing moves by itself here, so the step can have any length.
            _space.Update(1f);
            var collisions = new List<FaceCollision>();
            var seen = new HashSet<Face>();

            foreach (var face in faces)
            {
                seen.Add(face);

                foreach (var info in _colliders[face].Handle.Collisions)
                {
                    var other = (Face)info.Subject;
                    if (seen.Contains(other) || !isWanted(other)) continue;

                    var (from, to) = (info.ContactPoints[0].Position, info.ContactPoints[1].Position);
                    collisions.Add(new FaceCollision(face, other, from, to));
                }
            }

            return collisions.ToArray();
        }

        // Lifetime
        public void Dispose()
        {
            _space.Dispose();
            _agency.Dispose();
        }
    }
}
