using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    internal class DemoWindow : Window
    {
        // Internal --------------------
        // Scene
        private readonly MapDemoScene _map = new();
        private readonly CityDemoScene _city = new();
        private readonly MapViewport _mapViewport;
        private readonly CityViewport _cityViewport;
        private IDemoScene _scene;
        private SceneViewport _viewport;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16d) };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private TimeSpan _previousTime;
        private bool _refreshing;

        // Controls
        private readonly TextBlock _guide = new() { Foreground = _muted };
        private readonly TextBlock _view = new() { LineHeight = 21d };
        private readonly TextBlock _controls = new() { LineHeight = 21d };
        private readonly CheckBox _orthographic = new() { Content = "직교 투영" };
        private readonly TextBlock _minHeightLabel = new();
        private readonly TextBlock _maxHeightLabel = new();
        private readonly TextBlock _worldLabel = new();
        private readonly Slider _minHeight;
        private readonly Slider _maxHeight;
        private readonly Slider _world;
        private readonly CheckBox _bounds = new() { Content = "월드 경계로 제한" };

        // Style
        private static readonly IBrush _muted = new SolidColorBrush(Color.Parse("#97A9BE"));
        private static readonly IBrush _panel = new SolidColorBrush(Color.Parse("#182538"));
        private static readonly IBrush _border = new SolidColorBrush(Color.Parse("#2B3D53"));


        // Content --------------------
        // Construction
        public DemoWindow()
        {
            Title = "UniEngine · CameraSystem Lab";
            Width = 1280;
            Height = 820;
            MinWidth = 900;
            MinHeight = 600;
            Background = new SolidColorBrush(Color.Parse("#0B1422"));
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            FontSize = 13d;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _mapViewport = new MapViewport(_map);
            _cityViewport = new CityViewport(_city);
            _minHeight = CreateSlider(5d, 150d, value => _scene.SetMinHeight(value));
            _maxHeight = CreateSlider(5d, 200d, value => _scene.SetMaxHeight(value));
            _world = CreateSlider(40d, CityMap.Length, value => _scene.SetWorldLength(value));
            _bounds.IsCheckedChanged += (_, _) =>
            {
                if (!_refreshing) _scene.SetBoundsEnabled(_bounds.IsChecked == true);
            };
            _orthographic.IsCheckedChanged += (_, _) =>
            {
                if (!_refreshing) _city.SetOrthographic(_orthographic.IsChecked == true);
            };

            var viewports = new Panel();
            viewports.Children.Add(_mapViewport);
            viewports.Children.Add(_cityViewport);

            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,20,320") };
            Grid.SetRow(body, 1);
            body.Children.Add(new Border
            {
                BorderBrush = _border,
                BorderThickness = new Thickness(1d),
                CornerRadius = new CornerRadius(10d),
                ClipToBounds = true,
                Child = viewports,
            });
            var sidebar = new ScrollViewer
            {
                Content = CreateSidebar(),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
            Grid.SetColumn(sidebar, 2);
            body.Children.Add(sidebar);

            var root = new Grid
            {
                Margin = new Thickness(24d, 20d, 24d, 20d),
                RowDefinitions = new RowDefinitions("72,*"),
            };
            root.Children.Add(CreateHeading());
            root.Children.Add(body);
            Content = root;

            ShowMap();
            _map.Changed += Refresh;
            _city.Changed += Refresh;
            _timer.Tick += (_, _) => Tick();
            Opened += (_, _) =>
            {
                _previousTime = _clock.Elapsed;
                _timer.Start();
                _viewport.Focus();
            };
            Closed += (_, _) =>
            {
                _timer.Stop();
                _map.Dispose();
                _city.Dispose();
            };
        }

        private Control CreateHeading()
        {
            var heading = new StackPanel { Spacing = 5d };
            heading.Children.Add(new TextBlock
            {
                Text = "CameraSystem Lab",
                FontSize = 27d,
                FontWeight = FontWeight.SemiBold,
            });
            heading.Children.Add(_guide);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8d,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
            };
            buttons.Children.Add(CreateMode("2D 맵형", true, ShowMap));
            buttons.Children.Add(CreateMode("3D 자유형", false, () => ShowCity(true)));
            buttons.Children.Add(CreateMode("3D 플라이형", false, () => ShowCity(false)));
            buttons.Children.Add(new Border { Width = 12d });
            buttons.Children.Add(CreateButton("전체 보기", () => _scene.ShowWorld()));
            buttons.Children.Add(CreateButton("처음으로", () => _scene.Reset()));

            var row = new Grid();
            row.Children.Add(heading);
            row.Children.Add(buttons);
            return row;
        }

        private Control CreateSidebar()
        {
            var sidebar = new StackPanel { Spacing = 12d };
            sidebar.Children.Add(Card("VIEW  /  현재 시점", _view, _orthographic));
            sidebar.Children.Add(Card(
                "ZOOM  /  보이는 세로 길이의 한도", _minHeightLabel, _minHeight, _maxHeightLabel, _maxHeight));
            sidebar.Children.Add(Card("WORLD  /  월드 범위", _bounds, _worldLabel, _world));
            sidebar.Children.Add(Card("CONTROLS  /  조작", _controls));
            return sidebar;
        }

        private Control CreateMode(string text, bool isChecked, Action show)
        {
            var mode = new RadioButton { Content = text, IsChecked = isChecked, GroupName = "Mode" };

            // Looks like the buttons next to it.
            if (Application.Current.TryGetResource(typeof(ToggleButton), ActualThemeVariant, out var theme))
                mode.Theme = (ControlTheme)theme;

            mode.IsCheckedChanged += (_, _) =>
            {
                if (mode.IsChecked != true) return;

                show();
                _viewport.Focus();
            };
            return mode;
        }

        // Focus returns to the viewport, so that the movement keys keep working.
        private Button CreateButton(string text, Action action)
        {
            var button = new Button { Content = text };
            button.Click += (_, _) =>
            {
                action();
                _viewport.Focus();
            };
            return button;
        }

        private Slider CreateSlider(double minimum, double maximum, Action<float> change)
        {
            var slider = new Slider
            {
                Minimum = minimum,
                Maximum = maximum,
                SmallChange = 1d,
                LargeChange = 5d,
                Margin = new Thickness(0d, -12d, 0d, -8d),
            };
            slider.PropertyChanged += (_, e) =>
            {
                if (!_refreshing && e.Property == RangeBase.ValueProperty) change((float)slider.Value);
            };
            return slider;
        }

        private Control Card(string title, params Control[] controls)
        {
            var content = new StackPanel { Spacing = 7d };
            content.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 11d,
                FontWeight = FontWeight.SemiBold,
                Foreground = _muted,
            });
            content.Children.AddRange(controls);
            return new Border
            {
                Background = _panel,
                BorderBrush = _border,
                BorderThickness = new Thickness(1d),
                CornerRadius = new CornerRadius(10d),
                Padding = new Thickness(16d, 13d),
                Child = content,
            };
        }

        // Modes
        private void ShowMap()
        {
            _guide.Text = "지도를 끌고 휠로 확대하며, 잡은 지점이 포인터 아래에 남는지 확인하세요.";
            _controls.Text = "드래그  ·  잡은 지점을 끌기\n"
                + "휠  ·  포인터 아래를 기준으로 확대·축소\n"
                + "방향키, WASD  ·  이동\n"
                + "미니맵 클릭·드래그  ·  그 위치로 이동\n"
                + "F  ·  전체 보기";
            Show(_map, _mapViewport);
        }

        private void ShowCity(bool isFree)
        {
            _guide.Text = isFree
                ? "건물을 우클릭한 채 움직여 그 지점을 중심으로 돌려 보세요."
                : "지면 위를 날며 내려다보고, 건물을 잡아 끌거나 확대해 보세요.";
            _controls.Text = "좌클릭 드래그  ·  잡은 지점을 끌기\n"
                + (isFree ? "우클릭 드래그  ·  잡은 지점을 중심으로 회전\n" : "우클릭 드래그  ·  화면 중앙을 중심으로 회전\n")
                + "휠  ·  포인터 아래를 기준으로 확대·축소\n"
                + (isFree ? "방향키, WASD  ·  화면 방향으로 이동\n" : "방향키, WASD  ·  지면을 따라 이동\n")
                + "Q, E  ·  좌우 회전\n"
                + "F  ·  전체 보기";
            _city.SetFree(isFree);
            Show(_city, _cityViewport);
        }

        private void Show(IDemoScene scene, SceneViewport viewport)
        {
            (_scene, _viewport) = (scene, viewport);
            _mapViewport.IsVisible = viewport == _mapViewport;
            _cityViewport.IsVisible = viewport == _cityViewport;
            _orthographic.IsVisible = viewport == _cityViewport;
            Refresh();
        }

        // Update
        private void Tick()
        {
            var now = _clock.Elapsed;
            var seconds = Math.Clamp((now - _previousTime).TotalSeconds, 0.001d, 0.1d);
            _previousTime = now;
            _scene.Advance((float)seconds);
        }

        private void Refresh()
        {
            _refreshing = true;
            try
            {
                _view.Text = (_scene == _map ? DescribeMap() : DescribeCity())
                    + $"\n보이는 범위  {_scene.VisibleSize.X:F1} × {_scene.VisibleSize.Y:F1}";
                _minHeightLabel.Text = $"최솟값  {_scene.MinHeight:F0}  ·  가장 가까이";
                _maxHeightLabel.Text = $"최댓값  {_scene.MaxHeight:F0}  ·  가장 멀리";
                _worldLabel.Text = $"크기  {_scene.WorldLength:F0} × {_scene.WorldLength:F0}";
                _minHeight.Value = _scene.MinHeight;
                _maxHeight.Value = _scene.MaxHeight;
                _world.Value = _scene.WorldLength;
                _bounds.IsChecked = _scene.HasBounds;
                _orthographic.IsChecked = _city.IsOrthographic;
            }
            finally { _refreshing = false; }

            _viewport.Refresh();
        }

        private string DescribeMap()
        {
            var center = _map.Map.View.Center;
            return $"중심점  {center.X:F1}, {center.Y:F1}";
        }

        private string DescribeCity()
        {
            var view = _city.View;
            return $"중심점  {view.Center.X:F1}, {view.Center.Y:F1}, {view.Center.Z:F1}\n"
                + $"방향  좌우 {view.Yaw:F0}°  ·  상하 {view.Pitch:F0}°";
        }
    }
}
