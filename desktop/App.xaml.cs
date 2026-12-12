using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Wattson.Desktop;

public partial class App : Application
{
    private const string Instance = @"Local\Wattson.Desktop";
    private Mutex? singleton;
    private EventWaitHandle? exit, open, snapshot;
    private Badge badge = null!;
    private Flyout panel = null!;
    private Collector? collector;
    private string? port;
    private bool expanded, paused, suspended;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly MinuteHistory history = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // 两个小窗口每秒只重绘一次，避免常驻独占图形资源。
        System.Windows.Media.RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        singleton = new Mutex(false, Instance, out var first);
        exit = new EventWaitHandle(false, EventResetMode.AutoReset, Instance + ".Exit");
        open = new EventWaitHandle(false, EventResetMode.AutoReset, Instance + ".Open");
        snapshot = new EventWaitHandle(false, EventResetMode.AutoReset, Instance + ".Snapshot");
        if (!first || e.Args.Contains("--exit"))
        {
            if (!first)
            {
                if (e.Args.Contains("--exit")) exit.Set();
                else if (e.Args.Contains("--snapshot")) snapshot.Set();
                else open.Set();
            }
            Shutdown();
            return;
        }

        int index = Array.IndexOf(e.Args, "--port");
        if (index >= 0 && !Settings.Valid(e.Args.ElementAtOrDefault(index + 1)))
        {
            MessageBox.Show("请用 --port COM4 这样的格式指定电源串口。", "Wattson");
            Shutdown(2);
            return;
        }
        try
        {
            if (index >= 0) Settings.WritePort(e.Args[index + 1]);
            port = Settings.ReadPort();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("无法读取或保存串口配置，请检查用户目录权限。", "Wattson");
        }
        expanded = port is null || e.Args.Contains("--open");
        CreateWindows();
        new WindowInteropHelper(badge).EnsureHandle();
        new WindowInteropHelper(panel).EnsureHandle();
        collector = new Collector(Receive);
        if (e.Args.Contains("--snapshot")) snapshot.Set();
        Resume();
        SystemEvents.PowerModeChanged += OnPower;
        clock.Tick += (_, _) =>
        {
            if (exit.WaitOne(0)) { Shutdown(); return; }
            if (open.WaitOne(0)) Expand(true);
            if (suspended) return;
            collector.Tick();
            Taskbar.Place(badge, panel, expanded);
            if (snapshot.WaitOne(0)) Export();
        };
        clock.Start();
        Taskbar.Place(badge, panel, expanded);
    }

    internal (Badge, Flyout) CreateWindows()
    {
        badge = new Badge();
        panel = new Flyout();
        badge.Toggle.Click += (_, _) => Expand(!expanded);
        panel.MouseLeftButtonUp += (_, _) => Expand(false);
        foreach (var view in new Window[] { badge, panel })
        {
            view.ContextMenu = new ContextMenu();
            PopulateMenu(view.ContextMenu);
            // 弹出前刷新端口和开关，首次定位时就采用完整菜单的高度。
            view.ContextMenuOpening += (_, _) => PopulateMenu(view.ContextMenu);
            view.Closed += (_, _) => Shutdown();
        }
        return (badge, panel);
    }

    private void Export()
    {
        Expand(true);
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            if (!badge.IsVisible || !panel.IsVisible) return;
            try { Capture.Save(badge, panel); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(error.Message, "Wattson · 导出失败");
            }
        });
    }

    private void Receive(double? watts, string status, string hint)
    {
        history.Push(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), watts);
        badge.UpdateReading(watts, expanded);
        panel.UpdateReading(history, status, hint);
    }

    private void Expand(bool visible)
    {
        expanded = visible;
        badge.UpdateReading(history.Current, expanded);
        if (clock.IsEnabled) Taskbar.Place(badge, panel, expanded);
    }

    private void Resume()
    {
        collector!.Select(paused || suspended ? null : port);
        if (port is null) Receive(null, "待设置", "右键任务栏瓦数，选择电源串口");
    }

    private void OnPower(object sender, PowerModeChangedEventArgs args)
    {
        if (args.Mode == PowerModes.StatusChange) return;
        Dispatcher.BeginInvoke(() =>
        {
            suspended = args.Mode == PowerModes.Suspend;
            Resume();
        });
    }

    private static MenuItem ActionItem(string title, Action action, bool check = false)
    {
        var item = new MenuItem { Header = title, IsChecked = check };
        item.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or COMException)
            {
                MessageBox.Show(error.Message, "Wattson · 无法保存设置");
            }
        };
        return item;
    }

    private void PopulateMenu(ContextMenu menu)
    {
        menu.Items.Clear();
        menu.Items.Add(ActionItem(expanded ? "收起功率面板" : "查看最近一分钟", () => Expand(!expanded)));
        menu.Items.Add(ActionItem("导出面板截图", Export));
        var ports = new MenuItem { Header = "电源串口" + (port is null ? "" : " · " + port) };
        try
        {
            foreach (var name in Settings.Ports())
                ports.Items.Add(ActionItem(name, () =>
                {
                    Settings.WritePort(name);
                    port = name;
                    paused = false;
                    Resume();
                    Expand(true);
                }, name == port));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            ports.Items.Add(new MenuItem { Header = "无法读取串口列表", IsEnabled = false });
        }
        if (ports.Items.Count == 0)
            ports.Items.Add(new MenuItem { Header = "未发现可用串口", IsEnabled = false });
        menu.Items.Add(ports);
        if (port is not null)
            menu.Items.Add(ActionItem(paused ? "恢复采集" : "暂停采集并释放串口", () =>
            {
                paused = !paused;
                Resume();
            }));
        menu.Items.Add(ActionItem("登录时启动", () => Settings.SetAtLogin(!Settings.AtLogin), Settings.AtLogin));
        menu.Items.Add(new Separator());
        menu.Items.Add(ActionItem("退出 Wattson", () => Shutdown()));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        clock.Stop();
        SystemEvents.PowerModeChanged -= OnPower;
        collector?.Dispose();
        open?.Dispose();
        snapshot?.Dispose();
        exit?.Dispose();
        singleton?.Dispose();
        base.OnExit(e);
    }
}
