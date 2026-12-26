using System;
using System.Collections.Generic;
using System.Linq;
using U = UnityEngine;

namespace BlackThunder.UniEngine.DirectMapping.Unity
{
    /// <summary>
    /// Turns what Direct Mapping gives into meshes and materials. Objects that show the same share them. They last
    /// until this is disposed, which comes after the objects are disconnected.
    /// </summary>
    public sealed class DirectMappingAssets : IDisposable
    {
        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly IAssetFinder _finder;
        private readonly U.Material _template;
        private readonly Dictionary<string, string> _properties;
        private readonly Dictionary<(SourceTexture Texture, bool IsRealLength), U.Material> _materials = new();
        private readonly Dictionary<string, DirectMesh> _meshes = new();
        private readonly HashSet<string> _warnings = new();


        // Content
        /// <param name="finder">Finds the files.</param>
        /// <param name="template">
        /// What the materials are copies of. It decides about the shader and everything that is not in a texture, such
        /// as the keywords that a normal map needs. The caller keeps it.
        /// </param>
        /// <param name="properties">
        /// The property of the shader for each role, such as _MainTex or _BaseMap for color. Other roles are left out.
        /// </param>
        public DirectMappingAssets(
            IAssetFinder finder,
            U.Material template,
            IEnumerable<KeyValuePair<string, string>> properties)
        {
            _finder = finder ?? throw new ArgumentNullException(nameof(finder));
            _template = template ? template : throw new ArgumentNullException(nameof(template));
            if (properties == null) throw new ArgumentNullException(nameof(properties));

            _properties = properties.ToDictionary(each => each.Key, each => each.Value);
            var missing = _properties.Values.FirstOrDefault(each => !template.HasProperty(each));
            if (missing != null)
                throw new ArgumentException($"The shader {template.shader.name} has no {missing}.", nameof(properties));
        }

        /// <param name="texture">What a SubjectTexture or a SingleTexture gave.</param>
        /// <param name="isRealLength">
        /// Whether the UV of the mesh is a real length, so that the picture has to cover its real size. Models from
        /// files have a UV that fits the picture already.
        /// </param>
        public U.Material GetMaterial(SourceTexture texture, bool isRealLength)
        {
            ThrowIfDisposed();
            if (texture == null) throw new ArgumentNullException(nameof(texture));
            if (_materials.TryGetValue((texture, isRealLength), out var known)) return known;

            var material = new U.Material(_template) { name = texture.TypeTextures.Values.First() };
            foreach (var (role, path) in texture.TypeTextures.Select(each => (each.Key, each.Value)))
            {
                if (!_properties.TryGetValue(role, out var property)) continue;

                var picture = _finder.FindTexture(path);
                if (picture) material.SetTexture(property, picture);
                else Warn($"Direct Mapping found no texture at '{path}'.");

                if (isRealLength)
                    material.SetTextureScale(property, new U.Vector2(1f / texture.Size.X, 1f / texture.Size.Y));
            }

            _materials.Add((texture, isRealLength), material);
            return material;
        }

        /// <summary>
        /// The models of a place in one mesh, and a material for each of its submeshes. The mesh is null when there is
        /// nothing to show.
        /// </summary>
        public (U.Mesh Mesh, U.Material[] Materials) GetMesh(IReadOnlyList<SourceModel> models)
        {
            ThrowIfDisposed();
            if (models == null) throw new ArgumentNullException(nameof(models));

            var key = string.Join("\n", models.Select(each => each.ModelPath));
            if (!_meshes.TryGetValue(key, out var mesh))
            {
                mesh = new DirectMesh(models.Select(each => FindModel(each.ModelPath)).ToArray(), Warn);
                _meshes.Add(key, mesh);
            }

            return (mesh.Mesh, mesh.GetMaterials(models, texture => GetMaterial(texture, false)));
        }

        private U.GameObject FindModel(string path)
        {
            var model = _finder.FindModel(path);
            if (!model) Warn($"Direct Mapping found no model at '{path}'.");

            return model;
        }

        // Many places can miss the same file.
        private void Warn(string message)
        {
            if (_warnings.Add(message)) U.Debug.LogWarning(message);
        }

        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(DirectMappingAssets));
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            foreach (var material in _materials.Values) DirectMesh.Destroy(material);
            foreach (var mesh in _meshes.Values) mesh.Dispose();
            _materials.Clear();
            _meshes.Clear();
        }
    }
}
