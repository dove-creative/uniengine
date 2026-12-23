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
        private readonly SceneViewport _viewport = new();
        private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center };
        // In the order of RoadKind, and then of JunctionKind.
        private readonly ComboBox _scenes = new()
        {
            ItemsSource = new[]
            {
                "도로: 바깥 차선이 끝남", "도로: 안쪽 차선이 끊김", "도로: 차선이 옮겨 감", "도로: 차선이 갈라져 나감",
                "도로: 두 갈래로 갈라짐", "도로: 차선이 들어와 합쳐짐",
                "교차로: 4차선끼리", "교차로: 4차선과 2차선", "교차로: 3차선과 2차선", "교차로: 삼거리",
                "교차로: 지나가는 도로", "교차로: 오거리", "교차로: 안쪽 차선이 빈 도로",
            },
            SelectedIndex = 0,
        };
        // In the order of SpineShape.
        private readonly ComboBox _shape = new()
        {
            ItemsSource = new[] { "곧은 Spine", "굽은 Spine", "두 번 굽은 Spine" },
            SelectedIndex = 0,
        };
        private readonly CheckBox _triangles = new() { Content = "삼각형 보기" };
        private readonly CheckBox _lanes = new() { Content = "차선 보기", IsChecked = true };
        private readonly CheckBox _regions = new() { Content = "격자 보기" };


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
            _lanes.Click += (_, _) => _viewport.ShowsLanes = _lanes.IsChecked == true;
            _regions.Click += (_, _) => _viewport.ShowsRegions = _regions.IsChecked == true;
            _viewport.Changed += Update;

            var reset = new Button { Content = "처음 자리로" };
            reset.Click += (_, _) =>
            {
                _viewport.ResetView();
                ShowScene();
            };

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14d };
            tools.Children.AddRange(new Control[] { _scenes, _shape, _lanes, _regions, _triangles, reset });
            var hint = new TextBlock
            {
                Text = "빨간 선은 Avenue의 Spine이고, 화살표는 차선입니다. 흰 점은 Spine의 끝이며, 끌면 Spine이 돌고 도로와 "
                    + "교차로가 따라옵니다. 빈 곳을 끌면 시점이 돌고, 오른쪽 버튼으로 끌면 옮겨지며, 휠로 확대합니다.",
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
            Update();
        }

        private void ShowScene()
        {
            var roads = Enum.GetValues<RoadKind>().Length;
            var index = _scenes.SelectedIndex;
            _viewport.Show(index < roads
                ? new RoadScene((RoadKind)index, (SpineShape)_shape.SelectedIndex)
                : new JunctionScene((JunctionKind)(index - roads)));
        }

        private void Update()
        {
            var scene = _viewport.Scene;
            _shape.IsVisible = scene is RoadScene;
            var built = scene.Changed.Count(region => region.Element != null);
            _status.Text = $"Avenue {scene.Avenues.Count}개   차선 {scene.Lanes.Count}개   "
                + $"격자 {scene.Builders.Builders.Count}칸 (방금 그린 칸 {built})   "
                + $"삼각형 {scene.Mesh.Indices.Values.Sum(indices => indices.Count) / 3}개";
        }
    }
}
