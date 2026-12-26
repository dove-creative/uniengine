using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// An id that a space and a file both have, with other contents. The application shows both and asks for the
    /// choice.
    /// </summary>
    public sealed class MappingConflict
    {
        // Front
        /// <summary>
        /// The object in the space.
        /// </summary>
        public IProvider Present { get; }
        /// <summary>
        /// The object as the file has it. It lives in a space of its own to be looked at, and can be asked for any
        /// place.
        /// </summary>
        public IProvider Loaded { get; }
        /// <summary>
        /// False when they are not even of the same kind. Then only KeepBoth is possible.
        /// </summary>
        public bool CanMerge => Present.GetType() == Loaded.GetType();

        // Control
        public MappingChoice Choice
        {
            get => _choice;
            set
            {
                if (!Enum.IsDefined(typeof(MappingChoice), value))
                    throw new ArgumentOutOfRangeException(nameof(value), value, null);
                if (value != MappingChoice.KeepBoth && !CanMerge)
                    throw new InvalidOperationException("Objects of different kinds cannot become one.");

                _choice = value;
            }
        }

        // Internal
        private MappingChoice _choice;


        // Content
        internal MappingConflict(IProvider present, IProvider loaded) => (Present, Loaded) = (present, loaded);
    }
}
