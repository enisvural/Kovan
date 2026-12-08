// Tik olcumu ("--shot dosya.png --tick-bench <tekrar>"): dock'un, menu cubugunun ve notch'un zamanlayicilarinda calisan
// parcalarin cagri basina suresini kovan.log'a yazar. Performans degisikliklerini once / sonra karsilastirmak icin.
// Ekrana bir sey koymaz (resim modunda calisir), ayar dosyasina yazmaz.
using System;
using System.Diagnostics;
using System.Text;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Kovan
{
    static class Bench
    {
        // cagri basina mikrosaniye (ilk 3 cagri isinma, olcuye girmez)
        public static string Time(string name, int n, Action a)
        {
            try
            {
                for (int i = 0; i < 3; i++) a();
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < n; i++) a();
                sw.Stop();
                return string.Format("  {0,-34} {1,10:N1} us\n", name, sw.Elapsed.TotalMilliseconds * 1000.0 / n);
            }
            catch (Exception ex) { return "  " + name + ": " + ex.Message + "\n"; }
        }

        public static void Run(int n)
        {
            var sb = new StringBuilder("Tik olcumu (" + n + " tekrar, cagri basina):\n");
            if (App.Dock != null) sb.Append(App.Dock.TickBench(n));
            if (App.Menu != null) sb.Append(App.Menu.TickBench(n));
            if (App.NotchUi != null) sb.Append(App.NotchUi.TickBench(n));
            sb.Append(Time("Dock.WallpaperKey", n, () => Dock.WallpaperKey()));
            sb.Append(Time("KAudio.GetState", n, () => { bool m; KAudio.GetState(out m); }));
            sb.Append(Time("PowerStatus", n, () => { var ps = System.Windows.Forms.SystemInformation.PowerStatus; var k = ps.BatteryChargeStatus + "|" + ps.BatteryLifePercent + "|" + ps.PowerLineStatus; }));
            sb.Append(Time("Ag arayuzleri", Math.Max(5, n / 10), () => System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()));
            sb.Append(Time("KWlan.Networks", Math.Max(5, n / 10), () => KWlan.Networks()));
            // buzlu cam: dock seridi boyunda (fiziksel px) ekran yakalama + bulaniklastirma
            int gn = Math.Max(5, n / 20);
            sb.Append(Time("Cam: yakalama 1700x80", gn, () => KNative.CaptureBehindMany(new IntPtr[0], 100, 900, 1700, 80)));
            sb.Append(Time("Cam: GlassBrush dock r=27", gn, () => Dock.GlassBrush(new IntPtr[0], 100, 900, 1700, 80, Ui.Brush("#73141416"), 27)));
            sb.Append(Time("Cam: GlassBrush dock r=6", gn, () => Dock.GlassBrush(new IntPtr[0], 100, 900, 1700, 80, Ui.Brush("#73141416"), 6)));
            sb.Append(Time("Cam: GlassBrush panel r=30", gn, () => Dock.GlassBrush(new IntPtr[0], 300, 300, 700, 900, Ui.Brush("#F2141416"), 30)));
            // bulaniklastirma tek basina (ekrandan bagimsiz, sabit desenli resim): eski yol (kucultmesiz) / yeni yol
            foreach (var c in new[] { new { W = 1700, H = 80, R = 27.0, N = "dock r=27" }, new { W = 1700, H = 80, R = 6.0, N = "dock r=6" }, new { W = 700, H = 900, R = 30.0, N = "panel r=30" }, new { W = 2560, H = 40, R = 30.0, N = "menu r=30" } })
            {
                int m = (int)Math.Max(30, c.R + 12), cw = c.W + 2 * m, ch = c.H + 2 * m;
                var px = new byte[cw * ch * 4]; for (int i = 0; i < px.Length; i++) px[i] = (byte)((i * 7) ^ (i >> 9));
                var tint = Ui.Brush("#73141416"); var cc = c;
                sb.Append(Time("Bulanik " + c.N + " eski (f=1)", gn, () => Dock.BlurBrush(px, cw, ch, m, cc.W, cc.H, tint, cc.R, 1)));
                sb.Append(Time("Bulanik " + c.N + " yeni", gn, () => Dock.BlurBrush(px, cw, ch, m, cc.W, cc.H, tint, cc.R, 0)));
            }            sb.Append(Time("Theme.CheckSystem", n, () => Theme.CheckSystem(App.Settings)));
            try { BlurSamples(); } catch (Exception ex) { sb.Append("  ornek resimler: " + ex.Message + "\n"); }
            Log.Write(sb.ToString());
        }
        // eski ve yeni bulaniklastirmanin ornek resimleri (duvar kagidinin alt seridinden): blur-<ad>-eski.png / -yeni.png
        static void BlurSamples()
        {
            string wp = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
            if (!System.IO.File.Exists(wp)) return;
            System.Windows.Media.Imaging.BitmapSource img;
            using (var fs = System.IO.File.OpenRead(wp))
                img = System.Windows.Media.Imaging.BitmapDecoder.Create(fs, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
            var bgr = new System.Windows.Media.Imaging.FormatConvertedBitmap(img, System.Windows.Media.PixelFormats.Bgr32, null, 0);
            foreach (var c in new[] { new { W = 1700, H = 80, R = 27.0, N = "dock" }, new { W = 600, H = 700, R = 30.0, N = "panel" } })
            {
                int m = (int)Math.Max(30, c.R + 12), cw = Math.Min(c.W + 2 * m, bgr.PixelWidth), ch = Math.Min(c.H + 2 * m, bgr.PixelHeight);
                int w = cw - 2 * m, h = ch - 2 * m;
                var px = new byte[cw * ch * 4];
                bgr.CopyPixels(new System.Windows.Int32Rect((bgr.PixelWidth - cw) / 2, bgr.PixelHeight - ch, cw, ch), px, cw * 4, 0);
                foreach (var s in new[] { 1, 0 })
                {
                    var br = Dock.BlurBrush(px, cw, ch, m, w, h, Ui.Brush("#73141416"), c.R, s);
                    var dv = new System.Windows.Media.DrawingVisual();
                    using (var dc = dv.RenderOpen()) dc.DrawRectangle(br, null, new System.Windows.Rect(0, 0, w, h));
                    var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); rtb.Render(dv);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                    using (var o = System.IO.File.Create(System.IO.Path.Combine(App.Root, "blur-" + c.N + (s == 1 ? "-eski" : "-yeni") + ".png"))) enc.Save(o);
                }
            }
        }
    }

    public partial class Dock
    {
        internal string TickBench(int n)
        {
            var sb = new StringBuilder("Dock:\n");
            sb.Append(Bench.Time("Tick (tamami)", n, () => { nextUpdate = DateTime.MinValue; Tick(); }));
            sb.Append(Bench.Time("Update(false) degisiklik yok", n, () => Update(false)));
            sb.Append(Bench.Time("KNative.GetWindows", n, () => KNative.GetWindows()));
            var w = KNative.GetWindows();
            sb.Append(Bench.Time("KNative.DockSig", n, () => KNative.DockSig(w)));
            sb.Append(Bench.Time("BuildModel", n, () => BuildModel(w)));
            sb.Append(Bench.Time("RecycleCount", n, () => KShellIcon.RecycleCount()));
            sb.Append(Bench.Time("UpdateVisibility", n, () => UpdateVisibility()));
            sb.Append(Bench.Time("KNative.FullscreenFg", n, () => KNative.FullscreenFg()));
            sb.Append(Bench.Time("WorkArea", n, () => WorkArea()));
            sb.Append(Bench.Time("UpdateDsActive", n, () => UpdateDsActive()));
            sb.Append(Bench.Time("UpdateStatusTiles", n, () => UpdateStatusTiles()));
            sb.Append(Bench.Time("UpdateBlur", n, () => UpdateBlur()));
            sb.Append(Bench.Time("StackTick", n, () => StackTick()));
            return sb.ToString();
        }
    }

    public partial class MenuBar
    {
        internal string TickBench(int n)
        {
            var sb = new StringBuilder("Menu cubugu:\n");
            sb.Append(Bench.Time("Tick (tamami)", n, () => { slowAt = DateTime.MinValue; appAt = DateTime.MinValue; liveAt = DateTime.MinValue; Tick(); }));
            sb.Append(Bench.Time("UpdateApp", n, () => UpdateApp()));
            sb.Append(Bench.Time("UpdateStatus (ag yok)", n, () => { KNative.NetChanged = false; slowCount = 2; UpdateStatus(); }));
            sb.Append(Bench.Time("UpdateStatus (ag ile)", n, () => { KNative.NetChanged = true; UpdateStatus(); }));
            sb.Append(Bench.Time("UpdateExtrasLive", n, () => UpdateExtrasLive()));
            sb.Append(Bench.Time("UpdateContrast (olcum)", n, () => { lumaAt = null; UpdateContrast(); }));
            sb.Append(Bench.Time("UpdateContrast (bekleme)", n, () => UpdateContrast()));
            sb.Append(Bench.Time("UpdateBlur(false)", n, () => UpdateBlur(false)));
            return sb.ToString();
        }
    }

    public partial class Notch
    {
        internal string TickBench(int n)
        {
            var sb = new StringBuilder("Notch:\n");
            sb.Append(Bench.Time("FastTick", n, () => FastTick()));
            sb.Append(Bench.Time("SlowTick", n, () => SlowTick()));
            return sb.ToString();
        }
    }

    // TEST-MENU-REAL: gercek ekranda sag tik menusunu kodla acar, yerini kovan.log'a yazar ve Kovan'dan cikar
    public partial class Dock
    {
        public void RealMenuTest()
        {
            int step = 0; FrameworkElement el = null;
            var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            tm.Tick += delegate
            {
                step++;
                try
                {
                    if (step == 2)
                    {
                        el = items.Children.OfType<FrameworkElement>().Where(c => magTiles.Contains(c)).FirstOrDefault();
                        if (el == null) { Log.Write("menu-real: oge yok"); App.Quit(); return; }
                        var par = VisualTreeHelper.GetParent(el) as Visual; Vector off = VisualTreeHelper.GetOffset(el);
                        Log.Write("menu-real: oge " + par.PointToScreen(new Point(off.X, off.Y)) + ", serit " + BarRect() + ", win " + Win.Left + "," + Win.Top + " " + Win.ActualWidth + "x" + Win.ActualHeight + ", dpi " + dpi + ", edge " + edge);
                        ShowMenu(el);
                    }
                    else if (step == 3)
                    {
                        var cm = openMenu;
                        if (cm == null) { Log.Write("menu-real: menu acik degil"); }
                        else
                        {
                            var src = PresentationSource.FromVisual(cm) as System.Windows.Interop.HwndSource;
                            int[] rc = src != null ? KNative.Rect(src.Handle) : null;
                            Log.Write("menu-real: offset " + cm.HorizontalOffset + "," + cm.VerticalOffset + " placement " + cm.Placement + ", pencere " + (rc == null ? "?" : string.Join(",", rc)) + ", hesap " + MenuSpot(cm, el));
                            cm.IsOpen = false;
                        }
                    }
                    else if (step >= 4) { tm.Stop(); App.Quit(); }
                }
                catch (Exception ex) { Log.Write("menu-real: " + ex); tm.Stop(); App.Quit(); }
            };
            tm.Start();
        }
    }
}
