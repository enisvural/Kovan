// Kovan yerel kodu (Win32 / COM cagrilari). PowerShell surumundeki $cs blogundan birebir tasindi.
// Not: Windows'taki yerlesik derleyiciyle (C# 5) derlenebilir olmali.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

public class KWin { public IntPtr Handle; public int Pid; public string Title; public string Path; public string Class; }

public static class KNative {
  // ---- Cokme kaydi: PowerShell'in yakalayamadigi (arka plan is parcacigi / yerel kod) hatalar da log'a yazilir
  public static void InstallCrashLog(string path) {
    AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) {
      try { System.IO.File.AppendAllText(path, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] COKME: " + e.ExceptionObject + "\r\n"); } catch {}
    };
  }
  // ---- Uyku / uyanma: uyaninca bayrak kalkar, Kovan'in zamanlayicisi dock ve menu cubugunu yeniler
  public static volatile bool Resumed;
  public static void WatchPower() {
    Microsoft.Win32.SystemEvents.PowerModeChanged += delegate(object s, Microsoft.Win32.PowerModeChangedEventArgs e) {
      if (e.Mode == Microsoft.Win32.PowerModes.Resume) Resumed = true;
    };
  }
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
  [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint acc, bool inh, uint pid);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder sb, ref int n);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool b);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("shell32.dll", CharSet=CharSet.Unicode)] static extern int SHDefExtractIcon(string path, int idx, uint flags, out IntPtr large, out IntPtr small, uint size);
  [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
  [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [StructLayout(LayoutKind.Sequential)] class MEMSTATUS {
    public uint dwLength; public uint load; public ulong total, avail, tpf, apf, tv, av, aev;
    public MEMSTATUS() { dwLength = (uint)Marshal.SizeOf(typeof(MEMSTATUS)); }
  }
  [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MEMSTATUS m);
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct SHFILEINFO {
    public IntPtr hIcon; public int iIcon; public uint dwAttributes;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string szDisplayName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst=80)] public string szTypeName;
  }
  [DllImport("shell32.dll", CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string p, uint attr, ref SHFILEINFO sfi, uint cb, uint flags);

  public static string ClassOf(IntPtr h) { var cb = new StringBuilder(256); GetClassName(h, cb, 256); return cb.ToString(); }

  public static string PathOf(uint pid) {
    IntPtr hp = OpenProcess(0x1000, false, pid);
    if (hp == IntPtr.Zero) return null;
    try { var sb = new StringBuilder(1024); int n = 1024; if (QueryFullProcessImageName(hp, 0, sb, ref n)) return sb.ToString(); return null; }
    finally { CloseHandle(hp); }
  }

  // surec yolu onbellegi: her saniye her pencere icin OpenProcess yapmamak icin (2 dakikada bir sifirlanir, PID yeniden kullanimina karsi)
  static Dictionary<uint, string> pathCache = new Dictionary<uint, string>();
  static int pathCacheAt = Environment.TickCount;
  public static string CachedPath(uint pid) {
    if (unchecked(Environment.TickCount - pathCacheAt) > 120000 || pathCache.Count > 300) { pathCache.Clear(); pathCacheAt = Environment.TickCount; }
    string p; if (pathCache.TryGetValue(pid, out p)) return p;
    p = PathOf(pid); if (p != null) pathCache[pid] = p; return p;
  }
  static int selfPid = Process.GetCurrentProcess().Id;
  // dock'u yeniden kurmak gerekip gerekmedigini anlamak icin ucuz imza: pencere tutamaclari, UWP basliklari ve on plandaki pencere
  public static string DockSig(List<KWin> l) {
    var sb = new StringBuilder();
    foreach (var w in l) {
      sb.Append(w.Handle.ToInt64()).Append(':');
      if (w.Path == null || w.Path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) sb.Append(w.Title);
      sb.Append('|');
    }
    sb.Append(GetForegroundWindow().ToInt64());
    return sb.ToString();
  }

  // ---- ekranin en ust 2 piksel satirinin parlakligi (menu cubugu yazi rengi icin): { sol %40 ortanca, sag %40 ortanca }
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
  [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
  [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
  [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
  [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);
  [StructLayout(LayoutKind.Sequential)] struct BMIH { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPels, biYPels, biClrUsed, biClrImportant; }
  [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BMIH bi, uint usage, out IntPtr bits, IntPtr sec, uint off);
  public static double[] TopLuma(int width) {
    var res = new double[] { -1, -1 };
    IntPtr sdc = GetDC(IntPtr.Zero); if (sdc == IntPtr.Zero) return res;
    IntPtr mdc = CreateCompatibleDC(sdc), bmp = IntPtr.Zero, bits;
    try {
      var bi = new BMIH(); bi.biSize = Marshal.SizeOf(bi); bi.biWidth = width; bi.biHeight = -2; bi.biPlanes = 1; bi.biBitCount = 32;
      bmp = CreateDIBSection(sdc, ref bi, 0, out bits, IntPtr.Zero, 0);
      if (bmp == IntPtr.Zero) return res;
      IntPtr old = SelectObject(mdc, bmp);
      BitBlt(mdc, 0, 0, width, 2, sdc, 0, 0, 0x00CC0020);
      SelectObject(mdc, old);
      var px = new int[width * 2]; Marshal.Copy(bits, px, 0, px.Length);
      res[0] = MedianLuma(px, width, 0, (int)(width * 0.4));
      res[1] = MedianLuma(px, width, (int)(width * 0.6), width - 1);
    } finally { if (bmp != IntPtr.Zero) DeleteObject(bmp); DeleteDC(mdc); ReleaseDC(IntPtr.Zero, sdc); }
    return res;
  }
  static double MedianLuma(int[] px, int w, int x0, int x1) {
    var v = new List<double>();
    for (int r = 0; r < 2; r++) for (int x = x0; x <= x1; x += 4) { int c = px[r * w + x]; v.Add((0.0722 * (c & 255) + 0.7152 * ((c >> 8) & 255) + 0.2126 * ((c >> 16) & 255)) / 255.0); }
    if (v.Count == 0) return -1; v.Sort(); return v[v.Count / 2];
  }

  // ---- ag degisikligi bayragi: ag durumu her saniye sorgulanmaz, yalnizca Windows bir degisiklik bildirince (ya da seyrek aralikla)
  public static volatile bool NetChanged = true;
  static bool netHooked;
  public static void HookNet() {
    if (netHooked) return; netHooked = true;
    System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += delegate { NetChanged = true; };
    System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += delegate { NetChanged = true; };
  }

  public static List<KWin> GetWindows() {
    var list = new List<KWin>();
    int self = selfPid;
    EnumWindows(delegate(IntPtr h, IntPtr l) {
      if (!IsWindowVisible(h)) return true;
      if (GetWindow(h, 4) != IntPtr.Zero) return true;
      int ex = GetWindowLong(h, -20);
      if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return true;
      int cloaked;
      if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
      var sb = new StringBuilder(512); GetWindowText(h, sb, 512);
      string t = sb.ToString(); if (t.Length == 0) return true;
      string c = ClassOf(h);
      if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return true;
      uint pid; GetWindowThreadProcessId(h, out pid);
      if ((int)pid == self) return true;
      var w = new KWin(); w.Handle = h; w.Pid = (int)pid; w.Title = t; w.Class = c; w.Path = CachedPath(pid);
      list.Add(w); return true;
    }, IntPtr.Zero);
    return list;
  }

  [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(IntPtr h);
  // kabuk kancasi: HSHELL_GETMINRECT (5) ile kuculme hedefi sorulur; lParam: SHELLHOOKINFO { HWND hwnd; RECT rc; }
  public static uint ShellHookMsg;
  public static bool HookShell(IntPtr h) {
    if (h == IntPtr.Zero) return false;
    if (ShellHookMsg == 0) ShellHookMsg = RegisterWindowMessage("SHELLHOOK");
    return RegisterShellHookWindow(h);
  }
  public static void UnhookShell(IntPtr h) { try { if (h != IntPtr.Zero) DeregisterShellHookWindow(h); } catch {} }
  public static IntPtr MinRectWindow(IntPtr info) { return Marshal.ReadIntPtr(info); }
  public static void SetMinRect(IntPtr info, int l, int t, int r, int b) {
    int o = IntPtr.Size;
    Marshal.WriteInt32(info, o, l); Marshal.WriteInt32(info, o + 4, t); Marshal.WriteInt32(info, o + 8, r); Marshal.WriteInt32(info, o + 12, b);
  }

  public static void Activate(IntPtr h) { if (IsIconic(h)) ShowWindow(h, 9); SwitchToThisWindow(h, true); }
  public static void Toggle(IntPtr h) {
    if (GetForegroundWindow() == h && !IsIconic(h)) ShowWindow(h, 6); else Activate(h);
  }
  public static void Close(IntPtr h) { PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }

  public static void Press(byte vk) { keybd_event(vk, 0, 1, UIntPtr.Zero); keybd_event(vk, 0, 3, UIntPtr.Zero); }
  public static void PressWin() { keybd_event(0x5B, 0, 0, UIntPtr.Zero); keybd_event(0x5B, 0, 2, UIntPtr.Zero); }

  public static IntPtr ExeIcon(string path, int size) {
    IntPtr l, s;
    try {
      int hr = SHDefExtractIcon(path, 0, 0, out l, out s, (uint)((16 << 16) | size));
      if (hr == 0) { if (s != IntPtr.Zero) DestroyIcon(s); return l; }
    } catch {}
    return IntPtr.Zero;
  }
  public static IntPtr ShellIcon(string p) {
    var s = new SHFILEINFO();
    SHGetFileInfo(p, 0, ref s, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), 0x100);
    return s.hIcon;
  }

  static long pIdle, pKernel, pUser;
  public static double Cpu() {
    long i, k, u;
    if (!GetSystemTimes(out i, out k, out u)) return 0;
    long di = i - pIdle, dk = k - pKernel, du = u - pUser;
    pIdle = i; pKernel = k; pUser = u;
    long tot = dk + du; if (tot <= 0) return 0;
    return Math.Max(0, Math.Min(100, (tot - di) * 100.0 / tot));
  }
  public static double[] Mem() {
    var m = new MEMSTATUS(); GlobalMemoryStatusEx(m);
    return new double[] { m.load, m.total / 1073741824.0, m.avail / 1073741824.0 };
  }
  public static int[] Rect(IntPtr h) { RECT r; if (!GetWindowRect(h, out r)) return null; return new int[] { r.Left, r.Top, r.Right, r.Bottom }; }
  [DllImport("dwmapi.dll", EntryPoint="DwmGetWindowAttribute")] static extern int DwmGetRect(IntPtr h, int a, out RECT v, int s);
  // on plandaki pencere tam ekran mi (video, oyun, F11). Ekrani kaplayan buyutulmus pencere tam ekran sayilmaz
  // (gorev cubugu gizliyken buyutulmus pencerenin siniri de ekran kadar olur).
  public static bool FullscreenFg() {
    IntPtr fg = GetForegroundWindow(); if (fg == IntPtr.Zero) return false;
    string c = ClassOf(fg);
    if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return false;
    if (PidOf(fg) == (uint)selfPid || IsIconic(fg) || !IsWindowVisible(fg) || Cloaked(fg)) return false;
    int[] r = VisibleRect(fg); if (r == null) return false;
    var sb = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
    if (!(r[0] <= sb.Left && r[1] <= sb.Top && r[2] >= sb.Right && r[3] >= sb.Bottom)) return false;
    if (IsZoomed(fg) && (GetWindowLong(fg, -16) & 0x00C00000) == 0x00C00000) return false;   // basligi olan buyutulmus pencere
    return true;
  }
  // pencerenin gorunen siniri (Windows 10/11'deki gorunmez yeniden boyutlandirma kenarlari olmadan)
  public static int[] VisibleRect(IntPtr h) {
    RECT r;
    if (DwmGetRect(h, 9, out r, Marshal.SizeOf(typeof(RECT))) == 0 && r.Right > r.Left) return new int[] { r.Left, r.Top, r.Right, r.Bottom };
    return Rect(h);
  }

  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
  public static void DarkTitle(IntPtr h) { int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4); }
  public static void SetDarkTitle(IntPtr h, bool dark) { int v = dark ? 1 : 0; DwmSetWindowAttribute(h, 20, ref v, 4); }

  // ---- dock buzlu cami icin: bir pencerenin ARKASINDA kalan ekran alaninin goruntusu.
  // Pencere kisa sureligine ekran goruntulerinden haric tutulur (ekranda gorunmeye devam eder), DWM yeni kareyi
  // olusturana kadar beklenir, alan kopyalanir ve pencere tekrar goruntulere dahil edilir. Donus: BGRA (ust-alt sirali).
  [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
  [DllImport("dwmapi.dll")] static extern int DwmFlush();
  public static byte[] CaptureBehind(IntPtr hide, int x, int y, int w, int h) { return CaptureBehindMany(new IntPtr[] { hide }, x, y, w, h); }
  // birden fazla pencereyi (or. menu cubugu + notch) ayni anda haric tutarak
  public static byte[] CaptureBehindMany(IntPtr[] hides, int x, int y, int w, int h) {
    if (w <= 0 || h <= 0) return null;
    var hidden = new System.Collections.Generic.List<IntPtr>();
    foreach (var hd in hides) { if (hd != IntPtr.Zero && SetWindowDisplayAffinity(hd, 0x11)) hidden.Add(hd); }   // WDA_EXCLUDEFROMCAPTURE
    bool ex = hidden.Count > 0;
    IntPtr sdc = IntPtr.Zero, mdc = IntPtr.Zero, bmp = IntPtr.Zero;
    try {
      if (ex) { DwmFlush(); DwmFlush(); }
      sdc = GetDC(IntPtr.Zero); if (sdc == IntPtr.Zero) return null;
      mdc = CreateCompatibleDC(sdc); IntPtr bits;
      var bi = new BMIH(); bi.biSize = Marshal.SizeOf(bi); bi.biWidth = w; bi.biHeight = -h; bi.biPlanes = 1; bi.biBitCount = 32;
      bmp = CreateDIBSection(sdc, ref bi, 0, out bits, IntPtr.Zero, 0);
      if (bmp == IntPtr.Zero) return null;
      IntPtr old = SelectObject(mdc, bmp);
      BitBlt(mdc, 0, 0, w, h, sdc, x, y, 0x00CC0020);
      SelectObject(mdc, old);
      var px = new byte[w * h * 4]; Marshal.Copy(bits, px, 0, px.Length);
      return px;
    } finally {
      if (bmp != IntPtr.Zero) DeleteObject(bmp); if (mdc != IntPtr.Zero) DeleteDC(mdc); if (sdc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, sdc);
      foreach (var hd in hidden) SetWindowDisplayAffinity(hd, 0);
    }
  }

  // ---- buzlu cam (Windows'un "akrilik" bulaniklastirmasi): pencerenin arkasindaki her sey bulanik gorunur
  [StructLayout(LayoutKind.Sequential)] struct ACCENTPOLICY { public int State; public int Flags; public uint Gradient; public int AnimId; }
  [StructLayout(LayoutKind.Sequential)] struct WCADATA { public int Attr; public IntPtr Data; public int Size; }
  [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref WCADATA d);
  // state: 3 = bulaniklastir, 4 = akrilik (bulanik + doku); tint: AABBGGRR
  public static void SetBlur(IntPtr h, int state, uint tint) {
    var ap = new ACCENTPOLICY(); ap.State = state; ap.Flags = 2; ap.Gradient = tint;
    int sz = Marshal.SizeOf(ap); IntPtr p = Marshal.AllocHGlobal(sz);
    try { Marshal.StructureToPtr(ap, p, false); var d = new WCADATA(); d.Attr = 19; d.Data = p; d.Size = sz; SetWindowCompositionAttribute(h, ref d); }
    finally { Marshal.FreeHGlobal(p); }
    int none = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(h, 34, ref none, 4);   // Windows 11 cerceve cizgisi yok
    int noRound = 1; DwmSetWindowAttribute(h, 33, ref noRound, 4);                       // kose yuvarlamayi bolge yapar
  }
  [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
  [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
  // pencereyi yuvarlak koseli dikdortgen bicimine kes (bulaniklik da yalnizca bu alanda olur)
  public static void SetRoundRegion(IntPtr h, int w, int ht, int r) { SetWindowRgn(h, CreateRoundRectRgn(0, 0, w + 1, ht + 1, r * 2, r * 2), true); }
  [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
  // sahiplik: sahiplenilen pencere her zaman sahibinin ustunde durur
  public static void SetOwner(IntPtr h, IntPtr owner) { SetWindowLongPtr(h, -8, owner); }
  public static void Place(IntPtr h, int x, int y, int w, int ht) { SetWindowPos(h, IntPtr.Zero, x, y, w, ht, 0x0004 | 0x0010); }

  // ---- Windows gorev cubugu
  [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint cb; public uint edge; public RECT rc; public IntPtr lParam; }
  [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string title);
  static List<IntPtr> Bars() {
    var l = new List<IntPtr>();
    IntPtr m = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
    if (m != IntPtr.Zero) l.Add(m);
    IntPtr s = IntPtr.Zero;
    while ((s = FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) l.Add(s);
    return l;
  }
  public static bool TaskbarAutoHide() {
    var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(d);
    return (SHAppBarMessage(4, ref d).ToInt64() & 1) != 0;
  }
  public static void SetTaskbarAutoHide(bool on) {
    var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(d);
    d.hWnd = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
    d.lParam = (IntPtr)(on ? 1 : 2);
    SHAppBarMessage(10, ref d);
  }
  // Gorev cubugu gizliyken Windows onu gosterirse (fare ekranin kenarina gidince, otomatik gizleme) aninda yeniden gizlenir.
  // Gezgin'in (explorer) penceresi gorunur oldugunda gelen WinEvent ile; Gezgin yeniden baslarsa kanca yenilenir (TaskbarGuard).
  public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
  [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc cb, uint pid, uint tid, uint flags);
  [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
  static IntPtr tbHook; static uint tbHookPid; static WinEventProc tbProc;
  public static void TaskbarGuard(bool on) {
    uint pid = 0;
    if (on) { IntPtr m = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null); if (m != IntPtr.Zero) GetWindowThreadProcessId(m, out pid); }
    if (on && pid != 0 && pid == tbHookPid && tbHook != IntPtr.Zero) return;
    if (tbHook != IntPtr.Zero) { UnhookWinEvent(tbHook); tbHook = IntPtr.Zero; tbHookPid = 0; }
    if (!on || pid == 0) return;
    if (tbProc == null) tbProc = delegate(IntPtr hk, uint ev, IntPtr h, int obj, int child, uint thread, uint time) {
      if (obj != 0 || h == IntPtr.Zero) return;   // yalnizca pencerenin kendisi (OBJID_WINDOW)
      string c = ClassOf(h);
      if (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") ShowWindow(h, 0);
    };
    tbHook = SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, tbProc, pid, 0, 0);   // EVENT_OBJECT_SHOW, WINEVENT_OUTOFCONTEXT
    tbHookPid = pid;
  }
  // true = en az bir cubugun durumu degisti
  public static bool SetTaskbarVisible(bool show) {
    bool ch = false;
    foreach (var h in Bars()) { if (IsWindowVisible(h) != show) { ShowWindow(h, show ? 5 : 0); ch = true; } }
    return ch;
  }

  // ---- Menu cubugu yardimcilari
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
  public static IntPtr FindTop(string cls) { return FindWindowEx(IntPtr.Zero, IntPtr.Zero, cls, null); }
  public static IntPtr ChildOf(IntPtr p, string cls) {
    IntPtr r = IntPtr.Zero;
    if (p == IntPtr.Zero) return r;
    EnumChildWindows(p, delegate(IntPtr h, IntPtr l) { if (ClassOf(h) == cls) { r = h; return false; } return true; }, IntPtr.Zero);
    return r;
  }
  public static bool Visible(IntPtr h) { return h != IntPtr.Zero && IsWindowVisible(h); }
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint f);
  [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
  // pencere acilana kadar bekle, acilinca hemen verilen konuma (or. ekran disina) tasi
  public static IntPtr WaitWindow(string cls, int ms, int x, int y) {
    var sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < ms) {
      IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, cls, null);
      if (h != IntPtr.Zero) { SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); return h; }
      System.Threading.Thread.Sleep(2);
    }
    return IntPtr.Zero;
  }
  [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
  public static void SetAlpha(IntPtr h, byte a) { int ex = GetWindowLong(h, -20); SetWindowLong(h, -20, ex | 0x80000); SetLayeredWindowAttributes(h, 0, a, 2); }
  // SetAlpha'yi geri al: pencere tamamen opak ve katmansiz (Windows'un kendi penceresi eski haline doner)
  public static void RestoreAlpha(IntPtr h) {
    if (h == IntPtr.Zero) return;
    int ex = GetWindowLong(h, -20);
    if ((ex & 0x80000) == 0) return;
    SetLayeredWindowAttributes(h, 0, 255, 2); SetWindowLong(h, -20, ex & ~0x80000);
  }
  public static void Key(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); keybd_event(vk, 0, 2, UIntPtr.Zero); }
  public static bool Cloaked(IntPtr h) { int v = 0; DwmGetWindowAttribute(h, 14, out v, 4); return v != 0; }
  public static void MoveTo(IntPtr h, int x, int y) { SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); }
  // pencereyi en ustteki pencerelerin de en ustune al (aktif etmeden)
  [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
  public static IntPtr RootOwner(IntPtr h) { IntPtr r = GetAncestor(h, 3); return r == IntPtr.Zero ? h : r; }   // acilir menu -> ana pencere
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
  public static bool MouseDown() { return (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0; }
  public static void RaiseTop(IntPtr h) { SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
  public static uint PidOf(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return p; }
  public static string TitleOf(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, 512); return sb.ToString(); }
  // tus kombinasyonu: hepsine bas, ters sirada birak (or. Win+A)
  public static void Combo(byte[] vks) {
    // ok tuslari, Home/End, PgUp/PgDn, Insert/Delete "genisletilmis" tus olarak gonderilmeli (yoksa sayi tus takimi sanilir)
    foreach (var v in vks) keybd_event(v, 0, Ext(v), UIntPtr.Zero);
    for (int i = vks.Length - 1; i >= 0; i--) keybd_event(vks[i], 0, Ext(vks[i]) | 2, UIntPtr.Zero);
  }
  static uint Ext(byte v) { return ((v >= 0x21 && v <= 0x28) || v == 0x2D || v == 0x2E) ? 1u : 0u; }
  [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
  // ekranin ustunde yer ayir (AppBar): ekrani kaplayan pencereler menu cubugunun altinda baslar
  static HashSet<IntPtr> abRegistered = new HashSet<IntPtr>();
  static APPBARDATA AbData(IntPtr h) {
    var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(d); d.hWnd = h;
    if (!abRegistered.Contains(h)) { d.cb = RegisterWindowMessage("KovanAppBar"); SHAppBarMessage(0, ref d); abRegistered.Add(h); }
    return d;
  }
  public static void AppBarTop(IntPtr h, int left, int right, int height) {
    var d = AbData(h);
    d.edge = 1; d.rc.Left = left; d.rc.Right = right; d.rc.Top = 0; d.rc.Bottom = height;
    SHAppBarMessage(2, ref d);
    d.rc.Bottom = d.rc.Top + height;
    SHAppBarMessage(3, ref d);
  }
  // alt kenarda yer ayir (dock); ayrilan alanin alt kenarini (fiziksel piksel) dondurur
  public static int AppBarBottom(IntPtr h, int left, int right, int screenBottom, int height) {
    var d = AbData(h);
    d.edge = 3; d.rc.Left = left; d.rc.Right = right; d.rc.Top = screenBottom - height; d.rc.Bottom = screenBottom;
    SHAppBarMessage(2, ref d);
    d.rc.Top = d.rc.Bottom - height;
    SHAppBarMessage(3, ref d);
    return d.rc.Bottom;
  }
  // sol (0) / sag (2) / alt (3) kenarda yer ayir; ekran kenarina dayanan dis kenari (fiziksel piksel) dondurur
  public static int AppBarEdge(IntPtr h, int edge, int left, int top, int right, int bottom, int size) {
    var d = AbData(h);
    d.edge = (uint)edge; d.rc.Left = left; d.rc.Top = top; d.rc.Right = right; d.rc.Bottom = bottom;
    if (edge == 0) d.rc.Right = left + size; else if (edge == 2) d.rc.Left = right - size; else if (edge == 1) d.rc.Bottom = top + size; else d.rc.Top = bottom - size;
    SHAppBarMessage(2, ref d);
    if (edge == 0) d.rc.Right = d.rc.Left + size; else if (edge == 2) d.rc.Left = d.rc.Right - size; else if (edge == 1) d.rc.Bottom = d.rc.Top + size; else d.rc.Top = d.rc.Bottom - size;
    SHAppBarMessage(3, ref d);
    return edge == 0 ? d.rc.Left : (edge == 2 ? d.rc.Right : (edge == 1 ? d.rc.Top : d.rc.Bottom));
  }
  // Geri Donusum Kutusunu bosalt: Windows'un kendi onay penceresi ve ilerleme gostergesiyle (bayrak 0)
  [DllImport("shell32.dll", CharSet=CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr h, string root, uint flags);
  public static void EmptyRecycleBin() { SHEmptyRecycleBin(IntPtr.Zero, null, 0); }
  public static void AppBarRemove(IntPtr h) {
    if (!abRegistered.Contains(h)) return;
    var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(d); d.hWnd = h;
    SHAppBarMessage(1, ref d); abRegistered.Remove(h);
  }

  public static void MakeTool(IntPtr h, bool noActivate) {
    int ex = GetWindowLong(h, -20);
    ex = (ex | 0x80) & ~0x40000;
    if (noActivate) ex |= 0x08000000;
    SetWindowLong(h, -20, ex);
  }
}

// ---- Ses (Core Audio: IMMDeviceEnumerator / IAudioEndpointVolume / IPolicyConfig)
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator {
  int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection col);
  int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
  int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice dev);
}
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection { int GetCount(out uint n); int Item(uint i, out IMMDevice dev); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice {
  int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
  int OpenPropertyStore(int access, out IPropertyStore ps);
  int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
  int GetState(out int st);
}
[StructLayout(LayoutKind.Sequential)] struct PKEY { public Guid fmt; public int pid; }
[StructLayout(LayoutKind.Sequential)] struct PVAR { public ushort vt; public ushort r1, r2, r3; public IntPtr p; public IntPtr p2; }
[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore { int GetCount(out uint n); int GetAt(uint i, out PKEY k); int GetValue(ref PKEY k, out PVAR v); }
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume {
  int RegisterControlChangeNotify(IntPtr p); int UnregisterControlChangeNotify(IntPtr p); int GetChannelCount(out uint n);
  int SetMasterVolumeLevel(float v, ref Guid g); int SetMasterVolumeLevelScalar(float v, ref Guid g);
  int GetMasterVolumeLevel(out float v); int GetMasterVolumeLevelScalar(out float v);
  int SetChannelVolumeLevel(uint c, float v, ref Guid g); int SetChannelVolumeLevelScalar(uint c, float v, ref Guid g);
  int GetChannelVolumeLevel(uint c, out float v); int GetChannelVolumeLevelScalar(uint c, out float v);
  int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
}
[ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig {
  int M1(); int M2(); int M3(); int M4(); int M5(); int M6(); int M7(); int M8(); int M9(); int M10();
  int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
}
public class KAudioDev { public string Id; public string Name; public bool IsDefault; }
public static class KAudio {
  [DllImport("ole32.dll")] static extern int PropVariantClear(ref PVAR v);
  static IMMDeviceEnumerator Enum() { return (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))); }
  // menu cubugu her saniye ses durumunu okur: numaralandirici bir kez olusturulur, ses ve sessiz tek seferde okunur
  static IMMDeviceEnumerator cachedEnum;
  // varsayilan cihazin ses denetimi de tutulur: her saniye cihazi bulup etkinlestirmek ~1.4 ms suruyordu. Varsayilan
  // cihaz degismis olabilir diye 5 saniyede bir (ya da hata olunca) yeniden alinir.
  static IAudioEndpointVolume cachedVol; static int cachedVolAt;
  public static float GetState(out bool mute) {
    mute = false;
    try {
      if (cachedVol == null || unchecked(Environment.TickCount - cachedVolAt) > 5000) {
        DropVol();
        if (cachedEnum == null) cachedEnum = Enum();
        IMMDevice dev = null;
        try {
          if (cachedEnum.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return -1;
          Guid iid = typeof(IAudioEndpointVolume).GUID; object o;
          if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return -1;
          cachedVol = (IAudioEndpointVolume)o; cachedVolAt = Environment.TickCount;
        } finally { Rel(dev); }
      }
      float f; cachedVol.GetMasterVolumeLevelScalar(out f); bool m; cachedVol.GetMute(out m); mute = m; return f;
    } catch { DropVol(); Rel(cachedEnum); cachedEnum = null; return -1; }
  }
  static void DropVol() { var v = cachedVol; cachedVol = null; Rel(v); }
  static IAudioEndpointVolume Vol(out IMMDeviceEnumerator en, out IMMDevice dev) {
    en = Enum(); dev = null;
    if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return null;
    Guid iid = typeof(IAudioEndpointVolume).GUID; object o;
    if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return null;
    return (IAudioEndpointVolume)o;
  }
  static void Rel(object o) { if (o != null) try { Marshal.ReleaseComObject(o); } catch {} }
  // 0..1, cihaz yoksa -1
  public static float GetVolume() {
    IMMDeviceEnumerator en = null; IMMDevice dev = null; IAudioEndpointVolume v = null;
    try { v = Vol(out en, out dev); if (v == null) return -1; float f; v.GetMasterVolumeLevelScalar(out f); return f; }
    catch { return -1; } finally { Rel(v); Rel(dev); Rel(en); }
  }
  public static void SetVolume(float f) {
    IMMDeviceEnumerator en = null; IMMDevice dev = null; IAudioEndpointVolume v = null;
    try { v = Vol(out en, out dev); if (v == null) return; Guid g = Guid.Empty; v.SetMasterVolumeLevelScalar(Math.Max(0f, Math.Min(1f, f)), ref g); }
    catch {} finally { Rel(v); Rel(dev); Rel(en); }
  }
  public static bool GetMute() {
    IMMDeviceEnumerator en = null; IMMDevice dev = null; IAudioEndpointVolume v = null;
    try { v = Vol(out en, out dev); if (v == null) return false; bool m; v.GetMute(out m); return m; }
    catch { return false; } finally { Rel(v); Rel(dev); Rel(en); }
  }
  public static void SetMute(bool m) {
    IMMDeviceEnumerator en = null; IMMDevice dev = null; IAudioEndpointVolume v = null;
    try { v = Vol(out en, out dev); if (v == null) return; Guid g = Guid.Empty; v.SetMute(m, ref g); }
    catch {} finally { Rel(v); Rel(dev); Rel(en); }
  }
  static string NameOf(IMMDevice d) {
    IPropertyStore ps = null;
    try {
      if (d.OpenPropertyStore(0, out ps) != 0) return null;
      var k = new PKEY(); k.fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"); k.pid = 14;
      PVAR v; if (ps.GetValue(ref k, out v) != 0) return null;
      string s = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null; PropVariantClear(ref v); return s;
    } catch { return null; } finally { Rel(ps); }
  }
  // etkin cikis aygitlari
  public static List<KAudioDev> Devices() {
    var res = new List<KAudioDev>();
    IMMDeviceEnumerator en = null; IMMDeviceCollection col = null; IMMDevice def = null;
    try {
      en = Enum();
      string defId = null; if (en.GetDefaultAudioEndpoint(0, 1, out def) == 0 && def != null) def.GetId(out defId);
      if (en.EnumAudioEndpoints(0, 1, out col) != 0) return res;
      uint n; col.GetCount(out n);
      for (uint i = 0; i < n; i++) {
        IMMDevice d = null;
        try { if (col.Item(i, out d) != 0) continue; var x = new KAudioDev(); d.GetId(out x.Id); x.Name = NameOf(d) ?? x.Id; x.IsDefault = x.Id == defId; res.Add(x); }
        finally { Rel(d); }
      }
    } catch {} finally { Rel(def); Rel(col); Rel(en); }
    return res;
  }
  public static bool SetDefault(string id) {
    object pc = null;
    try {
      pc = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")));
      var p = (IPolicyConfig)pc;
      for (int r = 0; r < 3; r++) p.SetDefaultEndpoint(id, r);
      return true;
    } catch { return false; } finally { Rel(pc); }
  }
}

// ---- Wi-Fi (Windows Native Wifi API, wlanapi.dll)
public class KNet { public string Ssid; public string Profile; public int Signal; public bool Secure; public bool Connected; public bool HasProfile; public int Auth; public int Cipher; }
public static class KWlan {
  [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint ver, IntPtr r, out uint neg, out IntPtr h);
  [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr list);
  [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);
  [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid g, IntPtr ssid, IntPtr ie, IntPtr r);
  [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid g, uint flags, IntPtr r, out IntPtr list);
  [DllImport("wlanapi.dll")] static extern int WlanDisconnect(IntPtr h, ref Guid g, IntPtr r);
  [DllImport("wlanapi.dll")] static extern int WlanConnect(IntPtr h, ref Guid g, ref CONNP p, IntPtr r);
  [DllImport("wlanapi.dll", CharSet=CharSet.Unicode)] static extern int WlanSetProfile(IntPtr h, ref Guid g, uint flags, string xml, string sec, bool overwrite, IntPtr r, out uint reason);
  [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr h, ref Guid g, int op, IntPtr r, out int size, out IntPtr data, IntPtr type);
  [DllImport("wlanapi.dll")] static extern int WlanSetInterface(IntPtr h, ref Guid g, int op, int size, IntPtr data, IntPtr r);
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
  struct CONNP { public int mode; [MarshalAs(UnmanagedType.LPWStr)] public string profile; public IntPtr ssid; public IntPtr bssids; public int bssType; public uint flags; }
  static IntPtr H = IntPtr.Zero; static Guid G;
  public static int LastCode;
  static bool Init() {
    if (H == IntPtr.Zero) { uint n; if (WlanOpenHandle(2, IntPtr.Zero, out n, out H) != 0) { H = IntPtr.Zero; return false; } }
    IntPtr list; if (WlanEnumInterfaces(H, IntPtr.Zero, out list) != 0) return false;
    try {
      if (Marshal.ReadInt32(list) < 1) return false;
      byte[] g = new byte[16]; Marshal.Copy(IntPtr.Add(list, 8), g, 0, 16); G = new Guid(g); return true;
    } finally { WlanFreeMemory(list); }
  }
  public static bool HasAdapter() { return Init(); }
  public static void Scan() { if (Init()) WlanScan(H, ref G, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); }
  // WLAN_AVAILABLE_NETWORK = 628 bayt; alanlar ofsetle okunur
  public static List<KNet> Networks() {
    var res = new List<KNet>(); LastCode = 0;
    if (!Init()) { LastCode = -1; return res; }
    IntPtr list; int rc = WlanGetAvailableNetworkList(H, ref G, 0, IntPtr.Zero, out list);
    if (rc != 0) { LastCode = rc; return res; }
    try {
      int cnt = Marshal.ReadInt32(list);
      for (int i = 0; i < cnt; i++) {
        IntPtr p = IntPtr.Add(list, 8 + i * 628);
        var n = new KNet();
        n.Profile = Marshal.PtrToStringUni(p);
        int len = Math.Max(0, Math.Min(32, Marshal.ReadInt32(p, 512)));
        byte[] s = new byte[len]; Marshal.Copy(IntPtr.Add(p, 516), s, 0, len);
        n.Ssid = Encoding.UTF8.GetString(s);
        n.Signal = Marshal.ReadInt32(p, 604);
        n.Secure = Marshal.ReadInt32(p, 608) != 0;
        n.Auth = Marshal.ReadInt32(p, 612); n.Cipher = Marshal.ReadInt32(p, 616);
        int fl = Marshal.ReadInt32(p, 620); n.Connected = (fl & 1) != 0; n.HasProfile = (fl & 2) != 0;
        res.Add(n);
      }
    } finally { WlanFreeMemory(list); }
    return res;
  }
  public static int Connect(string profile) {
    if (!Init()) return -1;
    var c = new CONNP(); c.mode = 0; c.profile = profile; c.bssType = 1;
    return WlanConnect(H, ref G, ref c, IntPtr.Zero);
  }
  public static int Disconnect() { if (!Init()) return -1; return WlanDisconnect(H, ref G, IntPtr.Zero); }
  public static int SetProfile(string xml) { if (!Init()) return -1; uint reason; return WlanSetProfile(H, ref G, 0, xml, null, true, IntPtr.Zero, out reason); }
  // yazilim radyo durumu: 1 = acik, 2 = kapali, 0 = bilinmiyor
  public static int Radio() {
    if (!Init()) return 0;
    int size; IntPtr data;
    if (WlanQueryInterface(H, ref G, 4, IntPtr.Zero, out size, out data, IntPtr.Zero) != 0) return 0;
    try { if (Marshal.ReadInt32(data) < 1) return 0; int sw = Marshal.ReadInt32(data, 8); int hw = Marshal.ReadInt32(data, 12); return (sw == 1 && hw == 1) ? 1 : 2; }
    finally { WlanFreeMemory(data); }
  }
  public static int SetRadio(bool on) {
    if (!Init()) return -1;
    IntPtr d = Marshal.AllocHGlobal(12);
    try { Marshal.WriteInt32(d, 0, 0); Marshal.WriteInt32(d, 4, on ? 1 : 2); Marshal.WriteInt32(d, 8, on ? 1 : 2); return WlanSetInterface(H, ref G, 4, 12, d, IntPtr.Zero); }
    finally { Marshal.FreeHGlobal(d); }
  }
}

// Windows 11 guc modu (overlay) ve pil durumu
public static class KPower {
  [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid g);
  [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid g);
  [StructLayout(LayoutKind.Sequential)] struct SPS { public byte AC, Flag, Pct, Sys; public int Life, Full; }
  [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SPS s);
  static readonly Guid[] Modes = { new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a"), Guid.Empty, new Guid("ded574b5-45a0-4f42-8737-46345c09c238") };
  // 0 = en iyi verimlilik, 1 = dengeli, 2 = en iyi performans, -1 = bilinmiyor
  public static int Mode() {
    Guid g; if (PowerGetEffectiveOverlayScheme(out g) != 0) return -1;
    for (int i = 0; i < Modes.Length; i++) if (Modes[i] == g) return i;
    return -1;
  }
  public static bool SetMode(int m) { if (m < 0 || m > 2) return false; return PowerSetActiveOverlayScheme(Modes[m]) == 0; }
  public static bool Saver() { SPS s; return GetSystemPowerStatus(out s) && s.Sys == 1; }
}

// ---- Windows kabugunun kendi ikonlari (Geri Donusum Kutusu, Ayarlar ve diger Store uygulamalari)
// IShellItemImageFactory ile istenen boyutta, saydamligi korunmus 32 bit BGRA piksel verir.
[ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItemImageFactory { [PreserveSig] int GetImage(KSize size, int flags, out IntPtr phbm); }
[StructLayout(LayoutKind.Sequential)] public struct KSize { public int cx, cy; }
[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore2 { int GetCount(out uint c); int GetAt(uint i, out PKEY2 k); int GetValue(ref PKEY2 k, out PVAR2 v); }
[StructLayout(LayoutKind.Sequential)] struct PKEY2 { public Guid fmt; public uint pid; }
[StructLayout(LayoutKind.Sequential)] struct PVAR2 { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }
public static class KShellIcon {
  [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
  [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biX, biY, biClrUsed, biClrImportant; }
  [StructLayout(LayoutKind.Sequential)] struct DIBSECTION { public int bmType, bmWidth, bmHeight, bmWidthBytes; public short bmPlanes, bmBitsPixel; public IntPtr bmBits; public BITMAPINFOHEADER dsBmih; public int f1, f2, f3; public IntPtr dshSection; public int dsOffset; }
  [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int c, out DIBSECTION d);
  [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
  [DllImport("ole32.dll")] static extern int PropVariantClear(ref PVAR2 v);
  [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore2 ps);
  // parsingName: dosya yolu, "::{CLSID}" ya da "shell:AppsFolder\<AUMID>". Donus: ust-alt sirali BGRA (on carpimli), w/h cikis.
  public static byte[] Get(string parsingName, int size, out int w, out int h) {
    w = 0; h = 0;
    try {
      Guid iid = typeof(IShellItemImageFactory).GUID; IShellItemImageFactory f;
      if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out f) != 0 || f == null) return null;
      IntPtr hb; var sz = new KSize(); sz.cx = size; sz.cy = size;
      if (f.GetImage(sz, 0x4 /* SIIGBF_ICONONLY */, out hb) != 0 || hb == IntPtr.Zero) return null;
      try {
        DIBSECTION d; if (GetObject(hb, Marshal.SizeOf(typeof(DIBSECTION)), out d) == 0 || d.bmBits == IntPtr.Zero || d.bmBitsPixel != 32) return null;
        w = d.bmWidth; h = d.bmHeight; int stride = d.bmWidthBytes;
        var src = new byte[stride * h]; Marshal.Copy(d.bmBits, src, 0, src.Length);
        if (d.dsBmih.biHeight < 0) return src;            // zaten yukaridan asagi
        var dst = new byte[src.Length];                   // asagidan yukari -> cevir
        for (int y = 0; y < h; y++) Buffer.BlockCopy(src, (h - 1 - y) * stride, dst, y * stride, stride);
        return dst;
      } finally { DeleteObject(hb); }
    } catch { return null; }
  }
  // Store/UWP penceresinin uygulama kimligi (AUMID) -> "shell:AppsFolder\<AUMID>" ile ikonu alinir
  public static string WindowAumid(IntPtr hwnd) {
    try {
      Guid iid = typeof(IPropertyStore2).GUID; IPropertyStore2 ps;
      if (SHGetPropertyStoreForWindow(hwnd, ref iid, out ps) != 0 || ps == null) return null;
      var k = new PKEY2(); k.fmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"); k.pid = 5;
      PVAR2 v; if (ps.GetValue(ref k, out v) != 0) return null;
      string s = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null; PropVariantClear(ref v); return s;
    } catch { return null; }
  }
  [StructLayout(LayoutKind.Sequential)] struct SHQUERYRBINFO { public int cbSize; public long size; public long items; }
  [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
  // Ikonun saydam olmayan kisminin sinirlari { x, y, w, h } (BGRA, alfa > 24). Dock'ta ikonlari esit boyutlamak icin.
  public static int[] Bounds(byte[] px, int w, int h, int stride) {
    int x0 = w, y0 = h, x1 = -1, y1 = -1;
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
      if (px[y * stride + x * 4 + 3] > 24) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
    }
    if (x1 < 0) return new int[] { 0, 0, w, h };
    return new int[] { x0, y0, x1 - x0 + 1, y1 - y0 + 1 };
  }
  // Windows tepsi panelinden kesilen simge goruntusunun zeminini saydam yap (BGRA, sol ust kosedeki renk = zemin).
  // Kenarlardaki yumusatilmis pikseller icin alfa zemine uzakliga gore verilir ve renk zeminden ayristirilir.
  public static void KeyOutBg(byte[] px, int w, int h, int stride) {
    int i0 = 1 * stride + 1 * 4; int b0 = px[i0], g0 = px[i0 + 1], r0 = px[i0 + 2];
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
      int i = y * stride + x * 4; int b = px[i], g = px[i + 1], r = px[i + 2];
      int d = Math.Max(Math.Abs(b - b0), Math.Max(Math.Abs(g - g0), Math.Abs(r - r0)));
      double a = d < 6 ? 0 : Math.Min(1.0, (d - 6) / 42.0);
      if (a <= 0) { px[i] = 0; px[i + 1] = 0; px[i + 2] = 0; px[i + 3] = 0; continue; }
      px[i] = Un(b, b0, a); px[i + 1] = Un(g, g0, a); px[i + 2] = Un(r, r0, a); px[i + 3] = (byte)Math.Round(a * 255);
    }
  }
  static byte Un(int c, int c0, double a) { double v = (c - c0 * (1 - a)) / a; return (byte)Math.Max(0, Math.Min(255, Math.Round(v))); }
  // Geri Donusum Kutusundaki oge sayisi (bos/dolu ikonu icin)
  public static long RecycleCount() { var i = new SHQUERYRBINFO(); i.cbSize = Marshal.SizeOf(i); return SHQueryRecycleBin(null, ref i) == 0 ? i.items : -1; }
}
