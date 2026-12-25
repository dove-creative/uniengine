using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BlackThunder.UniEngine.Sentences
{
    public enum TokenKind
    {
        Keyword,
        Name,
        Number,
        Text,
        Symbol,
        End,
    }

    /// <summary>
    /// A word or sign of a text, with the place where it begins.
    /// </summary>
    public readonly struct SentenceToken
    {
        // Front
        public TokenKind Kind { get; }
        /// <summary>
        /// What is written there. The value of a Text is without its quotes.
        /// </summary>
        public string Value { get; }
        /// <summary>
        /// Counts from 1, like the Column.
        /// </summary>
        public int Line { get; }
        public int Column { get; }

        // Internal
        private static readonly string[] _symbols =
        {
            "==", "!=", "<=", ">=", "=", "<", ">", "%", "(", ")", "[", "]", ",", ".",
        };
        private readonly SentenceLanguage _language;


        // Content --------------------
        // Construction
        private SentenceToken(SentenceLanguage language, TokenKind kind, string value, int line, int column) =>
            (_language, Kind, Value, Line, Column) = (language, kind, value, line, column);

        // Text
        internal static IReadOnlyList<SentenceToken> Read(string text, SentenceLanguage language)
        {
            var tokens = new List<SentenceToken>();
            var (line, lineStart, i) = (1, 0, 0);

            while (i < text.Length)
            {
                if (text[i] == '\n') (line, lineStart) = (line + 1, i + 1);

                if (char.IsWhiteSpace(text[i])) i++;
                else if (IsAt("--")) SkipComment();
                else tokens.Add(ReadToken());
            }

            tokens.Add(Create(TokenKind.End, "", 0));
            return tokens;

            void SkipComment()
            {
                while (i < text.Length && text[i] != '\n') i++;
            }

            SentenceToken ReadToken()
            {
                if (text[i] == '\'') return ReadText();
                if (IsNumber(i) || (text[i] == '-' && IsNumber(i + 1)))
                    return ReadWhile(TokenKind.Number, each => char.IsDigit(each) || each == '.');
                if (IsLetter(text[i])) return ReadWord();

                var symbol = _symbols.FirstOrDefault(IsAt)
                    ?? throw Create(TokenKind.Symbol, "", 0).Fail($"'{text[i]}' has no meaning here.");
                return Create(TokenKind.Symbol, symbol, symbol.Length);
            }

            SentenceToken ReadText()
            {
                var end = text.IndexOfAny(new[] { '\'', '\n' }, i + 1);
                if (end < 0 || text[end] == '\n')
                    throw Create(TokenKind.Text, "", 0).Fail("The quote has no end on its line.");

                return Create(TokenKind.Text, text.Substring(i + 1, end - i - 1), end + 1 - i);
            }

            SentenceToken ReadWord()
            {
                var token = ReadWhile(TokenKind.Name, each => IsLetter(each) || char.IsDigit(each));
                if (language.IsKeyword(token.Value))
                    return new SentenceToken(language, TokenKind.Keyword, token.Value, token.Line, token.Column);

                var letters = token.Value.Where(char.IsLetter).ToArray();
                return letters.Length > 0 && letters.All(char.IsUpper)
                    ? throw token.Fail($"There is no word {token}, and a name needs a lower-case letter.")
                    : token;
            }

            // The first character belongs to it in any case.
            SentenceToken ReadWhile(TokenKind kind, Func<char, bool> belongs)
            {
                var length = 1;
                while (i + length < text.Length && belongs(text[i + length])) length++;

                return Create(kind, text.Substring(i, length), length);
            }

            // Makes a token and goes on behind it.
            SentenceToken Create(TokenKind kind, string value, int length)
            {
                var token = new SentenceToken(language, kind, value, line, i - lineStart + 1);
                i += length;

                return token;
            }

            bool IsAt(string symbol) => string.CompareOrdinal(text, i, symbol, 0, symbol.Length) == 0;
            bool IsLetter(char each) => char.IsLetter(each) || each == '_';
            bool IsDigit(int index) => index < text.Length && char.IsDigit(text[index]);
            bool IsNumber(int index) =>
                IsDigit(index) || (index < text.Length && text[index] == '.' && IsDigit(index + 1));
        }

        // Query
        /// <summary>
        /// Whether it is this keyword or symbol.
        /// </summary>
        public bool Is(string value) => Kind is TokenKind.Keyword or TokenKind.Symbol && Value == value;

        public bool TryGetNumber(out float number)
        {
            number = 0f;
            return Kind == TokenKind.Number
                && float.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                && !float.IsInfinity(number);
        }

        /// <summary>
        /// Only for whole numbers that are not negative.
        /// </summary>
        public bool TryGetWholeNumber(out int number)
        {
            number = 0;
            return Kind == TokenKind.Number
                && int.TryParse(Value, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }

        /// <summary>
        /// Makes the exception of the language for a mistake at this place.
        /// </summary>
        public SentenceException Fail(string message) => _language.CreateException(message, Line, Column);

        public override string ToString() => Kind == TokenKind.End ? "the end of the text" : $"'{Value}'";
    }
}
