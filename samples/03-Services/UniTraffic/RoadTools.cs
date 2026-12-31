using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // The kinds of roads at the bottom of a draft. On the left is that of the next road, as it will look and below that
    // as boxes that can be edited. In the middle are those that were saved, and at the end of them which roads a
    // rectangle selects. On the right are the lines that a road can follow, and the bulldozer.
    internal class RoadTools : Grid
    {
        // Front --------------------
        // What the part under the pointer is for. Null when there is nothing to tell.
        public string Hint => _slotHint ?? _board.Hint;
        public event Action HintChanged;

        // Internal --------------------
        private readonly DraftScene _draft;

        // The current kind
        private const double BoardWidth = 264d;
        private const double BoardHeight = 108d;
        private const double PreviewHeight = 76d;
        private readonly SketchBoard _board;
        private readonly SceneViewport _preview;

        // Saved ones, only for as long as the window is open
        private const double SlotSize = 62d;
        // How much of the ground a slot shows at least, in meters.
        private const float SlotRange = 12f;
        private readonly List<(Template Template, Button Button)> _saved = new();
        private readonly StackPanel _slots = new() { Orientation = Orientation.Horizontal, Spacing = 8d };
        private readonly Button _save = CreateButton("＋", 26d);
        private string _slotHint;

        // Lines, in the order of SpineType, each with a picture of 26 by 26
        private static readonly (SpineType Type, string Name, string Picture, string Hint)[] _lines =
        {
            (SpineType.Straight, "직선", "M 3,23 L 23,3",
                "곧은 길을 긋습니다. 단축키는 1이고, 다시 누르면 꺼져서 길을 고르는 모드가 됩니다."),
            (SpineType.Quadratic, "곡선", "M 3,23 Q 4,4 23,3",
                "굽은 길(2차 베지어)을 긋습니다. 시작점, 휘는 점, 끝점을 차례로 누릅니다. 단축키는 2이고, 다시 누르면 꺼집니다."),
        };
        private readonly List<Button> _lineButtons = new();
        // Seen from the side: the track, the cab and the blade.
        private readonly Button _bulldoze = CreatePictureButton(
            "M 5,21 H 16 M 4,16 H 17 V 11 H 12 V 5 H 5 V 16 M 17,14 H 21 M 22,8 C 20,13 20,17 24,21", "불도저  B");
        // A rectangle with a road in it. It is on when only such roads are selected, and none that it just touches. It
        // means nothing while a road can be drawn.
        private readonly Button _enclose = CreatePictureButton("M 2,2 H 24 V 24 H 2 Z M 8,18 L 18,8", "안쪽만");

        // Style
        private static readonly IBrush _panelBrush = new SolidColorBrush(Color.Parse("#4A4A4A"));
        private static readonly IBrush _groundBrush = new SolidColorBrush(Color.Parse("#5A5E62"));
        private static readonly IBrush _buttonBrush = new SolidColorBrush(Color.Parse("#63686D"));
        private static readonly IBrush _markBrush = new SolidColorBrush(Color.Parse("#6BEE8A"));
        private static readonly IBrush _bulldozeBrush = new SolidColorBrush(Color.Parse("#FF6B57"));


        // Content --------------------
        // Construction
        public RoadTools(DraftScene draft)
        {
            _draft = draft;
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
            ColumnSpacing = 14d;
            VerticalAlignment = VerticalAlignment.Bottom;

            _board = new SketchBoard(new TemplateSketch(draft.Template), BoardWidth, BoardHeight);
            _board.Changed += Show;
            _board.Edited += Use;
            _board.HintChanged += () => HintChanged?.Invoke();
            _preview = CreatePreview(CreateScene(), BoardWidth, PreviewHeight);

            foreach (var template in DraftScene.Templates) Keep(template);
            _slots.Children.Add(_save);
            _save.Click += (_, _) => Save();
            Tell(_save, "지금의 도로를 저장합니다. 창을 닫을 때까지 남아 있습니다.");

            var current = new StackPanel { Spacing = 8d };
            current.Children.AddRange(new Control[] { _preview, _board });
            Children.Add(CreatePanel(current));

            var shelf = new ScrollViewer
            {
                Content = _slots,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };

            // The wheel has nothing else to do there.
            shelf.PointerWheelChanged += (_, e) =>
            {
                shelf.Offset = shelf.Offset.WithX(shelf.Offset.X - e.Delta.Y * SlotSize);
                e.Handled = true;
            };

            // It stays at the end, however many are saved.
            _enclose.Click += (_, _) =>
            {
                _draft.IsEnclosing = !_draft.IsEnclosing;
                MarkLine();
            };
            Tell(_enclose, "켜면 끌어서 그린 사각형 안에 모두 들어온 길만 고르고, 끄면 닿기만 해도 고릅니다.");
            var middle = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12d };
            SetColumn(_enclose, 1);
            middle.Children.AddRange(new Control[] { shelf, _enclose });

            var panel = CreatePanel(middle);
            SetColumn(panel, 1);
            Children.Add(panel);

            var lines = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8d };
            foreach (var (type, name, picture, hint) in _lines)
            {
                var button = CreatePictureButton(picture, $"{name}  {(int)type + 1}");
                button.Click += (_, _) => Take(type);
                Tell(button, hint);
                _lineButtons.Add(button);
                lines.Children.Add(button);
            }

            _bulldoze.Click += (_, _) => Bulldoze();
            Tell(_bulldoze, "누른 길이나 교차로를 바로 지웁니다. 끌면 사각형에 닿은 길을 모두 지웁니다. 단축키는 B이고, 다시 누르면 꺼집니다.");
            lines.Children.Add(_bulldoze);

            var last = CreatePanel(lines);
            SetColumn(last, 2);
            Children.Add(last);

            draft.LineChanged += MarkLine;
            Mark();
            MarkLine();
        }

        private static Button CreatePictureButton(string picture, string text)
        {
            var content = new StackPanel { Spacing = 3d };
            content.Children.AddRange(new Control[]
            {
                new Path
                {
                    Data = Geometry.Parse(picture),
                    Stroke = Brushes.White,
                    StrokeThickness = 3d,
                    StrokeLineCap = PenLineCap.Round,
                    HorizontalAlignment = HorizontalAlignment.Center,
                },
                new TextBlock { Text = text, HorizontalAlignment = HorizontalAlignment.Center },
            });

            return CreateButton(content, 12d);
        }

        private static Border CreatePanel(Control content) => new()
        {
            Child = content,
            Background = _panelBrush,
            Padding = new Thickness(12d),
            CornerRadius = new CornerRadius(4d),
            VerticalAlignment = VerticalAlignment.Bottom,
        };

        private static Button CreateButton(object content, double fontSize) => new()
        {
            Content = content,
            FontSize = fontSize,
            Width = SlotSize,
            Height = SlotSize,
            Padding = new Thickness(0d),
            Background = _buttonBrush,
            BorderThickness = new Thickness(2d),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };

        // Only to look at.
        private static SceneViewport CreatePreview(TemplateScene scene, double width, double height) =>
            new(scene, _groundBrush) { Width = width, Height = height, ShowsLanes = false, IsHitTestVisible = false };

        // The text appears while the pointer is there.
        private void Tell(Control control, string hint)
        {
            control.PointerEntered += (_, _) => Say(hint);
            control.PointerExited += (_, _) => Say(null);

            void Say(string text)
            {
                _slotHint = text;
                HintChanged?.Invoke();
            }
        }

        // Lines --------------------
        // The next road follows another line, also when it is begun already. The line that is on goes off again.
        public void Take(SpineType type) => _draft.Line = _draft.Line == type ? null : type;

        public void Bulldoze() => _draft.IsBulldozing = !_draft.IsBulldozing;

        private void MarkLine()
        {
            _bulldoze.BorderBrush = _draft.IsBulldozing ? _bulldozeBrush : Brushes.Transparent;
            for (int i = 0; i < _lines.Length; i++)
                _lineButtons[i].BorderBrush = _lines[i].Type == _draft.Line ? _markBrush : Brushes.Transparent;
            _enclose.BorderBrush = _draft.IsEnclosing ? _markBrush : Brushes.Transparent;
            _enclose.IsEnabled = _draft.IsSelecting;
        }

        // The current kind --------------------
        // It looks the same as on the ground, and each line lies right above the side of its box.
        private TemplateScene CreateScene() => new(_board.Sketch.Template, _board.Middle,
            new Vector2(_board.Range, _board.Range * (float)(PreviewHeight / BoardWidth)));

        private void Show()
        {
            var before = _preview.Scene;
            _preview.Show(CreateScene());
            before.Dispose();
            Mark();
        }

        // However far something was dragged, it is one text.
        private void Use()
        {
            if (!TemplateSketch.IsSame(_board.Sketch.Template, _draft.Template)) _draft.Take(_board.Sketch.Template);
        }

        // After each text, which can have changed the current kind as well.
        public void Follow()
        {
            if (TemplateSketch.IsSame(_board.Sketch.Template, _draft.Template)) return;
            _board.Sketch.Load(_draft.Template);
            _board.Reset();
        }

        // Saved ones --------------------
        private void Save()
        {
            Keep(_board.Sketch.Template);
            Mark();
        }

        private void Keep(Template template)
        {
            var sketch = new TemplateSketch(template);
            var (left, right) = sketch.Pavement;
            var range = Math.Max(SlotRange, right - left);
            var scene = new TemplateScene(template, (left + right) / 2f, new Vector2(range, range));
            var button = CreateButton(CreatePreview(scene, SlotSize - 8d, SlotSize - 8d), 12d);
            Tell(button, $"{TemplateSketch.Describe(template)}. 누르면 불러옵니다.");

            // It takes the kind away again, and only appears while the pointer is there.
            var erase = new Button
            {
                Content = "×",
                FontSize = 13d,
                Width = 20d,
                Height = 20d,
                Padding = new Thickness(0d, -2d, 0d, 0d),
                CornerRadius = new CornerRadius(10d),
                Background = _buttonBrush,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                IsVisible = false,
            };

            var slot = new Panel();
            slot.Children.AddRange(new Control[] { button, erase });
            slot.PointerEntered += (_, _) => erase.IsVisible = true;
            slot.PointerExited += (_, _) => erase.IsVisible = false;

            var saved = (template, button);
            button.Click += (_, _) =>
            {
                _board.Sketch.Load(template);
                _board.Reset();
                Use();
            };

            erase.Click += (_, _) =>
            {
                _saved.Remove(saved);
                _slots.Children.Remove(slot);
                scene.Dispose();
                _slotHint = null;
                Mark();
                HintChanged?.Invoke();
            };

            _saved.Add(saved);
            // The last one saves the next kind.
            _slots.Children.Insert(_saved.Count - 1, slot);
        }

        // Shows which kind is used now.
        private void Mark()
        {
            foreach (var (template, button) in _saved)
                button.BorderBrush = TemplateSketch.IsSame(template, _board.Sketch.Template)
                    ? _markBrush : Brushes.Transparent;
            _save.IsEnabled = _saved.All(saved => !TemplateSketch.IsSame(saved.Template, _board.Sketch.Template));
        }
    }
}
