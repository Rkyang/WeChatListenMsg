using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class Native
{
    internal const int KeyDown = 0x100, KeyUp = 0x101, SystemKeyDown = 0x104, SystemKeyUp = 0x105;
    internal const int LeftDown = 0x201, LeftUp = 0x202, RightDown = 0x204, MouseWheel = 0x20A;
    internal const int Enter = 0x0D;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rectangle : IEquatable<Rectangle>
    {
        public int Left, Top, Right, Bottom;
        public bool Contains(Point point)
        {
            return point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;
        }
        public bool Equals(Rectangle other)
        {
            return Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyEvent
    {
        public uint Key, ScanCode, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseEvent
    {
        public Point Position;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThread
    {
        public int Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rectangle CaretBounds;
    }

    internal delegate IntPtr Hook(int code, IntPtr message, IntPtr data);
    private delegate bool EnumerateWindow(IntPtr window, IntPtr data);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")]
    internal static extern IntPtr GetAncestor(IntPtr window, uint mode);
    [DllImport("user32.dll")]
    internal static extern bool GetWindowRect(IntPtr window, out Rectangle rectangle);
    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr window, out Rectangle rectangle);
    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rectangle rectangle, int size);
    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool SetProp(IntPtr window, string name, IntPtr value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr GetProp(IntPtr window, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr RemoveProp(IntPtr window, string name);
    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")]
    internal static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetWindowsHookEx(int type, Hook callback, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")]
    internal static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThread info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder buffer, int capacity);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumerateWindow callback, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(IntPtr window, ref Point point);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("imm32.dll")]
    private static extern IntPtr ImmGetContext(IntPtr window);
    [DllImport("imm32.dll")]
    private static extern bool ImmReleaseContext(IntPtr window, IntPtr context);
    [DllImport("imm32.dll", CharSet = CharSet.Unicode)]
    private static extern int ImmGetCompositionString(IntPtr context, int kind, IntPtr buffer, int bytes);

    internal static bool IsPressed(int key) { return GetAsyncKeyState(key) < 0; }

    internal static bool GetVisibleBounds(IntPtr window, out Rectangle bounds)
    {
        return DwmGetWindowAttribute(window, 9, out bounds, Marshal.SizeOf(typeof(Rectangle))) == 0
            || GetWindowRect(window, out bounds);
    }

    internal static bool GetClientBounds(IntPtr window, out Rectangle bounds)
    {
        Rectangle client;
        bounds = new Rectangle();
        if (!GetClientRect(window, out client)) return false;
        var origin = new Point { X = client.Left, Y = client.Top };
        var opposite = new Point { X = client.Right, Y = client.Bottom };
        if (!ClientToScreen(window, ref origin) || !ClientToScreen(window, ref opposite)) return false;
        bounds = new Rectangle { Left = origin.X, Top = origin.Y, Right = opposite.X, Bottom = opposite.Y };
        return bounds.Right > bounds.Left && bounds.Bottom > bounds.Top;
    }

    internal static IntPtr RootAt(Point point)
    {
        return GetAncestor(WindowFromPoint(point), 2);
    }

    internal static bool ClickSendButton(IntPtr window, Point point)
    {
        IntPtr receiver = WindowFromPoint(point);
        if (GetForegroundWindow() != window || GetAncestor(receiver, 2) != window) return false;
        if (!ScreenToClient(receiver, ref point)) return false;
        var position = new IntPtr((point.Y << 16) | (point.X & 0xFFFF));
        if (!PostMessage(receiver, LeftDown, new IntPtr(1), position)) return false;
        return PostMessage(receiver, LeftUp, IntPtr.Zero, position);
    }

    internal static bool IsWeChat(int process)
    {
        if (process <= 0) return false;
        try
        {
            using (var item = Process.GetProcessById(process))
            {
                string imagePath = null;
                try { imagePath = item.MainModule.FileName; }
                catch (Win32Exception) { }
                catch (InvalidOperationException) { }

                if (!string.IsNullOrEmpty(imagePath) && File.Exists(imagePath))
                {
                    var version = FileVersionInfo.GetVersionInfo(imagePath);
                    string product = version.ProductName ?? string.Empty;
                    string company = version.CompanyName ?? string.Empty;
                    string file = Path.GetFileNameWithoutExtension(imagePath);
                    bool tencentProduct = company.IndexOf("Tencent", StringComparison.OrdinalIgnoreCase) >= 0
                        && (product.IndexOf("Weixin", StringComparison.OrdinalIgnoreCase) >= 0
                            || product.IndexOf("WeChat", StringComparison.OrdinalIgnoreCase) >= 0);
                    bool knownImageName = string.Equals(file, "Weixin", StringComparison.OrdinalIgnoreCase)
                        || file.StartsWith("Weixin", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(file, "WeChat", StringComparison.OrdinalIgnoreCase)
                        || file.StartsWith("WeChat", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(file, "Weixi1", StringComparison.OrdinalIgnoreCase);
                    return tencentProduct || knownImageName;
                }

                string processName = item.ProcessName;
                return string.Equals(processName, "Weixin", StringComparison.OrdinalIgnoreCase)
                    || processName.StartsWith("Weixin", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(processName, "WeChat", StringComparison.OrdinalIgnoreCase)
                    || processName.StartsWith("WeChat", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(processName, "Weixi1", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (Win32Exception) { return false; }
    }

    internal static string GetProcessPath(IntPtr window)
    {
        int process;
        GetWindowThreadProcessId(window, out process);
        try
        {
            using (var item = Process.GetProcessById(process))
                return item.MainModule.FileName ?? string.Empty;
        }
        catch (ArgumentException) { return string.Empty; }
        catch (InvalidOperationException) { return string.Empty; }
        catch (Win32Exception) { return string.Empty; }
    }

    private static bool HasComposition(IntPtr window)
    {
        if (window == IntPtr.Zero) return false;
        var context = ImmGetContext(window);
        if (context == IntPtr.Zero) return false;
        try { return ImmGetCompositionString(context, 0x0008, IntPtr.Zero, 0) > 0; }
        finally { ImmReleaseContext(window, context); }
    }

    internal static bool ImeIsComposing(IntPtr window)
    {
        int process;
        uint thread = GetWindowThreadProcessId(window, out process);
        var info = new GuiThread { Size = Marshal.SizeOf(typeof(GuiThread)) };
        if (thread != 0 && GetGUIThreadInfo(thread, ref info))
        {
            if (HasComposition(info.Focus)) return true;
        }

        Rectangle bounds;
        if (!GetWindowRect(window, out bounds)) return false;
        bool visibleCandidates = false;
        var className = new StringBuilder(120);
        EnumWindows(delegate(IntPtr candidate, IntPtr unused)
        {
            if (!IsWindowVisible(candidate)) return true;
            if (GetClassName(candidate, className, className.Capacity) == 0) return true;
            string name = className.ToString();
            if (name.IndexOf("CandidateWindow", StringComparison.OrdinalIgnoreCase) < 0
                && name.IndexOf("CandidateWnd", StringComparison.OrdinalIgnoreCase) < 0)
                return true;
            Rectangle candidateBounds;
            if (!GetWindowRect(candidate, out candidateBounds)) return true;
            visibleCandidates = candidateBounds.Left < bounds.Right && candidateBounds.Right > bounds.Left
                && candidateBounds.Top < bounds.Bottom + 100 && candidateBounds.Bottom > bounds.Top;
            return !visibleCandidates;
        }, IntPtr.Zero);
        return visibleCandidates;
    }

    internal static bool RestoreForConfirmation(IntPtr target)
    {
        SetForegroundWindow(target);
        for (int i = 0; i < 12; i++)
        {
            if (GetForegroundWindow() == target) return true;
            Thread.Sleep(15);
        }
        return false;
    }
}
