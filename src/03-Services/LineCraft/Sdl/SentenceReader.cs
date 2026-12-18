using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.LineCraft
{
    // Takes the words of a text one after another, knows what got a name in it, and stops at the first mistake. What
    // the sentences mean is up to the kind of text.
    internal abstract class SentenceReader
    {
        // Internal --------------------
        // Text
        protected Token Next => _tokens[_position];
        private readonly IReadOnlyList<Token> _tokens;
        private int _position;

        // Names
        private static readonly string[] _reservedNames = { "baseline", "baselines", "blueprints" };
        private readonly Dictionary<string, object> _named = new();


        // Content --------------------
        // Text
        protected SentenceReader(string text) => _tokens = Token.Read(text);

        protected void ReadSentences()
        {
            while (Next.Kind != TokenKind.End) ReadSentence();
        }

        protected abstract void ReadSentence();

        // Names --------------------
        // What a name stands for, such as "a line".
        protected abstract string Describe(Type type);

        protected void Add(Token name, object value) => _named.Add(name.Value, value);

        // What the next word is the name of, or nothing.
        protected object FindNamed() =>
            Next.Kind == TokenKind.Name && _named.TryGetValue(Next.Value, out var value) ? value : null;

        protected Token TakeNewName()
        {
            var token = Next;
            if (token.Kind != TokenKind.Name) throw token.Fail($"Expected a new name, not {token}.");
            if (_reservedNames.Contains(token.Value)) throw token.Fail($"{token} cannot be a new name.");
            if (_named.ContainsKey(token.Value)) throw token.Fail($"Something has the name {token} already.");

            return Take();
        }

        protected T TakeNamed<T>() where T : class
        {
            var token = Next;
            var expected = Describe(typeof(T));
            if (token.Kind != TokenKind.Name) throw token.Fail($"Expected the name of {expected}, not {token}.");
            if (!_named.TryGetValue(token.Value, out var value)) throw token.Fail($"Nothing has the name {token}.");
            if (value is not T named) throw token.Fail($"{token} is {Describe(value.GetType())}, not {expected}.");
            Take();

            return named;
        }

        // Words --------------------
        protected Token Take() => _tokens[_position++];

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
