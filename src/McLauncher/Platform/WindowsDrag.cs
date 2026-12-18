using System.Runtime.InteropServices;

namespace McLauncher.Platform;

internal static class WindowsDrag
{
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern bool PostMessageW(nint hwnd, uint msg, nint hit, nint point);

    public static void Begin(nint handle, Edge edge, int x, int y)
    {
        // WM_NCLBUTTONDOWN with HTCAPTION or a native resize border.
        int[] hits = [2, 13, 12, 14, 10, 11, 16, 15, 17];
        ReleaseCapture();
        PostMessageW(handle, 0xA1, hits[(int)edge], (y << 16) | (x & 65535));
    }
}
