namespace BlackThunder.UniEngine.ScreenSystem
{
    // How a screen shares the input with what is behind it.
    public enum ScreenMode
    {
        // Takes the input from everything behind it.
        Cover,

        // Leaves the input to what is behind it as well.
        Beside,
    }
}
