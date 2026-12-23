using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.ScreenSystem
{
    // Keeps the open screens in the order they were opened. It decides which one closes next and who may take input;
    // the application reads the devices, draws the screens and moves them.
    public class ScreenStack
    {
        // Front
        // From the bottom to the top. The list is not changed later; opening and closing replace it.
        public IReadOnlyList<ScreenLayer> Layers { get; private set; } = Array.Empty<ScreenLayer>();
        public ScreenLayer Top => Layers.Count > 0 ? Layers[Layers.Count - 1] : null;

        // The highest screen that covers the ones behind it, or null. A dark backdrop belongs right behind it.
        public ScreenLayer TopCover
        {
            get
            {
                for (int i = Layers.Count - 1; i >= 0; i--)
                    if (Layers[i].Mode == ScreenMode.Cover) return Layers[i];

                return null;
            }
        }

        public bool IsBlocked => _blocks > 0;

        // Whether what lies below all the screens, such as the game world, may take input.
        public bool AcceptsInputBelow => !IsBlocked && TopCover == null;

        // Internal
        private int _blocks;


        // Content --------------------
        // Screens
        public ScreenLayer Open(ScreenMode mode)
        {
            if (mode != ScreenMode.Cover && mode != ScreenMode.Beside)
                throw new ArgumentOutOfRangeException(nameof(mode), mode, null);

            var layer = new ScreenLayer(this, mode);
            Layers = Layers.Append(layer).ToList().AsReadOnly();
            return layer;
        }

        // Closes the top screen for the user, and tells whether there was one. Blocked input includes this request.
        public bool Back()
        {
            if (IsBlocked || Layers.Count == 0) return false;

            CloseFrom(Layers.Count - 1);
            return true;
        }

        // Closes every screen that is open now, even while the input is blocked.
        public void CloseAll() => CloseFrom(0);

        internal void Close(ScreenLayer layer)
        {
            for (int i = Layers.Count - 1; i >= 0; i--)
            {
                if (Layers[i] != layer) continue;

                CloseFrom(i);
                return;
            }
        }

        // All of them leave before the first one is told, so a listener sees the final order and may open a new screen.
        private void CloseFrom(int index)
        {
            var closed = Layers.Skip(index).Reverse().ToArray();
            Layers = Layers.Take(index).ToList().AsReadOnly();

            foreach (var layer in closed) layer.Leave();
            foreach (var layer in closed) layer.NotifyClosed();
        }

        // Input
        internal bool AcceptsInput(ScreenLayer layer)
        {
            if (IsBlocked) return false;

            for (int i = Layers.Count - 1; i >= 0; i--)
            {
                if (Layers[i] == layer) return true;
                if (Layers[i].Mode == ScreenMode.Cover) return false;
            }

            return false;
        }

        // Keeps every screen and what lies below from taking input until the handle is disposed, for example while the
        // scene changes. Several blocks can overlap.
        public Handle Block()
        {
            _blocks++;
            return new Handle(() => _blocks--);
        }
    }
}
