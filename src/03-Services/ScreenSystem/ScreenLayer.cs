using System;
using BlackThunder.UniEngine.Infrastructure;

namespace BlackThunder.UniEngine.ScreenSystem
{
    // A screen that is open in a ScreenStack. It knows its place there, but not what the application shows in it.
    public class ScreenLayer
    {
        // Front
        public ScreenMode Mode { get; }
        public bool IsOpen { get; private set; } = true;

        // Whether the screen may take input: it is open, no screen above covers it, and the input is not blocked.
        public bool AcceptsInput => _stack.AcceptsInput(this);

        // Property
        // Raised once. This screen and all that close with it have left the stack by then.
        public event Action Closed;

        // Internal
        private readonly ScreenStack _stack;


        // Content
        internal ScreenLayer(ScreenStack stack, ScreenMode mode) => (_stack, Mode) = (stack, mode);

        // Closes the screens above first, from the top. A closed screen stays closed.
        public void Close() => _stack.Close(this);

        internal void Leave() => IsOpen = false;

        internal void NotifyClosed()
        {
            var closed = Closed;
            Closed = null;
            closed.SafeInvoke();
        }
    }
}
