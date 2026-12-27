using System;
using System.Linq;
using BlackThunder.UniEngine.Core;
using U = UnityEngine;

namespace BlackThunder.UniEngine.DirectMapping.Unity
{
    /// <summary>
    /// Gives the Renderer of this object the texture for its number, and leaves its mesh, such as a wall or a road that
    /// code has made.
    /// </summary>
    [U.AddComponentMenu("UniEngine/Direct Texture Provider"), U.DisallowMultipleComponent]
    [U.RequireComponent(typeof(U.Renderer))]
    public sealed class DirectTextureProvider : DirectProvider
    {
        // Front
        /// <summary>
        /// Whether the UV of the mesh is a real length. The picture covers its real size then.
        /// </summary>
        public bool IsRealLength
        {
            get => _isRealLength;
            set
            {
                if (value == _isRealLength) return;
                _isRealLength = value;
                Texture = null;
                if (IsConnected) Show(Number, Level);
            }
        }

        /// <summary>
        /// What is shown now, or null while the object has its own materials.
        /// </summary>
        public SourceTexture Texture { get; private set; }

        // Internal
        [U.SerializeField, U.Tooltip("Whether the UV of the mesh is a real length, and not made to fit a picture.")]
        private bool _isRealLength = true;
        private ITexture _texture;
        private DirectMappingAssets _assets;
        private U.Renderer _renderer;
        private U.Material[] _before;


        // Content
        private protected override IEventHubBuilder<StreamEvents> Find(DirectMappingSpace space, Guid id)
        {
            _texture = space.Find<ITexture>(id);
            return _texture?.TextureStream.Subscribe(this);
        }

        private protected override void Begin(DirectMappingAssets assets)
        {
            (_assets, _renderer) = (assets, GetComponent<U.Renderer>());
            _before = _renderer.sharedMaterials;
        }

        private protected override void Show(int number, int level)
        {
            var texture = _texture.Get(number, level);
            if (texture != null && texture == Texture) return;

            Texture = texture;
            var material = texture == null ? null : _assets.GetMaterial(texture, _isRealLength);
            _renderer.sharedMaterials = material ? _before.Select(_ => material).ToArray() : _before;
        }

        private protected override void End()
        {
            _texture.TextureStream.Unsubscribe(this);
            if (_renderer) _renderer.sharedMaterials = _before;
            (_texture, _assets, _before, Texture) = (null, null, null, null);
        }
    }
}
