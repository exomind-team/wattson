using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Wattson.Desktop;

// 一秒一个值，按时间裁剪。没有数据的区间不插值，断连后另起一段。
internal sealed class MinuteHistory
{
    private readonly List<(long Second, double Watts)> samples = new(61);
    public IReadOnlyList<(long Second, double Watts)> Samples => samples;
    public int Count => samples.Count;
    public double? Current => Count > 0 ? samples[^1].Watts : null;
    public double? Average => Count > 0 ? samples.Average(p => p.Watts) : null;
    public double? Peak => Count > 0 ? samples.Max(p => p.Watts) : null;

    public void Push(long timeMs, double? watts)
    {
        long second = timeMs / 1000;
        if (watts is null || (Count > 0 && second < samples[^1].Second))
            samples.Clear();
        if (watts is not double value) return;
        samples.RemoveAll(p => second - p.Second >= 60);
        if (Count > 0 && second == samples[^1].Second) samples.RemoveAt(Count - 1);
        samples.Add((second, value));
    }
}

internal static class PowerLine
{
    // 与 Rust 采集进程的私有管道协议。无效、过期、断连均不显示瓦数。
    public static double? Parse(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("connected", out var online) && online.ValueKind == JsonValueKind.True &&
                root.TryGetProperty("age_ms", out var age) && age.ValueKind == JsonValueKind.Number &&
                age.TryGetInt64(out var ms) && ms is >= 0 and <= 6000 &&
                root.TryGetProperty("watts", out var watts) && watts.ValueKind == JsonValueKind.Number &&
                watts.TryGetDouble(out var value) && double.IsFinite(value) && value >= 0)
                return value;
        }
        catch (JsonException) { /* 跳过受损行，等待下一次采集 */ }
        return null;
    }
}
