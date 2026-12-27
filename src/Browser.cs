using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Accessibility;
using Microsoft.Win32;

namespace LiveOpener
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int W { get { return Right - Left; } }
        public int H { get { return Bottom - Top; } }
        public bool Same(RECT o) { return Left == o.Left && Top == o.Top && Right == o.Right && Bottom == o.Bottom; }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)]
        public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public INPUTUNION u; }

        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT r, IntPtr l);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX mi);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevices(string dev, uint n, ref DISPLAY_DEVICE d, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] i, int size);
        [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("oleacc.dll")] public static extern int AccessibleObjectFromWindow(IntPtr h, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o);
        [DllImport("oleacc.dll")] public static extern int AccessibleChildren(IAccessible c, int start, int n, [Out] object[] kids, out int got);
    }

    public class MonitorItem
    {
        public string Id; public int Number; public RECT Bounds; public RECT Work; public bool Primary; public IntPtr Handle;
        public override string ToString()
        {
            return "画面 " + Number + "（" + Bounds.W + "×" + Bounds.H + (Primary ? "・メイン" : "") + "）";
        }
    }

    public static class Monitors
    {
        // 拡大率の違う画面が混ざっていても実際の座標で扱う
        public static void InRealPixels(Action a)
        {
            IntPtr old = IntPtr.Zero;
            try { old = Native.SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { }
            try { a(); }
            finally { if (old != IntPtr.Zero) Native.SetThreadDpiAwarenessContext(old); }
        }

        public static List<MonitorItem> All()
        {
            List<MonitorItem> list = new List<MonitorItem>();
            InRealPixels(delegate
            {
                Native.MonitorEnumProc cb = delegate(IntPtr h, IntPtr hdc, ref RECT r, IntPtr l)
                {
                    Native.MONITORINFOEX mi = new Native.MONITORINFOEX();
                    mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX));
                    if (!Native.GetMonitorInfo(h, ref mi)) return true;
                    Native.DISPLAY_DEVICE d = new Native.DISPLAY_DEVICE();
                    d.cb = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
                    MonitorItem m = new MonitorItem();
                    m.Id = (Native.EnumDisplayDevices(mi.szDevice, 0, ref d, 1) && !string.IsNullOrEmpty(d.DeviceID)) ? d.DeviceID : mi.szDevice;
                    m.Bounds = mi.rcMonitor; m.Work = mi.rcWork; m.Primary = (mi.dwFlags & 1) != 0; m.Handle = h;
                    list.Add(m);
                    return true;
                };
                Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero);
                GC.KeepAlive(cb);
            });
            list.Sort(delegate(MonitorItem a, MonitorItem b)
            {
                int c = a.Bounds.Left.CompareTo(b.Bounds.Left);
                return c != 0 ? c : a.Bounds.Top.CompareTo(b.Bounds.Top);
            });
            for (int i = 0; i < list.Count; i++) list[i].Number = i + 1;
            return list;
        }

        // 指定の画面が無ければメイン画面
        public static MonitorItem Find(string id)
        {
            List<MonitorItem> all = All();
            foreach (MonitorItem m in all) if (!string.IsNullOrEmpty(id) && m.Id == id) return m;
            foreach (MonitorItem m in all) if (m.Primary) return m;
            return all.Count > 0 ? all[0] : null;
        }
    }

    public enum OpenResult { Opened, AlreadyShowing, NoChrome, Failed }

    public static class Browser
    {
        static readonly object gate = new object();
        static HashSet<IntPtr> ignore = new HashSet<IntPtr>();
        public static void IgnoreExisting() { ignore = new HashSet<IntPtr>(ChromeWindows()); }   // 試験用

        public static string FindChrome()
        {
            string sub = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
            RegistryKey[] roots = { Registry.CurrentUser, Registry.LocalMachine };
            foreach (RegistryKey root in roots)
                using (RegistryKey k = root.OpenSubKey(sub))
                {
                    string p = k == null ? null : k.GetValue(null) as string;
                    if (p != null) { p = p.Trim('"'); if (File.Exists(p)) return p; }
                }
            string[] bases = { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles"),
                Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) };
            foreach (string b in bases)
            {
                if (string.IsNullOrEmpty(b)) continue;
                string p = Path.Combine(b, @"Google\Chrome\Application\chrome.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        static string Norm(string s) { return Regex.Replace(s ?? "", "\\s+", " ").Trim(); }

        static string TitleOf(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(1024);
            Native.GetWindowText(h, sb, sb.Capacity);
            return Norm(sb.ToString());
        }

        // 窓の題名は「題名 - YouTube - Google Chrome」。通知があると頭に「(3) 」が付く
        // 含むかどうかで見ると、「雑談」のような短い題名で別の窓と取り違える
        public static bool IsVideoWindow(string window, string title)
        {
            return Regex.Replace(window, "^\\([0-9]+\\+?\\) ", "").StartsWith(title + " - YouTube", StringComparison.Ordinal) || window.StartsWith(title + " - YouTube", StringComparison.Ordinal);
        }

        static bool IsAny(string window, string[] titles)
        {
            foreach (string t in titles) if (IsVideoWindow(window, t)) return true;
            return false;
        }

        // 裏に回っているタブの名前は窓の題名に出ないので、読み上げソフトと同じ方法でタブの列から読む。ページの中身は見ない
        // select があれば、その題名のタブを選ぶ（窓は前に出さない）
        public static List<string> Tabs(IntPtr h, string[] select)
        {
            List<string> l = new List<string>();
            Thread t = new Thread(delegate()
            {
                try
                {
                    Guid iid = typeof(IAccessible).GUID; object o; int left = 5000;
                    if (Native.AccessibleObjectFromWindow(h, 0xFFFFFFFC, ref iid, out o) == 0 && o is IAccessible) TabsIn((IAccessible)o, 0, ref left, l, select);
                }
                catch (Exception ex) { Store.Log("タブの名前を読めない: " + ex.Message); }
            });
            t.IsBackground = true;
            t.Start();
            bool done = t.Join(5000);   // Chrome が固まっている時に、ずっと待たない
            return done ? l : new List<string>();
        }

        static void TabsIn(IAccessible a, int depth, ref int left, List<string> l, string[] select)
        {
            int n = 0, got;
            try { n = a.accChildCount; } catch (COMException) { }
            if (n <= 0 || depth > 20) return;
            object[] kids = new object[n];
            if (Native.AccessibleChildren(a, 0, n, kids, out got) < 0) return;
            for (int i = 0; i < got && left-- > 0; i++)
            {
                IAccessible c = kids[i] as IAccessible;
                if (c == null) continue;
                try
                {
                    object role = c.get_accRole(0);
                    if (Equals(role, 15)) continue;   // 15 = ページの中身
                    if (Equals(role, 37))             // 37 = タブ
                    {
                        string t = Norm(c.get_accName(0));
                        l.Add(t);
                        if (select != null && IsAny(t, select)) { c.accDoDefaultAction(0); return; }
                        continue;
                    }
                }
                catch (COMException) { continue; }
                TabsIn(c, depth + 1, ref left, l, select);
            }
        }

        static IntPtr Showing(IEnumerable<IntPtr> windows, string[] titles)
        {
            foreach (IntPtr h in windows) if (IsAny(TitleOf(h), titles)) return h;
            foreach (IntPtr h in windows) foreach (string t in Tabs(h, null)) if (IsAny(t, titles)) return h;
            return IntPtr.Zero;
        }

        // もう開いているタブを、選んだ画面の手前に出す。キーボードとマウスの操作は、今使っている窓から動かさない
        static void BringOut(IntPtr win, string[] titles, string monitorId)
        {
            IntPtr now = Native.GetForegroundWindow();
            if (now == win) { Store.Log("今使っている窓なので、そのままにした"); return; }
            if (!IsAny(TitleOf(win), titles)) Tabs(win, titles);
            MonitorItem mon = Monitors.Find(monitorId);
            if (mon == null) return;
            const uint Keep = 0x0010 | 0x0200, Still = Keep | 0x0001 | 0x0002;   // 前面にしない・持ち主の窓を動かさない / 場所と大きさもそのまま
            if (Native.IsIconic(win) || Native.MonitorFromWindow(win, 2) != mon.Handle)
            {
                Native.ShowWindow(win, 4);   // 前面にせずに、最小化・最大化を解く。最大化し直すと前面を奪うので、画面いっぱいの大きさに置く
                Native.SetWindowPos(win, IntPtr.Zero, mon.Work.Left, mon.Work.Top, mon.Work.W, mon.Work.H, Keep | 0x0004);
            }
            StringBuilder cls = new StringBuilder(64);
            Native.GetClassName(now, cls, 64);
            string c = cls.ToString();
            bool working = now != IntPtr.Zero && c != "Progman" && c != "WorkerW" && c != "Shell_TrayWnd" && Native.MonitorFromWindow(now, 2) == mon.Handle;
            if (working && (Native.GetWindowLong(now, -20) & 8) == 0) Native.SetWindowPos(win, now, 0, 0, 0, 0, Still);   // 同じ画面で作業中なら、その窓のすぐ後ろまで
            else if ((Native.GetWindowLong(win, -20) & 8) == 0)
            {
                Native.SetWindowPos(win, new IntPtr(-1), 0, 0, 0, 0, Still);
                Native.SetWindowPos(win, new IntPtr(-2), 0, 0, 0, 0, Still);
            }
            Store.Log("開いていたタブを画面 " + mon.Number + (working ? " の、使っている窓の後ろに出した" : " の手前に出した"));
        }

        static List<IntPtr> ChromeWindows()
        {
            HashSet<uint> pids = new HashSet<uint>();
            foreach (Process p in Process.GetProcessesByName("chrome")) { pids.Add((uint)p.Id); p.Dispose(); }
            List<IntPtr> list = new List<IntPtr>();
            Native.EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                if (ignore.Contains(h) || !Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero) return true;
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains(pid)) return true;
                StringBuilder sb = new StringBuilder(64);
                Native.GetClassName(h, sb, 64);
                if (sb.ToString() != "Chrome_WidgetWin_1") return true;
                if ((Native.GetWindowLong(h, -16) & 0x00C00000) != 0x00C00000 && !CoversMonitor(h)) return true;  // メニュー等の小窓を除く
                list.Add(h);
                return true;
            };
            Native.EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return list;
        }

        static bool CoversMonitor(IntPtr h)
        {
            RECT r; Native.GetWindowRect(h, out r);
            Native.MONITORINFOEX mi = new Native.MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX));
            return Native.GetMonitorInfo(Native.MonitorFromWindow(h, 2), ref mi) && r.Same(mi.rcMonitor);
        }

        // 動画の題名があれば、もうその配信を開いているタブがある時は開かない（音が二重になるため）
        public static OpenResult Open(string url, string[] videoTitles, string monitorId, string mode, string extraArgs, bool front)
        {
            List<string> l = new List<string>();
            foreach (string s in videoTitles) if (Norm(s).Length > 0) l.Add(Norm(s));
            string[] titles = l.ToArray();
            lock (gate)
            {
                OpenResult res = OpenResult.Failed;
                try { Monitors.InRealPixels(delegate { res = OpenCore(url, titles, monitorId, mode, extraArgs, front); }); }
                catch (Exception ex) { Store.Log("開く途中で失敗: " + ex); }
                return res;
            }
        }

        static OpenResult OpenCore(string url, string[] titles, string monitorId, string mode, string extraArgs, bool front)
        {
            string chrome = FindChrome();
            if (chrome == null) return OpenResult.NoChrome;

            HashSet<IntPtr> before = new HashSet<IntPtr>(ChromeWindows());
            IntPtr shown = titles.Length > 0 ? Showing(before, titles) : IntPtr.Zero;
            if (shown != IntPtr.Zero)
            {
                if (front) BringOut(shown, titles, monitorId);
                return OpenResult.AlreadyShowing;
            }

            IntPtr prev = Native.GetForegroundWindow();
            ProcessStartInfo si = new ProcessStartInfo(chrome, (string.IsNullOrEmpty(extraArgs) ? "" : extraArgs + " ") + "--new-window \"" + url + "\"");
            si.UseShellExecute = false;
            using (Process.Start(si)) { }

            IntPtr win = WaitNewWindow(before, titles);
            if (win == IntPtr.Zero) { Store.Log("Chrome は起動したが、新しい窓を見つけられなかった"); return OpenResult.Opened; }

            MonitorItem mon = Monitors.Find(monitorId);
            if (mon == null) return OpenResult.Opened;
            if (!string.IsNullOrEmpty(monitorId) && mon.Id != monitorId) Store.Log("指定の画面が見つからないのでメイン画面に出した");
            bool placed = Place(win, mon);
            bool full = mode == "full" && FullScreen(win, mon, titles);
            Store.Log("窓: 画面 " + mon.Number + (placed ? " に配置" : " への配置に失敗") + (mode == "full" ? (full ? "・全画面" : "・全画面にできず最大化のまま") : ""));

            // 別の画面で作業中なら、操作をそちらに戻す
            if (prev != IntPtr.Zero && prev != win && Native.IsWindow(prev) && Native.MonitorFromWindow(prev, 2) != mon.Handle) Focus(prev);
            else Focus(win);
            return OpenResult.Opened;
        }

        static IntPtr WaitNewWindow(HashSet<IntPtr> before, string[] titles)
        {
            bool cold = before.Count == 0;   // Chrome を閉じていた時は、前回の窓が一緒に復元されることがある
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 30000)
            {
                IntPtr first = IntPtr.Zero;
                foreach (IntPtr h in ChromeWindows())
                {
                    if (before.Contains(h)) continue;
                    string t = TitleOf(h);
                    if (IsAny(t, titles)) return h;
                    if (t.Contains("YouTube") && titles.Length == 0) return h;
                    if (first == IntPtr.Zero) first = h;
                }
                if (first != IntPtr.Zero && (!cold || sw.ElapsedMilliseconds > 12000)) return first;
                Thread.Sleep(150);
            }
            return IntPtr.Zero;
        }

        static bool Place(IntPtr win, MonitorItem mon)
        {
            RECT w = mon.Work;
            for (int i = 0; i < 6; i++)
            {
                if (Native.MonitorFromWindow(win, 2) == mon.Handle && Native.IsZoomed(win)) { if (i > 0) return true; }
                else
                {
                    Native.ShowWindow(win, 4);   // 最大化・最小化を解いてから動かす
                    Native.SetWindowPos(win, IntPtr.Zero, w.Left + w.W / 10, w.Top + w.H / 10, w.W * 8 / 10, w.H * 8 / 10, 0x0014);
                    Thread.Sleep(100);
                    Native.ShowWindow(win, 3);
                }
                Thread.Sleep(350);
            }
            return Native.MonitorFromWindow(win, 2) == mon.Handle && Native.IsZoomed(win);
        }

        // 動画プレイヤーの全画面は F キーでしか入れない。前面にいるのを確かめた時だけ押す
        static bool FullScreen(IntPtr win, MonitorItem mon, string[] titles)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 20000 && !(titles.Length > 0 ? IsAny(TitleOf(win), titles) : TitleOf(win).Contains("YouTube"))) Thread.Sleep(250);
            Thread.Sleep(2500);   // プレイヤーの準備を待つ
            for (int i = 0; i < 4; i++)
            {
                if (IsFull(win, mon)) return true;
                if (Focus(win) && !ModifierDown())
                {
                    Thread.Sleep(200);
                    if (Native.GetForegroundWindow() == win) PressF();
                }
                for (int k = 0; k < 10; k++) { Thread.Sleep(250); if (IsFull(win, mon)) return true; }
            }
            return false;
        }

        static bool IsFull(IntPtr win, MonitorItem mon)
        {
            RECT r;
            return Native.GetWindowRect(win, out r) && r.Same(mon.Bounds) && (Native.GetWindowLong(win, -16) & 0x00C00000) != 0x00C00000;
        }

        static bool ModifierDown()
        {
            int[] keys = { 0x10, 0x11, 0x12, 0x5B, 0x5C };
            foreach (int k in keys) if ((Native.GetAsyncKeyState(k) & 0x8000) != 0) return true;
            return false;
        }

        static void PressF()
        {
            Native.INPUT[] a = new Native.INPUT[2];
            a[0].type = 1; a[0].u.ki.wVk = 0x46; a[0].u.ki.wScan = 0x21;
            a[1] = a[0]; a[1].u.ki.dwFlags = 2;
            Native.SendInput(2, a, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        static bool Focus(IntPtr h)
        {
            for (int i = 0; i < 3; i++)
            {
                if (Native.GetForegroundWindow() == h) return true;
                Native.INPUT[] nudge = new Native.INPUT[1];   // 動かないマウス入力。裏のアプリから前面を切り替えるのに要る
                Native.SendInput(1, nudge, Marshal.SizeOf(typeof(Native.INPUT)));
                Native.SetForegroundWindow(h);
                Thread.Sleep(150);
            }
            return Native.GetForegroundWindow() == h;
        }
    }
}
