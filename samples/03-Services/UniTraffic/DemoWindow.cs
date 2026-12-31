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
using BlackThunder.UniEngine.SelectionSystem;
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
        // A key that is held comes again and again, and would put the bulldozer away at once.
        private bool _isBulldozeHeld;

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
        // Each menu keeps its own choice, in the order of the menus. Roads are made without the lanes at first.
        private readonly bool[] _showsLanes = { true, false };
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
                _lanes.IsChecked = _viewport.ShowsLanes = _showsLanes[_menus.SelectedIndex];
                ShowScene();
            };
            _tools = new RoadTools(_draft) { Margin = new Thickness(14d) };
            _tools.HintChanged += Update;
            // What is begun has ended then.
            _draft.LineChanged += () =>
            {
                if (IsMaking) _viewport.Refresh();
                _viewport.Look();
            };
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
            AddHandler(KeyDownEvent, OnViewKey, RoutingStrategies.Tunnel);
            AddHandler(KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel);
            // Another window hears it when they are let go.
            Deactivated += (_, _) =>
            {
                _isBulldozeHeld = false;
                _viewport.ReleaseKeys();
                _viewport.Keep(KeyModifiers.None);
            };
            _copy.Click += (_, _) => Copy();
            _scenes.SelectionChanged += (_, _) => ShowScene();
            _shape.SelectionChanged += (_, _) => ShowScene();
            _triangles.Click += (_, _) => _viewport.ShowsTriangles = _triangles.IsChecked == true;
            _lanes.Click += (_, _) =>
                _viewport.ShowsLanes = _showsLanes[_menus.SelectedIndex] = _lanes.IsChecked == true;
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

        // Wherever the last click went, unless the key writes something or chooses from a list.
        private void OnViewKey(object sender, KeyEventArgs e)
        {
            _viewport.Keep(e.KeyModifiers | GetModifier(e.Key));
            if (IsMaking && e.Source is not TextBox && !e.KeyModifiers.HasFlag(KeyModifiers.Control)
                && GetSpineType(e.Key) is { } type)
            {
                _tools.Take(type);
                e.Handled = true;
                return;
            }

            if (IsMaking && e.Source is not TextBox && e.KeyModifiers == KeyModifiers.None && e.Key == Key.B)
            {
                if (!_isBulldozeHeld) _tools.Bulldoze();
                _isBulldozeHeld = e.Handled = true;
                return;
            }

            if (IsMaking && e.Source is not TextBox && e.Key == Key.Delete)
            {
                _draft.EraseSelected();
                e.Handled = true;
                return;
            }

            var isArrow = e.Key is Key.Left or Key.Right or Key.Up or Key.Down;
            if (e.KeyModifiers != KeyModifiers.None || e.Source is TextBox
                || (isArrow && e.Source is ComboBox or ComboBoxItem or TabStripItem))
                return;

            e.Handled = _viewport.Press(e.Key);
        }

        private void OnKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.B) _isBulldozeHeld = false;
            _viewport.Release(e.Key);
            _viewport.Keep(e.KeyModifiers & ~GetModifier(e.Key));
        }

        private static SpineType? GetSpineType(Key key) => key switch
        {
            Key.D1 or Key.NumPad1 => SpineType.Straight,
            Key.D2 or Key.NumPad2 => SpineType.Quadratic,
            _ => null,
        };

        private static KeyModifiers GetModifier(Key key) => key switch
        {
            Key.LeftAlt or Key.RightAlt => KeyModifiers.Alt,
            Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control,
            Key.LeftShift or Key.RightShift => KeyModifiers.Shift,
            _ => KeyModifiers.None,
        };

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key == Key.Escape) _viewport.Stop();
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
            _hint.Text = IsMaking
                ? _draft.IsBulldozing
                    ? "불도저  ·  누르기: 가리킨 길이나 교차로를 바로 지웁니다.  끌기: 사각형에 닿은 길을 모두 지웁니다.\n"
                        + "Ctrl+Z: 되돌립니다.  B, Esc: 불도저를 끕니다.  1, 2: 직선, 곡선으로 긋습니다."
                : _draft.IsSelecting
                    ? "고르기  ·  누르기, 땅에서 끌기: 길과 교차로를 고릅니다(Shift 더하기, Alt 빼기).  길 끌기: 고른 길을 모두 옮깁니다(Shift 45°씩).\n"
                        + "Ctrl+누르기·끌기, Delete: 지웁니다.  Esc: 선택을 풉니다.  1, 2: 직선, 곡선으로 긋습니다.  B: 불도저."
                    : "긋기  ·  누르기: 긋고, 차선에서 갈라지고, ＋로 차선을 더합니다.  끌기: 흰 점·빨간 선·휘는 점(◇)·가장자리를 옮깁니다.  "
                        + "Ctrl+누르기: 지웁니다.  Alt: 차선을 당겨 지우고, 빨간 선을 휘고, 앞의 길과 같은 종류로 긋습니다.  Shift: 45°씩.  "
                        + "1, 2: 직선, 곡선. 다시 누르거나 Esc를 누르면 고르기로 갑니다.  B: 불도저."
                : "빨간 선은 Avenue의 Spine이고, 화살표는 차선입니다. 흰 점은 Spine의 끝이며, 끌면 Spine이 돌고 도로와 "
                    + "교차로가 따라옵니다. 시점은 WASD로 옮기고, Alt와 휠 버튼으로 끌어 돌리고, 휠로 확대합니다.";
            var built = scene.Changed.Count(region => region.Element != null);
            var (selected, junctions) = (_draft.Selected.Count, _draft.SelectedJunctions.Count);
            _status.Text = (IsMaking ? (_tools.Hint ?? DescribeDraft()) + "   " : "")
                + (IsMaking && selected > 0 ? $"고른 길 {selected}개   " : "")
                + (IsMaking && junctions > 0 ? $"고른 교차로 {junctions}개   " : "")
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

        // Without a rectangle, a drag, and a road that would be deleted.
        private string DescribeSelecting() => (_draft.PointedRoad, _draft.CanDraw) switch
        {
            (null, _) when _draft.PointedJunction != null => _draft.SelectType switch
            {
                SelectType.Additional => "이 교차로를 고른 것에 더합니다.",
                SelectType.Subtractive => "이 교차로를 고른 것에서 뺍니다.",
                _ => "누르면 이 교차로를 고릅니다. 만나는 길은 그대로 있습니다.",
            },
            (null, _) => _draft.Avenues.Count == 0 ? "길이 없습니다. 1이나 2를 눌러 길을 그으세요."
                : "누르면 선택이 풀리고, 끌면 사각형으로 고릅니다.",
            (_, false) => "끌면 고른 길을 모두 옮깁니다.",
            _ => _draft.SelectType switch
            {
                SelectType.Additional => "이 길을 고른 것에 더합니다.",
                SelectType.Subtractive => "이 길을 고른 것에서 뺍니다.",
                _ => "누르면 이 길을 고르고, 끌면 옮깁니다.",
            },
        };

        private string DescribeDraft() => (_draft.IsDrawing, _draft.CanDraw) switch
        {
            _ when _draft.Area is { Roads: { Count: var count } } => _draft switch
            {
                { IsDeleting: true } => $"놓으면 길 {count}개를 지웁니다.",
                { SelectType: SelectType.Additional } => $"놓으면 길 {count}개를 고른 것에 더합니다.",
                { SelectType: SelectType.Subtractive } => $"놓으면 길 {count}개를 고른 것에서 뺍니다.",
                _ => $"놓으면 길 {count}개를 고릅니다.",
            },
            _ when _draft.Handle != TdlHandle.None && (_draft.IsDeleting || _draft.Marked != null) =>
                (_draft.Marked, _draft.CanDraw) switch
                {
                    (Avenue or Junction, _) when _draft.MarkedRoads.Count + _draft.MarkedJunctions.Count > 1 =>
                        $"고른 길과 교차로 {_draft.MarkedRoads.Count + _draft.MarkedJunctions.Count}개를 지웁니다.",
                    (Lane, true) => _draft.IsClosing ? "이 차선을 없애고 바깥 차선을 당깁니다."
                        : "이 차선을 지우고 자리는 빗금으로 남깁니다.",
                    (Lane, false) => "이 차선은 지울 수 없습니다. 갈라진 길이 여기서 이어지거나, 갈 수 있는 차가 없어집니다.",
                    (Avenue, _) => "이 길을 지웁니다.",
                    (Junction, _) => "이 교차로만 지웁니다. 길은 여기 앞에서 끝납니다.",
                    _ => _draft.IsSelecting ? "지울 길이나 교차로를 가리키세요." : "지울 차선이나 길, 교차로를 가리키세요.",
                },
            _ when _draft.IsPulling => _draft.CanChange ? "양쪽 갓길의 폭을 바꿉니다."
                : "이 폭으로는 바꿀 수 없어 앞의 폭에 머뭅니다. 이웃한 길이 모퉁이보다 짧아집니다.",
            _ when _draft.Bending != null => _draft.CanChange ? "길을 휩니다."
                : "이렇게는 휠 수 없어 앞의 모양에 머뭅니다. 차선이 돌기에 너무 급하거나, 다른 길과 30° 안쪽이거나, 너무 짧아집니다.",
            _ when _draft.IsSelecting && _draft.Dragged == null => DescribeSelecting(),
            _ when _draft.PointedBend != null => "끌면 길이 휘는 자리가 바뀝니다.",
            _ when _draft.Dragged is { Roads: { Count: var count } } =>
                !_draft.IsFollowing ? "여기로는 옮길 수 없습니다. 갈라진 길은 본선도 함께 골라야 옮겨집니다."
                : count > 1 ? $"길 {count}개를 옮깁니다." : "길을 옮깁니다.",
            _ when _draft.IsHolding && _draft.Manipulator.Step == TdlStep.Move => "점과 거기에 닿은 길을 옮깁니다.",
            _ when _draft.Handle == TdlHandle.Shoulder => "끌면 양쪽 갓길의 폭이 바뀝니다.",
            _ when _draft.Handle == TdlHandle.NewLane => _draft.CanChange ? "이쪽에 차선을 하나 더합니다."
                : _draft.Change == null ? $"차선은 {_draft.Manipulator.MostLanes}개까지입니다."
                : "차선을 더할 수 없습니다. 이웃한 길이 모퉁이보다 짧아지거나, 갈라진 길을 가로막습니다.",
            _ when _draft.PointedLane is { } pointed => _draft.Picked == null ? "이 차선을 고릅니다."
                : _draft.Picked.Lanes.Contains(pointed.Lanes[0]) ? "바깥쪽 차선을 누르면 빠집니다." : "이 차선도 함께 고릅니다.",
            _ when _draft.AwaitsBend => _draft.CanDraw ? "길이 휘는 점을 누르세요. 길은 이쪽으로 나갑니다."
                : "이쪽으로는 나갈 수 없습니다. 시작점과 너무 가깝거나, 다른 길과 30° 안쪽입니다.",
            _ when _draft.Picked is { } picked => _draft.CanDraw
                ? $"차선 {picked.Lanes.Count}개로 {DescribeWay()}, 길이 {Length:0.0} m"
                : "여기로는 갈라질 수 없습니다. 너무 짧거나, 본선과 15° 안쪽이거나, 중앙선을 넘습니다. 넘으려면 빨간 선에서 시작하세요.",
            (false, true) => !_draft.IsOnRoad ? "첫 점을 놓으세요."
                : _draft.IsBending && _draft.Manipulator.Handle == TdlHandle.Spine
                    ? "누르면 같은 종류로 이어 긋고, 빨간 선을 끌면 길이 휩니다." : "누르면 여기서 이어 긋고, 끌면 옮깁니다.",
            (false, false) => "여기서는 시작할 수 없습니다.",
            (true, true) => $"길이 {Length:0.0} m"
                + (_draft.KeepsTemplate ? ", 앞의 길과 같은 종류" : "")
                + (_draft.KeepsSlope ? ", 45°씩" : "")
                + (_draft.IsOnRoad ? ", 이 길에 잇습니다." : ""),
            _ => _draft.Bend != null
                ? "길을 낼 수 없습니다. 차선이 돌기에 너무 급하거나, 너무 짧거나, 다른 길과 30° 안쪽입니다."
                : "길을 낼 수 없습니다. 너무 짧거나, 다른 길과 30° 안쪽이거나, 이어질 차선이 없습니다.",
        };

        // Of the next road.
        private float Length => _draft.Way.Skip(1).Select((place, i) => Vector2.Distance(_draft.Way[i], place)).Sum();
    }
}
