using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Sentences;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("Sentences")]
    public class SentenceReaderTests
    {
        private class ListException : SentenceException
        {
            public ListException(string message, int line, int column) : base(message, line, column) { }
        }

        // Every sentence is SAY with anything behind it, and the reader keeps what it found.
        private class ListReader : SentenceReader
        {
            public static SentenceLanguage Language { get; } = new(
                new[] { "SAY", "NAME", "NUMBER", "COUNT", "LAST" }, new[] { "nobody" },
                (message, line, column) => new ListException(message, line, column));
            public List<SentenceToken> Tokens { get; } = new();
            public List<object> Values { get; } = new();


            public ListReader(string text, SentenceLanguage language) : base(text, language) { }

            public static ListReader Read(string text)
            {
                var reader = new ListReader(text, Language);
                reader.ReadSentences();

                return reader;
            }

            protected override void ReadSentence()
            {
                if (TryTake("NAME")) Values.Add(TakeNewName().Value);
                else if (TryTake("NUMBER")) Values.Add(TakeNumber());
                else if (TryTake("COUNT")) Values.Add(TakeWholeNumber());
                else if (TryTake("LAST")) TakeName("last");
                else
                {
                    Take("SAY");
                    while (Next.Kind != TokenKind.End && !Next.Is("SAY"))
                    {
                        Assert.That(AfterNext.Kind == TokenKind.End || AfterNext.Column != Next.Column
                            || AfterNext.Line != Next.Line);
                        Tokens.Add(Take());
                    }
                }
            }

            public SentenceToken TakeEnd() => Take();
        }


        // Words --------------------
        [Test]
        public void AWordHasAKindAndAPlace()
        {
            var tokens = ListReader
                .Read("SAY one_2 'a -- b' 3.5 -.25 -- SAY 'not read'\r\n  NAME <= .[]\n\t이름").Tokens;

            Assert.That(tokens.Select(token => (token.Kind, token.Value, token.Line, token.Column)), Is.EqualTo(new[]
            {
                (TokenKind.Name, "one_2", 1, 5), (TokenKind.Text, "a -- b", 1, 11), (TokenKind.Number, "3.5", 1, 20),
                (TokenKind.Number, "-.25", 1, 24), (TokenKind.Keyword, "NAME", 2, 3), (TokenKind.Symbol, "<=", 2, 8),
                (TokenKind.Symbol, ".", 2, 11), (TokenKind.Symbol, "[", 2, 12), (TokenKind.Symbol, "]", 2, 13),
                (TokenKind.Name, "이름", 3, 2),
            }));
        }

        [Test]
        public void OnlyKeywordsAndSymbolsAreWhatTheySay()
        {
            var tokens = ListReader.Read("SAY NAME name 'NAME' (").Tokens;

            Assert.That(tokens.Select(token => token.Is("NAME")), Is.EqualTo(new[] { true, false, false, false }));
            Assert.That(tokens[1].Is("name"), Is.False);
            Assert.That(tokens[3].Is("("), Is.True);
        }

        [Test]
        public void QuotesOfBothKindsAreRead()
        {
            var tokens = ListReader.Read("SAY '''a'' and \"b\"' \"it's -- \" '' 'c' 'd' \"\"").Tokens;

            Assert.That(tokens.Select(token => (token.Kind, token.Value, token.Column)), Is.EqualTo(new[]
            {
                (TokenKind.Text, "'a' and \"b\"", 5), (TokenKind.Quote, "it's -- ", 21), (TokenKind.Text, "", 32),
                (TokenKind.Text, "c", 35), (TokenKind.Text, "d", 39), (TokenKind.Quote, "", 43),
            }));
            Assert.That(tokens[1].ToString(), Is.EqualTo("\"it's -- \""));
        }

        [TestCase("")]
        [TestCase(" \r\n -- nothing")]
        public void ATextCanBeEmpty(string text) => Assert.That(ListReader.Read(text).Tokens, Is.Empty);

        [Test]
        public void TheEndIsNeverTaken()
        {
            var reader = ListReader.Read("SAY it");
            Assert.That(reader.TakeEnd().Kind, Is.EqualTo(TokenKind.End));
            Assert.That(reader.TakeEnd().ToString(), Is.EqualTo("the end of the text"));
        }

        // Values --------------------
        [Test]
        public void NamesAndNumbersAreRead()
        {
            var values = ListReader.Read("NAME a NAME _1b NUMBER -0.5 NUMBER .25 NUMBER 007 COUNT 12 LAST last").Values;
            Assert.That(values, Is.EqualTo(new object[] { "a", "_1b", -0.5f, 0.25f, 7f, 12 }));
        }

        // Mistakes --------------------
        // The mark stands in front of the word that is wrong.
        [TestCase("^say it")]
        [TestCase("SAY it\n ^'and on")]
        [TestCase("SAY ^'and on''")]
        [TestCase("SAY it\n ^\"and on\n\"")]
        [TestCase("SAY ^$")]
        [TestCase("SAY ^-")]
        [TestCase("SAY ^SAID")]
        [TestCase("NAME ^NUMBER")]
        [TestCase("NAME ^3")]
        [TestCase("NAME ^nobody")]
        [TestCase("NAME ^")]
        [TestCase("NUMBER ^one")]
        [TestCase("NUMBER ^1.2.3")]
        [TestCase("NUMBER ^999999999999999999999999999999999999999999")]
        [TestCase("COUNT ^-1")]
        [TestCase("COUNT ^1.0")]
        [TestCase("COUNT ^99999999999")]
        [TestCase("LAST ^first")]
        [TestCase("LAST ^LAST")]
        public void AMistakeHasTheExceptionOfTheLanguage(string text)
        {
            var before = text.Substring(0, text.IndexOf('^'));
            var place = (
                Line: before.Count(each => each == '\n') + 1, Column: before.Length - before.LastIndexOf('\n'));
            var error = Assert.Throws<ListException>(() => ListReader.Read(text.Replace("^", "")));

            Assert.That((error.Line, error.Column), Is.EqualTo(place), error.Message);
            Assert.That(error.Message, Does.StartWith($"Line {place.Line}, column {place.Column}: "));
        }

        [Test]
        public void EverythingIsNeeded()
        {
            Assert.Throws<ArgumentNullException>(() => _ = new ListReader(null, ListReader.Language));
            Assert.Throws<ArgumentNullException>(() => _ = new ListReader("", null));
            var words = Array.Empty<string>();
            Func<string, int, int, SentenceException> create = (message, line, column) => new(message, line, column);
            Assert.Throws<ArgumentNullException>(() => _ = new SentenceLanguage(null, words, create));
            Assert.Throws<ArgumentNullException>(() => _ = new SentenceLanguage(words, null, create));
            Assert.Throws<ArgumentNullException>(() => _ = new SentenceLanguage(words, words, null));
        }

        [Test]
        public void AnExceptionKeepsItsCause()
        {
            var cause = new InvalidOperationException();
            var error = new SentenceException("No.", 2, 3, cause);

            Assert.That((error.Message, error.InnerException), Is.EqualTo(("Line 2, column 3: No.", cause)));
        }
    }
}
