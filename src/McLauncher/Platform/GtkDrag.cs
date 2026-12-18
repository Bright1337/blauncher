using System.Runtime.InteropServices;

namespace McLauncher.Platform;

internal static class GtkDrag
{
    const string Gtk = "libgtk-3.so.0";
    [DllImport(Gtk)] static extern nint gtk_window_list_toplevels();
    [DllImport(Gtk)] static extern int gtk_window_is_active(nint window);
    [DllImport(Gtk)] static extern void gtk_window_begin_move_drag(nint window, int button, int x, int y, uint time);
    [DllImport(Gtk)] static extern void gtk_window_begin_resize_drag(nint window, int edge, int button, int x, int y, uint time);
    [DllImport("libglib-2.0.so.0")] static extern void g_list_free(nint list);

    public static void Begin(Edge edge, int x, int y)
    {
        var list = gtk_window_list_toplevels();
        try
        {
            for (var node = list; node != 0; node = Marshal.ReadIntPtr(node, IntPtr.Size))
            {
                var window = Marshal.ReadIntPtr(node);
                if (gtk_window_is_active(window) == 0) continue;
                // Resize edges follow GdkWindowEdge order.
                if (edge == Edge.Move) gtk_window_begin_move_drag(window, 1, x, y, 0);
                else gtk_window_begin_resize_drag(window, (int)edge - 1, 1, x, y, 0);
                break;
            }
        }
        finally { g_list_free(list); }
    }
}
