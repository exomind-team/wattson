using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;

namespace Wattson.Desktop;

internal static class Taskbar
{
    // 主任务栏的坐标都是物理像素。仅窗口尺寸和间距从 DIP 换算一次。
    internal static (Rect Badge, Rect Panel) Layout(Rect monitor, Rect bar, Rect tray,
        double? buttonsRight, double scale, Size badge, Size panel)
    {
        double Px(double value) => Math.Round(value * scale);
        double width = Px(badge.Width), height = Px(badge.Height);
        double gap = Px(7);
        bool bottom = bar.Top > monitor.Top + monitor.Height / 2;
        double x = tray.Left - gap - width;
        bool dock = buttonsRight.HasValue && x >= buttonsRight.Value + gap
                    && height <= bar.Height && x >= monitor.Left + gap;
        double y;
        if (dock)
            y = bar.Top + Math.Round((bar.Height - height) / 2);
        else
        {
            // 按钮区拥挤、托盘布局无法识别时，浮到工作区内，避免遮挡已有按钮。
            x = monitor.Right - width - gap;
            y = bottom ? bar.Top - gap - height : bar.Bottom + gap;
        }

        var chip = new Rect(x, y, width, height);
        double cardWidth = Px(panel.Width), cardHeight = Px(panel.Height);
        double right = Math.Min(monitor.Right - gap, chip.Right + Px(130));
        double top = bottom ? Math.Min(bar.Top, chip.Top) - Px(10) - cardHeight
                            : Math.Max(bar.Bottom, chip.Bottom) + Px(10);
        return (chip, new Rect(Math.Max(monitor.Left, right - cardWidth),
            Math.Max(monitor.Top, Math.Min(top, monitor.Bottom - cardHeight)), cardWidth, cardHeight));
    }

    internal static bool BarVisible(Rect monitor, Rect bar) =>
        bar.Width > bar.Height && bar.Height >= 16 && Rect.Intersect(monitor, bar).Height >= bar.Height / 2;

    internal static bool Fullscreen(Rect monitor, Rect foreground) => foreground.Contains(monitor);

    internal static void Place(Window badge, Window panel, bool showPanel)
    {
        nint shell = FindWindow("Shell_TrayWnd", null);
        var screen = new Rect(0, 0, GetSystemMetrics(0), GetSystemMetrics(1));
        var bar = Bounds(shell);
        var active = GetForegroundWindow();
        if (!IsWindowVisible(shell) || !BarVisible(screen, bar)
            || (Fullscreen(screen, Bounds(active)) && !IsDesktop(active)))
        {
            if (panel.IsVisible) panel.Hide();
            if (badge.IsVisible) badge.Hide();
            return;
        }

        var tray = Bounds(FindWindowEx(shell, 0, "TrayNotifyWnd", null));
        double scale = Math.Max(96u, GetDpiForWindow(shell)) / 96.0;
        double? edge = tray.IntersectsWith(bar) ? ButtonEdge(shell, tray) : null;
        // 首次展示等一拍，让首个 UIA 结果就绪，避免窗口先出现在右下角再跳进任务栏。
        if (!badge.IsVisible && edge == null && probe != null && Environment.TickCount64 - started < 400)
            return;
        var layout = Layout(screen, bar, tray, edge, scale,
            new Size(badge.Width, badge.Height), new Size(panel.Width, panel.Height));
        Display(badge, layout.Badge, active == shell);
        if (showPanel) Display(panel, layout.Panel, active == shell);
        else if (panel.IsVisible) panel.Hide();
    }

    private static bool IsDesktop(nint hwnd)
    {
        var name = new StringBuilder(64);
        GetClassName(hwnd, name, name.Capacity);
        return name.ToString() is "WorkerW" or "Progman";
    }

    private static void Display(Window window, Rect target, bool raise)
    {
        const int extendedStyle = -20, noActivate = 0x08000000, toolWindow = 0x80;
        const uint keepFocus = 0x0010, keepSize = 0x0001;
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (!window.IsVisible)
        {
            SetWindowLong(hwnd, extendedStyle, GetWindowLong(hwnd, extendedStyle) | noActivate | toolWindow);
            SetWindowPos(hwnd, -1, (int)target.X, (int)target.Y, 0, 0, keepSize | keepFocus);
            window.Show();
            raise = true;
        }
        if (raise || Bounds(hwnd).Location != target.Location)
            SetWindowPos(hwnd, -1, (int)target.X, (int)target.Y, 0, 0, keepSize | keepFocus);
    }

    // Win11 的 ReBarWindow32 范围可能只覆盖部分任务按钮。用 UIA 批量读取
    // 按钮几何，不读取应用标题。慢速或重启中的 Explorer 不阻塞界面或积压任务。
    private static Task<double?>? probe;
    private static (nint Shell, Rect Tray) source;
    private static long started;
    private static double? lastEdge;

    private static double? ButtonEdge(nint shell, Rect tray)
    {
        long now = Environment.TickCount64;
        if (probe is { IsCompleted: true })
        {
            lastEdge = probe.IsCompletedSuccessfully ? probe.Result : null;
            // Explorer 在异步探测期间退出时，消费这次故障并沿用避让布局。
            if (probe.IsFaulted) _ = probe.Exception;
            probe = null;
        }
        bool changed = source != (shell, tray);
        if (changed || now - started > 4500) lastEdge = null;
        if (probe == null && (changed || now - started >= 1500))
        {
            started = now;
            source = (shell, tray);
            probe = Task.Run(() => ReadEdge(shell, tray));
        }
        return lastEdge;
    }

    private static double? ReadEdge(nint shell, Rect tray)
    {
        var root = AutomationElement.FromHandle(shell);
        var request = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
        request.Add(AutomationElement.BoundingRectangleProperty);
        request.Add(AutomationElement.ClassNameProperty);
        using var cache = request.Activate();
        var buttons = root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        double? edge = null;
        foreach (AutomationElement element in buttons)
        {
            var button = element.Cached;
            var bounds = button.BoundingRectangle;
            if (bounds.IsEmpty || bounds.Left >= tray.Left || bounds.Bottom <= tray.Top
                || bounds.Top >= tray.Bottom || button.ClassName.StartsWith("SystemTray.", StringComparison.Ordinal))
                continue;
            edge = Math.Max(bounds.Right, edge ?? double.NegativeInfinity);
        }
        return edge;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    private static Rect Bounds(nint hwnd) =>
        hwnd != 0 && GetWindowRect(hwnd, out var r)
            ? new Rect(new Point(r.Left, r.Top), new Point(r.Right, r.Bottom)) : Rect.Empty;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string className, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string className, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(nint hwnd, int index, int value);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
