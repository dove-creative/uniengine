using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.Sentences
{
    /// <summary>
    /// Takes the words of a text one after another and stops at the first mistake. What the sentences mean is up to the
    /// reader of a language, which derives from it.
    /// </summary>
    public abstract class SentenceReader
    {
        // Internal
        protected SentenceToken Next => _tokens[_position];
        protected SentenceToken AfterNext => _tokens[Math.Min(_position + 1, _tokens.Count - 1)];
        private readonly IReadOnlyList<SentenceToken> _tokens;
        private readonly SentenceLanguage _language;
        private int _position;


        // Content --------------------
        // Text
        protected SentenceReader(string text, SentenceLanguage language)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            _language = language ?? throw new ArgumentNullException(nameof(language));
            _tokens = SentenceToken.Read(text, language);
        }

        protected void ReadSentences()
        {
            while (Next.Kind != TokenKind.End) ReadSentence();
        }

        /// <summary>
        /// Reads from the word that starts a sentence to the next one.
        /// </summary>
        protected abstract void ReadSentence();

        // Words --------------------
        /// <summary>
        /// Takes any word, but never the end of the text.
        /// </summary>
        protected SentenceToken Take()
        {
            var token = Next;
            if (token.Kind != TokenKind.End) _position++;

            return token;
        }

        protected bool TryTake(string value)
        {
            var isNext = Next.Is(value);
            if (isNext) Take();

            return isNext;
        }

        protected void Take(string value)
        {
            if (!TryTake(value)) throw Next.Fail($"Expected '{value}', not {Next}.");
        }

        // Names --------------------
        /// <summary>
        /// Takes a word that has a meaning of its own at this place, such as last.
        /// </summary>
        protected bool TryTakeName(string name)
        {
            var isNext = Next.Kind == TokenKind.Name && Next.Value == name;
            if (isNext) Take();

            return isNext;
        }

        protected void TakeName(string name)
        {
            if (!TryTakeName(name)) throw Next.Fail($"Expected '{name}', not {Next}.");
        }

        /// <summary>
        /// Takes the name that the sentence gives to something.
        /// </summary>
        protected SentenceToken TakeNewName()
        {
            var token = Next;
            if (token.Kind != TokenKind.Name) throw token.Fail($"Expected a new name, not {token}.");
            if (_language.IsReserved(token.Value)) throw token.Fail($"{token} cannot be a new name.");

            return Take();
        }

        // Numbers --------------------
        protected float TakeNumber()
        {
            if (!Next.TryGetNumber(out var number)) throw Next.Fail($"Expected a number, not {Next}.");
            Take();

            return number;
        }

        protected int TakeWholeNumber()
        {
            if (!Next.TryGetWholeNumber(out var number))
                throw Next.Fail($"Expected a whole number that is not negative, not {Next}.");
            Take();

            return number;
        }
    }
}
