using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.StateMachines.Scp
{
    public enum CheckType
    {
        All,
        Any,
    }

    public class PlayCondition
    {
        // Front
        /// <summary>Names the condition in a <see cref="SequenceLog"/>. It may be empty.</summary>
        public string Id { get; init; }
        public TokenCondition[] Conditions { get; }
        public CheckType CheckType { get; private set; } = CheckType.All;
        /// <summary>A condition apart from the tokens, which always has to hold too. Null if there is none.</summary>
        public Func<bool> Predicate { get; private set; }
        /// <summary>
        /// Whether a clip that has ended may start again by this condition, once a token arrives that meets it.
        /// </summary>
        public bool Replay { get; private set; }


        // Content
        public PlayCondition() => Conditions = Array.Empty<TokenCondition>();
        public PlayCondition(params IClip[] clips)
        {
            Conditions = clips
                .Select(c => new TokenCondition(c))
                .ToArray();
        }
        public PlayCondition(params TokenCondition[] conditions)
        {
            Conditions = conditions;
        }

        public PlayCondition SetCheckType(CheckType checkType)
        {
            CheckType = checkType;
            return this;
        }
        /// <param name="predicate">
        /// Asked at every check of the sequence. Call 'Check' of the sequence when its answer may have changed.
        /// </param>
        public PlayCondition SetPredicate(Func<bool> predicate)
        {
            Predicate = predicate;
            return this;
        }
        public PlayCondition SetReplay(bool replay = true)
        {
            Replay = replay;
            return this;
        }

        /// <summary>
        /// Looks for the latest token that meets each condition, so that a clip played again gets the new result.
        /// </summary>
        internal bool CanPlay(List<ClipToken> tokens, out IReadOnlyList<ClipToken> hits)
        {
            hits = Array.Empty<ClipToken>();
            List<ClipToken> found = null;

            foreach (var condition in Conditions)
            {
                var hit = tokens.FindLast(condition.Correspond);

                if (hit != null)
                {
                    found ??= new();
                    found.Add(hit);
                }

                if (CheckType == CheckType.All)
                {
                    if (hit == null) return false;
                }
                else if (CheckType == CheckType.Any)
                {
                    if (hit != null) break;
                }
                else
                    throw new InvalidOperationException($"Unknown CheckType '{CheckType}' detected.");
            }

            if (found == null && Conditions.Length > 0) return false;
            if (Predicate != null && !Predicate()) return false;

            if (found != null) hits = found;
            return true;
        }
    }
}
