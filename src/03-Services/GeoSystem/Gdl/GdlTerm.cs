using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // Stands in a sentence for things that are there: for what has a name, for what is selected, or for what was
    // clicked. It can also stand for a part of a line.
    internal class GdlTerm
    {
        // Front
        public const string Selected = "selected";
        public const string From = "from";
        public const string To = "to";
        public const string Handles = "handles";
        // Only for a space that has sides.
        public const string Side = "SIDE";

        public SentenceToken Token { get; }
        // Null for something without a name in the text.
        public string Name { get; }
        // Null for all that is selected.
        public Func<object> Clicked { get; }
        public string Part { get; }
        public int Index { get; }

        // Control
        // The names of what was selected or clicked, which are known when the sentence has been run.
        public IReadOnlyList<string> FoundNames { get; set; }


        // Content
        public GdlTerm(SentenceToken token, string name, string part = null, int index = 0) =>
            (Token, Name, Part, Index) = (token, name == Selected ? null : name, part, index);
        public GdlTerm(Func<object> clicked, string part = null, int index = 0) =>
            (Clicked, Part, Index) = (clicked, part, index);

        public override string ToString()
        {
            var part = Part == null ? "" : Part == Handles ? $".{Handles}[{Index}]" : $".{Part}";
            var names = Name != null ? new[] { Name } : FoundNames ?? new[] { Selected };

            return string.Join(", ", names.Select(name => name + part));
        }
    }
}
