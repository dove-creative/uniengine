using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    internal class DemoWindow : Window
    {
        // Internal --------------------
        // Scene
        private readonly CameraDemoScene _scene = new();
        private readonly MapViewport _viewport;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16d) };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private TimeSpan _previousTime;
        private bool _refreshing;

        // Controls
        private readonly TextBlock _view = new() { LineHeight = 21d };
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

            _viewport = new MapViewport(_scene);
            _minHeight = CreateSlider(5d, 150d, _scene.SetMinHeight);
            _maxHeight = CreateSlider(5d, 200d, _scene.SetMaxHeight);
            _world = CreateSlider(40d, CityMap.Length, _scene.SetWorldLength);
            _bounds.IsCheckedChanged += (_, _) =>
            {
                if (!_refreshing) _scene.SetBoundsEnabled(_bounds.IsChecked == true);
            };

            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,20,320") };
            Grid.SetRow(body, 1);
            body.Children.Add(new Border
            {
                BorderBrush = _border,
                BorderThickness = new Thickness(1d),
                CornerRadius = new CornerRadius(10d),
                ClipToBounds = true,
                Child = _viewport,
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

            _scene.Changed += Refresh;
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
                _scene.Dispose();
            };
            Refresh();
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
            heading.Children.Add(new TextBlock
            {
                Text = "지도를 끌고 휠로 확대하며, 잡은 지점이 포인터 아래에 남는지 확인하세요.",
                Foreground = _muted,
            });

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8d,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
            };
            buttons.Children.Add(CreateButton("전체 보기", _scene.ShowWorld));
            buttons.Children.Add(CreateButton("처음으로", _scene.Reset));

            var row = new Grid();
            row.Children.Add(heading);
            row.Children.Add(buttons);
            return row;
        }

        private Control CreateSidebar()
        {
            var sidebar = new StackPanel { Spacing = 12d };
            sidebar.Children.Add(Card("VIEW  /  현재 시점", _view));
            sidebar.Children.Add(Card(
                "ZOOM  /  보이는 세로 길이의 한도", _minHeightLabel, _minHeight, _maxHeightLabel, _maxHeight));
            sidebar.Children.Add(Card("WORLD  /  월드 범위", _bounds, _worldLabel, _world));
            sidebar.Children.Add(Card("CONTROLS  /  조작", new TextBlock
            {
                Text = "드래그  ·  잡은 지점을 끌기\n"
                    + "휠  ·  포인터 아래를 기준으로 확대·축소\n"
                    + "방향키, WASD  ·  이동\n"
                    + "미니맵 클릭·드래그  ·  그 위치로 이동\n"
                    + "F  ·  전체 보기",
                LineHeight = 21d,
            }));
            return sidebar;
        }

        // Focus returns to the map, so that the movement keys keep working.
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
                var map = _scene.Map;
                var center = map.View.Center;
                _view.Text = $"중심점  {center.X:F1}, {center.Y:F1}\n"
                    + $"보이는 범위  {map.VisibleSize.X:F1} × {map.VisibleSize.Y:F1}";
                _minHeightLabel.Text = $"최솟값  {map.MinVisibleHeight:F0}  ·  가장 가까이";
                _maxHeightLabel.Text = $"최댓값  {map.MaxVisibleHeight:F0}  ·  가장 멀리";
                _worldLabel.Text = $"크기  {_scene.World.Size.X:F0} × {_scene.World.Size.Y:F0}";
                _minHeight.Value = map.MinVisibleHeight;
                _maxHeight.Value = map.MaxVisibleHeight;
                _world.Value = _scene.World.Size.X;
                _bounds.IsChecked = _scene.HasBounds;
            }
            finally { _refreshing = false; }

            _viewport.InvalidateVisual();
        }
    }
}
