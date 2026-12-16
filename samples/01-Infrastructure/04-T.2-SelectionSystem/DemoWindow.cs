using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BlackThunder.UniEngine.Samples.SelectionSystem
{
    internal sealed class DemoWindow : Window
    {
        // Internal --------------------
        // Scene
        private const double MaxStep = 0.1d;
        private readonly SelectionDemoScene _scene = new();
        private readonly SelectionViewport _viewport;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16d) };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private TimeSpan _previousTime;

        // Panel
        private readonly TextBlock _hovered = new();
        private readonly CheckBox _units = new() { Content = "유닛", IsChecked = true };
        private readonly CheckBox _structures = new() { Content = "구조물", IsChecked = true };
        private readonly TextBlock _handlesTitle;
        private readonly TextBlock _handles = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 90d };
        private readonly TextBlock _subjectsTitle;
        private readonly TextBlock _subjects = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 72d };
        private readonly Button _delete = new() { Content = "선택 삭제  ·  Delete" };
        private readonly TextBlock _events = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11d };

        // Style
        private static readonly IBrush _muted = new SolidColorBrush(Color.Parse("#97A9BE"));
        private static readonly IBrush _panel = new SolidColorBrush(Color.Parse("#182538"));
        private static readonly IBrush _border = new SolidColorBrush(Color.Parse("#2B3D53"));


        // Content --------------------
        // Construction
        public DemoWindow()
        {
            Title = "UniEngine · SelectionSystem Lab";
            Width = 1280;
            Height = 860;
            MinWidth = 1060;
            MinHeight = 740;
            Background = new SolidColorBrush(Color.Parse("#0B1422"));
            FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            FontSize = 13d;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            _viewport = new SelectionViewport(_scene);
            _handlesTitle = SectionTitle(null);
            _subjectsTitle = SectionTitle(null);

            var root = new Grid
            {
                Margin = new Thickness(24d, 20d, 24d, 14d),
                RowDefinitions = new RowDefinitions("72,*,30"),
            };

            var heading = new StackPanel { Spacing = 5d };
            heading.Children.Add(new TextBlock
            {
                Text = "SelectionSystem Lab",
                FontSize = 27d,
                FontWeight = FontWeight.SemiBold,
            });
            heading.Children.Add(new TextBlock
            {
                Text = "클릭과 드래그로 대상을 고르고, 선택 집합이 바뀌는 과정을 확인하세요.",
                Foreground = _muted,
            });
            root.Children.Add(heading);

            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,20,304") };
            Grid.SetRow(body, 1);
            root.Children.Add(body);
            body.Children.Add(BuildSceneCard());
            var sidebar = BuildSidebar();
            Grid.SetColumn(sidebar, 2);
            body.Children.Add(sidebar);

            var footer = new TextBlock
            {
                Text = "클릭 교체  ·  Shift 추가  ·  Ctrl 제거  ·  오른쪽 클릭 겹친 대상 순환  ·  드래그 영역 선택  ·  "
                    + "Esc 드래그 취소  ·  휠 확대/축소  ·  가운데 버튼 드래그 화면 이동",
                FontSize = 11d,
                Foreground = _muted,
                VerticalAlignment = VerticalAlignment.Bottom,
            };
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);
            Content = root;

            _units.IsCheckedChanged += (_, _) => ApplyFilter();
            _structures.IsCheckedChanged += (_, _) => ApplyFilter();
            _scene.Selection.Changed += _ => ShowSelection();
            _timer.Tick += (_, _) => Advance();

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

            ShowSelection();
        }

        private Border BuildSceneCard()
        {
            var legend = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 22d,
                Margin = new Thickness(18d, 0d),
                VerticalAlignment = VerticalAlignment.Center,
            };
            legend.Children.Add(ColoredLabel("■  유닛", "#4C8FB5"));
            legend.Children.Add(ColoredLabel("■  구조물", "#6B7C92"));
            legend.Children.Add(ColoredLabel("━  포커스", "#E9F1FA"));
            legend.Children.Add(ColoredLabel("━  선택", "#64CDE5"));
            legend.Children.Add(ColoredLabel("╌  드래그 후보", "#F5B866"));

            _delete.Click += (_, _) => _scene.DeleteSelected();
            var reset = new Button { Content = "장면 복원" };
            reset.Click += (_, _) => _scene.Reset();
            var fit = new Button { Content = "전체 보기  ·  F" };
            fit.Click += (_, _) => _viewport.FitToScene();

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8d,
                Margin = new Thickness(12d, 0d),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
            actions.Children.Add(_delete);
            actions.Children.Add(reset);
            actions.Children.Add(fit);
            Grid.SetRow(legend, 1);
            Grid.SetRow(actions, 1);

            var content = new Grid { RowDefinitions = new RowDefinitions("*,52") };
            content.Children.Add(_viewport);
            content.Children.Add(legend);
            content.Children.Add(actions);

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

        private ScrollViewer BuildSidebar()
        {
            var filter = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18d };
            filter.Children.Add(_units);
            filter.Children.Add(_structures);

            var filterNote = new TextBlock
            {
                Text = "포커스 강조에는 적용되지 않습니다.",
                FontSize = 11d,
                Foreground = _muted,
            };

            _events.Foreground = _muted;
            var sidebar = new StackPanel { Spacing = 12d };
            sidebar.Children.Add(Card(SectionTitle("FOCUS  /  포인터 아래 대상"), _hovered));
            sidebar.Children.Add(Card(SectionTitle("MASKS  /  클릭·드래그로 고를 대상"), filter, filterNote));
            sidebar.Children.Add(Card(_handlesTitle, _handles));
            sidebar.Children.Add(Card(_subjectsTitle, _subjects));
            sidebar.Children.Add(Card(SectionTitle("CHANGED  /  선택 변경 기록"), _events));

            return new ScrollViewer
            {
                Content = sidebar,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
        }

        private TextBlock SectionTitle(string text) =>
            new() { Text = text, FontSize = 11d, FontWeight = FontWeight.SemiBold, Foreground = _muted };

        private TextBlock ColoredLabel(string text, string color) =>
            new() { Text = text, FontSize = 11d, Foreground = new SolidColorBrush(Color.Parse(color)) };

        private Border Card(params Control[] contents)
        {
            var stack = new StackPanel { Spacing = 8d };
            stack.Children.AddRange(contents);

            return new Border
            {
                Background = _panel,
                BorderBrush = _border,
                BorderThickness = new Thickness(1d),
                CornerRadius = new CornerRadius(10d),
                Padding = new Thickness(16d, 13d),
                Child = stack,
            };
        }

        // Updates
        private void Advance()
        {
            var now = _clock.Elapsed;
            var seconds = Math.Min(MaxStep, (now - _previousTime).TotalSeconds);
            _previousTime = now;
            if (seconds <= 0d) return;

            _scene.Advance((float)seconds);
            _hovered.Text = _scene.Hovered == null ? "없음" : _scene.ItemOf(_scene.Hovered).ToString();
            _viewport.InvalidateVisual();
        }

        private void ApplyFilter() => _scene.SetSelectable(_units.IsChecked == true, _structures.IsChecked == true);

        private void ShowSelection()
        {
            var items = _scene.Selection.Selections.Select(_scene.ItemOf).ToList();

            // The selection holds handles, so the window groups them when it wants to show domain objects.
            var subjects = items.GroupBy(item => item.Owner).ToList();

            _handlesTitle.Text = $"HANDLES  /  선택한 핸들 {items.Count}개";
            _handles.Text = Lines(items.Select(item => item.ToString()));
            _subjectsTitle.Text = $"SUBJECTS  /  Subject별 묶음 {subjects.Count}개";
            _subjects.Text = Lines(subjects.Select(subject => $"{subject.Key.Name}  ·  핸들 {subject.Count()}개"));
            _events.Text = Lines(_scene.Events);
            _delete.IsEnabled = items.Count != 0;
        }

        private string Lines(IEnumerable<string> lines)
        {
            var text = string.Join(Environment.NewLine, lines);
            return text.Length == 0 ? "없음" : text;
        }

        // Input
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled) return;

            // The window takes the keys so that they also work while the side panel has the focus.
            if (e.Key == Key.Escape) _viewport.CancelGesture();
            else if (e.Key == Key.Delete) _scene.DeleteSelected();
            else if (e.Key == Key.F) _viewport.FitToScene();
            else return;

            e.Handled = true;
        }
    }
}
