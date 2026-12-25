using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace BlackThunder.UniEngine.Samples.GeoSystem
{
    // Draws with the mouse and shows the sentences of GDL that come from it. Typed sentences do the same.
    internal class EditorWindow : Window
    {
        // Internal
        private const string Example =
            "DEFINE point a AS (1, 1)\nDEFINE point b AS (9, 1)\n"
            + "DEFINE line road FROM a, b WITH quadratic((5, 7))\n"
            + "DEFINE point gate ON road AT 3\nMOVE b BY (2, 1)";
        private static readonly KeyModifiers[] _keys = { KeyModifiers.Alt, KeyModifiers.Control, KeyModifiers.Shift };

        private readonly EditorScene _scene = new();
        private readonly EditorViewport _viewport;
        // It can be selected and copied, to be run again somewhere else.
        private readonly TextBox _sentences = new()
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = new FontFamily("Consolas, Malgun Gothic"),
            FontSize = 12d,
        };
        private readonly TextBox _text = new()
        {
            Text = Example,
            AcceptsReturn = true,
            Height = 128d,
            FontFamily = new FontFamily("Consolas, Malgun Gothic"),
            FontSize = 12d,
        };
        private readonly TextBlock _error = new()
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#FF8A80"),
        };
        private readonly TextBlock _hint = new()
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#A8BBD0"),
        };
        private readonly Button _undo = new() { Content = "되돌리기  ·  Ctrl+Z" };
        private readonly ComboBox _mode = new() { ItemsSource = new[] { "그리기", "고르기" }, SelectedIndex = 0 };
        private readonly ComboBox _key = new() { ItemsSource = new[] { "Alt", "Ctrl", "Shift" }, SelectedIndex = 0 };


        // Content --------------------
        public EditorWindow()
        {
            Title = "GeoSystem · GDL 편집기";
            (Width, Height, MinWidth, MinHeight) = (1240, 800, 940, 600);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Brush.Parse("#0B1422");
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            _viewport = new EditorViewport(_scene);

            var snaps = new CheckBox { Content = "0.5 칸에 맞추기", IsChecked = true };
            var run = new Button { Content = "실행  ·  Ctrl+Enter" };
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12d };
            tools.Children.AddRange(new Control[] { _mode, Label("선에 붙이는 키"), _key, snaps, _undo });

            var side = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto,Auto"), RowSpacing = 8d };
            side.Children.AddRange(new Control[]
            {
                Label("실행한 문장"), _sentences, Label("문장 쓰기"), _text, run, _error,
            });
            for (int i = 0; i < side.Children.Count; i++) Grid.SetRow(side.Children[i], i);

            var root = new Grid
            {
                Margin = new Thickness(20d),
                RowDefinitions = new RowDefinitions("Auto,*,Auto"),
                ColumnDefinitions = new ColumnDefinitions("*,360"),
                RowSpacing = 12d,
                ColumnSpacing = 18d,
            };
            root.Children.AddRange(new Control[] { tools, _viewport, side, _hint });
            Grid.SetColumnSpan(tools, 2);
            Grid.SetRow(_viewport, 1);
            Grid.SetRow(side, 1);
            Grid.SetColumn(side, 1);
            Grid.SetRow(_hint, 2);
            Grid.SetColumnSpan(_hint, 2);
            Content = root;

            _mode.SelectionChanged += (_, _) => _scene.SetDrawing(_mode.SelectedIndex == 0);
            _key.SelectionChanged += (_, _) => _viewport.AttachingKey = _keys[_key.SelectedIndex];
            snaps.Click += (_, _) => _scene.SnapsToGrid = snaps.IsChecked == true;
            _undo.Click += (_, _) => _scene.Undo();
            run.Click += (_, _) => _scene.Run(_text.Text ?? "");
            // The text box would take these keys for itself.
            AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
            _scene.Changed += Refresh;
            Closed += (_, _) =>
            {
                _scene.Changed -= Refresh;
                _scene.Dispose();
            };
            Refresh();
        }

        private static TextBlock Label(string text) =>
            new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#A8BBD0") };

        private void OnShortcut(object sender, KeyEventArgs e)
        {
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            if (e.Key == Key.Enter && _text.IsFocused) _scene.Run(_text.Text ?? "");
            else if (e.Key == Key.Z && !_text.IsFocused) _scene.Undo();
            else return;
            e.Handled = true;
        }

        private void Refresh()
        {
            var sentences = string.Join('\n', _scene.Editor.Sentences);
            if (_sentences.Text != sentences)
            {
                // The last sentence comes into view, from its start.
                _sentences.Text = sentences;
                _sentences.CaretIndex = sentences.LastIndexOf('\n') + 1;
            }

            _undo.IsEnabled = _scene.Editor.CanUndo;
            _error.Text = _scene.Error;
            _hint.Text = (_scene.IsDrawing
                ? $"누를 때마다 점이 놓이고 앞의 점과 이어집니다. 선의 중간을 누르면 그 자리에서 나뉘고, {_key.SelectedItem} 키를 "
                    + "누른 채 누르면 나누지 않고 붙이기만 합니다. 오른쪽 버튼이나 Esc로 끊습니다."
                : "점과 선을 눌러 고르고 Shift로 더 고릅니다. 고른 것과 보라색 손잡이를 끌면 옮겨지고, Delete로 이어진 "
                    + "것까지, Shift+Delete로 그것만 지웁니다. 문장에서는 selected로 씁니다.")
                + " 휠로 확대하고 가운데 버튼으로 옮깁니다.";
            _viewport.InvalidateVisual();
        }
    }
}
