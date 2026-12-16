using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace BlackThunder.UniEngine.Samples.Mep
{
    internal class DemoWindow : Window
    {
        // Internal
        private const string PointHint =
            "창문의 변을 누르면 점이 생기고, 흰 점을 누르면 그 점이 없어집니다. 점과 변, 창문은 끌어서 옮깁니다.";
        private const string RingHint = "창틀의 변을 누르면 그 자리에 고리가 붙습니다. 창문을 끌면 고리도 따라옵니다.";
        private const string FinishedHint = "편집 구조를 저장하고 없앤 상태입니다. 지금 보이는 것은 출력해 둔 메시입니다.";
        private readonly MeshViewport _viewport = new();
        private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly RadioButton _pointTool = new() { Content = "점 편집", IsChecked = true };
        private readonly RadioButton _ringTool = new() { Content = "고리 달기" };
        private readonly Button _editing = new();


        // Content
        public DemoWindow()
        {
            Title = "UniEngine · MEP";
            Width = 1100;
            Height = 780;
            MinWidth = 720;
            MinHeight = 520;
            Background = new SolidColorBrush(Color.Parse("#0B1422"));
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            _hint.Foreground = new SolidColorBrush(Color.Parse("#97A9BE"));

            var reset = new Button { Content = "처음으로" };
            reset.Click += (_, _) => _viewport.Reset();
            _editing.Click += (_, _) => _viewport.ToggleEditing();
            _pointTool.IsCheckedChanged += (_, _) => SelectTool();
            _viewport.Changed += UpdateTexts;

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12d };
            tools.Children.AddRange(new Control[] { _pointTool, _ringTool, _editing, reset });
            var root = new Grid
            {
                Margin = new Thickness(20d),
                RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
                RowSpacing = 12d,
            };
            root.Children.AddRange(new Control[] { tools, _hint, _viewport, _status });
            for (int i = 0; i < root.Children.Count; i++) Grid.SetRow(root.Children[i], i);

            Content = root;
            UpdateTexts();
        }

        private void SelectTool()
        {
            _viewport.Tool = _pointTool.IsChecked == true ? DemoTool.Point : DemoTool.Ring;
            _viewport.InvalidateVisual();
            UpdateTexts();
        }

        private void UpdateTexts()
        {
            var scene = _viewport.Scene;
            _editing.Content = scene.IsEditing ? "편집 끝내기" : "다시 편집";
            _pointTool.IsEnabled = _ringTool.IsEnabled = scene.IsEditing;
            _hint.Text = !scene.IsEditing ? FinishedHint : _viewport.Tool == DemoTool.Point ? PointHint : RingHint;
            _hint.Text += " 빈 곳이나 오른쪽 버튼으로 끌면 시점이 돕니다.";
            _status.Text = scene.IsEditing
                ? $"마지막 편집의 변경 알림   벽 {scene.WallReports}회  →  창틀 {scene.FrameReports}회  →  "
                    + $"고리 {scene.Rings.Count}개 중 {scene.MovedRings}개"
                : $"출력한 메시   정점 {scene.Mesh.Positions.Count}개";
        }
    }
}
