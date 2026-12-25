using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Shows the sentences of TDL that a draft has run, and runs those that are typed.
    internal class TextPanel : Border
    {
        // Front
        // Whether the keys belong to the text that is typed.
        public bool IsTyping => _text.IsFocused;

        // Internal --------------------
        private const string Example =
            "DEFINE template bus AS (-5b, -1.5b, 1.5f, 5f)\n  WIDTH 4, 3, 3, 4 SHOULDER 1\n"
            + "DEFINE road main FROM (-45, 12), (45, 12) WITH bus\nDEFINE point c ON main AT 45\n"
            + "SPLIT main AT c\nDEFINE road side FROM c, (0, -25) WITH now";
        private static readonly FontFamily _font = new("Consolas, Malgun Gothic");
        private static readonly IBrush _labelBrush = new SolidColorBrush(Color.Parse("#C4CBD2"));
        private readonly DraftScene _draft;
        // It can be selected and copied, to be run again somewhere else.
        private readonly TextBox _sentences = new()
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = _font,
            FontSize = 12d,
        };
        private readonly TextBox _text = new()
        {
            Text = Example,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = _font,
            FontSize = 12d,
            Height = 96d,
        };
        private readonly TextBlock _error = new()
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12d,
            Foreground = new SolidColorBrush(Color.Parse("#FF9C8A")),
        };


        // Content --------------------
        public TextPanel(DraftScene draft)
        {
            _draft = draft;
            Background = new SolidColorBrush(Color.Parse("#4A4A4A"));
            CornerRadius = new CornerRadius(4d);
            Padding = new Thickness(12d);

            var run = new Button { Content = "실행  ·  Ctrl+Enter" };
            run.Click += (_, _) => Run();
            var parts = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto,Auto"), RowSpacing = 8d };
            parts.Children.AddRange(new Control[]
            {
                Label("실행한 TDL"), _sentences, Label("TDL 쓰기"), _text, run, _error,
            });
            for (int i = 0; i < parts.Children.Count; i++) Grid.SetRow(parts.Children[i], i);

            Child = parts;
            Follow();
        }

        private static TextBlock Label(string text) => new() { Text = text, Foreground = _labelBrush };

        public void Run() => _draft.Run(_text.Text ?? "");

        // After each text and each refusal.
        public void Follow()
        {
            _error.Text = _draft.Error;
            _error.IsVisible = _draft.Error != null;
            if (_sentences.Text == _draft.Text) return;

            // The last sentence comes into view, from its start.
            _sentences.Text = _draft.Text;
            _sentences.CaretIndex = _draft.Text.LastIndexOf('\n') + 1;
        }
    }
}
