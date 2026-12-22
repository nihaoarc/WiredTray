using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("网线状态")]
[assembly: AssemblyProduct("网线状态")]
[assembly: AssemblyDescription("显示实时网速和物理网卡的 IPv4 优先级")]
[assembly: AssemblyVersion("1.2.0.0")]

internal sealed class WiredTray : ApplicationContext
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string AppId = "WiredTray";
    internal const long Missing = long.MaxValue;

    [DllImport("iphlpapi.dll")]
    static extern uint GetIpForwardTable(IntPtr table, ref int bytes, bool ordered);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    internal sealed class Snapshot
    {
        public bool Up, Wireless;
        public long WiredMetric = Missing, WifiMetric = Missing;
        public NetworkInterface Lan, Radio;
        public bool UseWifi { get { return Wireless && (!Up || WifiMetric < WiredMetric); } }
        public string Priority
        {
            get
            {
                if (!Up) return Wireless ? "网线未连接 · Wi-Fi 已连接" : "网线和 Wi-Fi 均未连接";
                if (WiredMetric == Missing && WifiMetric == Missing) return "网线已连接 · 无默认路由";
                if (WifiMetric == Missing) return Wireless ? "网线优先 · Wi-Fi 无默认路由" : "网线已连接 · Wi-Fi 未连接";
                if (WiredMetric == Missing) return "Wi-Fi 优先 · 网线无默认路由";
                return WiredMetric < WifiMetric ? "网线优先 · Wi-Fi 备用"
                      : WiredMetric > WifiMetric ? "Wi-Fi 优先 · 网线备用" : "网线与 Wi-Fi 优先级相同";
            }
        }
    }

    internal sealed class Meter
    {
        long tick, received, sent;
        string previous;
        internal static string Rate(double bytes)
        {
            if (bytes < 1024) return Math.Floor(bytes).ToString("0") + " B/s";
            double value = bytes / 1024.0;
            string unit = " KB/s";
            if (value >= 1024) { value /= 1024; unit = " MB/s"; }
            if (value >= 1024) { value /= 1024; unit = " GB/s"; }
            return value.ToString(value < 10 ? "0.00" : value < 100 ? "0.0" : "0") + unit;
        }
        internal string Sample(string id, long now, long rx, long tx)
        {
            double dt = (now - tick) / (double)Stopwatch.Frequency;
            string line = "正在测量网速…";
            if (previous == id && dt > 0.2 && dt <= 5 && rx >= received && tx >= sent)
                line = "下载 " + Rate((rx - received) / dt) + "   上传 " + Rate((tx - sent) / dt);
            tick = now;
            previous = id;
            received = rx;
            sent = tx;
            return line;
        }
        internal string Describe(Snapshot s)
        {
            var nic = s.UseWifi ? s.Radio : s.Lan;
            if (nic == null) { previous = null; return s.Priority; }
            var stat = nic.GetIPStatistics();
            string speed = Sample(nic.Id, Stopwatch.GetTimestamp(), stat.BytesReceived, stat.BytesSent);
            string priority = s.Priority;
            if (s.Up && s.Wireless && s.WifiMetric == s.WiredMetric)
                priority = "显示网线网速 · " + priority;
            return speed + "\n" + priority;
        }
    }
    readonly Meter meter = new Meter();

    // Resolve the physical default route independently for each type. Connections
    // bound to a specific adapter and VPN policies can override this preference.
    internal static Snapshot Read()
    {
        var s = new Snapshot();
        var routes = DefaultRoutes();
        var devices = Adapters.GetPhysical();
        devices.Sort((a,b) => StringComparer.OrdinalIgnoreCase.Compare(a.Id,b.Id));
        foreach (var nic in devices)
        {
            long cost = Missing;
            try
            {
                var ipv4 = nic.GetIPProperties().GetIPv4Properties();
                long combined;
                if (ipv4 != null && routes.TryGetValue(ipv4.Index, out combined))
                    cost = combined;
            }
            catch (NetworkInformationException) { /* An interface may be IPv6-only. */ }
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
            {
                if (s.Wireless && s.WifiMetric <= cost) continue;
                s.Wireless = true;
                s.Radio = nic;
                s.WifiMetric = cost;
            }
            else
            {
                if (s.Up && s.WiredMetric <= cost) continue;
                s.Up = true;
                s.Lan = nic;
                s.WiredMetric = cost;
            }
        }
        return s;
    }

    static Dictionary<int,long> DefaultRoutes()
    {
        var routes = new Dictionary<int,long>();
        // MIB_IPFORWARDTABLE has a 4-byte count and 14 DWORDs per row.
        // dwForwardMetric1 already includes the IPv4 interface metric.
        int size = 0;
        GetIpForwardTable(IntPtr.Zero, ref size, false);
        if (size < 4) return routes;
        IntPtr mem = Marshal.AllocHGlobal(size);
        try
        {
            if (GetIpForwardTable(mem, ref size, false) != 0) return routes;
            int n = Math.Min(Marshal.ReadInt32(mem), (size - 4) / 56);
            for (int i=0; i<n; i++)
            {
                var row = IntPtr.Add(mem, 4 + i*56);
                if (Marshal.ReadInt32(row, 0) != 0 || Marshal.ReadInt32(row, 4) != 0
                    || Marshal.ReadInt32(row, 20) == 2) continue;
                int ix = Marshal.ReadInt32(row, 16);
                long cost = (uint)Marshal.ReadInt32(row, 36);
                long old;
                if (!routes.TryGetValue(ix, out old) || cost < old) routes[ix] = cost;
            }
        }
        finally { Marshal.FreeHGlobal(mem); }
        return routes;
    }

    static Color Foreground()
    {
        if (SystemInformation.HighContrast) return SystemColors.WindowText;
        object theme = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                                          "SystemUsesLightTheme", 1);
        return Convert.ToInt32(theme) == 0 ? Color.White : Color.FromArgb(22,22,22);
    }

    internal static Icon DrawIcon(bool up, Color ink, int size)
    {
        using (var bmp = new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        using (var glyph = new GraphicsPath())
        using (var font = new FontFamily("Segoe Fluent Icons"))
        using (var brush = new SolidBrush(ink))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            glyph.AddString("\uE839", font, 0, 128, Point.Empty, StringFormat.GenericTypographic);
            var b = glyph.GetBounds();
            float k = size / Math.Max(b.Width,b.Height);
            using (var m = new Matrix(k,0,0,k,(size-b.Width*k)/2-b.Left*k,(size-b.Height*k)/2-b.Top*k))
                glyph.Transform(m);
            g.FillPath(brush,glyph);
            if (!up)
            {
                g.ScaleTransform(size / 16f,size / 16f);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillEllipse(Brushes.Transparent,8,8,10,10);
                using (var p = new Pen(SystemInformation.HighContrast ? ink :
                    (ink.GetBrightness() < 0.5f ? Color.FromArgb(183,28,40) : Color.FromArgb(255,130,130)),1.55f))
                {
                    g.DrawLine(p,10.5f,10.5f,15.3f,15.3f);
                    g.DrawLine(p,10.5f,15.3f,15.3f,10.5f);
                }
            }
            IntPtr h = bmp.GetHicon();
            try { using (var icon=Icon.FromHandle(h)) return (Icon)icon.Clone(); }
            finally { DestroyIcon(h); }
        }
    }

    readonly NotifyIcon tray = new NotifyIcon();
    readonly Timer timer = new Timer { Interval=1000 };
    readonly ContextMenu menu = new ContextMenu();
    readonly MenuItem startup = new MenuItem("登录时启动");
    Icon current;
    int lastInk, lastSize;
    bool lastUp;
    static string Command { get { return "\"" + Application.ExecutablePath + "\""; } }
    static bool IsStartup()
    {
        return String.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\" + RunKey,AppId,"") as string,
                            Command,StringComparison.OrdinalIgnoreCase);
    }

    void OnStartup(object sender, EventArgs e)
    {
        try
        {
            using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (IsStartup()) rk.DeleteValue(AppId,false);
                else rk.SetValue(AppId,Command,RegistryValueKind.String);
            }
            startup.Checked = IsStartup();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "无法更新登录启动设置"); }
    }

    void RefreshStatus()
    {
        try
        {
            var s = Read();
            var ink = Foreground();
            int px = SystemInformation.SmallIconSize.Width;
            if (current == null || lastInk != ink.ToArgb() || lastUp != s.Up || lastSize != px)
            {
                var next = DrawIcon(s.Up,ink,px);
                var old = current;
                tray.Icon = current = next;
                if (old != null) old.Dispose();
                lastInk = ink.ToArgb(); lastUp = s.Up; lastSize = px;
            }
            string text = meter.Describe(s);
            if (tray.Text != text) tray.Text = text;
        }
        catch (Exception)
        {
            if (current == null) tray.Icon = SystemIcons.Information;
            tray.Text = "网线状态暂时不可用";
        }
    }

    static void Settings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:network-ethernet") { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message,"无法打开以太网设置"); }
    }

    WiredTray()
    {
        menu.MenuItems.Add("以太网设置",delegate { Settings(); });
        startup.Click += OnStartup;
        menu.MenuItems.Add(startup);
        menu.MenuItems.Add("-");
        menu.MenuItems.Add("退出网线图标",delegate { ExitThread(); });
        menu.Popup += delegate { startup.Checked = IsStartup(); };
        tray.ContextMenu = menu;
        tray.MouseClick += delegate(object sender, MouseEventArgs e) {
            if (e.Button == MouseButtons.Left) Settings();
        };
        // Windows may use the initial tooltip as the accessibility name.
        tray.Text = "网线状态";
        try { tray.Icon = current = DrawIcon(true, Foreground(), SystemInformation.SmallIconSize.Width); }
        catch (Exception) { tray.Icon = SystemIcons.Information; }
        tray.Visible = true;
        RefreshStatus();
        timer.Tick += delegate { RefreshStatus(); };
        timer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            if (current != null) current.Dispose();
        }
        base.Dispose(disposing);
    }

    [STAThread]
    static void Main()
    {
        bool own;
        using (var instance = new System.Threading.Mutex(true,@"Local\nihaoarc.WiredTray",out own))
        {
            if (!own) return;
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            using (var ctx = new WiredTray()) Application.Run(ctx);
        }
    }
}
