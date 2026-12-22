using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

internal static class Tests
{
    static int count;
    static void Check(bool pass, string label)
    {
        if (!pass) throw new Exception("FAIL " + label);
        Console.WriteLine("PASS " + label);
        count++;
    }

    static void Main()
    {
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        var s = new WiredTray.Snapshot();
        var m = new WiredTray.Meter();
        Check(m.Describe(s) == "网线和 Wi-Fi 均未连接", "offline");
        s.Wireless = true;
        Check(s.UseWifi && s.Priority.Contains("网线未连接"), "Wi-Fi only");
        s.Up = true;
        Check(!s.UseWifi && s.Priority.Contains("无默认路由"), "both up without IPv4 routes");
        s.WifiMetric = 30;
        Check(s.UseWifi && s.Priority.Contains("网线无默认路由"), "only Wi-Fi has a route");
        s.WiredMetric = 15;
        Check(!s.UseWifi && s.Priority.StartsWith("网线优先"), "lower Ethernet metric");
        s.WiredMetric = 50;
        Check(s.UseWifi && s.Priority.StartsWith("Wi-Fi 优先"), "lower Wi-Fi metric");
        s.WiredMetric = 30;
        Check(!s.UseWifi && s.Priority.Contains("相同"), "tie displays Ethernet rate");
        s.WifiMetric = WiredTray.Missing;
        Check(!s.UseWifi && s.Priority.Contains("Wi-Fi 无默认路由"), "no Wi-Fi route");
        s.Wireless = false;
        Check(!s.UseWifi && s.Priority.Contains("Wi-Fi 未连接"), "Ethernet only");

        var sec = Stopwatch.Frequency;
        const long large = 1L << 38;
        Check(m.Sample("a", sec, large, 0).Contains("测量"), "first sample");
        Check(m.Sample("a", 2*sec, large + 1048576, 2048) == "下载 1.00 MB/s   上传 2.00 KB/s", "64 bit counters and direction");
        Check(m.Sample("a", 4*sec, large + 1048576, 2560) == "下载 0 B/s   上传 256 B/s", "elapsed time");
        Check(m.Sample("a", 5*sec, 0, 0).Contains("测量"), "counter reset");
        Check(m.Sample("b", 6*sec, large, large).Contains("测量"), "interface change");
        Check(m.Sample("b", 20*sec, large, large).Contains("测量"), "resume");
        Check(m.Sample("b", 20*sec, large, large).Contains("测量"), "no elapsed time");
        Check(m.Sample("b", 21*sec, large, large) == "下载 0 B/s   上传 0 B/s", "idle");
        Check(WiredTray.Meter.Rate(1023) == "1023 B/s", "bytes");
        Check(WiredTray.Meter.Rate(1024) == "1.00 KB/s", "kilobytes");
        Check(WiredTray.Meter.Rate(1024 * 15.5) == "15.5 KB/s", "one decimal");
        Check(WiredTray.Meter.Rate(1024 * 144.2) == "144 KB/s", "rounding");
        Check(WiredTray.Meter.Rate(1073741824) == "1.00 GB/s", "gigabytes");
        Check(m.Describe(new WiredTray.Snapshot()).Length > 0 &&
              m.Sample("b", 22*sec, large, large).Contains("测量"), "reconnect resets baseline");
        Console.WriteLine("Passed " + count + " tests.");
    }
}
