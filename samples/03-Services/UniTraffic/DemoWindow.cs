using System;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    internal class DemoWindow : Window
    {
        // Internal
        private readonly SceneViewport _viewport = new(new RoadScene(RoadKind.OuterEnds, SpineShape.Straight));
        private readonly TextBlock _status = new()
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // As high for one line as for two, so that the ground does not move under the pointer with another tool.
        private readonly TextBlock _hint = new()
        {
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19d,
            MinHeight = 38d,
            Foreground = new SolidColorBrush(Color.Parse("#A9B2BC")),
        };
        // It stays while the other menu is open.
        private readonly DraftScene _draft = new();
        private readonly TabStrip _menus = new() { ItemsSource = new[] { "보기", "만들기" }, SelectedIndex = 0 };
        private bool IsMaking => _menus.SelectedIndex == 1;

        // View
        // In the order of RoadKind, and then of JunctionKind. The city comes last.
        private readonly ComboBox _scenes = new()
        {
            ItemsSource = new[]
            {
                "도로: 바깥 차선이 끝남", "도로: 안쪽 차선이 끊김", "도로: 차선이 옮겨 감", "도로: 차선이 갈라져 나감",
                "도로: 두 갈래로 갈라짐", "도로: 차선이 들어와 합쳐짐",
                "교차로: 4차선끼리", "교차로: 4차선과 2차선", "교차로: 3차선과 2차선", "교차로: 삼거리",
                "교차로: 지나가는 도로", "교차로: 오거리", "교차로: 안쪽 차선이 빈 도로",
                "도시: 서울 시청역",
            },
            SelectedIndex = 0,
            Width = 215d,
        };
        // In the order of SpineShape.
        private readonly ComboBox _shape = new()
        {
            ItemsSource = new[] { "곧은 Spine", "굽은 Spine", "두 번 굽은 Spine" },
            SelectedIndex = 0,
        };

        // Make
        private readonly RoadTools _tools;
        private readonly TextPanel _texts;
        private readonly CheckBox _showsTexts = new() { Content = "TDL 보기", IsChecked = true };
        private readonly Button _undo = new() { Content = "되돌리기  ·  Ctrl+Z" };
        private readonly Button _eraseAll = new() { Content = "모두 지우기" };
        private readonly Button _copy = new() { Content = "행동 복사" };

        // Both
        private readonly CheckBox _triangles = new() { Content = "삼각형 보기" };
        private readonly CheckBox _lanes = new() { Content = "차선 보기", IsChecked = true };
        private readonly CheckBox _regions = new() { Content = "격자 보기" };


        // Content
        public DemoWindow()
        {
            Title = "UniTraffic";
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://UniEngine.UniTraffic.Sample/UniTraffic.ico")));
            Width = 1240;
            Height = 860;
            MinWidth = 920;
            MinHeight = 680;
            Background = new SolidColorBrush(Color.Parse("#232323"));
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _menus.SelectionChanged += (_, _) =>
            {
                _viewport.ResetView();
                ShowScene();
            };
            _tools = new RoadTools(_draft) { Margin = new Thickness(14d) };
            _tools.Changed += _viewport.Refresh;
            _tools.HintChanged += Update;
            _texts = new TextPanel(_draft)
            {
                Width = 330d,
                Margin = new Thickness(14d, 14d, 14d, 114d),
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            _draft.Edited += Follow;
            _showsTexts.Click += (_, _) => Update();
            _undo.Click += (_, _) => _draft.Undo();
            _eraseAll.Click += (_, _) => _draft.EraseAll();
            // A text box would take these keys for itself.
            AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
            _copy.Click += (_, _) => Copy();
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
            tools.Children.AddRange(new Control[]
            {
                _scenes, _shape, _undo, _eraseAll, _copy, _showsTexts, _lanes, _regions, _triangles, reset,
            });

            var root = new Grid
            {
                Margin = new Thickness(20d),
                RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"),
                RowSpacing = 12d,
            };
            root.Children.AddRange(new Control[] { _menus, tools, _hint, _viewport, _status });
            for (int i = 0; i < root.Children.Count; i++) Grid.SetRow(root.Children[i], i);
            // They lie on the ground.
            foreach (var panel in new Control[] { _texts, _tools })
            {
                Grid.SetRow(panel, Grid.GetRow(_viewport));
                root.Children.Add(panel);
            }

            Content = root;
            Update();
        }

        private void ShowScene()
        {
            var (before, index) = (_viewport.Scene, _scenes.SelectedIndex);
            var (roads, junctions) = (Enum.GetValues<RoadKind>().Length, Enum.GetValues<JunctionKind>().Length);
            _draft.Stop();
            _viewport.Show(IsMaking ? _draft
                : index < roads ? new RoadScene((RoadKind)index, (SpineShape)_shape.SelectedIndex)
                : index < roads + junctions ? new JunctionScene((JunctionKind)(index - roads))
                : new StationScene());
            if (before != _draft) before.Dispose();
        }

        // After each text, wherever it comes from.
        private void Follow()
        {
            _tools.Follow();
            _texts.Follow();
            if (IsMaking) _viewport.Refresh();
        }

        // Another program can hold the clipboard, and the roads do not get lost for that.
        private async void Copy()
        {
            try
            {
                await Clipboard.SetTextAsync(_draft.Text);
                // The text stays there when the window is closed.
                await Clipboard.FlushAsync();
                _status.Text = $"TDL {_draft.Text.Split('\n').Length}줄을 복사했습니다.";
            }
            catch (Exception exception)
            {
                _status.Text = $"복사하지 못했습니다. {exception.Message}";
            }
        }

        private void OnShortcut(object sender, KeyEventArgs e)
        {
            if (!IsMaking || !e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            if (e.Key == Key.Enter && _texts.IsTyping) _texts.Run();
            else if (e.Key == Key.Z && !_texts.IsTyping) _draft.Undo();
            else return;
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key == Key.Escape) _viewport.Cancel();
        }

        private void Update()
        {
            var scene = _viewport.Scene;
            _scenes.IsVisible = !IsMaking;
            _shape.IsVisible = scene is RoadScene;
            foreach (var control in new Control[] { _tools, _undo, _eraseAll, _copy, _showsTexts })
                control.IsVisible = IsMaking;
            _texts.IsVisible = IsMaking && _showsTexts.IsChecked == true;
            _undo.IsEnabled = _draft.CanUndo;
            _eraseAll.IsEnabled = !_draft.IsEmpty;
            _hint.Text = (IsMaking
                ? _draft.Tool switch
                {
                    DraftTool.None => "아래쪽에서 도구를 고르세요. ",
                    DraftTool.Create => "땅을 차례로 누르면 길이 이어지고, 있는 길을 누르면 거기에 잇습니다. "
                        + "오른쪽 버튼으로 끊고, Esc로 도구를 내려놓습니다. ",
                    DraftTool.Extend => "길의 차선을 누른 뒤 땅을 누르면 그 차선에서 길이 갈라집니다. "
                        + "오른쪽 버튼으로 끊고, Esc로 도구를 내려놓습니다. ",
                    DraftTool.Move => "흰 점을 끌면 거기에 닿은 길이 따라옵니다. 끄는 동안 Esc를 누르면 처음 자리로 돌아가고 "
                        + "도구를 내려놓습니다. ",
                    _ => "길을 누르면 그 길이 없어지고 남은 길끼리 다시 이어집니다. 교차로나 꺾인 곳을 누르면 거기만 "
                        + "없어지고 길은 그 앞에서 끝납니다. ",
                }
                : "빨간 선은 Avenue의 Spine이고, 화살표는 차선입니다. 흰 점은 Spine의 끝이며, 끌면 Spine이 돌고 도로와 "
                    + "교차로가 따라옵니다. ") + "빈 곳을 끌면 시점이 돌고, 오른쪽 버튼으로 끌면 옮겨지며, 휠로 확대합니다.";
            var built = scene.Changed.Count(region => region.Element != null);
            _status.Text = (IsMaking ? (_tools.Hint ?? DescribeDraft()) + "   " : "")
                + $"Avenue {scene.Avenues.Count}개   차선 {scene.Lanes.Count}개   "
                + $"격자 {scene.Builders.Builders.Count}칸 (방금 그린 칸 {built})   "
                + $"삼각형 {scene.Mesh.Indices.Values.Sum(indices => indices.Count) / 3}개";
        }

        // Of the road that branches off, for its vehicles.
        private string DescribeWay()
        {
            var ways = _draft.Manipulator.Next?.Template.Lanes.Select(lane => lane.Direction).Distinct().ToArray();
            return ways?.Length != 1 ? "오가는 길"
                : ways[0] == LaneDirection.Forward ? "빠져나가는 길" : "들어오는 길";
        }

        private string DescribeDraft() => (_draft.IsDrawing, _draft.CanDraw) switch
        {
            _ when _draft.Tool == DraftTool.None => "고른 도구가 없습니다.",
            _ when _draft.Tool == DraftTool.Move => "옮길 점을 끄세요.",
            _ when _draft.Tool == DraftTool.Erase => _draft.Erased switch
            {
                Avenue => "이 길을 지웁니다.",
                Junction => "이 교차로만 지웁니다. 길은 여기 앞에서 끝납니다.",
                _ => "지울 길이나 교차로를 가리키세요.",
            },
            _ when _draft.PointedLane is { } pointed => _draft.Picked == null ? "이 차선을 고릅니다."
                : _draft.Picked.Lanes.Contains(pointed.Lanes[0]) ? "바깥쪽 차선을 누르면 빠집니다." : "이 차선도 함께 고릅니다.",
            _ when _draft.Picked is { } picked => _draft.CanDraw
                ? $"차선 {picked.Lanes.Count}개로 {DescribeWay()}, 길이 {Vector2.Distance(_draft.Start, _draft.End):0.0} m"
                : "여기로는 갈라질 수 없습니다. 너무 짧거나, 본선과 15° 안쪽이거나, 다른 차선을 가로지릅니다.",
            _ when _draft.IsPicking => "길이 갈라질 차선을 고르세요.",
            (false, true) => _draft.IsOnRoad ? "이 길에서 시작합니다." : "첫 점을 놓으세요.",
            (false, false) => "여기서는 시작할 수 없습니다.",
            (true, true) => $"길이 {Vector2.Distance(_draft.Start, _draft.End):0.0} m"
                + (_draft.IsOnRoad ? ", 이 길에 잇습니다." : ""),
            _ => "길을 낼 수 없습니다. 너무 짧거나, 다른 길과 30° 안쪽이거나, 이어질 차선이 없습니다.",
        };
    }
}
