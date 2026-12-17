using Avalonia;
using Avalonia.Controls;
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
            ItemsSource = new[] { "GridRule로 만든 창살", "직접 쓴 Rule로 만든 창살", "글(DSL)로 쓴 Rule로 만든 창살" },
            SelectedIndex = 0,
        };
        private readonly CheckBox _block = new() { Content = "보의 모서리 부품", IsChecked = true };

        // The text of a Rule, which is used while it is typed
        private readonly Grid _editor = new()
        {
            RowDefinitions = new RowDefinitions("*,Auto"),
            RowSpacing = 8d,
            Width = 400d,
        };
        private readonly TextBox _text = new()
        {
            Text = DemoScene.WindowText,
            AcceptsReturn = true,
            FontFamily = new FontFamily("Consolas, Malgun Gothic"),
            FontSize = 13d,
            TextWrapping = TextWrapping.NoWrap,
        };
        private readonly TextBlock _error = new() { MinHeight = 40d, TextWrapping = TextWrapping.Wrap };


        // Content
        public DemoWindow()
        {
            Title = "LineCraft";
            Width = 1180;
            Height = 820;
            MinWidth = 860;
            MinHeight = 540;
            Background = new SolidColorBrush(Color.Parse("#1B1D20"));
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _rule.SelectionChanged += (_, _) => UpdateRule();
            _text.TextChanged += (_, _) => UpdateRule();
            _block.Click += (_, _) => _viewport.Edit(scene => scene.SetBlock(_block.IsChecked == true));

            var reset = new Button { Content = "처음으로" };
            reset.Click += (_, _) =>
            {
                _viewport.Reset();
                (_rule.SelectedIndex, _block.IsChecked, _text.Text) = (0, true, DemoScene.WindowText);
            };
            _viewport.Changed += UpdateTexts;

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14d };
            tools.Children.AddRange(new Control[] { _rule, _block, reset });
            var hint = new TextBlock
            {
                Text = "흰 점은 노드, 검은 점은 선에 추가한 점입니다. 끌어서 옮기면 구조물이 따라옵니다. "
                    + "선을 두 번 누르면 점이 생기고, 검은 점을 오른쪽 버튼으로 누르면 없어집니다. "
                    + "빈 곳을 끌면 시점이 돌고, 휠로 확대합니다.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.Parse("#A9B2BC")),
            };

            Grid.SetRow(_error, 1);
            _editor.Children.AddRange(new Control[] { _text, _error });
            var middle = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12d };
            Grid.SetColumn(_editor, 1);
            middle.Children.AddRange(new Control[] { _viewport, _editor });

            var root = new Grid
            {
                Margin = new Thickness(20d),
                RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
                RowSpacing = 12d,
            };
            root.Children.AddRange(new Control[] { tools, hint, middle, _status });
            for (int i = 0; i < root.Children.Count; i++) Grid.SetRow(root.Children[i], i);

            Content = root;
            _editor.IsVisible = false;
            UpdateTexts();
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
            _error.Text = error ?? "고치는 대로 적용됩니다.";
            _error.Foreground = new SolidColorBrush(Color.Parse(error == null ? "#A9B2BC" : "#FF8A7A"));
        }

        private void UpdateTexts()
        {
            var scene = _viewport.Scene;
            _status.Text = $"세로 살 {scene.GetBars(scene.Up).Length}개   "
                + $"가로 살 {scene.GetBars(scene.Across).Length}개   "
                + $"판 {scene.GetPanes().Length}개   "
                + $"보 {scene.BeamStructure.Blueprint.Shapes.Count}개      "
                + $"마지막 편집에서 바뀐 메시 {scene.ChangedBars}개";
        }
    }
}
