using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    internal class DemoWindow : Window
    {
        // Internal
        private readonly LaneTableView _table = new();
        private readonly SceneViewport _viewport = new();
        private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center };
        // In the order of RoadEdit.
        private readonly ComboBox _edit = new()
        {
            ItemsSource = new[] { "zone으로 덮기", "바깥 차로 빼기", "zone 끼워 넣기", "안쪽 차로 빼기" },
            SelectedIndex = 0,
        };
        // In the order of BaselineShape.
        private readonly ComboBox _shape = new()
        {
            ItemsSource = new[] { "곧은 기준선", "굽은 기준선", "두 번 굽은 기준선" },
            SelectedIndex = 0,
        };
        private readonly CheckBox _triangles = new() { Content = "삼각형 보기" };


        // Content
        public DemoWindow()
        {
            Title = "UniTraffic";
            Width = 1240;
            Height = 860;
            MinWidth = 820;
            MinHeight = 600;
            Background = new SolidColorBrush(Color.Parse("#232323"));
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _edit.SelectionChanged += (_, _) => ShowRoad();
            _shape.SelectionChanged += (_, _) => ShowRoad();
            _triangles.Click += (_, _) => _viewport.ShowsTriangles = _triangles.IsChecked == true;
            _viewport.Changed += Update;

            var reset = new Button { Content = "처음 자리로" };
            reset.Click += (_, _) =>
            {
                _viewport.ResetView();
                ShowRoad();
            };

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14d };
            tools.Children.AddRange(new Control[] { _edit, _shape, _triangles, reset });
            var hint = new TextBlock
            {
                Text = "위는 차로 표, 아래는 그 표로 만든 메시입니다. 흰 점은 기준선의 양 끝이며, 끌면 기준선이 돌고 도로가 "
                    + "따라옵니다. 빈 곳을 끌면 시점이 돌고, 오른쪽 버튼으로 끌면 옮겨지며, 휠로 확대합니다.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.Parse("#A9B2BC")),
            };

            var root = new Grid
            {
                Margin = new Thickness(20d),
                RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"),
                RowSpacing = 12d,
            };
            root.Children.AddRange(new Control[] { tools, hint, _table, _viewport, _status });
            for (int i = 0; i < root.Children.Count; i++) Grid.SetRow(root.Children[i], i);

            Content = root;
            Update();
        }

        private void ShowRoad() =>
            _viewport.Show((RoadEdit)_edit.SelectedIndex, (BaselineShape)_shape.SelectedIndex);

        private void Update()
        {
            var scene = _viewport.Scene;
            var blueprint = scene.RoadMesh.Structure.Blueprint;
            _table.Road = scene.Road;
            _status.Text = $"도로 길이 {scene.Road.Length:0.0} m   "
                + $"면 {blueprint.Surfaces.Count}개   "
                + $"선 {blueprint.Shapes.Count}개   "
                + $"삼각형 {scene.Mesh.Indices.Values.Sum(indices => indices.Count) / 3}개";
        }
    }
}
