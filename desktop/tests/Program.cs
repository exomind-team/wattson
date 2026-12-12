using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Wattson.Desktop;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var history = new MinuteHistory();
Require(history.Current is null && history.Average is null, "初始不能伪装成 0W");
history.Push(1000, 100);
history.Push(1450, 110);
history.Push(2000, 130);
Require(history.Count == 2 && history.Average == 120 && history.Peak == 130, "每秒一个读数");
history.Push(61000, 0);
Require(history.Count == 2 && history.Current == 0 && history.Average == 65, "过期淘汰，保留真实零值");
history.Push(62000, null);
Require(history.Current is null && history.Average is null && history.Peak is null, "断连不展示缓存");
history.Push(63500, 218.5);
Require(history.Current == 218.5 && history.Peak == 218.5 && history.Count == 1, "恢复后不补点");
history.Push(400, 8);
Require(history.Count == 1 && history.Average == 8, "时间回拨后不沿用旧时间轴");
for (var i = 1; i <= 180; i++) history.Push(i * 1000, i);
Require(history.Count == 60 && history.Average == 150.5 && history.Peak == 180, "严格 60 秒窗口");
Require(PowerLine.Parse("""{"watts":162.55,"age_ms":420,"connected":true}""") == 162.55, "有效输入");
Require(PowerLine.Parse("""{"watts":0,"age_ms":0,"connected":true}""") == 0, "0 W 有效");
foreach (var invalid in new[] {
    "bad", "[]", "{}",
    """{"watts":-20,"age_ms":0,"connected":true}""",
    """{"watts":170,"age_ms":0,"connected":false}""",
    """{"watts":170,"age_ms":7000,"connected":true}""",
    """{"watts":null,"age_ms":null,"connected":true}"""
})
    Require(PowerLine.Parse(invalid) is null, "错误输入不可作为功率 " + invalid);
Console.WriteLine("通过 · 60 秒功率窗口、断连、解析与过期保护");
TaskbarTests.Run();
Console.WriteLine("通过 · 任务栏定位、缩放、全屏与避让");

// 在 STA 上测试真实窗口的路由事件，不启动串口或向桌面发送输入。
var ui = new Thread(() =>
{
    var app = new App();
    app.InitializeComponent();
    var (badge, panel) = app.CreateWindows();
    void Toggle() => badge.Toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Toggle();
    Require(badge.Indicator.Visibility == Visibility.Visible, "展开后应显示指示条");
    Require(badge.ContextMenu.Items.OfType<MenuItem>().Any(item => (string)item.Header == "退出 Wattson"),
        "徽标右键应提供退出菜单");
    Require(panel.ContextMenu.Items.OfType<MenuItem>().Any(item => (string)item.Header == "登录时启动"),
        "面板右键应提供自启菜单");
    Toggle();
    Require(badge.Indicator.Visibility == Visibility.Hidden, "再次单击应收起");
    ((MenuItem)badge.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    Require(badge.Indicator.Visibility == Visibility.Visible, "菜单也应能展开");
    app.Shutdown();
});
ui.SetApartmentState(ApartmentState.STA);
ui.Start();
ui.Join();
Console.WriteLine("通过 · WPF 徽标点击、菜单展开与收起");
