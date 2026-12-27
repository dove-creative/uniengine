using System;
using System.Collections.Generic;
using System.Linq;
using U = UnityEngine;

namespace BlackThunder.UniEngine.DirectMapping.Unity
{
    /// <summary>
    /// The models of a place as one mesh. Each model has submeshes of its own, so each can have its own texture.
    /// </summary>
    internal class DirectMesh
    {
        // Front
        public U.Mesh Mesh { get; }

        // Internal
        // For each submesh, which of the models it comes from, and the material that it has in its file
        private readonly (int Model, U.Material Own)[] _slots;
        private readonly bool _isOwn;

        // A piece of a file: one submesh with the place where it lies
        private readonly struct Piece
        {
            public readonly int Model;
            public readonly U.Material Own;
            public readonly U.CombineInstance Instance;


            public Piece(int model, U.Material own, U.CombineInstance instance) =>
                (Model, Own, Instance) = (model, own, instance);
        }


        // Content
        /// <param name="models">Null stands for a model that was not found.</param>
        /// <param name="warn">Hears of meshes that cannot be used.</param>
        public DirectMesh(IReadOnlyList<U.GameObject> models, Action<string> warn)
        {
            var pieces = models.SelectMany(GetPieces).ToArray();
            if (IsOneMesh(pieces))
            {
                (Mesh, _slots) = (pieces[0].Instance.mesh, pieces.Select(each => (each.Model, each.Own)).ToArray());
                return;
            }

            var closed = pieces.Select(each => each.Instance.mesh).Where(mesh => !mesh.isReadable).Distinct();
            foreach (var mesh in closed.ToArray())
                warn($"Direct Mapping cannot use the mesh '{mesh.name}'. Turn on Read/Write for its file.");
            pieces = pieces.Where(each => each.Instance.mesh.isReadable).ToArray();
            if (pieces.Length == 0)
            {
                _slots = Array.Empty<(int, U.Material)>();
                return;
            }

            var groups = pieces.GroupBy(each => (each.Model, each.Own)).ToArray();
            var parts = groups.Select(group => Combine(group.Select(each => each.Instance), true)).ToArray();
            Mesh = Combine(parts.Select(part => new U.CombineInstance { mesh = part }), false);
            Mesh.name = string.Join(" + ", models.Where(model => model).Select(model => model.name));
            (_slots, _isOwn) = (groups.Select(group => group.Key).ToArray(), true);
            foreach (var part in parts) Destroy(part);
        }

        // A file that is one mesh, and lies just as it should, needs no copy.
        private static bool IsOneMesh(Piece[] pieces) =>
            pieces.Length > 0
            && pieces.All(each => each.Instance.mesh == pieces[0].Instance.mesh && each.Instance.transform.isIdentity)
            && pieces.Select(each => each.Instance.subMeshIndex)
                .SequenceEqual(Enumerable.Range(0, pieces[0].Instance.mesh.subMeshCount));

        // The axes and the scale of a file lie in the transforms above its meshes. Where the file itself was left does
        // not count.
        private static IEnumerable<Piece> GetPieces(U.GameObject model, int index)
        {
            if (!model) yield break;

            var origin = U.Matrix4x4.Translate(-model.transform.root.position);
            var far = GetFarRenderers(model);
            // Nothing in a prefab counts as active, so each object has to be asked itself.
            foreach (var filter in model.GetComponentsInChildren<U.MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !filter.TryGetComponent<U.MeshRenderer>(out var renderer) || !renderer.enabled) continue;
                if (far.Contains(renderer) || !IsOn(filter.transform, model.transform)) continue;

                var place = origin * filter.transform.localToWorldMatrix;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    yield return new Piece(index, i < materials.Length ? materials[i] : null, new U.CombineInstance
                    {
                        mesh = mesh,
                        subMeshIndex = i,
                        transform = place,
                    });
                }
            }
        }

        // A file with levels of its own has all of them in the same place. Only the nearest one with something in it
        // counts, and a path to a part stands for another one.
        private static HashSet<U.Renderer> GetFarRenderers(U.GameObject model)
        {
            var far = new HashSet<U.Renderer>();
            foreach (var group in model.GetComponentsInChildren<U.LODGroup>(true))
            {
                var levels = group.GetLODs().Select(each => each.renderers.Where(renderer => renderer).ToArray())
                    .Where(renderers => renderers.Length > 0).ToArray();
                if (levels.Length > 0) far.UnionWith(levels.Skip(1).SelectMany(each => each).Except(levels[0]));
            }

            return far;
        }

        private static bool IsOn(U.Transform part, U.Transform model)
        {
            for (var each = part; each != model; each = each.parent)
                if (!each.gameObject.activeSelf) return false;

            return true;
        }

        private static U.Mesh Combine(IEnumerable<U.CombineInstance> instances, bool isOneSubmesh)
        {
            var all = instances.ToArray();
            var mesh = new U.Mesh();
            if (all.Sum(each => (long)each.mesh.vertexCount) > ushort.MaxValue)
                mesh.indexFormat = U.Rendering.IndexFormat.UInt32;
            mesh.CombineMeshes(all, isOneSubmesh, isOneSubmesh);

            return mesh;
        }

        /// <summary>
        /// The material for each submesh. A model without a texture has the ones of its file.
        /// </summary>
        public U.Material[] GetMaterials(
            IReadOnlyList<SourceModel> models,
            Func<SourceTexture, U.Material> getMaterial) =>
            _slots.Select(slot => models[slot.Model].Texture is { } texture ? getMaterial(texture) : slot.Own)
                .ToArray();

        public void Dispose()
        {
            if (_isOwn) Destroy(Mesh);
        }

        // Unity only waits for the end of the frame while the game plays.
        public static void Destroy(U.Object target)
        {
            if (!target) return;
            if (U.Application.isPlaying) U.Object.Destroy(target);
            else U.Object.DestroyImmediate(target);
        }
    }
}
