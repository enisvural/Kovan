// Calan medya (Windows'un medya oturumlari: Spotify, tarayicilar, Medya Oynatici...).
// PowerShell surumunde bu sorgular arayuz is parcaciginda bekliyordu; burada arka plandaki bir is parcaciginda yapilir,
// sonuc arayuze hazir bir "anlik goruntu" (MediaInfo) olarak verilir. Arayuz hic beklemez.
#pragma warning disable 4014   // medya dugmeleri bilerek beklenmez (sonuc bir sonraki sorguda gorunur)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Kovan
{
    public class MediaInfo
    {
        public bool Has, Playing;
        public string Title = "", Artist = "", Key = "";
        public byte[] Art;
        public List<string> Ids = new List<string>(), Names = new List<string>();
        public int Sel = -1;
        // zaman cizelgesi: Pos saniye (PosAt aninda), Dur toplam sure; CanSeek: kaynak konum degistirmeye izin veriyor
        public double Pos, Dur; public DateTime PosAt = DateTime.Now; public bool CanSeek;
        public MediaInfo Clone() { return (MediaInfo)MemberwiseClone(); }
        // su anki konum (calarken son okumadan bu yana gecen sure eklenir)
        public double PosNow()
        {
            if (Dur <= 0) return 0;
            double p = Pos + (Playing ? (DateTime.Now - PosAt).TotalSeconds : 0);
            return Math.Max(0, Math.Min(Dur, p));
        }
    }

    public static class Media
    {
        static GlobalSystemMediaTransportControlsSessionManager mgr;
        static GlobalSystemMediaTransportControlsSession cur;
        static Dictionary<string, bool> srcPlaying;
        static readonly HashSet<string> hooked = new HashSet<string>(); static volatile bool rehook;
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static Timer refreshTimer;
        static Dispatcher ui;
        static int errors;

        public static volatile MediaInfo Cur = new MediaInfo();
        public static volatile string PinId;   // kullanicinin sectigi kaynak (uygulama)
        public static bool Ok { get { return mgr != null; } }
        public static event Action Changed;     // arayuz is parcaciginda cagrilir

        static T Await<T>(IAsyncOperation<T> op, int ms)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (op.Status == AsyncStatus.Started && sw.ElapsedMilliseconds < ms) Thread.Sleep(3);
            return op.Status == AsyncStatus.Completed ? op.GetResults() : default(T);
        }

        public static void Start(Dispatcher d)
        {
            ui = d;
            var t = new Thread(Loop) { IsBackground = true, Name = "Kovan medya" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        // test (--shot): ilk sorguyu bekle
        public static void InitSync(int ms)
        {
            var t = new Thread(() => { try { Init(); Poll(); } catch (Exception ex) { Log.Write("Medya: " + ex.Message); } }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.MTA); t.Start(); t.Join(ms);
        }

        static void Init()
        {
            if (mgr != null) return;
            mgr = Await(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 8000);
            if (mgr == null) { Log.Write("Medya baslatilamadi"); return; }
            try { mgr.SessionsChanged += (a, b) => { rehook = true; wake.Set(); }; }
            catch (Exception ex) { Log.Write("Medya olaylari: " + ex.Message); }
        }

        static void Loop()
        {
            try { Init(); } catch (Exception ex) { Log.Write("Medya baslatilamadi: " + ex.Message); }
            while (true)
            {
                try { Poll(); errors = 0; }
                catch (Exception ex) { if (errors++ < 3) Log.Write("Medya: " + ex.Message); }
                wake.WaitOne(2000);
            }
        }

        // birazdan yeniden sorgula (dugmeye basildiktan sonra durum degissin)
        public static void Refresh(int ms)
        {
            if (ms <= 0) { wake.Set(); return; }
            refreshTimer = new Timer(_ => wake.Set(), null, ms, Timeout.Infinite);
        }

        public static string SourceName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string n = id;
            if (n.Contains("!")) n = n.Split('!').Last();
            if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            if (n.Contains(".")) n = n.Split('.').Last();
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "msedge", "Edge" }, { "chrome", "Chrome" }, { "firefox", "Firefox" }, { "spotify", "Spotify" }, { "ZuneMusic", "Medya Oynatıcı" }, { "vlc", "VLC" } };
            string m; return map.TryGetValue(n, out m) ? m : n;
        }

        static void Poll()
        {
            if (mgr == null) return;
            var all = mgr.GetSessions().ToList();
            var info = new MediaInfo();
            var prev = Cur;
            if (all.Count == 0) { cur = null; Publish(info, prev); return; }
            // daha once calmayan bir kaynak calmaya baslarsa (kullanici o uygulamada oynat'a basti) secili kaynak o olur
            var st = new Dictionary<string, bool>();
            foreach (var s in all) try { st[s.SourceAppUserModelId] = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; } catch { }
            // (yeni acilan bir kaynak da sayilir: or. Spotify calarken Brave'de video baslatilinca kaynak Brave olur)
            if (srcPlaying != null)
                foreach (var kv in st)
                {
                    bool was;
                    if (kv.Value && kv.Key != PinId && (!srcPlaying.TryGetValue(kv.Key, out was) || !was)) PinId = kv.Key;
                }
            srcPlaying = st;
            // calma durumu degisince 2 sn'lik yoklamayi beklemeden hemen yeniden sorgula
            if (rehook) { rehook = false; hooked.Clear(); }
            foreach (var s in all)
                try
                {
                    string id = s.SourceAppUserModelId;
                    if (hooked.Contains(id)) continue;
                    hooked.Add(id);
                    s.PlaybackInfoChanged += (a, b) => wake.Set();
                    s.TimelinePropertiesChanged += (a, b) => wake.Set();
                }
                catch { }
            GlobalSystemMediaTransportControlsSession sess = null;
            if (PinId != null) { sess = all.FirstOrDefault(s => s.SourceAppUserModelId == PinId); if (sess == null) PinId = null; }
            if (sess == null) sess = mgr.GetCurrentSession() ?? all[0];
            cur = sess;
            foreach (var s in all) { info.Ids.Add(s.SourceAppUserModelId); info.Names.Add(SourceName(s.SourceAppUserModelId)); }
            info.Sel = info.Ids.IndexOf(sess.SourceAppUserModelId);
            info.Has = true;
            var pb = sess.GetPlaybackInfo();
            info.Playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            try { info.CanSeek = pb.Controls.IsPlaybackPositionEnabled; } catch { }
            try
            {
                var tl = sess.GetTimelineProperties();
                info.Dur = Math.Max(0, (tl.EndTime - tl.StartTime).TotalSeconds);
                info.Pos = Math.Max(0, (tl.Position - tl.StartTime).TotalSeconds);
                var at = tl.LastUpdatedTime.LocalDateTime; var now = DateTime.Now;
                info.PosAt = at > now.AddDays(-1) && at <= now.AddSeconds(1) ? at : now;
            }
            catch { }
            var props = Await(sess.TryGetMediaPropertiesAsync(), 800);
            if (props == null) { info.Title = prev.Title; info.Artist = prev.Artist; info.Key = prev.Key; info.Art = prev.Art; Publish(info, prev); return; }
            info.Title = string.IsNullOrEmpty(props.Title) ? "Bilinmeyen parça" : props.Title;
            info.Artist = string.IsNullOrEmpty(props.Artist) ? props.AlbumTitle ?? "" : props.Artist;
            info.Key = props.Title + "|" + props.Artist + "|" + sess.SourceAppUserModelId;
            if (info.Key == prev.Key) info.Art = prev.Art;
            else if (props.Thumbnail != null)
            {
                try
                {
                    var ras = Await(props.Thumbnail.OpenReadAsync(), 1500);
                    if (ras != null && ras.Size > 0 && ras.Size < 20000000)
                    {
                        var dr = new DataReader(ras.GetInputStreamAt(0));
                        uint n = Await(dr.LoadAsync((uint)ras.Size), 1500);
                        var buf = new byte[n]; dr.ReadBytes(buf); info.Art = buf;
                    }
                }
                catch { info.Art = null; }
            }
            Publish(info, prev);
        }

        static void Publish(MediaInfo info, MediaInfo prev)
        {
            bool same = info.Has == prev.Has && info.Playing == prev.Playing && info.Key == prev.Key && info.Sel == prev.Sel
                && string.Join("|", info.Names) == string.Join("|", prev.Names);
            Cur = info;
            if (same || ui == null) return;
            ui.BeginInvoke(new Action(() => { var h = Changed; if (h != null) try { h(); } catch (Exception ex) { Log.Write("Medya arayuzu: " + ex.Message); } }));
        }

        public static void Select(int i)
        {
            var c = Cur;
            if (i >= 0 && i < c.Ids.Count) PinId = c.Ids[i];
            Refresh(0);
        }

        // onceki / oynat-duraklat / sonraki (oturum yoksa medya tuslari)
        public static void Control(string what)
        {
            var s = cur;
            try
            {
                if (s != null)
                {
                    if (what == "prev") s.TrySkipPreviousAsync();
                    else if (what == "next") s.TrySkipNextAsync();
                    else if (what == "play")
                    {
                        s.TryTogglePlayPauseAsync();
                        var c = Cur; var n = c.Clone(); n.Pos = c.PosNow(); n.PosAt = DateTime.Now; n.Playing = !c.Playing;
                        Cur = n;   // dugme hemen degissin
                        var h = Changed; if (h != null) h();
                    }
                }
                else KNative.Press(what == "prev" ? (byte)0xB1 : what == "next" ? (byte)0xB0 : (byte)0xB3);
            }
            catch (Exception ex) { Log.Write("Medya kontrol: " + ex.Message); }
            Refresh(400);
        }

        // konum degistir: delta saniye ileri/geri (abs: true ise delta mutlak konumdur)
        public static void Seek(double v, bool abs)
        {
            var s = cur; var c = Cur;
            if (s == null || !c.Has || c.Dur <= 0) return;
            double target = Math.Max(0, Math.Min(c.Dur - 0.5, abs ? v : c.PosNow() + v));
            try { s.TryChangePlaybackPositionAsync((long)(target * 10000000)); }
            catch (Exception ex) { Log.Write("Medya konum: " + ex.Message); return; }
            var n = c.Clone(); n.Pos = target; n.PosAt = DateTime.Now; Cur = n;   // cubuk hemen yerine gitsin
            Refresh(500);
        }
    }
}
