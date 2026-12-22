using Photino.NET;

namespace McLauncher.Platform;

public enum Edge { Move, NorthWest, North, NorthEast, West, East, SouthWest, South, SouthEast }

public interface IWindowControls
{
    bool Maximized { get; }
    event Action? Changed;
    void Minimize();
    void ToggleMaximize();
    void Close();
    Task<string?> PickFolder(string title, string initial);
    void Begin(Edge edge, int x, int y);
}

public sealed class WindowControls : IWindowControls
{
    readonly PhotinoWindow window;
    public bool Maximized { get; private set; }
    public event Action? Changed;

    public WindowControls(PhotinoWindow window)
    {
        this.window = window;
        window.WindowMaximized += (_, _) => Update(true);
        window.WindowRestored += (_, _) => Update(window.Maximized);
    }

    void Update(bool value)
    {
        Maximized = value;
        Changed?.Invoke();
    }

    public void Minimize() => window.Minimized = true;
    public void ToggleMaximize() => window.Maximized = !window.Maximized;
    public void Close() => window.Close();
    public async Task<string?> PickFolder(string title, string initial)
    {
        var folders = await window.ShowOpenFolderAsync(title, Directory.Exists(initial) ? initial : "", false);
        return folders?.FirstOrDefault();
    }

    public void Begin(Edge edge, int x, int y) => window.Invoke(() =>
    {
        if (OperatingSystem.IsWindows()) WindowsDrag.Begin(window.WindowHandle, edge, x, y);
        else if (OperatingSystem.IsLinux()) GtkDrag.Begin(edge, x, y);
    });
}
