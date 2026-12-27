using System;
using BlackThunder.UniEngine.Core;
using U = UnityEngine;

namespace BlackThunder.UniEngine.DirectMapping.Unity
{
    /// <summary>
    /// Gives an object of the scene what a space has for its place. The scene keeps the number of the place and the id
    /// of what is asked, and code connects the space.
    /// </summary>
    public abstract class DirectProvider : U.MonoBehaviour
    {
        // Front
        /// <summary>
        /// Objects with the same number get the same, so a copy of an object needs another one.
        /// </summary>
        public int Number
        {
            get => _number;
            set
            {
                _number = value;
                if (IsConnected) Refresh();
            }
        }

        /// <summary>
        /// From how far the object is meant to be seen, where 0 is the nearest level. A place with an LODGroup has an
        /// object for each level, and all of them have the same number.
        /// </summary>
        public int Level
        {
            get => _level;
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value), value, null);
                _level = value;
                if (IsConnected) Refresh();
            }
        }

        /// <summary>
        /// The id of the texture, model or group in the space. Connect again after a change.
        /// </summary>
        public Guid Id
        {
            get => Guid.TryParse(_id, out var id) ? id : Guid.Empty;
            set => _id = value.ToString();
        }

        // Property
        public bool IsConnected => _space != null;

        // Internal
        [U.SerializeField] private int _number;
        [U.SerializeField, U.Min(0), U.Tooltip("From how far the object is meant to be seen. 0 is the nearest level.")]
        private int _level;
        [U.SerializeField, U.Tooltip("The id of a texture, a model or a group, as it is in the file.")]
        private string _id = "";
        private DirectMappingSpace _space;
        private bool _isStale;


        // Content --------------------
        // Construction
        /// <summary>
        /// A number that hardly any other object has.
        /// </summary>
        public static int CreateNumber() => Guid.NewGuid().GetHashCode();

        // Unity calls it when the component is added in the editor.
        private void Reset() => _number = CreateNumber();

        // Connections
        /// <summary>
        /// Shows what the space has for the number and the level now, and follows its changes. The caller keeps both
        /// and disconnects before it disposes the assets.
        /// </summary>
        /// <returns>Whether the space has the id. Nothing changes otherwise, apart from a warning.</returns>
        public bool Connect(DirectMappingSpace space, DirectMappingAssets assets)
        {
            if (space == null) throw new ArgumentNullException(nameof(space));
            if (assets == null) throw new ArgumentNullException(nameof(assets));

            Disconnect();
            var stream = Find(space, Id);
            if (stream == null)
            {
                U.Debug.LogWarning($"The space has nothing with the id '{_id}' that {GetType().Name} can use.", this);
                return false;
            }

            Begin(assets);
            _space = space;
            stream.OnUpdated(() => _isStale = true).OnDisposed(Disconnect);
            Refresh();
            return true;
        }

        /// <summary>
        /// Gives the object back what it had before.
        /// </summary>
        public void Disconnect()
        {
            if (!IsConnected) return;

            (_space, _isStale) = (null, false);
            End();
        }

        // Many changes in a frame are taken over together.
        private void LateUpdate()
        {
            if (_isStale) Refresh();
        }

        private void Refresh()
        {
            _isStale = false;
            Show(_number, _level);
        }

        private void OnDestroy() => Disconnect();

        // What it gives
        /// <summary>
        /// Remembers what is asked, and connects to its Stream. Null when there is none.
        /// </summary>
        private protected abstract IEventHubBuilder<StreamEvents> Find(DirectMappingSpace space, Guid id);
        private protected abstract void Begin(DirectMappingAssets assets);
        private protected abstract void Show(int number, int level);
        private protected abstract void End();
    }
}
