using System;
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
        // In the order of RoadEdit, and then of JunctionKind.
        private readonly ComboBox _scenes = new()
        {
            ItemsSource = new[]
            {
                "도로: zone으로 덮기", "도로: 바깥 차로 빼기", "도로: zone 끼워 넣기", "도로: 안쪽 차로 빼기",
                "교차로: 4차로끼리", "교차로: 4차로와 2차로", "교차로: 3차로와 2차로", "교차로: 삼거리",
                "교차로: 지나가는 도로", "교차로: 오거리", "교차로: zone이 닿는 도로",
            },
            SelectedIndex = 0,
        };
        // In the order of BaselineShape.
        private readonly ComboBox _shape = new()
        {
            ItemsSource = new[] { "곧은 기준선", "굽은 기준선", "두 번 굽은 기준선" },
            SelectedIndex = 0,
        };
        private readonly CheckBox _triangles = new() { Content = "삼각형 보기" };
        private readonly CheckBox _ways = new() { Content = "차가 다니는 길 보기" };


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

            _scenes.SelectionChanged += (_, _) => ShowScene();
            _shape.SelectionChanged += (_, _) => ShowScene();
            _triangles.Click += (_, _) => _viewport.ShowsTriangles = _triangles.IsChecked == true;
            _ways.Click += (_, _) => _viewport.ShowsWays = _ways.IsChecked == true;
            _viewport.Changed += Update;

            var reset = new Button { Content = "처음 자리로" };
            reset.Click += (_, _) =>
            {
                _viewport.ResetView();
                ShowScene();
            };

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14d };
            tools.Children.AddRange(new Control[] { _scenes, _shape, _ways, _triangles, reset });
            var hint = new TextBlock
            {
                Text = "도로는 차로 표와 그 표로 만든 메시를 함께 보여 줍니다. 흰 점은 기준선의 끝이며, 끌면 기준선이 돌고 "
                    + "도로와 교차로가 따라옵니다. 빈 곳을 끌면 시점이 돌고, 오른쪽 버튼으로 끌면 옮겨지며, 휠로 확대합니다.",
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

        private void ShowScene()
        {
            var edits = Enum.GetValues<RoadEdit>().Length;
            var index = _scenes.SelectedIndex;
            _viewport.Show(index < edits
                ? new RoadScene((RoadEdit)index, (BaselineShape)_shape.SelectedIndex)
                : new JunctionScene((JunctionKind)(index - edits)));
        }

        private void Update()
        {
            var scene = _viewport.Scene;
            var blueprints = scene.Structures.Select(structure => structure.Blueprint).ToArray();
            var road = (scene as RoadScene)?.Road;
            (_table.Road, _table.IsVisible, _shape.IsVisible) = (road, road != null, road != null);
            _ways.IsVisible = road == null;
            _status.Text = (road != null ? $"도로 길이 {road.Length:0.0} m   " : $"차로 연결 {scene.Ways.Count}개   ")
                + $"면 {blueprints.Sum(blueprint => blueprint.Surfaces.Count + blueprint.Areas.Count)}개   "
                + $"선 {blueprints.Sum(blueprint => blueprint.Shapes.Count)}개   "
                + $"삼각형 {scene.Mesh.Indices.Values.Sum(indices => indices.Count) / 3}개";
        }
    }
}
