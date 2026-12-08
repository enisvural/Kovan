// Ekran koseleri (Ayarlar -> Gorunum -> Ekran koseleri): ekranin dort kosesine siyah, ice dogru yuvarlak birer parca konur;
// ekran macOS'taki gibi yuvarlak koseli gorunur. Her kose ayri, kucuk (yaricap kadar) bir penceredir: tam ekran saydam bir
// pencere her karede butunuyle yeniden cizildigi icin kullanilmaz. Pencereler fareyi gecirir (tiklamalar alttaki pencereye
// gider), odak almaz, gorev cubugunda / Alt+Tab'da gorunmez ve hep en ustte kalir (baska bir "en ustte" pencere ustune
// cikarsa 2 sn'de bir yeniden one alinir). Ekran boyutu degisince (cozunurluk, uykudan uyanma) yerlerine yeniden konur.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Kovan
{
    public static class ScreenCorners
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);

        public const double DefaultRadius = 12;
        static Window[] wins;
        static DispatcherTimer timer;
        static double curR = -1, curW, curH;

        public static bool On(Settings s) { return s.Bool("screenCorners", false); }
        public static double Radius(Settings s) { return s.Num("screenCornerRadius", DefaultRadius, 4, 40); }

        // ayara gore kurar, gunceller ya da kaldirir (acilis, ayar degisikligi, Vazgec, uykudan uyanma)
        public static void Apply()
        {
            var s = App.Settings;
            if (s == null || !On(s)) { Close(); return; }
            double r = Radius(s), sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            if (wins == null)
            {
                wins = new Window[4];
                for (int i = 0; i < 4; i++) wins[i] = Make();
                curR = -1;
            }
            if (r != curR || sw != curW || sh != curH)
            {
                curR = r; curW = sw; curH = sh;
                for (int i = 0; i < 4; i++) Place(wins[i], i, r, sw, sh);
            }
            foreach (var w in wins) if (!w.IsVisible) w.Show();
            Raise();
            if (timer == null)
            {
                timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                timer.Tick += delegate
                {
                    try
                    {
                        if (wins == null) { timer.Stop(); return; }
                        double w2 = SystemParameters.PrimaryScreenWidth, h2 = SystemParameters.PrimaryScreenHeight;
                        if (w2 != curW || h2 != curH) Apply(); else Raise();
                    }
                    catch (Exception ex) { Log.Write("Ekran koseleri: " + ex.Message); }
                };
            }
            timer.Start();
        }

        public static void Close()
        {
            if (timer != null) timer.Stop();
            if (wins == null) return;
            foreach (var w in wins) try { w.Close(); } catch { }
            wins = null; curR = -1;
        }

        static Window Make()
        {
            var w = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
                Focusable = false, IsHitTestVisible = false, Title = "Kovan corner"
            };
            w.Content = new Path { Fill = Brushes.Black, IsHitTestVisible = false };
            w.SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(w).Handle;
                // WS_EX_TRANSPARENT (fare gecer) | WS_EX_LAYERED | WS_EX_TOOLWINDOW (Alt+Tab'da yok) | WS_EX_NOACTIVATE
                int ex = GetWindowLong(h, -20);
                SetWindowLong(h, -20, (ex | 0x20 | 0x80000 | 0x80 | 0x08000000) & ~0x40000);
            };
            return w;
        }

        // i: 0 sol ust, 1 sag ust, 2 sol alt, 3 sag alt. Parca: r x r kare eksi yaricapi r olan daire (merkezi ekranin icinde)
        static void Place(Window w, int i, double r, double sw, double sh)
        {
            bool right = i == 1 || i == 3, bottom = i == 2 || i == 3;
            w.Width = r; w.Height = r;
            w.Left = right ? sw - r : 0; w.Top = bottom ? sh - r : 0;
            var c = new Point(right ? 0 : r, bottom ? 0 : r);
            var g = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, r, r)), new EllipseGeometry(c, r, r));
            g.Freeze();
            ((Path)w.Content).Data = g;
        }

        // baska bir "en ustte" pencere (dock, menu cubugu, notch, uygulamalar) koselerin ustune cikmasin
        static void Raise()
        {
            if (wins == null) return;
            foreach (var w in wins)
            {
                IntPtr h = new WindowInteropHelper(w).Handle;
                if (h != IntPtr.Zero) SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
            }
        }
    }
}
