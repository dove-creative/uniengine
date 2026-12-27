using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Core;
using U = UnityEngine;

namespace BlackThunder.UniEngine.DirectMapping.Unity
{
    /// <summary>
    /// Gives the MeshFilter and the MeshRenderer of this object the model for its number. A model of several parts,
    /// such as the frame and the glass of a window, becomes one mesh with a material for each part.
    /// </summary>
    [U.AddComponentMenu("UniEngine/Direct Mesh Provider"), U.DisallowMultipleComponent]
    [U.RequireComponent(typeof(U.MeshFilter), typeof(U.MeshRenderer))]
    public sealed class DirectMeshProvider : DirectProvider
    {
        // Front
        /// <summary>
        /// What is shown now.
        /// </summary>
        public IReadOnlyList<SourceModel> Models { get; private set; } = Array.Empty<SourceModel>();

        // Internal
        private IModel _model;
        private DirectMappingAssets _assets;
        private U.MeshFilter _filter;
        private U.MeshRenderer _renderer;
        private (U.Mesh Mesh, U.Material[] Materials) _before;


        // Content
        private protected override IEventHubBuilder<StreamEvents> Find(DirectMappingSpace space, Guid id)
        {
            _model = space.Find<IModel>(id);
            return _model?.ModelStream.Subscribe(this);
        }

        private protected override void Begin(DirectMappingAssets assets)
        {
            (_assets, _filter, _renderer) = (assets, GetComponent<U.MeshFilter>(), GetComponent<U.MeshRenderer>());
            _before = (_filter.sharedMesh, _renderer.sharedMaterials);
        }

        private protected override void Show(int number, int level)
        {
            var models = _model.Get(number, level);
            if (models.Count > 0 && models.SequenceEqual(Models)) return;

            Models = models;
            Fill(_assets.GetMesh(models));
        }

        private protected override void End()
        {
            _model.ModelStream.Unsubscribe(this);
            Fill(_before);
            (_model, _assets, _before, Models) = (null, null, default, Array.Empty<SourceModel>());
        }

        private void Fill((U.Mesh Mesh, U.Material[] Materials) contents)
        {
            // Either of them may have been destroyed before this one.
            if (_filter) _filter.sharedMesh = contents.Mesh;
            if (_renderer) _renderer.sharedMaterials = contents.Materials;
        }
    }
}
