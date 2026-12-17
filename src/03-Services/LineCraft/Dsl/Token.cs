using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BlackThunder.LineCraft
{
    internal enum TokenKind
    {
        Keyword,
        Name,
        Number,
        Text,
        Symbol,
        End,
    }

    // A word or sign of the text, with the place where it begins.
    internal readonly struct Token
    {
        // Front
        public TokenKind Kind { get; }
        public string Value { get; }
        public int Line { get; }
        public int Column { get; }

        // Internal
        private static readonly HashSet<string> _keywords = new()
        {
            "DEFINE", "SHAPE", "DIVIDE", "PLACE", "FILL", "AS", "AT", "FROM", "WHERE", "DROP", "IS", "NOT", "AND",
            "BETWEEN", "EACH", "WHOLE", "LINE", "SPLIT", "POINT", "ON", "INTO",
        };
        private static readonly string[] _symbols =
        {
            "==", "!=", "<=", ">=", "=", "<", ">", "%", "(", ")", "[", "]", ",", ".",
        };


        // Content --------------------
        // Construction
        private Token(TokenKind kind, string value, int line, int column) =>
            (Kind, Value, Line, Column) = (kind, value, line, column);

        // Text
        public static IReadOnlyList<Token> Read(string text)
        {
            var tokens = new List<Token>();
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

            Token ReadToken()
            {
                if (text[i] == '\'') return ReadText();
                if (IsNumber(i) || (text[i] == '-' && IsNumber(i + 1)))
                    return ReadWhile(TokenKind.Number, each => char.IsDigit(each) || each == '.');
                if (IsLetter(text[i])) return ReadWord();

                var symbol = _symbols.FirstOrDefault(IsAt)
                    ?? throw Create(TokenKind.Symbol, "", 0).Fail($"'{text[i]}' has no meaning here.");
                return Create(TokenKind.Symbol, symbol, symbol.Length);
            }

            Token ReadText()
            {
                var end = text.IndexOfAny(new[] { '\'', '\n' }, i + 1);
                if (end < 0 || text[end] == '\n')
                    throw Create(TokenKind.Text, "", 0).Fail("The quote has no end on its line.");

                return Create(TokenKind.Text, text.Substring(i + 1, end - i - 1), end + 1 - i);
            }

            Token ReadWord()
            {
                var token = ReadWhile(TokenKind.Name, each => IsLetter(each) || char.IsDigit(each));
                if (_keywords.Contains(token.Value))
                    return new Token(TokenKind.Keyword, token.Value, token.Line, token.Column);

                var letters = token.Value.Where(char.IsLetter).ToArray();
                return letters.Length > 0 && letters.All(char.IsUpper)
                    ? throw token.Fail($"There is no word {token}, and a name needs a lower-case letter.")
                    : token;
            }

            // The first character belongs to it in any case.
            Token ReadWhile(TokenKind kind, Func<char, bool> belongs)
            {
                var length = 1;
                while (i + length < text.Length && belongs(text[i + length])) length++;

                return Create(kind, text.Substring(i, length), length);
            }

            // Makes a token and goes on behind it.
            Token Create(TokenKind kind, string value, int length)
            {
                var token = new Token(kind, value, line, i - lineStart + 1);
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
        // Whether it is this keyword or symbol.
        public bool Is(string value) => Kind is TokenKind.Keyword or TokenKind.Symbol && Value == value;

        public bool TryGetNumber(out float number)
        {
            number = 0f;
            return Kind == TokenKind.Number
                && float.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                && !float.IsInfinity(number);
        }

        public bool TryGetWholeNumber(out int number)
        {
            number = 0;
            return Kind == TokenKind.Number
                && int.TryParse(Value, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }

        public DslException Fail(string message) => new(message, Line, Column);

        public override string ToString() => Kind == TokenKind.End ? "the end of the text" : $"'{Value}'";
    }
}
