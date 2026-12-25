using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace BlackThunder.UniEngine.Samples.LineCraft
{
    internal class DemoWindow : Window
    {
        // Internal
        private readonly SceneViewport _viewport = new();
        private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center };
        // In the order of WindowRule.
        private readonly ComboBox _rule = new()
        {
            ItemsSource = new[] { "GridRule로 만든 창살", "직접 쓴 Rule로 만든 창살", "글(SDL)로 쓴 Rule로 만든 창살" },
            SelectedIndex = 0,
        };
        private readonly CheckBox _block = new() { Content = "보의 모서리 부품", IsChecked = true };
        private readonly CheckBox _names = new() { Content = "이름 보기", IsChecked = true };

        // The sentences of the axes, which are run one text after another
        private const string FirstSentences =
            "SPLIT horizontal AT p5 INTO horizontal, rest\n"
            + "DEFINE horizontal AS horizontal, rest\n"
            + "MOVE p5 BY (0, 0, 1.5)";
        private readonly Button _undo = new() { Content = "되돌리기  ·  Ctrl+Z" };
        private readonly TextBox _sentences = CreateTextBox("");
        private readonly TextBox _input = CreateTextBox(FirstSentences);
        private readonly TextBlock _inputError = new() { TextWrapping = TextWrapping.Wrap };

        // The text of a Rule, which is used while it is typed
        private readonly Grid _editor = new() { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 6d };
        private readonly TextBox _text = CreateTextBox(DemoScene.WindowText);
        private readonly TextBlock _error = new() { MinHeight = 40d, TextWrapping = TextWrapping.Wrap };
        private readonly Grid _side = new() { Width = 420d, RowSpacing = 12d };

        private static readonly IBrush _muted = new SolidColorBrush(Color.Parse("#A9B2BC"));
        private static readonly IBrush _wrong = new SolidColorBrush(Color.Parse("#FF8A7A"));


        // Content
        public DemoWindow()
        {
            Title = "LineCraft";
            Width = 1320;
            Height = 860;
            MinWidth = 960;
            MinHeight = 640;
            Background = new SolidColorBrush(Color.Parse("#1B1D20"));
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _rule.SelectionChanged += (_, _) => UpdateRule();
            _text.TextChanged += (_, _) => UpdateRule();
            _block.Click += (_, _) => _viewport.Edit(scene => scene.SetBlock(_block.IsChecked == true));
            _names.Click += (_, _) =>
            {
                _viewport.ShowsNames = _names.IsChecked == true;
                _viewport.InvalidateVisual();
            };
            _undo.Click += (_, _) => _viewport.Edit(scene => scene.Undo());
            // The text boxes would take these keys for themselves.
            AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);

            var reset = new Button { Content = "처음으로" };
            reset.Click += (_, _) =>
            {
                _viewport.Reset();
                (_rule.SelectedIndex, _block.IsChecked, _text.Text) = (0, true, DemoScene.WindowText);
                (_input.Text, _inputError.Text) = (FirstSentences, null);
            };
            _viewport.Changed += UpdateTexts;

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14d };
            tools.Children.AddRange(new Control[] { _rule, _block, _names, reset, _undo });
            var hint = new TextBlock
            {
                Text = "흰 점은 노드, 검은 점은 선에 붙은 점입니다. 끌어서 옮기면 구조물이 따라옵니다. "
                    + "선을 두 번 누르면 점이 생기고, 검은 점을 오른쪽 버튼으로 누르면 없어집니다. "
                    + "이 조작은 모두 오른쪽의 문장이 됩니다. 빈 곳을 끌면 시점이 돌고, 휠로 확대합니다.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = _muted,
            };

            _sentences.IsReadOnly = true;
            _input.Height = 84d;
            var run = new Button { Content = "실행  ·  Ctrl+Enter" };
            run.Click += (_, _) => RunSentences();
            var axes = CreateRows(
                "Auto,*,Auto,Auto,Auto", CreateLabel("축의 문장 (GDL)"), _sentences, _input, run, _inputError);
            Fill(_editor, CreateLabel("Rule의 글 (SDL)"), _text, _error);
            _side.RowDefinitions = new RowDefinitions("*,Auto");
            Fill(_side, axes, _editor);
            var middle = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12d };
            Grid.SetColumn(_side, 1);
            middle.Children.AddRange(new Control[] { _viewport, _side });

            var root = CreateRows("Auto,Auto,*,Auto", tools, hint, middle, _status);
            (root.Margin, root.RowSpacing) = (new Thickness(20d), 12d);

            Content = root;
            _editor.IsVisible = false;
            UpdateTexts();
        }

        private static TextBox CreateTextBox(string text) => new()
        {
            Text = text,
            AcceptsReturn = true,
            FontFamily = new FontFamily("Consolas, Malgun Gothic"),
            FontSize = 12d,
            TextWrapping = TextWrapping.NoWrap,
        };

        private static TextBlock CreateLabel(string text) => new() { Text = text, Foreground = _muted };

        private static Grid CreateRows(string rows, params Control[] children)
        {
            var grid = new Grid { RowDefinitions = new RowDefinitions(rows), RowSpacing = 6d };
            Fill(grid, children);
            return grid;
        }

        private static void Fill(Grid grid, params Control[] children)
        {
            grid.Children.AddRange(children);
            for (int i = 0; i < children.Length; i++) Grid.SetRow(children[i], i);
        }

        private void OnShortcut(object sender, KeyEventArgs e)
        {
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            if (e.Key == Key.Enter && _input.IsFocused) RunSentences();
            else if (e.Key == Key.Z && !_input.IsFocused && !_text.IsFocused) _viewport.Edit(scene => scene.Undo());
            else return;
            e.Handled = true;
        }

        private void RunSentences()
        {
            string error = null;
            _viewport.Edit(scene => scene.TryRun(_input.Text ?? "", out error));
            (_inputError.Text, _inputError.Foreground) = (error, _wrong);
        }

        private void UpdateRule()
        {
            var rule = (WindowRule)_rule.SelectedIndex;
            string error = null;
            _viewport.Edit(scene =>
            {
                if (rule == WindowRule.Text) scene.TryUseText(_text.Text ?? "", out error);
                else scene.SetRule(rule);
            });

            _editor.IsVisible = rule == WindowRule.Text;
            _side.RowDefinitions = new RowDefinitions(_editor.IsVisible ? "*,*" : "*,Auto");
            (_error.Text, _error.Foreground) = (error ?? "고치는 대로 적용됩니다.", error == null ? _muted : _wrong);
        }

        private void UpdateTexts()
        {
            var scene = _viewport.Scene;
            var sentences = string.Join("\n", scene.Editor.Sentences);
            if (_sentences.Text != sentences)
            {
                // The last sentence comes into view, from its start.
                _sentences.Text = sentences;
                _sentences.CaretIndex = sentences.LastIndexOf('\n') + 1;
            }

            _undo.IsEnabled = scene.Editor.CanUndo;
            _status.Text = $"세로 살 {scene.GetBars(scene.Up).Length}개   "
                + $"가로 살 {scene.GetBars(scene.Across).Length}개   "
                + $"판 {scene.GetPanes().Length}개   "
                + $"보 {scene.BeamStructure.Blueprint.Shapes.Count}개      "
                + $"마지막 편집에서 바뀐 메시 {scene.ChangedBars}개";
        }
    }
}
