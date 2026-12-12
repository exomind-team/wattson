using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Wattson.Desktop;

internal static class Settings
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wattson");
    private static readonly string PortFile = Path.Combine(Folder, "port.txt");
    private static readonly string LoginLink = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Wattson.lnk");

    public static bool Valid(string? value) =>
        value is not null && Regex.IsMatch(value, @"\ACOM[1-9][0-9]{0,4}\z", RegexOptions.IgnoreCase);

    public static string? ReadPort()
    {
        if (!File.Exists(PortFile)) return null;
        var port = File.ReadAllText(PortFile).Trim();
        return Valid(port) ? port.ToUpperInvariant() : null;
    }

    public static void WritePort(string port)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(PortFile, port.ToUpperInvariant());
    }

    // 只列 Windows 已登记的串口，不向其他设备发探测帧。
    public static IEnumerable<string> Ports()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
        if (key is null) return [];
        return key.GetValueNames().Select(n => key.GetValue(n) as string)
            .OfType<string>().Where(Valid).Distinct().Order().ToArray();
    }

    public static bool AtLogin => File.Exists(LoginLink);

    public static void SetAtLogin(bool enabled)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        dynamic link = shell.CreateShortcut(LoginLink);
        if (AtLogin && !string.Equals((string)link.TargetPath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            throw new IOException("同名启动快捷方式属于其他程序，已保留。");
        if (!enabled)
        {
            File.Delete(LoginLink);
            return;
        }
        link.TargetPath = Environment.ProcessPath!;
        link.Arguments = "";
        link.WorkingDirectory = AppContext.BaseDirectory;
        link.Description = "Wattson 任务栏功耗监控";
        link.Save();
    }
}
