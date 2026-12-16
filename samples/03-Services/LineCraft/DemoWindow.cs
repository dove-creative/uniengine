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
        private readonly RadioButton _cells = new() { Content = "칸 수 유지" };
        private readonly RadioButton _spacing = new() { Content = "간격 유지" };
        private readonly RadioButton _fixed = new() { Content = "정해 둔 자리" };
        private readonly CheckBox _block = new() { Content = "보의 모서리 부품", IsChecked = true };


        // Content
        public DemoWindow()
        {
            Title = "LineCraft";
            Width = 1180;
            Height = 820;
            MinWidth = 760;
            MinHeight = 540;
            Background = new SolidColorBrush(Color.Parse("#1B1D20"));
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            foreach (var (button, policy) in new[]
                { (_cells, MarkPolicy.Cells), (_spacing, MarkPolicy.Spacing), (_fixed, MarkPolicy.Fixed) })
                button.Click += (_, _) => _viewport.Edit(scene => scene.SetPolicy(policy));
            _block.Click += (_, _) => _viewport.Edit(scene => scene.SetBlock(_block.IsChecked == true));

            var reset = new Button { Content = "처음으로" };
            reset.Click += (_, _) =>
            {
                _block.IsChecked = true;
                _viewport.Reset();
            };
            _viewport.Changed += UpdateTexts;

            var label = new TextBlock { Text = "창의 가로축 중간 선", VerticalAlignment = VerticalAlignment.Center };
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14d };
            tools.Children.AddRange(new Control[] { label, _cells, _spacing, _fixed, _block, reset });
            var hint = new TextBlock
            {
                Text = "축의 흰 점은 양 끝과 모서리, 검은 점은 중간 선입니다. 끌어서 옮기면 구조물이 따라옵니다. "
                    + "빈 곳을 끌면 시점이 돌고, 휠로 확대합니다.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.Parse("#A9B2BC")),
            };

            var root = new Grid
            {
                Margin = new Thickness(20d),
                RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
                RowSpacing = 12d,
            };
            root.Children.AddRange(new Control[] { tools, hint, _viewport, _status });
            for (int i = 0; i < root.Children.Count; i++) Grid.SetRow(root.Children[i], i);

            Content = root;
            UpdateTexts();
        }

        private void UpdateTexts()
        {
            var scene = _viewport.Scene;
            _cells.IsChecked = scene.Policy == MarkPolicy.Cells;
            _spacing.IsChecked = scene.Policy == MarkPolicy.Spacing;
            _fixed.IsChecked = scene.Policy == MarkPolicy.Fixed;
            _status.Text = $"세로 살 {scene.Window.GetBars(scene.Up).Count}개   "
                + $"가로 살 {scene.Window.GetBars(scene.Across).Count}개   "
                + $"보 {scene.BeamStructure.GetBars(scene.Beam).Count}개      "
                + $"마지막 편집에서 바뀐 살과 보 {scene.ChangedBars}개";
        }
    }
}
