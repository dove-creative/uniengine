using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // The tools at the bottom of a draft. On the left is the kind of the next road, as it will look and below that as
    // boxes that can be edited. On the right are the kinds that were saved, and what to do on the ground.
    internal class RoadTools : Grid
    {
        // Front --------------------
        // What the part under the pointer is for. Null when there is nothing to tell.
        public string Hint => _slotHint ?? _board.Hint;
        // Raised when another tool comes next.
        public event Action Changed;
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

        // Tools
        private readonly Dictionary<DraftTool, Button> _tools = new();
        private static readonly (DraftTool Tool, string Name, string Hint, string Icon)[] _toolKinds =
        {
            (DraftTool.Create, "생성", "땅에 점을 찍어 길을 긋습니다.", "M4,20 L5.5,14 L15.5,4 L20,8.5 L10,18.5 Z"),
            (DraftTool.Extend, "확장", "있는 길의 차선을 골라 거기서 길을 갈라지게 합니다.",
                "M5,2 H9 V11 L15.5,7 V3.5 L22,8.5 L15.5,13.5 V10.5 L9,15 V22 H5 Z"),
            (DraftTool.Move, "이동", "흰 점을 끌어 길을 옮깁니다.",
                "M12,1 L16,6 H13.2 V10.8 H18 V8 L23,12 L18,16 V13.2 H13.2 V18 H16 L12,23 L8,18 H10.8 V13.2 H6 V16 "
                    + "L1,12 L6,8 V10.8 H10.8 V6 H8 Z"),
            (DraftTool.Erase, "삭제", "누른 길이나 교차로를 지웁니다.", "M5,8 H19 L18,22 H6 Z M3,4 H9 V2 H15 V4 H21 V6.5 H3 Z"),
        };

        // Style
        private static readonly IBrush _panelBrush = new SolidColorBrush(Color.Parse("#4A4A4A"));
        private static readonly IBrush _groundBrush = new SolidColorBrush(Color.Parse("#5A5E62"));
        private static readonly IBrush _buttonBrush = new SolidColorBrush(Color.Parse("#63686D"));
        private static readonly IBrush _usedBrush = new SolidColorBrush(Color.Parse("#0A74D1"));
        private static readonly IBrush _markBrush = new SolidColorBrush(Color.Parse("#6BEE8A"));


        // Content --------------------
        // Construction
        public RoadTools(DraftScene draft)
        {
            _draft = draft;
            ColumnDefinitions = new ColumnDefinitions("Auto,*");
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
            foreach (var kind in _toolKinds) AddTool(kind.Tool, kind.Name, kind.Hint, kind.Icon);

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

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6d };
            tools.Children.AddRange(_tools.Values);
            var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 14d };
            bar.Children.AddRange(new Control[] { shelf, tools });
            SetColumn(tools, 1);
            var panel = CreatePanel(bar);
            SetColumn(panel, 1);
            Children.Add(panel);
            // The keys can put a tool away as well.
            draft.ToolChanged += () =>
            {
                Mark();
                Changed?.Invoke();
            };
            Mark();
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

        // Tools --------------------
        private void AddTool(DraftTool tool, string name, string hint, string icon)
        {
            var content = new StackPanel { Spacing = 5d };
            content.Children.Add(new PathIcon { Data = StreamGeometry.Parse(icon), Width = 20d, Height = 20d });
            content.Children.Add(new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center });
            var button = CreateButton(content, 12d);
            button.Width = SlotSize - 8d;
            button.Click += (_, _) => _draft.Tool = tool;
            Tell(button, hint);
            _tools.Add(tool, button);
        }

        // Shows which kind and which tool are used now.
        private void Mark()
        {
            foreach (var (tool, button) in _tools) button.Background = tool == _draft.Tool ? _usedBrush : _buttonBrush;
            foreach (var (template, button) in _saved)
                button.BorderBrush = TemplateSketch.IsSame(template, _board.Sketch.Template)
                    ? _markBrush : Brushes.Transparent;
            _save.IsEnabled = _saved.All(saved => !TemplateSketch.IsSame(saved.Template, _board.Sketch.Template));
        }
    }
}
