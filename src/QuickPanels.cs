// Menu cubugunun ek ogeleri: hava durumu, Bluetooth, ucak modu, gece isigi, erisilebilirlik, canli altyazi, mobil etkin
// nokta, yakindaki paylasim, yayinlama (cast) ve yansitma (project). Her biri Wi-Fi paneli gibi kendi panelini acar.
// Gorunurluk: mbWeather, mbBluetooth, ... (Ayarlar > Menu Cubugu). Menu cubugu kapaliyken dock'taki kapsulde dururlar.
// Yavas isler (WinRT, ag, kayit defteri) arka planda yapilir; sonuc arayuze BeginInvoke ile gelir.
#pragma warning disable 4014
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Devices.Radios;
using Windows.Foundation;

namespace Kovan
{
    // ===================================================================== ortak: anahtarlar, durum, arka plan isleri
    public static class Quick
    {
        public static readonly string[] Keys = { "weather", "bluetooth", "airplane", "nightlight", "focus", "notifications", "access", "captions", "hotspot", "nearby", "cast", "project" };
        public static readonly string[] Names = { "Hava durumu", "Bluetooth", "Uçak modu", "Gece ışığı", "Odaklanma", "Bildirimler", "Erişilebilirlik", "Canlı altyazı", "Mobil etkin nokta", "Yakındaki paylaşım", "Yayınla", "Yansıt" };
        public static readonly int[] Glyphs = { 0x26C5, 0xE702, 0xE709, 0xE708, Focus.GlyphCode, 0xEA8F, 0xE776, 0xE7F0, 0xE704, 0xE72D, 0xEC15, 0xEBC6 };
        // paneli olmayan oge: tiklayinca dogrudan Windows'un kendi penceresi acilir (su an yok; bildirimlerin kendi paneli var)
        public static bool Direct(string k) { return false; }
        public static void InvokeDirect(string k) { }
        public static readonly FontFamily SymbolFont = new FontFamily("Segoe UI Symbol");
        public static bool SyncMode;   // test (--shot): arka plan isleri hemen, ayni is parcaciginda

        public static bool Is(string k) { return Array.IndexOf(Keys, k) >= 0; }
        public static string Name(string k) { int i = Array.IndexOf(Keys, k); return i < 0 ? k : Names[i]; }
        public static int Glyph(string k) { int i = Array.IndexOf(Keys, k); return i < 0 ? 0xE712 : Glyphs[i]; }
        public static FontFamily FontFor(string k) { return k == "weather" ? SymbolFont : k == "focus" && Focus.Font != null ? Focus.Font : Ui.IconFont; }
        // simge yazisi: odaklanma simgesi Windows Ayarlar'in kendi yazi tipinden gelir (menu cubugu, dock, ayarlar)
        public static void ApplyFont(TextBlock t, string k) { if (t != null && k == "focus" && Focus.Font != null) t.FontFamily = Focus.Font; }
        // bildirimler simgesi: odaklanma ya da rahatsiz etmeyin aciksa F285 (Windows'taki gibi), degilse zil
        public const int NotifFocusGlyph = 0xF285;
        public static void SyncNotifGlyph(TextBlock t)
        {
            if (t == null) return;
            string want = ((char)(State("notifications") > 0 ? NotifFocusGlyph : Glyph("notifications"))).ToString();
            if (t.Text != want) t.Text = want;
        }
        public static string SettingKey(string k) { return "mb" + char.ToUpper(k[0]) + k.Substring(1); }
        // ilk kurulumda hava durumu ve Bluetooth gorunur, digerleri ayarlardan acilir
        public static bool DefaultOn(string k) { return k == "weather" || k == "bluetooth"; }
        public static bool Visible(Settings s, string k) { return s.Bool(SettingKey(k), DefaultOn(k)); }

        public static MenuPanel Create(string k)
        {
            switch (k)
            {
                case "weather": return new WeatherPanel();
                case "bluetooth": return new BluetoothPanel();
                case "airplane": return new AirplanePanel();
                case "nightlight": return new NightLightPanel();
                case "focus": return new FocusPanel();
                case "notifications": return new NotificationsPanel();
                case "access": return new AccessPanel();
                case "captions": return new CaptionsPanel();
                case "hotspot": return new HotspotPanel();
                case "nearby": return new NearbyPanel();
                case "cast": return new CastPanel();
                case "project": return new ProjectPanel();
            }
            return null;
        }

        // ---- arka plan isi: work MTA is parcaciginda, done arayuz is parcaciginda (sonuc ya da Exception)
        public static void Bg(Func<object> work, Action<object> done)
        {
            var d = Dispatcher.CurrentDispatcher;
            if (SyncMode)
            {
                object r; try { r = work(); } catch (Exception ex) { r = ex; }
                try { done(r); } catch (Exception ex) { Log.Write("Panel: " + ex.Message); }
                return;
            }
            var t = new Thread(() =>
            {
                object r; try { r = work(); } catch (Exception ex) { r = ex; }
                try { d.BeginInvoke(new Action(() => { try { done(r); } catch (Exception ex) { Log.Write("Panel: " + ex.Message); } })); } catch { }
            }) { IsBackground = true, Name = "Kovan panel" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }
        public static T Await<T>(IAsyncOperation<T> op, int ms)
        {
            var sw = Stopwatch.StartNew();
            while (op.Status == AsyncStatus.Started && sw.ElapsedMilliseconds < ms) Thread.Sleep(5);
            return op.Status == AsyncStatus.Completed ? op.GetResults() : default(T);
        }

        // ---- menu cubugu / dock simgelerinin durumu: etkin (vurgu rengi) ya da kapali (soluk). 5 sn'de bir arka planda.
        static readonly Dictionary<string, int> state = new Dictionary<string, int>();   // 1: etkin, -1: kapali, 0: normal
        public static int State(string k) { int v; lock (state) return state.TryGetValue(k, out v) ? v : 0; }
        static DateTime stateAt = DateTime.MinValue; static bool stateBusy;
        public static event Action Changed;
        public static void StateTick(Settings s, bool force)
        {
            if (stateBusy || (!force && (DateTime.Now - stateAt).TotalSeconds < 5)) return;
            var want = Keys.Where(k => Visible(s, k)).ToList();
            if (want.Count == 0) return;
            stateAt = DateTime.Now; stateBusy = true;
            Bg(() =>
            {
                var r = new Dictionary<string, int>();
                foreach (var k in want)
                {
                    try
                    {
                        switch (k)
                        {
                            case "bluetooth": { var on = RadioOn(RadioKind.Bluetooth); r[k] = on == null ? 0 : on.Value ? 0 : -1; break; }
                            case "airplane": { var on = Airplane.Get(); r[k] = on == true ? 1 : 0; break; }
                            case "nightlight": r[k] = NightLight.Get() == true ? 1 : 0; break;
                            case "focus": r[k] = Focus.Active() == true ? 1 : 0; break;
                            // 2: odaklanma acik (simge odaklanma simgesine doner), 1: rahatsiz etmeyin
                            case "notifications": r[k] = Focus.Active() == true ? 2 : Focus.Dnd() == true ? 1 : 0; break;
                            case "captions": r[k] = Running("LiveCaptions") ? 1 : 0; break;
                            case "hotspot": r[k] = Hotspot.On() ? 1 : 0; break;
                            case "nearby": r[k] = Nearby.Get() == 0 ? -1 : 0; break;
                        }
                    }
                    catch { }
                }
                return r;
            }, res =>
            {
                stateBusy = false;
                var r = res as Dictionary<string, int>; if (r == null) return;
                bool ch = false;
                lock (state) foreach (var kv in r) { int v; if (!state.TryGetValue(kv.Key, out v) || v != kv.Value) { state[kv.Key] = kv.Value; ch = true; } }
                if (ch && Changed != null) Changed();
            });
        }
        public static void Refresh() { StateTick(App.Settings, true); }

        // calisan uygulama var mi (buyutec, ekran okuyucu, canli altyazi ...): surec listesini taramak arayuzu takardi
        // (her cagri ~20 ms). Liste arka planda alinir ve kisa sure saklanir; panel bu kopyadan okur.
        static HashSet<string> procs; static DateTime procsAt = DateTime.MinValue; static volatile bool procsBusy;
        static readonly object procLock = new object();
        public static bool Running(string name)
        {
            HashSet<string> p; DateTime at;
            lock (procLock) { p = procs; at = procsAt; }
            if (p == null || SyncMode) { var ps = Process.GetProcessesByName(name); bool r = ps.Length > 0; foreach (var x in ps) x.Dispose(); RefreshProcs(); return r; }
            if ((DateTime.Now - at).TotalMilliseconds > 700) RefreshProcs();
            return p.Contains(name.ToLowerInvariant());
        }
        public static void RefreshProcs()
        {
            if (procsBusy || SyncMode) return;
            procsBusy = true;
            var t = new Thread(() =>
            {
                var set = new HashSet<string>();
                try { foreach (var pr in Process.GetProcesses()) { try { set.Add(pr.ProcessName.ToLowerInvariant()); } catch { } pr.Dispose(); } }
                catch { }
                lock (procLock) { procs = set; procsAt = DateTime.Now; }
                procsBusy = false;
            }) { IsBackground = true, Name = "Kovan surecler" };
            t.Start();
        }

        // ---- WinRT radyolari (Wi-Fi, Bluetooth)
        static bool radioAccess;
        public static IReadOnlyList<Radio> Radios()
        {
            if (!radioAccess) { var a = Await(Radio.RequestAccessAsync(), 4000); radioAccess = a == RadioAccessStatus.Allowed; }
            return Await(Radio.GetRadiosAsync(), 4000);
        }
        public static bool? RadioOn(RadioKind kind)
        {
            var rs = Radios(); if (rs == null) return null;
            var r = rs.FirstOrDefault(x => x.Kind == kind); if (r == null) return null;
            return r.State == RadioState.On;
        }
        public static bool SetRadio(RadioKind kind, bool on)
        {
            var rs = Radios(); if (rs == null) return false;
            var r = rs.FirstOrDefault(x => x.Kind == kind); if (r == null) return false;
            var res = Await(r.SetStateAsync(on ? RadioState.On : RadioState.Off), 6000);
            return res == RadioAccessStatus.Allowed;
        }

        // ---- klavye kisayolu (Win+K, Ctrl+Win+Enter ...)
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        public static void Press(params byte[] vks)
        {
            foreach (var k in vks) keybd_event(k, 0, 0, UIntPtr.Zero);
            for (int i = vks.Length - 1; i >= 0; i--) keybd_event(vks[i], 0, 2, UIntPtr.Zero);
        }
        public const byte VK_LWIN = 0x5B, VK_CONTROL = 0x11, VK_RETURN = 0x0D, VK_ESCAPE = 0x1B;
    }

