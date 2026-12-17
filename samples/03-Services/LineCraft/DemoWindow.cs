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
        private readonly CheckBox _frame = new() { Content = "직접 쓴 Rule로 창살 만들기" };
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

            _frame.Click += (_, _) => _viewport.Edit(scene => scene.SetFrame(_frame.IsChecked == true));
            _block.Click += (_, _) => _viewport.Edit(scene => scene.SetBlock(_block.IsChecked == true));

            var reset = new Button { Content = "처음으로" };
            reset.Click += (_, _) =>
            {
                (_frame.IsChecked, _block.IsChecked) = (false, true);
                _viewport.Reset();
            };
            _viewport.Changed += UpdateTexts;

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14d };
            tools.Children.AddRange(new Control[] { _frame, _block, reset });
            var hint = new TextBlock
            {
                Text = "흰 점은 노드, 검은 점은 선에 추가한 점입니다. 끌어서 옮기면 구조물이 따라옵니다. "
                    + "선을 두 번 누르면 점이 생기고, 검은 점을 오른쪽 버튼으로 누르면 없어집니다. "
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
            _status.Text = $"세로 살 {scene.GetBars(scene.Up).Length}개   "
                + $"가로 살 {scene.GetBars(scene.Across).Length}개   "
                + $"보 {scene.BeamStructure.Blueprint.Shapes.Count}개      "
                + $"마지막 편집에서 바뀐 살과 보 {scene.ChangedBars}개";
        }
    }
}
