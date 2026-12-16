using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Samples.SpatialSystem
{
    internal class DemoWindow : Window
    {
        // Internal --------------------
        // Scene
        private readonly SpatialDemoScene _scene = new();
        private readonly SpatialViewport _viewport;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16d) };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private TimeSpan _previousTime;
        private bool _refreshing;

        // Controls
        private readonly Dictionary<ProbeShape, RadioButton> _shapes = new();
        private readonly Dictionary<SpatialBoundsMode, RadioButton> _bounds = new();
        private readonly CheckBox _meetObstacles = new() { Content = "장애물과 충돌" };
        private readonly CheckBox _meetZone = new() { Content = "영역 감지" };
        private readonly Slider _rotation;
        private readonly Slider _distance;
        private readonly Slider _radius;
        private readonly TextBlock _rotationLabel = new();
        private readonly TextBlock _distanceLabel = new();
        private readonly TextBlock _radiusLabel = new();
        private readonly TextBlock _sightResult = new() { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _senseResult = new() { TextWrapping = TextWrapping.Wrap };

        // These change while a shape is dragged; a minimum height keeps the cards below from jumping.
        private readonly TextBlock _contacts = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 54d };
        private readonly TextBlock _eventLog = new() { FontSize = 11d, MinHeight = 80d };

        // Style
        private static readonly IBrush _muted = new SolidColorBrush(Color.Parse("#97A9BE"));
        private static readonly IBrush _panel = new SolidColorBrush(Color.Parse("#182538"));
        private static readonly IBrush _border = new SolidColorBrush(Color.Parse("#2B3D53"));


        // Content --------------------
        // Construction
        public DemoWindow()
        {
            Title = "UniEngine · SpatialSystem Lab";
            Width = 1280;
            Height = 860;
            MinWidth = 960;
            MinHeight = 620;
            Background = new SolidColorBrush(Color.Parse("#0B1422"));
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            FontSize = 13d;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _viewport = new SpatialViewport(_scene);
            _rotation = CreateSlider(-180d, 180d, 5d, _scene.RotateProbe);
            _distance = CreateSlider(1d, 20d, 0.5d, _scene.SetSightDistance);
            _radius = CreateSlider(0.5d, 6d, 0.25d, _scene.SetSenseRadius);
            _meetObstacles.IsCheckedChanged += (_, _) => ChangeMask(_meetObstacles, SpatialDemoScene.ObstacleLayer);
            _meetZone.IsCheckedChanged += (_, _) => ChangeMask(_meetZone, SpatialDemoScene.ZoneLayer);

            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,20,320") };
            Grid.SetRow(body, 1);
            body.Children.Add(CreateWorldCard());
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
                Text = "SpatialSystem Lab",
                FontSize = 27d,
                FontWeight = FontWeight.SemiBold,
            });
            heading.Children.Add(new TextBlock
            {
                Text = "도형을 끌어 옮기며 충돌 알림과 공간 질의의 결과를 확인하세요.",
                Foreground = _muted,
            });

            var reset = new Button
            {
                Content = "처음으로",
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
            };
            reset.Click += (_, _) =>
            {
                _viewport.CancelDrag();
                _scene.Reset();
            };

            var row = new Grid();
            row.Children.Add(heading);
            row.Children.Add(reset);
            return row;
        }

        private Control CreateWorldCard()
        {
            var legend = new WrapPanel { Margin = new Thickness(18d, 12d) };
            legend.Children.Add(ColoredLabel("■  Probe", "#64CDE5"));
            legend.Children.Add(ColoredLabel("■  장애물", "#8EA4BF"));
            legend.Children.Add(ColoredLabel("■  Trigger 영역", "#BFA3FF"));
            legend.Children.Add(ColoredLabel("●  접촉점과 법선", "#FF7A85"));
            legend.Children.Add(ColoredLabel("━  광선", "#F5B866"));
            legend.Children.Add(ColoredLabel("◯  탐지 반경", "#93F0BC"));
            Grid.SetRow(legend, 1);

            var content = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
            content.Children.Add(_viewport);
            content.Children.Add(legend);
            return new Border
            {
                Background = _panel,
                BorderBrush = _border,
                BorderThickness = new Thickness(1d),
                CornerRadius = new CornerRadius(10d),
                ClipToBounds = true,
                Child = content,
            };
        }

        private Control CreateSidebar()
        {
            var sidebar = new StackPanel { Spacing = 12d };
            sidebar.Children.Add(Card(
                "PROBE  /  형상과 충돌 대상",
                Choices(_shapes, shape => shape.ToString(), shape =>
                {
                    _viewport.CancelDrag();
                    _scene.SetProbeShape(shape);
                }),
                _rotationLabel,
                _rotation,
                Row(_meetObstacles, _meetZone)));
            sidebar.Children.Add(Card(
                "WORLD  /  월드 범위",
                Choices(_bounds, mode => mode.ToString(), _scene.SetBoundsMode)));
            sidebar.Children.Add(Card("CONTACTS  /  현재 충돌", _contacts));
            sidebar.Children.Add(Card("EVENTS  /  최근 알림", _eventLog));
            sidebar.Children.Add(Card("RAY  /  공유 광선", _distanceLabel, _distance, _sightResult));
            sidebar.Children.Add(Card("OVERLAP  /  주변 탐지", _radiusLabel, _radius, _senseResult));
            return sidebar;
        }

        private Slider CreateSlider(double minimum, double maximum, double step, Action<float> change)
        {
            var slider = new Slider
            {
                Minimum = minimum,
                Maximum = maximum,
                SmallChange = step,
                LargeChange = step * 2d,
                Margin = new Thickness(0d, -12d, 0d, -8d),
            };
            slider.PropertyChanged += (_, e) =>
            {
                if (!_refreshing && e.Property == RangeBase.ValueProperty) change((float)slider.Value);
            };
            return slider;
        }

        private Control Choices<T>(Dictionary<T, RadioButton> buttons, Func<T, string> name, Action<T> choose)
            where T : struct, Enum
        {
            foreach (var value in Enum.GetValues<T>())
            {
                var button = new RadioButton { Content = name(value), GroupName = typeof(T).Name };
                button.IsCheckedChanged += (_, _) =>
                {
                    if (!_refreshing && button.IsChecked == true) choose(value);
                };
                buttons.Add(value, button);
            }

            return Row(buttons.Values.ToArray<Control>());
        }

        private Control Row(params Control[] controls)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14d };
            row.Children.AddRange(controls);
            return row;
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

        private TextBlock ColoredLabel(string text, string color) => new()
        {
            Text = text,
            FontSize = 11d,
            Foreground = new SolidColorBrush(Color.Parse(color)),
            Margin = new Thickness(0d, 2d, 22d, 2d),
        };

        // Update
        private void Tick()
        {
            var now = _clock.Elapsed;
            var seconds = Math.Clamp((now - _previousTime).TotalSeconds, 0.001d, 0.1d);
            _previousTime = now;
            _scene.Advance((float)seconds);
        }

        private void ChangeMask(CheckBox box, uint layer)
        {
            if (!_refreshing) _scene.SetProbeMask(layer, box.IsChecked == true);
        }

        private void Refresh()
        {
            _refreshing = true;
            try
            {
                var pose = _scene.Probe.Handle.Pose;
                _shapes[_scene.ProbeShape].IsChecked = true;
                _bounds[_scene.BoundsMode].IsChecked = true;
                _meetObstacles.IsChecked = (_scene.ProbeMasks & SpatialDemoScene.ObstacleLayer) != 0;
                _meetZone.IsChecked = (_scene.ProbeMasks & SpatialDemoScene.ZoneLayer) != 0;
                _rotation.Value = pose.Rotation;
                _distance.Value = _scene.Sight.MaxDistance;
                _radius.Value = _scene.SenseRadius;

                _rotationLabel.Text = $"회전  {pose.Rotation:F0}°    위치  {pose.Position.X:F2}, {pose.Position.Y:F2}";
                _distanceLabel.Text = $"최대 거리  {_scene.Sight.MaxDistance:F1}";
                _radiusLabel.Text = $"반경  {_scene.SenseRadius:F2}";
                _sightResult.Text = Lines(_scene.Sight.Hits.Select(
                    (hit, index) => $"{index + 1}.  {hit.Collider.Subject}  ·  거리 {hit.Distance:F2}"));
                _senseResult.Text = Lines(_scene.Sensed.Select(handle => handle.Subject.ToString()));
                _contacts.Text = Lines(_scene.Collisions.Select(collision => collision.ContactPoints.Count == 0
                    ? $"{_scene.Describe(collision.Subject)}  ·  Trigger"
                    : $"{_scene.Describe(collision.Subject)}  ·  접촉점 {collision.ContactPoints.Count}개"
                        + $"  ·  간격 {collision.ContactPoints.Min(point => point.Separation):F2}"))
                    + $"{Environment.NewLine}접촉 Stay 알림 {_scene.StayCount}회";
                _eventLog.Text = Lines(_scene.Events.Take(5));
                _viewport.InvalidateVisual();
            }
            finally
            {
                _refreshing = false;
            }
        }

        private string Lines(IEnumerable<string> lines)
        {
            var text = string.Join(Environment.NewLine, lines);
            return text.Length == 0 ? "없음" : text;
        }
    }
}
