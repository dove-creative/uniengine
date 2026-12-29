using System;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    public class ClipToken
    {
        public IClip Clip { get; }
        public bool Completed { get; private set; }
        public object Result { get; }
        public object Version { get; private set; }

        /// <summary>
        /// Names the token in an exported state. The sequence counts from 1, and it is 0 until the token is collected.
        /// </summary>
        internal int Id { get; }

        internal ClipToken(IClip clip, object result = null, int id = 0)
        {
            Clip = clip;
            Result = result;
            Id = id;
            Completed = true;
        }

        internal ClipToken With(int id, object version, bool complete) =>
            new ClipToken(Clip, Result, id)
            {
                Version = version,
                Completed = complete,
            };
    }

    public class TokenCondition
    {
        // Front
        public IClip TargetClip { get; }

        // Internal
        private bool _completedOnly = false;
        private bool _compareResult = false;
        private bool _compareVersion = false;

        private object _targetResult;
        private object _targetVersion;

        private Func<object, object, bool> _resultComparer;
        private Func<object, object, bool> _versionComparer;


        // Content
        public TokenCondition(IClip clip) => TargetClip = clip;

        public TokenCondition WithResult(object result = null, Func<object, object, bool> comparer = null)
        {
            _compareResult = true;
            _targetResult = result;
            _resultComparer = comparer ?? ((a, b) => Equals(a, b));

            return this;
        }

        public TokenCondition WithVersion(object version = null, Func<object, object, bool> comparer = null)
        {
            _compareVersion = true;
            _targetVersion = version;
            _versionComparer = comparer ?? ((a, b) => Equals(a, b));

            return this;
        }

        public TokenCondition CompletedOnly()
        {
            _completedOnly = true;
            return this;
        }

        public bool Correspond(ClipToken target)
        {
            if (target.Clip != TargetClip)
                return false;

            if (_completedOnly && !target.Completed)
                return false;

            if (_compareResult && !_resultComparer(_targetResult, target.Result))
                return false;

            if (_compareVersion && !_versionComparer(_targetVersion, target.Version))
                return false;

            return true;
        }
    }
}
