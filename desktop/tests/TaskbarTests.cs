using System;
using System.Windows;

namespace Wattson.Desktop;

internal static class TaskbarTests
{
    public static void Run()
    {
        var monitor = new Rect(0, 0, 3840, 2160);
        var bar = new Rect(0, 2064, 3840, 96);
        var tray = new Rect(3288, 2064, 552, 96);
        var badge = new Size(88, 38);
        var panel = new Size(300, 242);

        // 200% 缩放，位置坐标用物理像素，控件尺寸用 DIP。
        var docked = Taskbar.Layout(monitor, bar, tray, 2669, 2, badge, panel);
        if (docked.Badge != new Rect(3098, 2074, 176, 76)
            || docked.Panel != new Rect(2934, 1560, 600, 484))
            throw new Exception("徽标或详情卡片未对齐托盘");

        // 任务按钮占用预留区域或无法读取时，禁止挡住已有按钮。
        foreach (double? occupied in new double?[] { 3120, null })
        {
            var floating = Taskbar.Layout(monitor, bar, tray, occupied, 2, badge, panel);
            if (floating.Badge.Bottom >= bar.Top || floating.Panel.Bottom >= floating.Badge.Top)
                throw new Exception("任务栏拥挤时应浮在任务栏上方");
        }

        var leftScreen = new Rect(-1920, -100, 1920, 1080);
        var topBar = new Rect(-1920, -100, 1920, 60);
        var topTray = new Rect(-92, -100, 92, 60);
        var top = Taskbar.Layout(leftScreen, topBar, topTray, -600, 1.25, badge, panel);
        if (!topBar.Contains(top.Badge) || top.Badge.IntersectsWith(topTray)
            || top.Panel.Top <= topBar.Bottom || !leftScreen.Contains(top.Panel))
            throw new Exception("负坐标和顶部任务栏不得导致越界");

        if (!Taskbar.BarVisible(monitor, bar)
            || Taskbar.BarVisible(monitor, Rect.Empty)
            || Taskbar.BarVisible(monitor, new Rect(0, 2158, 3840, 96))
            || Taskbar.BarVisible(monitor, new Rect(0, 2158, 3840, 2)))
            throw new Exception("任务栏自动隐藏时徽标必须一并隐藏");

        var small = new Rect(0, 0, 1366, 768);
        var lower = new Rect(0, 720, 1366, 48);
        var restarting = Taskbar.Layout(small, lower, Rect.Empty, null, 1, badge, panel);
        if (!small.Contains(restarting.Badge) || !small.Contains(restarting.Panel)
            || restarting.Badge.IntersectsWith(lower))
            throw new Exception("资源管理器重启后托盘未就绪时也应安全避让");

        if (!Taskbar.Fullscreen(monitor, monitor)
            || Taskbar.Fullscreen(monitor, new Rect(-8, -8, 3856, 2080))
            || Taskbar.Fullscreen(monitor, leftScreen))
            throw new Exception("全屏、普通最大化、其他显示器应区分处理");
    }
}