    // ===================================================================== ucak modu (Windows'un radyo yoneticisi, belgelenmemis COM arayuzu)
    public static class Airplane
    {
        [ComImport, Guid("DB3AFBFB-08E6-46C6-AA70-BF9A34C30AB7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IRadioManager
        {
            [PreserveSig] int IsRMSupported(out int supported);
            [PreserveSig] int GetUIRadioInstances(out IntPtr instances);
            [PreserveSig] int GetSystemRadioState(out int airplane, out int p2, out int reason);
            [PreserveSig] int SetSystemRadioState(int airplane);
        }
        static IRadioManager Mgr() { return (IRadioManager)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("581333F6-28DB-41BE-BC7A-FF201F12F3F6"))); }

        public static bool? Get()
        {
            try { var m = Mgr(); int a, b, c; if (m.GetSystemRadioState(out a, out b, out c) == 0) return a != 0; }
            catch { }
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\RadioManagement\SystemRadioState"))
                    if (k != null) { var v = k.GetValue(""); if (v is int) return (int)v != 0; }
            }
            catch { }
            return null;
        }
        // ayarlanip yeniden okunur; tutmadiysa (deger anlami ters ise) obur degerle bir kez daha denenir
        public static bool Set(bool on)
        {
            try
            {
                var m = Mgr();
                m.SetSystemRadioState(on ? 1 : 0); Thread.Sleep(600);
                if (Get() == on) return true;
                m.SetSystemRadioState(on ? 0 : 1); Thread.Sleep(600);
                return Get() == on;
            }
            catch (Exception ex) { Log.Write("Ucak modu: " + ex.Message); return false; }
        }
    }

    // ===================================================================== gece isigi (Windows'un ayar kaydi; Ayarlar uygulamasi da bunu yazar)
    public static class NightLight
    {
        const string Path = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";
        static byte[] Data() { using (var k = Registry.CurrentUser.OpenSubKey(Path)) return k == null ? null : k.GetValue("Data") as byte[]; }
        public static bool? Get()
        {
            try { var d = Data(); if (d == null || d.Length < 25) return null; return d[18] == 0x15; }
            catch { return null; }
        }
        // yalnizca kayit taninan bicimdeyse (bir kez Windows ayarlarindan acilip kapatilmis) degistirilir
        public static bool CanSet() { try { var d = Data(); return d != null && d.Length >= 25 && (d[18] == 0x13 || d[18] == 0x15); } catch { return false; } }
        public static bool Set(bool on)
        {
            try
            {
                var d = Data(); if (d == null || d.Length < 25) return false;
                bool cur = d[18] == 0x15; if (cur == on) return true;
                if (d[18] != 0x13 && d[18] != 0x15) return false;
                byte[] n;
                if (on) { n = new byte[d.Length + 2]; Array.Copy(d, 0, n, 0, 23); n[23] = 0x10; n[24] = 0x00; Array.Copy(d, 23, n, 25, d.Length - 23); n[18] = 0x15; }
                else
                {
                    if (d[23] != 0x10 || d[24] != 0x00) return false;
                    n = new byte[d.Length - 2]; Array.Copy(d, 0, n, 0, 23); Array.Copy(d, 25, n, 23, d.Length - 25); n[18] = 0x13;
                }
                // zaman damgasi degismezse Windows degisikligi gormez
                for (int i = 10; i < 15; i++) { if (n[i] != 0xFF) { n[i]++; break; } }
                using (var k = Registry.CurrentUser.OpenSubKey(Path, true)) { if (k == null) return false; k.SetValue("Data", n, RegistryValueKind.Binary); }
                return true;
            }
            catch (Exception ex) { Log.Write("Gece isigi: " + ex.Message); return false; }
        }
    }

