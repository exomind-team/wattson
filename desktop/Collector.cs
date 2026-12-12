using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace Wattson.Desktop;

// 只启动同目录的 Wattson 采集进程，关闭管道即释放串口。没有 HTTP 或风扇写入入口。
internal sealed class Collector(Action<double?, string, string> receive) : IDisposable
{
    private Process? worker;
    private long lastResponse;
    private long retryAfter;
    private string? port;

    public void Select(string? newPort)
    {
        Stop();
        port = newPort;
        retryAfter = 0;
        if (port is null) receive(null, "已暂停", "右键任务栏瓦数可恢复采集");
        else Tick();
    }

    public void Tick()
    {
        if (port is null) return;
        var now = Environment.TickCount64;
        if (worker is not null)
        {
            if (now - lastResponse < 4000) return;
            Stop();
            receive(null, "连接中断", "采集未响应，正在重试");
        }
        if (now < retryAfter) return;
        retryAfter = now + 5000;
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "wattson.exe"))
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            WorkingDirectory = AppContext.BaseDirectory, CreateNoWindow = true
        };
        start.ArgumentList.Add("power-stream");
        start.ArgumentList.Add("--port");
        start.ArgumentList.Add(port);
        try
        {
            receive(null, "正在连接", "等待电源发送第一帧功率");
            worker = Process.Start(start) ?? throw new InvalidOperationException();
            lastResponse = now;
            _ = ReadAsync(worker);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            receive(null, "采集失败", "请检查同目录下的 wattson.exe");
        }
    }

    private async Task ReadAsync(Process process)
    {
        try
        {
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                if (worker != process) return;
                lastResponse = Environment.TickCount64;
                var watts = PowerLine.Parse(line);
                if (watts.HasValue) receive(watts, "已连接", "");
                else receive(null, "等待数据", "检查电源连接或串口占用 · " + port);
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            // 休眠、切换端口或关闭窗口会使正在等待的管道读取结束。
        }
        if (worker != process) return;
        Stop();
        receive(null, "连接中断", "采集已停止，正在重试");
    }

    private void Stop()
    {
        var previous = worker;
        worker = null;
        if (previous is null) return;
        using (previous)
        {
            try
            {
                previous.StandardInput.Close();
                if (!previous.WaitForExit(1200)) previous.Kill();
            }
            catch (InvalidOperationException) { /* 进程已结束 */ }
            catch (IOException) { /* 管道已关闭 */ }
            catch (Win32Exception error) { Trace.TraceWarning("停止采集失败：{0}", error.Message); }
        }
    }

    public void Dispose() => Stop();
}