    // ===================================================================== yakindaki paylasim (Windows'un cihazlar arasi ayarlari)
    public static class Nearby
    {
        const string Path = @"Software\Microsoft\Windows\CurrentVersion\CDP";
        // 0: kapali, 1: yalnizca cihazlarim, 2: yakindaki herkes
        public static int Get()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(Path)) { if (k == null) return 0; var v = k.GetValue("NearShareChannelUserAuthzPolicy"); return v is int ? (int)v : 0; } }
            catch { return 0; }
        }
        public static bool Set(int mode)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Path))
                {
                    k.SetValue("NearShareChannelUserAuthzPolicy", mode, RegistryValueKind.DWord);
                    if (mode > 0) { var c = k.GetValue("CdpSessionUserAuthzPolicy"); if (!(c is int) || (int)c < 1) k.SetValue("CdpSessionUserAuthzPolicy", 1, RegistryValueKind.DWord); }
                }
                return true;
            }
            catch (Exception ex) { Log.Write("Yakindaki paylasim: " + ex.Message); return false; }
        }
    }

    // ===================================================================== mobil etkin nokta (WinRT tethering)
    public static class Hotspot
    {
        public class Info { public bool On, Ok; public string Ssid = "", Pass = "", Error; public int Clients, Max; }
        static Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager Mgr()
        {
            var p = Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
            if (p == null) return null;
            return Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager.CreateFromConnectionProfile(p);
        }
        public static bool On()
        {
            var m = Mgr(); return m != null && m.TetheringOperationalState == Windows.Networking.NetworkOperators.TetheringOperationalState.On;
        }
        public static Info Read()
        {
            var i = new Info();
            try
            {
                var m = Mgr();
                if (m == null) { i.Error = "İnternet bağlantısı yok: paylaşılacak bağlantı bulunamadı."; return i; }
                i.Ok = true;
                i.On = m.TetheringOperationalState == Windows.Networking.NetworkOperators.TetheringOperationalState.On;
                i.Clients = (int)m.ClientCount; i.Max = (int)m.MaxClientCount;
                var c = m.GetCurrentAccessPointConfiguration(); i.Ssid = c.Ssid ?? ""; i.Pass = c.Passphrase ?? "";
            }
            catch (Exception ex) { i.Error = "Mobil etkin nokta bu bilgisayarda kullanılamıyor."; Log.Write("Etkin nokta: " + ex.Message); }
            return i;
        }
        public static string Set(bool on)
        {
            try
            {
                var m = Mgr(); if (m == null) return "İnternet bağlantısı yok.";
                var r = Quick.Await(on ? m.StartTetheringAsync() : m.StopTetheringAsync(), 15000);
                if (r == null) return "Windows yanıt vermedi.";
                if (r.Status == Windows.Networking.NetworkOperators.TetheringOperationStatus.Success) return null;
                return Lang.L("Olmadı") + ": " + r.Status + (string.IsNullOrEmpty(r.AdditionalErrorMessage) ? "" : " · " + r.AdditionalErrorMessage);
            }
            catch (Exception ex) { return ex.Message; }
        }
    }

    // ===================================================================== hava durumu (Open-Meteo: anahtarsiz, ucretsiz)
    public static class Weather
    {
        public class Day { public DateTime Date; public int Code; public double Max, Min; }
        public class Data { public double Temp, Feels, Hum, Wind; public int Code; public bool IsDay = true; public List<Day> Days = new List<Day>(); public DateTime At; public string City; }
        public class Place { public string Name, Region, Country; public double Lat, Lon; }

        public static Data Cur;
        public static string Error;
        public static event Action Changed;
        static DateTime tryAt = DateTime.MinValue; static bool busy;

        public static bool HasPlace(Settings s) { return s.Has("weatherLat") && s.Has("weatherLon"); }
        public static string City(Settings s) { return s.Str("weatherCity", ""); }

        public static void Tick(Settings s, bool force)
        {
            if (busy || !HasPlace(s)) return;
            if (!force && (DateTime.Now - tryAt).TotalMinutes < (Cur == null ? 2 : 20)) return;
            tryAt = DateTime.Now; busy = true;
            double lat = s.Num("weatherLat", 0, -90, 90), lon = s.Num("weatherLon", 0, -180, 180); string city = City(s);
            Quick.Bg(() => Fetch(lat, lon, city), r =>
            {
                busy = false;
                var d = r as Data;
                if (d != null) { Cur = d; Error = null; }
                else { var ex = r as Exception; Error = "Hava durumu alınamadı."; if (ex != null) Log.Write("Hava durumu: " + ex.Message); }
                if (Changed != null) Changed();
            });
        }

        static string Get(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            using (var wc = new WebClient())
            {
                wc.Encoding = Encoding.UTF8; wc.Headers[HttpRequestHeader.UserAgent] = "Kovan";
                return wc.DownloadString(url);
            }
        }
        static double D(object o) { return o == null ? 0 : Convert.ToDouble(o, CultureInfo.InvariantCulture); }
        static string N(double v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }

        static Data Fetch(double lat, double lon, string city)
        {
            string url = "https://api.open-meteo.com/v1/forecast?latitude=" + N(lat) + "&longitude=" + N(lon) +
                "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day" +
                "&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=6&timezone=auto";
            var root = new JavaScriptSerializer().DeserializeObject(Get(url)) as Dictionary<string, object>;
            if (root == null) throw new Exception("yanit okunamadi");
            var d = new Data { At = DateTime.Now, City = city };
            var c = root["current"] as Dictionary<string, object>;
            d.Temp = D(c["temperature_2m"]); d.Feels = D(c["apparent_temperature"]); d.Hum = D(c["relative_humidity_2m"]);
            d.Code = (int)D(c["weather_code"]); d.Wind = D(c["wind_speed_10m"]); d.IsDay = D(c["is_day"]) != 0;
            var dl = root["daily"] as Dictionary<string, object>;
            var dates = dl["time"] as object[]; var codes = dl["weather_code"] as object[]; var mx = dl["temperature_2m_max"] as object[]; var mn = dl["temperature_2m_min"] as object[];
            for (int i = 0; dates != null && i < dates.Length; i++)
            {
                DateTime dt; DateTime.TryParse(Convert.ToString(dates[i]), CultureInfo.InvariantCulture, DateTimeStyles.None, out dt);
                d.Days.Add(new Day { Date = dt, Code = (int)D(codes[i]), Max = D(mx[i]), Min = D(mn[i]) });
            }
            return d;
        }

        public static List<Place> Search(string q)
        {
            string lang = Lang.En ? "en" : "tr";
            string url = "https://geocoding-api.open-meteo.com/v1/search?count=6&format=json&language=" + lang + "&name=" + Uri.EscapeDataString(q);
            var root = new JavaScriptSerializer().DeserializeObject(Get(url)) as Dictionary<string, object>;
            var res = new List<Place>();
            object arr;
            if (root == null || !root.TryGetValue("results", out arr) || !(arr is object[])) return res;
            foreach (var o in (object[])arr)
            {
                var r = o as Dictionary<string, object>; if (r == null) continue;
                object v;
                res.Add(new Place
                {
                    Name = Convert.ToString(r["name"]),
                    Region = r.TryGetValue("admin1", out v) ? Convert.ToString(v) : "",
                    Country = r.TryGetValue("country", out v) ? Convert.ToString(v) : "",
                    Lat = D(r["latitude"]), Lon = D(r["longitude"])
                });
            }
            return res;
        }

        // WMO hava kodu -> simge (Segoe UI Symbol) ve aciklama
        public static int Glyph(int code, bool day)
        {
            if (code == 0) return day ? 0x2600 : 0x1F319;
            if (code <= 2) return 0x26C5;
            if (code == 3) return 0x2601;
            if (code == 45 || code == 48) return 0x1F32B;
            if ((code >= 71 && code <= 77) || code == 85 || code == 86) return 0x2744;
            if (code >= 95) return 0x26C8;
            return 0x1F327;   // cisenti, yagmur, saganak
        }
        public static string Text(int code)
        {
            if (code == 0) return "Açık hava";
            if (code <= 2) return "Parçalı bulutlu";
            if (code == 3) return "Bulutlu";
            if (code == 45 || code == 48) return "Sisli";
            if (code >= 51 && code <= 57) return "Çisenti";
            if ((code >= 61 && code <= 67) || (code >= 80 && code <= 82)) return "Yağmurlu";
            if ((code >= 71 && code <= 77) || code == 85 || code == 86) return "Karlı";
            if (code >= 95) return "Gök gürültülü fırtına";
            return "Bulutlu";
        }
        public static string Deg(double t) { return Math.Round(t).ToString("0", CultureInfo.InvariantCulture) + "°"; }
    }

    // ===================================================================== hava durumu simgesi: menu cubugundaki Fluent simgeleriyle
    // ayni ince cizgi stilinde, 16x16 birimlik vektor cizim (renk: TextElement.Foreground, menu cubugunda zemine gore degisir)
    public class WeatherIcon : Viewbox
    {
        const string CloudG = "M4.5,13 H12 A3,3 0 0 0 12,7 A4,4 0 0 0 4.3,8.2 A2.4,2.4 0 0 0 4.5,13 Z";
        readonly Canvas cv = new Canvas { Width = 16, Height = 16 };
        string key;
        public WeatherIcon(double size)
        {
            Width = size; Height = size; Stretch = Stretch.Uniform; Child = cv;
            SnapsToDevicePixels = true;
            Set(-1, true);
        }
        System.Windows.Shapes.Path P(string data, bool fill = false, Transform tf = null, Geometry clip = null)
        {
            var g = Geometry.Parse(data);
            if (tf != null) { g = g.Clone(); g.Transform = tf; }
            var p = new System.Windows.Shapes.Path { Data = g, StrokeThickness = 1.25, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            var b = new System.Windows.Data.Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = System.Windows.Data.RelativeSource.Self };
            p.SetBinding(fill ? Shape.FillProperty : Shape.StrokeProperty, b);
            if (clip != null) p.Clip = clip;
            cv.Children.Add(p);
            return p;
        }
        static string Sun(double cx, double cy, double r, double r1, double r2)
        {
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "M{0},{1} A{2},{2} 0 1 0 {3},{1} A{2},{2} 0 1 0 {0},{1} Z", cx - r, cy, r, cx + r);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                sb.AppendFormat(CultureInfo.InvariantCulture, " M{0:0.##},{1:0.##} L{2:0.##},{3:0.##}", cx + r1 * Math.Cos(a), cy + r1 * Math.Sin(a), cx + r2 * Math.Cos(a), cy + r2 * Math.Sin(a));
            }
            return sb.ToString();
        }
        const string MoonG = "M10,2.6 A5.6,5.6 0 1 0 13.6,11.4 A4.6,4.6 0 0 1 10,2.6 Z";

        // kod: WMO hava kodu (-1: veri yok -> parcali bulutlu)
        public void Set(int code, bool day)
        {
            string k = Kind(code, day);
            if (k == key) return;
            key = k; cv.Children.Clear();
            var up = new TranslateTransform(0, -2.2);   // yagis cizgileri icin bulut yukarida
            switch (k)
            {
                case "sun": P(Sun(8, 8, 3, 5, 7)); break;
                case "moon": P(MoonG); break;
                case "cloud": P(CloudG, false, new TranslateTransform(0, -1)); break;
                case "fog": P("M2.5,5.5 H13.5 M4,8.5 H12 M2.5,11.5 H13.5"); break;
                case "rain": P(CloudG, false, up); P("M6,12.3 L5,14.6 M9,12.3 L8,14.6 M12,12.3 L11,14.6"); break;
                case "snow": P(CloudG, false, up); P("M5.6,13.6 m-0.75,0 a0.75,0.75 0 1 0 1.5,0 a0.75,0.75 0 1 0 -1.5,0 M8.6,14.6 m-0.75,0 a0.75,0.75 0 1 0 1.5,0 a0.75,0.75 0 1 0 -1.5,0 M11.6,13.6 m-0.75,0 a0.75,0.75 0 1 0 1.5,0 a0.75,0.75 0 1 0 -1.5,0", true); break;
                case "storm": P(CloudG, false, up); P("M9.4,11.6 L7.4,14 H9.4 L7.8,16"); break;
                default:
                    {
                        // parcali bulutlu: gunes (gece ay) bulutun arkasinda; bulutun kapladigi yer kesilir
                        var cloudTf = new TranslateTransform(1, 1.6);
                        var cloud = Geometry.Parse(CloudG).Clone(); cloud.Transform = cloudTf;
                        var hole = cloud.GetWidenedPathGeometry(new Pen(Brushes.Black, 2.6));
                        var clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new System.Windows.Rect(-2, -2, 20, 20)), new CombinedGeometry(GeometryCombineMode.Union, cloud, hole));
                        if (k == "pnight") P(MoonG, false, new TransformGroup { Children = { new ScaleTransform(0.7, 0.7), new TranslateTransform(-0.6, -0.8) } }, clip);
                        else P(Sun(5.6, 5.6, 2.1, 3.4, 4.8), false, null, clip);
                        P(CloudG, false, cloudTf);
                        break;
                    }
            }
        }
        static string Kind(int code, bool day)
        {
            if (code < 0) return "pday";
            if (code == 0) return day ? "sun" : "moon";
            if (code <= 2) return day ? "pday" : "pnight";
            if (code == 3) return "cloud";
            if (code == 45 || code == 48) return "fog";
            if ((code >= 71 && code <= 77) || code == 85 || code == 86) return "snow";
            if (code >= 95) return "storm";
            return "rain";
        }
    }
    // ===================================================================== ortak panel gorunumu (baslik, anahtar, durum yazisi, govde, ayarlar baglantisi)
    public abstract class QuickPanel : MenuPanel
    {
        const string Tpl = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Panel' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ResizeMode='NoResize' Width='340' SizeToContent='Height'
        FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='13' Foreground='White' UseLayoutRounding='True'>
  <Border Margin='10' CornerRadius='12' Background='#F51C1C20'>
    <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='2' Direction='270' Opacity='0.22' Color='Black'/></Border.Effect>
    <StackPanel Margin='12,10,12,8'>
      <Grid Margin='4,0,2,6' MinHeight='22'>
        <TextBlock x:Name='QpTitle' FontSize='14' FontWeight='Bold' VerticalAlignment='Center'/>
        <Border x:Name='QpToggle' HorizontalAlignment='Right' Width='38' Height='21' CornerRadius='10.5' Cursor='Hand' VerticalAlignment='Center' Visibility='Collapsed'>
          <Ellipse x:Name='QpKnob' Width='15' Height='15' Fill='White' Margin='3,0'/>
        </Border>
      </Grid>
      <TextBlock x:Name='QpStatus' Margin='4,0,4,6' FontSize='12' Foreground='#AAFFFFFF' TextWrapping='Wrap' Visibility='Collapsed'/>
      <StackPanel x:Name='QpBody'/>
      <Border x:Name='QpSep' Height='1' Background='#22FFFFFF' Margin='2,8,2,4'/>
      <Border x:Name='QpSettings' Padding='6,6' CornerRadius='6' Background='#00FFFFFF' Cursor='Hand'>
        <TextBlock x:Name='QpSettingsText' FontSize='13'/>
      </Border>
    </StackPanel>
  </Border>
</Window>";

        protected Border toggle; protected Ellipse knob; protected TextBlock status; protected StackPanel body;
        protected readonly List<Action> refreshers = new List<Action>();
        readonly string settingsUri;

        protected QuickPanel(string title, bool hasToggle, string settingsText, string settingsUri)
        {
            Init(Tpl);
            Win.Title = "Kovan " + title;
            El<TextBlock>("QpTitle").Text = title;
            toggle = El<Border>("QpToggle"); knob = El<Ellipse>("QpKnob"); status = El<TextBlock>("QpStatus"); body = El<StackPanel>("QpBody");
            if (hasToggle) { toggle.Visibility = Visibility.Visible; toggle.MouseLeftButtonUp += (s, e) => { e.Handled = true; OnToggle(); }; }
            this.settingsUri = settingsUri;
            var st = El<Border>("QpSettings");
            if (settingsText == null) { st.Visibility = Visibility.Collapsed; El<Border>("QpSep").Visibility = Visibility.Collapsed; }
            else
            {
                El<TextBlock>("QpSettingsText").Text = settingsText; Hover(st);
                if (settingsUri != null) st.MouseLeftButtonUp += delegate { Win.Hide(); Open(this.settingsUri); };
            }
            Win.SourceInitialized += delegate { if (!Ui.Light) KNative.DarkTitle(new WindowInteropHelper(Win).Handle); };
        }

        protected virtual void OnToggle() { }
        protected override void Prepare() { SetStatus(null, null, null); Refresh(); }
        // on kurulumda (bosta): durumlar okunur, ilk acilis hazir veriyle ve takilmadan gelsin
        public virtual void Preload() { try { Refresh(); } catch (Exception ex) { Log.Write("Panel: " + ex.Message); } }
        public override void Tick() { Refresh(); }
        protected virtual void Refresh() { foreach (var r in refreshers) try { r(); } catch (Exception ex) { Log.Write("Panel: " + ex.Message); } }

        protected static void SetSwitch(Border t, Ellipse k, bool? on)
        {
            t.Background = on == true ? Ui.Brush(Ui.Accent) : Ui.TBrush("#44FFFFFF");
            Ui.SetKnob(t, k, on == true);
            t.Opacity = on == null ? 0.4 : 1;
        }
        protected void SetHeader(bool? on) { SetSwitch(toggle, knob, on); }

        protected void SetStatus(string text, string linkText, string linkUri)
        {
            status.Inlines.Clear();
            if (string.IsNullOrEmpty(text)) { status.Visibility = Visibility.Collapsed; return; }
            status.Inlines.Add(new Run(Lang.L(text)));
            if (linkText != null)
            {
                var h = new Hyperlink(new Run(" " + Lang.L(linkText))) { Foreground = Ui.Brush(Ui.AccentText()) };
                h.Click += delegate { Open(linkUri); Win.Hide(); };
                status.Inlines.Add(h);
            }
            status.Visibility = Visibility.Visible;
        }

        protected static TextBlock Note(string s)
        {
            return new TextBlock { Text = Lang.L(s), FontSize = 12, Foreground = Ui.TBrush("#AAFFFFFF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 6) };
        }
        protected static TextBlock Head(string s)
        {
            return new TextBlock { Text = Lang.L(s), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.TBrush("#88FFFFFF"), Margin = new Thickness(4, 8, 0, 3) };
        }

        // simge dairesi + ad (+ alt yazi) + sag tarafta istege bagli ogeler; satirin tamami tiklanir
        protected Border Row(int glyph, string name, string sub, bool active, Action click, UIElement right = null)
        {
            var row = new Border { Padding = new Thickness(5, 4, 6, 4), CornerRadius = new CornerRadius(7), Background = Ui.TBrush("#00FFFFFF") };
            if (click != null) { row.Cursor = Cursors.Hand; Hover(row); row.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); }; }
            var g = Cols("Auto", "*", "Auto");
            var ic = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = active ? Ui.Brush(Ui.Accent) : Ui.TBrush("#26FFFFFF") };
            ic.Child = active ? Ui.Glyph(glyph, 13, "#FF111111") : Glyph(glyph, 13);
            g.Children.Add(ic);
            var txt = new StackPanel { Margin = new Thickness(10, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(txt, 1);
            var nm = Text(Lang.L(name), 13); nm.TextTrimming = TextTrimming.CharacterEllipsis; txt.Children.Add(nm);
            if (!string.IsNullOrEmpty(sub)) { var sb = Text(sub, 11, "#99FFFFFF"); sb.TextTrimming = TextTrimming.CharacterEllipsis; txt.Children.Add(sb); }
            g.Children.Add(txt);
            if (right != null) { Grid.SetColumn(right, 2); g.Children.Add(right); }
            row.Child = g;
            return row;
        }

        // anahtarli satir: durum get() ile okunur (null: bilinmiyor), tiklayinca set(!durum)
        protected Border SwitchRow(int glyph, string name, string sub, Func<bool?> get, Action<bool> set)
        {
            var t = new Border { Width = 34, Height = 19, CornerRadius = new CornerRadius(9.5), VerticalAlignment = VerticalAlignment.Center };
            var k = new Ellipse { Width = 13, Height = 13, Fill = Brushes.White, Margin = new Thickness(3, 0, 3, 0) };
            t.Child = k;
            Border row = null;
            bool? cur = null;
            row = Row(glyph, name, sub, false, () => { set(!(cur == true)); }, t);
            var ic = (Border)((Grid)row.Child).Children[0];
            Action rf = () =>
            {
                cur = get();
                SetSwitch(t, k, cur);
                ic.Background = cur == true ? Ui.Brush(Ui.Accent) : Ui.TBrush("#26FFFFFF");
                ic.Child = cur == true ? Ui.Glyph(glyph, 13, "#FF111111") : Glyph(glyph, 13);
            };
            refreshers.Add(rf); rf();
            return row;
        }

        protected Border Button(string text, bool primary, Action act)
        {
            var b = new Border { Padding = new Thickness(12, 5, 12, 5), CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, Background = primary ? Ui.Brush(Ui.Accent) : Ui.TBrush("#33FFFFFF"), HorizontalAlignment = HorizontalAlignment.Left };
            b.Child = primary ? new TextBlock { Text = Lang.L(text), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("#FF111111") } : Text(Lang.L(text), 12, "#FFFFFFFF", FontWeights.SemiBold);
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; act(); };
            return b;
        }

        // bir islemden sonra durum biraz gecikmeli degisir (Windows uygular): kisa aralarla yeniden oku
        protected void RefreshSoon()
        {
            int n = 0;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            t.Tick += delegate { if (++n >= 4 || !Win.IsVisible) t.Stop(); Refresh(); Quick.Refresh(); };
            t.Start();
        }
    }

    // ===================================================================== HAVA DURUMU
    public class WeatherPanel : QuickPanel
    {
        StackPanel now, days, search, results; TextBox box; bool searching;
        public WeatherPanel() : base("Hava durumu", false, "Şehri değiştir…", null)
        {
            now = new StackPanel(); days = new StackPanel(); search = new StackPanel { Visibility = Visibility.Collapsed }; results = new StackPanel();
            body.Children.Add(now); body.Children.Add(days); body.Children.Add(search);
            box = new TextBox { Height = 28, Padding = new Thickness(6, 3, 6, 3), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 2, 4, 6),
                Background = Ui.TBrush("#FF2A2A30"), Foreground = Ui.TBrush("#FFFFFFFF"), BorderBrush = Ui.TBrush("#44FFFFFF"), CaretBrush = Ui.TBrush("#FFFFFFFF"), ToolTip = Lang.L("Şehir adı yaz ve Enter'a bas") };
            box.KeyDown += (s, e) => { if (e.Key == Key.Return) { e.Handled = true; DoSearch(); } };
            search.Children.Add(Head("Şehir ara")); search.Children.Add(box); search.Children.Add(results);
            // ayarlar baglantisi yerine sehir arama kutusu acilir
            var st = El<Border>("QpSettings");
            st.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowSearch(search.Visibility != Visibility.Visible); };
            Weather.Changed += delegate { if (Win.IsVisible) Render(); };
        }
        protected override void Prepare()
        {
            SetStatus(null, null, null);
            bool has = Weather.HasPlace(App.Settings);
            ShowSearch(!has);
            Weather.Tick(App.Settings, false);   // (test modunda hemen sonuclanir; normalde gelince Changed ile yeniden cizilir)
            Render();
        }
        public override void Preload() { Weather.Tick(App.Settings, false); }
        void ShowSearch(bool on)
        {
            search.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            El<Border>("QpSettings").Visibility = on && !Weather.HasPlace(App.Settings) ? Visibility.Collapsed : Visibility.Visible;
            El<Border>("QpSep").Visibility = El<Border>("QpSettings").Visibility;
            if (on) { results.Children.Clear(); box.Text = ""; Win.Dispatcher.BeginInvoke(new Action(() => box.Focus()), DispatcherPriority.Input); }
        }
        void Render()
        {
            now.Children.Clear(); days.Children.Clear();
            var w = Weather.Cur; var S = App.Settings;
            if (!Weather.HasPlace(S)) { now.Children.Add(Note("Hava durumunu görmek için şehrini ara ve seç.")); return; }
            if (w == null) { now.Children.Add(Note(Weather.Error ?? "Hava durumu yükleniyor…")); return; }
            var g = Cols("Auto", "*");
            var big = new WeatherIcon(46) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 14, 0) };
            big.Set(w.Code, w.IsDay); big.SetValue(TextElement.ForegroundProperty, Ui.TBrush("#FFFFFFFF"));
            g.Children.Add(big);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(sp, 1);
            sp.Children.Add(Text(Weather.Deg(w.Temp), 30, "#FFFFFFFF", FontWeights.SemiBold));
            sp.Children.Add(Text(Lang.L(Weather.Text(w.Code)) + " · " + Weather.City(S), 12.5, "#CCFFFFFF"));
            g.Children.Add(sp);
            now.Children.Add(g);
            var info = Text(Lang.L("Hissedilen") + " " + Weather.Deg(w.Feels) + "   ·   " + Lang.L("Nem") + " %" + Math.Round(w.Hum) + "   ·   " + Lang.L("Rüzgâr") + " " + Math.Round(w.Wind) + " " + Lang.L("km/sa"), 11.5, "#99FFFFFF");
            info.Margin = new Thickness(6, 6, 4, 2); info.TextWrapping = TextWrapping.Wrap;
            now.Children.Add(info);
            if (w.Days.Count > 0) days.Children.Add(Head("Önümüzdeki günler"));
            for (int i = 0; i < w.Days.Count; i++)
            {
                var d = w.Days[i];
                var r = Cols("70", "34", "*", "Auto");
                r.Margin = new Thickness(4, 2, 4, 2);
                r.Children.Add(Text(i == 0 ? Lang.L("Bugün") : d.Date.ToString("dddd", TR), 12.5));
                var ic = new WeatherIcon(16) { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left }; ic.Set(d.Code, true); ic.SetValue(TextElement.ForegroundProperty, Ui.TBrush("#FFFFFFFF")); Grid.SetColumn(ic, 1); r.Children.Add(ic);
                var tx = Text(Lang.L(Weather.Text(d.Code)), 11.5, "#99FFFFFF"); tx.TextTrimming = TextTrimming.CharacterEllipsis; Grid.SetColumn(tx, 2); r.Children.Add(tx);
                var tt = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
                tt.Inlines.Add(new Run(Weather.Deg(d.Max)) { Foreground = Ui.TBrush("#FFFFFFFF"), FontWeight = FontWeights.SemiBold });
                tt.Inlines.Add(new Run("  " + Weather.Deg(d.Min)) { Foreground = Ui.TBrush("#88FFFFFF") });
                Grid.SetColumn(tt, 3); r.Children.Add(tt);
                days.Children.Add(r);
            }
        }
        void DoSearch()
        {
            string q = (box.Text ?? "").Trim(); if (q.Length < 2 || searching) return;
            searching = true; results.Children.Clear(); results.Children.Add(Note("Aranıyor…"));
            Quick.Bg(() => Weather.Search(q), r =>
            {
                searching = false; results.Children.Clear();
                var list = r as List<Weather.Place>;
                if (list == null) { results.Children.Add(Note("Arama yapılamadı. İnternet bağlantını kontrol et.")); return; }
                if (list.Count == 0) { results.Children.Add(Note("Bu adla bir yer bulunamadı.")); return; }
                foreach (var p in list)
                {
                    var pl = p;
                    string sub = string.Join(", ", new[] { p.Region, p.Country }.Where(x => !string.IsNullOrEmpty(x)).ToArray());
                    results.Children.Add(Row(0xE707, p.Name, sub, false, () => Pick(pl)));
                }
            });
        }
        void Pick(Weather.Place p)
        {
            var S = App.Settings;
            S.Set("weatherCity", p.Name); S.Set("weatherLat", Math.Round(p.Lat, 4)); S.Set("weatherLon", Math.Round(p.Lon, 4)); S.Save();
            Weather.Cur = null; Weather.Error = null;
            ShowSearch(false); Render();
            Weather.Tick(S, true);
        }
    }

    // ===================================================================== BLUETOOTH
    public class BluetoothPanel : QuickPanel
    {
        StackPanel list; bool? on; bool busy;
        public BluetoothPanel() : base("Bluetooth", true, "Bluetooth ve cihaz ayarları…", "ms-settings:bluetooth")
        {
            list = new StackPanel(); body.Children.Add(list);
        }
        protected override void Prepare() { SetStatus(null, null, null); SetHeader(on); AfterAnim(Load); }
        public override void Tick() { if (!busy) Load(); }
        public override void Preload() { if (!busy) Load(); }
        void Load()
        {
            busy = true;
            Quick.Bg(() =>
            {
                var r = new object[2];
                r[0] = Quick.RadioOn(RadioKind.Bluetooth);
                r[1] = Devices();
                return r;
            }, res =>
            {
                busy = false;
                var r = res as object[];
                if (r == null) { SetStatus("Bluetooth durumu okunamadı.", "Windows ayarlarını aç", "ms-settings:bluetooth"); return; }
                on = r[0] as bool?;
                SetHeader(on);
                Render(r[1] as List<string[]>);
            });
        }
        // eslesmis cihazlar: ad ve bagli olup olmadigi
        static List<string[]> Devices()
        {
            var res = new List<string[]>();
            try
            {
                string sel = Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true);
                var all = Quick.Await(Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(sel, new[] { "System.Devices.Aep.IsConnected" }, Windows.Devices.Enumeration.DeviceInformationKind.AssociationEndpoint), 5000);
                if (all != null)
                    foreach (var d in all)
                    {
                        object c; bool con = d.Properties.TryGetValue("System.Devices.Aep.IsConnected", out c) && c is bool && (bool)c;
                        if (!string.IsNullOrEmpty(d.Name)) res.Add(new[] { d.Name, con ? "1" : "0" });
                    }
            }
            catch (Exception ex) { Log.Write("Bluetooth cihazlari: " + ex.Message); }
            return res.OrderByDescending(x => x[1]).ThenBy(x => x[0]).ToList();
        }
        void Render(List<string[]> devs)
        {
            list.Children.Clear();
            if (on == null) { list.Children.Add(Note("Bu bilgisayarda Bluetooth bulunamadı.")); return; }
            if (on == false) { list.Children.Add(Note("Bluetooth kapalı. Cihazlarına bağlanmak için aç.")); return; }
            list.Children.Add(Head("Cihazlarım"));
            if (devs == null || devs.Count == 0) { list.Children.Add(Note("Eşleştirilmiş cihaz yok.")); }
            else foreach (var d in devs)
            {
                bool con = d[1] == "1";
                list.Children.Add(Row(0xE702, d[0], con ? Lang.L("Bağlı") : Lang.L("Bağlı değil"), con, () => { Win.Hide(); Open("ms-settings:bluetooth"); }));
            }
            var add = Button("Cihaz ekle", false, () => { Win.Hide(); Open("ms-settings:connecteddevices"); }); add.Margin = new Thickness(4, 8, 0, 2);
            list.Children.Add(add);
        }
        protected override void OnToggle()
        {
            if (busy || on == null) return;
            bool want = on != true; busy = true;
            Quick.Bg(() => Quick.SetRadio(RadioKind.Bluetooth, want), r =>
            {
                busy = false;
                if (!(r is bool) || !(bool)r) SetStatus("Bluetooth buradan açılıp kapatılamadı.", "Windows ayarlarını aç", "ms-settings:bluetooth");
                else { on = want; SetHeader(on); Load(); Quick.Refresh(); }
            });
        }
    }

    // ===================================================================== UCAK MODU
    public class AirplanePanel : QuickPanel
    {
        bool? on, wifi, bt; bool busy; StackPanel radios;
        public AirplanePanel() : base("Uçak modu", true, "Uçak modu ayarları…", "ms-settings:network-airplanemode")
        {
            body.Children.Add(Note("Uçak modu açıkken Wi-Fi, Bluetooth ve mobil bağlantı gibi kablosuz iletişimler durur."));
            radios = new StackPanel(); body.Children.Add(radios);
            radios.Children.Add(Head("Kablosuz aygıtlar"));
            radios.Children.Add(SwitchRow(0xE701, "Wi-Fi", null, () => wifi, v => SetRadio(RadioKind.WiFi, v)));
            radios.Children.Add(SwitchRow(0xE702, "Bluetooth", null, () => bt, v => SetRadio(RadioKind.Bluetooth, v)));
        }
        protected override void Prepare() { SetStatus(null, null, null); SetHeader(on); Refresh(); AfterAnim(Load); }
        public override void Tick() { if (!busy) Load(); }
        public override void Preload() { if (!busy) Load(); }
        void Load()
        {
            busy = true;
            Quick.Bg(() => new object[] { Airplane.Get(), Quick.RadioOn(RadioKind.WiFi), Quick.RadioOn(RadioKind.Bluetooth) }, res =>
            {
                busy = false; var r = res as object[]; if (r == null) return;
                on = r[0] as bool?; wifi = r[1] as bool?; bt = r[2] as bool?;
                SetHeader(on); Refresh();
            });
        }
        void SetRadio(RadioKind k, bool v)
        {
            if (busy) return; busy = true;
            Quick.Bg(() => Quick.SetRadio(k, v), r => { busy = false; if (!(r is bool) || !(bool)r) SetStatus("Bu aygıt buradan açılıp kapatılamadı.", null, null); Load(); Quick.Refresh(); });
        }
        protected override void OnToggle()
        {
            if (busy) return;
            bool want = on != true; busy = true;
            Quick.Bg(() => Airplane.Set(want), r =>
            {
                busy = false;
                if (!(r is bool) || !(bool)r) SetStatus("Uçak modu buradan değiştirilemedi.", "Windows ayarlarını aç", "ms-settings:network-airplanemode");
                Load(); Quick.Refresh();
            });
        }
    }

    // ===================================================================== GECE ISIGI
    public class NightLightPanel : QuickPanel
    {
        public NightLightPanel() : base("Gece ışığı", true, "Gece ışığı ayarları…", "ms-settings:nightlight")
        {
            body.Children.Add(Note("Ekran daha sıcak renkler göstererek gece uyumana yardımcı olur. Renk sıcaklığını ve zamanlamayı Windows ayarlarından değiştirebilirsin."));
            refreshers.Add(() => SetHeader(NightLight.Get() ?? false));
        }
        protected override void OnToggle()
        {
            if (!NightLight.CanSet()) { SetStatus("Gece ışığını ilk kez Windows ayarlarından aç; sonra buradan açıp kapatabilirsin.", "Windows ayarlarını aç", "ms-settings:nightlight"); return; }
            bool want = NightLight.Get() != true;
            if (!NightLight.Set(want)) SetStatus("Gece ışığı buradan değiştirilemedi.", "Windows ayarlarını aç", "ms-settings:nightlight");
            Refresh(); RefreshSoon();
        }
    }

    // ===================================================================== ODAKLANMA
    // Windows'un odaklanma oturumu (Saat uygulamasi / bildirim merkezi). Durum FocusSessionManager ile okunur; baslatma
    // ve bitirme bu arayuzde yalnizca Microsoft'un izin verdigi uygulamalara acik (Limited Access Feature), bu yuzden
    // Windows'un kendi dugmesine (bildirim merkezi: Win + N) ya da Saat uygulamasina yonlendirilir.
    public static class Focus
    {
        static readonly string FontDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"SystemResources\Windows.UI.SettingsAppThreshold\SystemSettings\Assets\Fonts");
        public static readonly FontFamily Font = LoadFont();
        // Ayarlar'daki odaklanma simgesi (kesikli daire icinde saat); yazi tipi yoksa Segoe Fluent'ten saat simgesi
        public static readonly int GlyphCode = Font != null ? 0xE5C4 : 0xE823;
        static FontFamily LoadFont()
        {
            try
            {
                if (!System.IO.File.Exists(System.IO.Path.Combine(FontDir, "SettingsIcons.ttf"))) return null;
                return new FontFamily(new Uri(FontDir + "\\"), "./#Settings Fluent Icons");
            }
            catch { return null; }
        }
        // ---- odaklanmayi / rahatsiz etmeyini dogrudan acip kapatma
        // Windows bunun icin uygulamalara arayuz vermiyor (FocusSessionManager sinirli erisim). Bildirim merkezi
        // (Win+N) acilir, dugmesine erisilebilirlik arayuzuyle (UI Automation, fare kullanmadan) basilir, merkez kapatilir.
        // Dugme kimlikleri: DoNotDisturbButton (ac / kapa), StartButton (odaklanmayi baslat), StopButton (oturumu bitir).
        // Gizli calisma: merkez acilmadan once penceresi tamamen saydam yapilir (WS_EX_LAYERED, alfa 0), dugmeye basilip
        // kapatildiktan sonra eski haline getirilir. Pencere kapaliyken de durur; EnumWindows onu listelemedigi icin
        // FindWindowEx ile aranir, bulunamazsa ilk seferde gorunur acilir ve tutamac saklanir.
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        const int GWL_EXSTYLE = -20, WS_EX_LAYERED = 0x80000;
        static bool centerBusy; static IntPtr centerHwnd;
        public static bool Busy { get { return centerBusy; } }
        static bool IsShellCore(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            var c = new System.Text.StringBuilder(128); GetClassName(h, c, 128);
            if (c.ToString() != "Windows.UI.Core.CoreWindow") return false;
            uint pid; GetWindowThreadProcessId(h, out pid);
            try { return System.Diagnostics.Process.GetProcessById((int)pid).ProcessName.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
        // acik bildirim merkezi (on planda), yoksa Zero
        static IntPtr CenterWindow()
        {
            var h = GetForegroundWindow();
            if (!IsShellCore(h)) return IntPtr.Zero;
            if (centerHwnd == IntPtr.Zero || !IsWindow(centerHwnd)) centerHwnd = h;
            return h;
        }
        // kapaliyken de bildirim merkezi penceresi (saydam yapmak icin)
        static IntPtr FindCenter()
        {
            if (centerHwnd != IntPtr.Zero && IsWindow(centerHwnd)) return centerHwnd;
            centerHwnd = IntPtr.Zero;
            IntPtr h = IntPtr.Zero;
            for (int i = 0; i < 200; i++)
            {
                h = FindWindowEx(IntPtr.Zero, h, "Windows.UI.Core.CoreWindow", null);
                if (h == IntPtr.Zero) break;
                var t = new System.Text.StringBuilder(128); GetWindowText(h, t, 128);
                string s = t.ToString();
                if ((s.IndexOf("Notification", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Bildirim", StringComparison.OrdinalIgnoreCase) >= 0) && IsShellCore(h))
                    return centerHwnd = h;
            }
            return IntPtr.Zero;
        }
        // Kovan ya da merkez yarida kalirsa (cokme) merkez saydam kalmasin: acilista ve her islemden sonra
        public static void RepairCenter()
        {
            try
            {
                var h = FindCenter(); if (h == IntPtr.Zero) return;
                int ex = GetWindowLong(h, GWL_EXSTYLE);
                if ((ex & WS_EX_LAYERED) != 0) { SetLayeredWindowAttributes(h, 0, 255, 2); SetWindowLong(h, GWL_EXSTYLE, ex & ~WS_EX_LAYERED); Log.Write("Bildirim merkezi saydamligi geri alindi"); }
            }
            catch { }
        }
        // ids: denenecek dugmeler (ilk bulunana basilir). done(true): basildi. Arka planda calisir.
        public static void CenterPress(string[] ids, Action<bool> done)
        {
            if (centerBusy) return;
            centerBusy = true;
            Quick.Bg(() =>
            {
                IntPtr h = IntPtr.Zero, ghost = IntPtr.Zero; bool opened = false; int ex0 = 0;
                try
                {
                    h = CenterWindow();
                    if (h == IntPtr.Zero)
                    {
                        // kullanici acmamis: gizli ac
                        var g = FindCenter();
                        if (g != IntPtr.Zero)
                        {
                            ex0 = GetWindowLong(g, GWL_EXSTYLE);
                            if ((ex0 & WS_EX_LAYERED) == 0 && SetWindowLong(g, GWL_EXSTYLE, ex0 | WS_EX_LAYERED) != 0 && SetLayeredWindowAttributes(g, 0, 0, 2)) ghost = g;
                        }
                        Quick.Press(Quick.VK_LWIN, 0x4E); opened = true;
                    }
                    for (int i = 0; i < 50 && h == IntPtr.Zero; i++) { System.Threading.Thread.Sleep(40); h = CenterWindow(); }
                    if (h == IntPtr.Zero) { Log.Write("Bildirim merkezi acilmadi"); return false; }
                    var root = System.Windows.Automation.AutomationElement.FromHandle(h);
                    System.Windows.Automation.AutomationElement el = null;
                    for (int t = 0; t < 10 && el == null; t++)
                    {
                        foreach (var id in ids)
                        {
                            el = root.FindFirst(System.Windows.Automation.TreeScope.Descendants,
                                new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, id));
                            if (el != null) break;
                        }
                        if (el == null) System.Threading.Thread.Sleep(60);
                    }
                    if (el == null) { Log.Write("Bildirim merkezinde dugme yok: " + string.Join(", ", ids)); return false; }
                    object p;
                    if (el.TryGetCurrentPattern(System.Windows.Automation.TogglePattern.Pattern, out p)) ((System.Windows.Automation.TogglePattern)p).Toggle();
                    else if (el.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern, out p)) ((System.Windows.Automation.InvokePattern)p).Invoke();
                    else return false;
                    System.Threading.Thread.Sleep(ghost != IntPtr.Zero ? 120 : 250);
                    return true;
                }
                catch (Exception ex) { Log.Write("Bildirim merkezi dugmesi: " + ex.Message); return false; }
                finally
                {
                    // yalnizca bizim actigimizi kapat; kapanma animasyonu bitene kadar saydam kalsin
                    if (opened && h != IntPtr.Zero && CenterWindow() == h) Quick.Press(Quick.VK_ESCAPE);
                    if (ghost != IntPtr.Zero)
                    {
                        for (int i = 0; i < 20 && GetForegroundWindow() == ghost; i++) System.Threading.Thread.Sleep(30);
                        System.Threading.Thread.Sleep(450);
                        try { SetLayeredWindowAttributes(ghost, 0, 255, 2); SetWindowLong(ghost, GWL_EXSTYLE, ex0); } catch { }
                    }
                }
            }, r => { centerBusy = false; Quick.Refresh(); if (done != null) done(r is bool && (bool)r); });
        }
        // odaklanma oturumunu baslat (kapaliysa) ya da bitir (aciksa)
        public static void ToggleSession(Action<bool> done) { CenterPress(Active() == true ? new[] { "StopButton" } : new[] { "StartButton" }, done); }
        public static void ToggleDnd(Action<bool> done) { CenterPress(new[] { "DoNotDisturbButton" }, done); }

        // Arayuz calisma aninda aranir (derleme Windows 10'da da bozulmasin: oradaki Windows.UI.winmd'de bu tur yok)
        static bool unsupported; static int fails; static object mgr; static System.Reflection.PropertyInfo activeProp;
        // true: oturum acik, false: kapali, null: okunamadi (Windows 10 ya da eski Windows 11)
        public static bool? Active()
        {
            if (unsupported) return null;
            try
            {
                if (mgr == null)
                {
                    var t = Type.GetType("Windows.UI.Shell.FocusSessionManager, Windows.UI, ContentType=WindowsRuntime");
                    if (t == null) { unsupported = true; return null; }
                    var sup = t.GetProperty("IsSupported", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (sup == null || !(bool)sup.GetValue(null, null)) { unsupported = true; return null; }
                    mgr = t.GetMethod("GetDefault", Type.EmptyTypes).Invoke(null, null);
                    activeProp = t.GetProperty("IsFocusActive");
                    if (mgr == null || activeProp == null) { unsupported = true; return null; }
                }
                return (bool)activeProp.GetValue(mgr, null);
            }
            catch (Exception ex) { mgr = null; if (++fails >= 3) unsupported = true; Log.Write("Odaklanma: " + ex.Message); return null; }
        }

        // Rahatsiz etmeyin (ya da odaklanma) acik mi: bildirim modu Unrestricted degilse bildirimler susturulmustur
        static bool dndUnsupported; static int dndFails; static object toastMgr; static System.Reflection.PropertyInfo modeProp;
        public static bool? Dnd()
        {
            if (dndUnsupported) return null;
            try
            {
                if (toastMgr == null)
                {
                    var t = Type.GetType("Windows.UI.Notifications.ToastNotificationManager, Windows.UI, ContentType=WindowsRuntime");
                    var gd = t == null ? null : t.GetMethod("GetDefault", Type.EmptyTypes);
                    if (gd == null) { dndUnsupported = true; return null; }
                    toastMgr = gd.Invoke(null, null);
                    modeProp = toastMgr == null ? null : toastMgr.GetType().GetProperty("NotificationMode");
                    if (toastMgr == null || modeProp == null) { dndUnsupported = true; return null; }
                }
                return Convert.ToInt32(modeProp.GetValue(toastMgr, null)) != 0;   // 0: Unrestricted
            }
            catch (Exception ex) { toastMgr = null; if (++dndFails >= 3) dndUnsupported = true; Log.Write("Bildirim modu: " + ex.Message); return null; }
        }
    }

    public class FocusPanel : QuickPanel
    {
        TextBlock state;
        public FocusPanel() : base("Odaklanma", false, "Bildirim ayarları…", "ms-settings:notifications")
        {
            body.Children.Add(Note("Odaklanma oturumu süresince bildirimler susturulur ve görev çubuğundaki rozetler gizlenir."));
            state = Text("", 13, "#FFFFFFFF", FontWeights.SemiBold); state.Margin = new Thickness(4, 0, 4, 8);
            body.Children.Add(state);
            body.Children.Add(Row(0xE7E7, "Odaklanmayı başlat ya da bitir", Lang.L("Windows bildirim merkezi üzerinden"), false, () => Focus.ToggleSession(ok => { if (!ok) SetStatus("Windows bildirim merkezindeki düğmeye basılamadı.", null, null); Refresh(); if (Win.IsVisible && !Win.Activate()) Win.Hide(); })));
            body.Children.Add(Row(0xE823, "Saat uygulamasında odaklanma", Lang.L("Süre, molalar ve günlük hedef"), false, () => { Win.Hide(); Open("ms-clock:"); }));
            refreshers.Add(() =>
            {
                var on = Focus.Active();
                state.Text = Lang.L(on == null ? "Odaklanma durumu okunamadı" : on.Value ? "Odaklanma oturumu açık" : "Odaklanma oturumu kapalı");
                state.Foreground = on == true ? Ui.Brush(Ui.AccentText()) : Ui.TBrush("#FFFFFFFF");
            });
        }
    }

    // ===================================================================== BILDIRIMLER
    // Windows'un bildirim merkezindeki bildirimler (UserNotificationListener): uygulama, baslik, metin, zaman. Tek tek
    // (X) ya da hepsi birden silinebilir. Okuma arka planda; panel acikken 3 sn'de bir yenilenir.
    public class NotificationsPanel : QuickPanel
    {
        class Item { public uint Id; public string App, Title, Body; public DateTimeOffset At; }
        class Snapshot { public bool Denied; public List<Item> Items = new List<Item>(); }

        readonly StackPanel list; readonly ScrollViewer scroll; readonly Border clearBtn; readonly TextBlock dnd;
        string key = null; DateTime loadAt = DateTime.MinValue; bool loading;

        public NotificationsPanel() : base("Bildirimler", false, "Bildirim ayarları…", "ms-settings:notifications")
        {
            var top = Cols("*", "Auto"); top.Margin = new Thickness(0, 0, 0, 4);
            dnd = Text("", 12, "#AAFFFFFF"); dnd.Margin = new Thickness(4, 0, 4, 0); dnd.VerticalAlignment = VerticalAlignment.Center; dnd.TextWrapping = TextWrapping.Wrap;
            top.Children.Add(dnd);
            clearBtn = Button("Tümünü temizle", false, ClearAll); clearBtn.Visibility = Visibility.Collapsed; Grid.SetColumn(clearBtn, 1);
            top.Children.Add(clearBtn);
            body.Children.Add(top);
            list = new StackPanel();
            scroll = new ScrollViewer { Content = list, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            body.Children.Add(scroll);
            // odaklanma ve rahatsiz etmeyin (Windows bildirim merkezindeki gibi): dogrudan acilir / kapanir
            // (Focus.CenterPress: bildirim merkezi bir an acilip dugmesine basilir)
            var focusBox = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            body.Children.Add(focusBox);
            int focusSt = -2;
            Action<bool> after = ok => { focusSt = -2; if (!ok) SetStatus("Windows bildirim merkezindeki düğmeye basılamadı.", null, null); Refresh(); if (Win.IsVisible && !Win.Activate()) Win.Hide(); };
            body.Children.Add(SwitchRow(0xE7ED, "Rahatsız etmeyin", null, () => Focus.Dnd(), v => { if ((Focus.Dnd() == true) != v) Focus.ToggleDnd(after); }));
            body.Children.Add(Row(0xE823, "Saat uygulamasında odaklanma", Lang.L("Süre, molalar ve günlük hedef"), false, () => { Win.Hide(); Open("ms-clock:"); }));
            body.Children.Add(Row(0xEA8F, "Bildirim merkezini aç", Lang.L("Windows bildirim merkezi") + " · Win + N", false, () => { Win.Hide(); Quick.Press(Quick.VK_LWIN, 0x4E); }));
            refreshers.Add(() =>
            {
                var fa = Focus.Active(); int fs = fa == null ? -1 : fa.Value ? 1 : 0;
                if (fs != focusSt)
                {
                    focusSt = fs; focusBox.Children.Clear();
                    string sub = Lang.L(fs == 1 ? "Açık · bitirmek için tıklayın" : fs == 0 ? "Kapalı · başlatmak için tıklayın" : "Durum okunamadı");
                    focusBox.Children.Add(Row(Quick.NotifFocusGlyph, "Odaklanma", sub, fs == 1, () => Focus.ToggleSession(after)));
                }
                var d = Focus.Dnd();
                dnd.Text = Lang.L(d == true ? "Rahatsız etmeyin açık: bildirimler susturuluyor" : "Bildirimler açık");
                dnd.Foreground = d == true ? Ui.Brush(Ui.AccentText()) : Ui.TBrush("#AAFFFFFF");
                if ((DateTime.Now - loadAt).TotalMilliseconds > 3000) Load();
            });
        }
        protected override void Prepare() { SetStatus(null, null, null); loadAt = DateTime.MinValue; Refresh(); }

        static Windows.UI.Notifications.Management.UserNotificationListener Listener { get { return Windows.UI.Notifications.Management.UserNotificationListener.Current; } }

        void Load()
        {
            if (loading) return;
            loading = true; loadAt = DateTime.Now;
            Quick.Bg(() =>
            {
                var snap = new Snapshot();
                var l = Listener;
                if (l.GetAccessStatus() != Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed) { snap.Denied = true; return snap; }
                var all = Quick.Await(l.GetNotificationsAsync(Windows.UI.Notifications.NotificationKinds.Toast), 4000);
                if (all == null) return snap;
                foreach (var u in all)
                {
                    try
                    {
                        var it = new Item { Id = u.Id, At = u.CreationTime, App = "", Title = "", Body = "" };
                        try { it.App = u.AppInfo.DisplayInfo.DisplayName; } catch { }
                        var v = u.Notification.Visual;
                        var b = v.GetBinding(Windows.UI.Notifications.KnownNotificationBindings.ToastGeneric);
                        if (b == null && v.Bindings.Count > 0) b = v.Bindings[0];
                        if (b != null)
                        {
                            var tx = b.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
                            if (tx.Count > 0) it.Title = tx[0];
                            if (tx.Count > 1) it.Body = string.Join("\n", tx.Skip(1));
                        }
                        snap.Items.Add(it);
                    }
                    catch { }
                }
                snap.Items = snap.Items.OrderByDescending(i => i.At).ToList();
                return snap;
            }, res =>
            {
                loading = false;
                var ex = res as Exception; if (ex != null) { Log.Write("Bildirimler: " + ex.Message); SetStatus("Bildirimler okunamadı.", "Bildirim merkezini aç", "ms-actioncenter:"); return; }
                Render(res as Snapshot);
            });
        }

        void Render(Snapshot s)
        {
            if (s == null) return;
            if (s.Denied)
            {
                SetStatus("Kovan'ın bildirimleri okumasına izin verilmemiş.", "Gizlilik ayarlarını aç", "ms-settings:privacy-notifications");
                list.Children.Clear(); key = null; clearBtn.Visibility = Visibility.Collapsed; return;
            }
            SetStatus(null, null, null);
            string k = string.Join(",", s.Items.Select(i => i.Id.ToString())) + "|" + DateTime.Now.ToString("HH:mm");
            if (k == key) return;   // degismediyse yeniden cizme (zamanlar dakikada bir yenilenir)
            key = k;
            list.Children.Clear();
            clearBtn.Visibility = s.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (s.Items.Count == 0) { list.Children.Add(Note("Yeni bildirim yok.")); return; }
            foreach (var it in s.Items.Take(30)) list.Children.Add(Card(it));
        }

        Border Card(Item it)
        {
            var card = new Border { Padding = new Thickness(10, 7, 8, 8), Margin = new Thickness(0, 0, 0, 6), CornerRadius = new CornerRadius(9), Background = Ui.TBrush("#14FFFFFF"), Tag = (uint?)it.Id };
            var g = new Grid();
            var sp = new StackPanel();
            var head = Cols("*", "Auto");
            var app = Text(string.IsNullOrEmpty(it.App) ? Lang.L("Uygulama") : it.App, 11, "#99FFFFFF", FontWeights.SemiBold); app.TextTrimming = TextTrimming.CharacterEllipsis;
            head.Children.Add(app);
            var when = Text(When(it.At), 11, "#77FFFFFF"); when.Margin = new Thickness(8, 0, 22, 0); Grid.SetColumn(when, 1);
            head.Children.Add(when);
            sp.Children.Add(head);
            if (!string.IsNullOrEmpty(it.Title)) { var t = Text(it.Title, 13, "#FFFFFFFF", FontWeights.SemiBold); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(t); }
            if (!string.IsNullOrEmpty(it.Body)) { var b = Text(it.Body, 12, "#CCFFFFFF"); b.TextWrapping = TextWrapping.Wrap; b.MaxHeight = 50; b.TextTrimming = TextTrimming.CharacterEllipsis; b.Margin = new Thickness(0, 2, 0, 0); sp.Children.Add(b); }
            g.Children.Add(sp);
            // X: bu bildirimi sil (uzerine gelince gorunur)
            var x = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Ui.TBrush("#33FFFFFF"), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden, ToolTip = Lang.L("Bu bildirimi sil") };
            x.Child = Glyph(0xE711, 8);
            uint id = it.Id;
            x.MouseLeftButtonUp += (s, e) => { e.Handled = true; Remove(id, card); };
            g.Children.Add(x);
            card.MouseEnter += delegate { x.Visibility = Visibility.Visible; card.Background = Ui.TBrush("#22FFFFFF"); };
            card.MouseLeave += delegate { x.Visibility = Visibility.Hidden; card.Background = Ui.TBrush("#14FFFFFF"); };
            card.Child = g;
            return card;
        }

        static string When(DateTimeOffset at)
        {
            var d = DateTime.Now - at.LocalDateTime;
            if (d.TotalMinutes < 1) return Lang.L("şimdi");
            if (d.TotalHours < 1) return string.Format(Lang.L("{0} dk"), (int)d.TotalMinutes);
            if (at.LocalDateTime.Date == DateTime.Today) return at.LocalDateTime.ToString("HH:mm", Lang.Culture);
            return at.LocalDateTime.ToString("d MMM HH:mm", Lang.Culture);
        }

        void Remove(uint id, Border card)
        {
            try { Listener.RemoveNotification(id); } catch (Exception ex) { Log.Write("Bildirim silme: " + ex.Message); }
            list.Children.Remove(card); key = null;
            if (list.Children.Count == 0) { clearBtn.Visibility = Visibility.Collapsed; list.Children.Add(Note("Yeni bildirim yok.")); }
            loadAt = DateTime.Now;   // hemen yeniden okuma: Windows silmeyi bir an sonra uygular
        }

        void ClearAll()
        {
            // ClearNotifications bazi bildirimlerde "Element not found" verip hicbirini silmiyor: tek tek silinir
            var ids = new List<uint>();
            foreach (var c in list.Children.OfType<Border>()) { var id = c.Tag as uint?; if (id.HasValue) ids.Add(id.Value); }
            int fail = 0;
            foreach (var id in ids) try { Listener.RemoveNotification(id); } catch { fail++; }
            if (ids.Count == 0 || fail > 0) try { Listener.ClearNotifications(); } catch (Exception ex) { Log.Write("Bildirimleri temizleme: " + ex.Message); }
            list.Children.Clear(); key = null; clearBtn.Visibility = Visibility.Collapsed;
            list.Children.Add(Note("Yeni bildirim yok."));
            loadAt = DateTime.Now;
        }
    }

    // ===================================================================== ERISILEBILIRLIK
    public class AccessPanel : QuickPanel
    {
        [StructLayout(LayoutKind.Sequential)] struct STICKYKEYS { public uint cbSize, dwFlags; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint a, uint b, ref STICKYKEYS p, uint c);

        public AccessPanel() : base("Erişilebilirlik", false, "Erişilebilirlik ayarları…", "ms-settings:easeofaccess")
        {
            body.Children.Add(SwitchRow(0xE71E, "Büyüteç", "Win + Artı", () => Quick.Running("Magnify"), v =>
            {
                if (v) Start("magnify.exe"); else Quick.Press(Quick.VK_LWIN, Quick.VK_ESCAPE);
                RefreshSoon();
            }));
            body.Children.Add(SwitchRow(0xE7F3, "Ekran okuyucu", "Ctrl + Win + Enter", () => Quick.Running("Narrator"), v =>
            {
                Quick.Press(Quick.VK_CONTROL, Quick.VK_LWIN, Quick.VK_RETURN);
                RefreshSoon();
            }));
            body.Children.Add(SwitchRow(0xE790, "Renk filtreleri", "Ctrl + Win + C", ColorFilter, v =>
            {
                if (!ColorHotkey()) { Win.Hide(); Open("ms-settings:easeofaccess-colorfilter"); return; }
                Quick.Press(Quick.VK_CONTROL, Quick.VK_LWIN, 0x43);
                RefreshSoon();
            }));
            body.Children.Add(SwitchRow(0xE765, "Ekran klavyesi", null, () => Quick.Running("osk"), v =>
            {
                if (v) Start("osk.exe"); else foreach (var p in Process.GetProcessesByName("osk")) try { p.CloseMainWindow(); } catch { }
                RefreshSoon();
            }));
            body.Children.Add(SwitchRow(0xE92E, "Yapışkan tuşlar", "Shift tuşuna 5 kez bas", Sticky, v => { SetSticky(v); Refresh(); }));
        }
        static void Start(string exe) { try { Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, exe)) { UseShellExecute = true }); } catch (Exception ex) { Log.Write("Erisilebilirlik: " + ex.Message); } }
        static int Reg(string name)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\ColorFiltering")) { if (k == null) return 0; var v = k.GetValue(name); return v is int ? (int)v : 0; } }
            catch { return 0; }
        }
        static bool? ColorFilter() { return Reg("Active") == 1; }
        static bool ColorHotkey() { return Reg("HotkeyEnabled") == 1; }
        static bool? Sticky()
        {
            var s = new STICKYKEYS { cbSize = 8 };
            if (!SystemParametersInfo(0x003A, 8, ref s, 0)) return null;
            return (s.dwFlags & 1) != 0;
        }
        static void SetSticky(bool on)
        {
            var s = new STICKYKEYS { cbSize = 8 };
            if (!SystemParametersInfo(0x003A, 8, ref s, 0)) return;
            s.dwFlags = on ? (s.dwFlags | 1u) : (s.dwFlags & ~1u);
            SystemParametersInfo(0x003B, 8, ref s, 3);
        }
    }

    // ===================================================================== CANLI ALTYAZI
    public class CaptionsPanel : QuickPanel
    {
        public CaptionsPanel() : base("Canlı altyazı", true, "Altyazı ayarları…", "ms-settings:easeofaccess-closedcaptioning")
        {
            body.Children.Add(Note("Bilgisayarda çalan konuşmalar ve mikrofonla konuşulanlar ekranın üstünde yazıya dökülür. Kısayol: Ctrl + Win + L"));
            refreshers.Add(() => SetHeader(Quick.Running("LiveCaptions")));
        }
        protected override void OnToggle()
        {
            if (Quick.Running("LiveCaptions"))
            {
                bool closed = false;
                foreach (var p in Process.GetProcessesByName("LiveCaptions")) try { closed |= p.CloseMainWindow(); } catch { }
                if (!closed) Quick.Press(Quick.VK_CONTROL, Quick.VK_LWIN, 0x4C);
            }
            else
            {
                string exe = System.IO.Path.Combine(Environment.SystemDirectory, "LiveCaptions.exe");
                if (!File.Exists(exe)) { SetStatus("Canlı altyazı bu Windows sürümünde yok.", null, null); return; }
                try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); } catch (Exception ex) { SetStatus("Canlı altyazı başlatılamadı.", null, null); Log.Write("Canli altyazi: " + ex.Message); }
            }
            RefreshSoon();
        }
    }

    // ===================================================================== MOBIL ETKIN NOKTA
    public class HotspotPanel : QuickPanel
    {
        Hotspot.Info info; bool busy, showPass; StackPanel details;
        public HotspotPanel() : base("Mobil etkin nokta", true, "Mobil etkin nokta ayarları…", "ms-settings:network-mobilehotspot")
        {
            body.Children.Add(Note("Bilgisayarının internet bağlantısını Wi-Fi üzerinden telefon ve diğer cihazlarla paylaş."));
            details = new StackPanel(); body.Children.Add(details);
        }
        protected override void Prepare() { SetStatus(null, null, null); SetHeader(info == null ? (bool?)null : info.On); Render(); AfterAnim(Load); }
        public override void Tick() { if (!busy) Load(); }
        public override void Preload() { if (!busy) Load(); }
        void Load()
        {
            busy = true;
            Quick.Bg(() => Hotspot.Read(), r => { busy = false; info = r as Hotspot.Info; Render(); });
        }
        void Render()
        {
            details.Children.Clear();
            if (info == null) { SetHeader(null); return; }
            SetHeader(info.Ok ? (bool?)info.On : null);
            if (!info.Ok) { SetStatus(info.Error, "Windows ayarlarını aç", "ms-settings:network-mobilehotspot"); return; }
            details.Children.Add(Row(0xE701, info.Ssid, Lang.L("Ağ adı"), info.On, null));
            var eye = new TextBlock { FontFamily = Ui.IconFont, Text = char.ConvertFromUtf32(showPass ? 0xED1A : 0xE7B3), FontSize = 13, Foreground = Ui.TBrush("#99FFFFFF"), Cursor = Cursors.Hand, Padding = new Thickness(6), Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, ToolTip = Lang.L("Şifreyi göster") };
            eye.MouseLeftButtonUp += (s, e) => { e.Handled = true; showPass = !showPass; Render(); };
            string pw = showPass ? info.Pass : new string('•', Math.Max(8, Math.Min(12, info.Pass.Length)));
            details.Children.Add(Row(0xE72E, pw, Lang.L("Şifre"), false, null, eye));
            if (info.On) details.Children.Add(Row(0xE8EA, Lang.L("Bağlı cihaz") + ": " + info.Clients + (info.Max > 0 ? " / " + info.Max : ""), null, false, null));
        }
        protected override void OnToggle()
        {
            if (busy || info == null || !info.Ok) return;
            bool want = !info.On; busy = true;
            SetStatus(want ? "Açılıyor…" : "Kapatılıyor…", null, null);
            Quick.Bg(() => Hotspot.Set(want), r =>
            {
                busy = false;
                var err = r as string;
                if (err != null) SetStatus(err, "Windows ayarlarını aç", "ms-settings:network-mobilehotspot"); else SetStatus(null, null, null);
                Load(); Quick.Refresh();
            });
        }
    }

    // ===================================================================== YAKINDAKI PAYLASIM
    public class NearbyPanel : QuickPanel
    {
        StackPanel opts;
        public NearbyPanel() : base("Yakındaki paylaşım", false, "Yakındaki paylaşım ayarları…", "ms-settings:crossdevice")
        {
            body.Children.Add(Note("Yakındaki Windows bilgisayarlarla Bluetooth ve Wi-Fi üzerinden dosya ve bağlantı paylaş. Paylaşmak için bir dosyaya sağ tıkla → Paylaş."));
            opts = new StackPanel(); body.Children.Add(opts);
            refreshers.Add(Render);
        }
        void Render()
        {
            opts.Children.Clear();
            int cur = Nearby.Get();
            string[] names = { "Kapalı", "Yalnızca cihazlarım", "Yakındaki herkes" };
            string[] subs = { "Paylaşım alınmaz ve gönderilmez", "Aynı hesaptaki cihazlarınla", "Yakındaki tüm cihazlarla" };
            int[] gl = { 0xE711, 0xE77B, 0xE716 };
            for (int i = 0; i < 3; i++)
            {
                int m = i;
                opts.Children.Add(Row(gl[i], names[i], Lang.L(subs[i]), cur == i, () => { if (!Nearby.Set(m)) SetStatus("Ayar değiştirilemedi.", "Windows ayarlarını aç", "ms-settings:crossdevice"); Render(); Quick.Refresh(); }));
            }
        }
    }

    // ===================================================================== YAYINLA (kablosuz ekrana baglan)
    public class CastPanel : QuickPanel
    {
        public CastPanel() : base("Yayınla", false, "Ekran ayarları…", "ms-settings:display")
        {
            body.Children.Add(Note("Ekranını kablosuz bir ekrana, televizyona ya da Miracast destekli bir cihaza yansıt."));
            body.Children.Add(Row(0xEC15, "Kablosuz ekran ara", "Win + K", false, () => { Win.Hide(); Quick.Press(Quick.VK_LWIN, 0x4B); }));
            body.Children.Add(Row(0xE7F4, "Kablosuz ekran ekle", Lang.L("Windows ayarları"), false, () => { Win.Hide(); Open("ms-settings:connecteddevices"); }));
        }
    }

    // ===================================================================== YANSIT (ekran modu)
    public class ProjectPanel : QuickPanel
    {
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPath, out uint numMode);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPath, byte[] paths, ref uint numMode, byte[] modes, out int topology);
        StackPanel opts;
        public ProjectPanel() : base("Yansıt", false, "Ekran ayarları…", "ms-settings:display")
        {
            opts = new StackPanel(); body.Children.Add(opts);
            refreshers.Add(Render);
        }
        // 1: yalnizca bilgisayar, 2: cogalt, 4: genislet, 8: yalnizca ikinci ekran (0: okunamadi)
        static int Topology()
        {
            try
            {
                uint np, nm;
                if (GetDisplayConfigBufferSizes(4, out np, out nm) != 0) return 0;
                var p = new byte[Math.Max(1, np) * 72]; var m = new byte[Math.Max(1, nm) * 64]; int t;
                return QueryDisplayConfig(4, ref np, p, ref nm, m, out t) == 0 ? t : 0;
            }
            catch { return 0; }
        }
        void Render()
        {
            opts.Children.Clear();
            int cur = Topology(); int screens = System.Windows.Forms.Screen.AllScreens.Length;
            string[] names = { "Yalnızca bilgisayar ekranı", "Çoğalt", "Genişlet", "Yalnızca ikinci ekran" };
            string[] args = { "/internal", "/clone", "/extend", "/external" };
            int[] tops = { 1, 2, 4, 8 };
            int[] gl = { 0xE7F4, 0xE8C8, 0xEBC6, 0xE7F8 };
            for (int i = 0; i < 4; i++)
            {
                string a = args[i];
                opts.Children.Add(Row(gl[i], names[i], null, cur == tops[i], () =>
                {
                    try { Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "DisplaySwitch.exe"), a) { UseShellExecute = false, CreateNoWindow = true }); }
                    catch (Exception ex) { Log.Write("Yansit: " + ex.Message); }
                    Win.Hide();
                }));
            }
            if (screens < 2 && cur != 2) opts.Children.Add(Note("Şu an tek ekran bağlı. Diğer seçenekler ikinci bir ekran bağlanınca çalışır."));
        }
    }
}
