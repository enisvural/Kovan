// Dock'un ikinci parcasi: buzlu cam, surukle-birak siralama, Indirilenler / grup yiginlari ve grup yapma.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Kovan
{
    public partial class Dock
    {
        // ================================================================ buzlu cam
        // Windows'un kendi bulaniklastirmasi bu tur saydam pencerelerde guvenilir degil: seridin arkasindaki alanin goruntusu
        // alinir (dock bu goruntuden gizlenir), bulaniklastirilir, ustune temaya gore renk eklenir ve serit arka plani yapilir.
        const int GlassMargin = 30;
        string glassKey = ""; DateTime glassAt = DateTime.MinValue; DateTime? blurAt; bool glassBusy; bool? plainFor;

        bool GlassOn() { return S.Bool("glassEffects", true); }
        double BlurAmt() { return CustomLook(S) ? S.Num("dockBlurAmt", 45, 10, 100) : 45; }
        // Gorunum > Tema > Dock saydamligi (dockTransparency %0-90; varsayilan 15 = eski gorunum: duz renk %85, cam rengi %45/%50)
        double DockAlpha() { return 1 - (CustomLook(S) ? S.Num("dockTransparency", 15, 0, 90) : 15) / 100.0; }
        // saydamlik / bulaniklik ayarlari yalnizca Siyah ya da Beyaz temada gecerli; "Windows temasina uy"da varsayilanlar kullanilir
        internal static bool CustomLook(Settings s) { return s != null && s.Str("theme", "dark") != "system"; }
        static string Hex(double a, string rgb) { return "#" + ((int)Math.Round(Math.Max(0, Math.Min(255, a)))).ToString("X2") + rgb; }
        Brush GlassTint() { return Ui.Brush(Hex((Ui.Light ? 0x80 : 0x73) * DockAlpha() / 0.85, Ui.Light ? "F4F4F6" : "141416")); }
        Brush PlainBrush() { return Ui.Brush(Hex(255 * DockAlpha(), Ui.Light ? "F4F4F6" : "141416")); }
        // menu cubugundan ve dock'tan acilan pencerelerin (sag tik menusu, paneller, yiginlar) arka plani.
        // Ayarlar > Gorunum > Tema: saydamlik (panelTransparency, %0-70) ve arkadakini bulaniklastirma (panelBlur, 0 = kapali)
        internal static double PanelAlpha() { var s = App.Settings; return 1 - (!CustomLook(s) ? 4 : s.Num("panelTransparency", 4, 0, 70)) / 100.0; }
        internal static string PanelHex() { return "#" + ((int)Math.Round(255 * PanelAlpha())).ToString("X2") + (Ui.Light ? "F6F6F8" : "222226"); }
        internal static Brush PanelBrush() { return Ui.Brush(PanelHex()); }
        internal static double PanelBlur() { var s = App.Settings; return !CustomLook(s) || !s.Bool("glassEffects", true) || !s.Bool("panelBlurOn", false) ? 0 : s.Num("panelBlur", 50, 10, 100); }

        // panelin arkasindaki ekran bulaniklastirilip ustune panel rengi konur (bulaniklik kapaliysa duz renk).
        // Panel ekrandaki yerine konduktan sonra cagrilir; panelin kendisi goruntuden ayiklanir.
        internal static void PanelGlass(Border bd)
        {
            if (bd == null) return;
            double r = PanelBlur();
            if (r <= 0 || PanelAlpha() >= 0.995 || !bd.IsVisible || bd.ActualWidth <= 0 || bd.ActualHeight <= 0) { bd.Background = PanelBrush(); return; }
            try
            {
                var src = PresentationSource.FromVisual(bd) as System.Windows.Interop.HwndSource;
                if (src == null) { bd.Background = PanelBrush(); return; }
                Point p0 = bd.PointToScreen(new Point(0, 0)), p1 = bd.PointToScreen(new Point(bd.ActualWidth, bd.ActualHeight));
                int x = (int)Math.Round(Math.Min(p0.X, p1.X)), y = (int)Math.Round(Math.Min(p0.Y, p1.Y));
                int w = (int)Math.Round(Math.Abs(p1.X - p0.X)), h = (int)Math.Round(Math.Abs(p1.Y - p0.Y));
                var ib = GlassBrush(new[] { src.Handle }, x, y, w, h, PanelBrush(), r * 0.6);
                bd.Background = ib != null ? (Brush)ib : PanelBrush();
            }
            catch (Exception ex) { Log.Write("Panel cami: " + ex.Message); bd.Background = PanelBrush(); }
        }
        internal static Brush PanelBorder() { return Ui.Brush(Ui.Light ? "#14000000" : "#1AFFFFFF"); }
        static string Fg() { return Ui.Light ? "#FF1C1C1E" : "#FFFFFFFF"; }

        // duvar kagidi anahtari dock, menu cubugu ve panellerce saniyede birkac kez sorulur (kayit defteri + dosya, ~0.1 ms):
        // 1 saniye onbellekte tutulur
        static string wpKeyCache; static int wpKeyAt;
        internal static string WallpaperKey()
        {
            if (wpKeyCache != null && unchecked(Environment.TickCount - wpKeyAt) < 1000) return wpKeyCache;
            wpKeyCache = ReadWallpaperKey(); wpKeyAt = Environment.TickCount;
            return wpKeyCache;
        }
        static string ReadWallpaperKey()
        {
            string k = "";
            try
            {
                using (var r = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop")) { if (r != null) k = Convert.ToString(r.GetValue("Wallpaper")); }
                string t = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
                if (File.Exists(t)) k += "|" + File.GetLastWriteTimeUtc(t).Ticks;
            }
            catch { }
            return k;
        }

        void InitGlass()
        {
            bar.LayoutUpdated += delegate { if (shown && !blurAt.HasValue) blurAt = DateTime.Now.AddMilliseconds(250); };
            blurAt = DateTime.Now.AddMilliseconds(100);
        }

        long glassSum;
        void UpdateBlur()
        {
            if (!GlassOn())
            {
                if (plainFor != Ui.Light || !(bar.Background is SolidColorBrush) || ((SolidColorBrush)bar.Background).Color != ((SolidColorBrush)PlainBrush()).Color) { bar.Background = PlainBrush(); plainFor = Ui.Light; }
                return;
            }
            plainFor = null;
            if (glassBusy || ShotMode) return;
            try
            {
                if (!Win.IsVisible || !shown || bar.ActualWidth <= 0 || Hwnd == IntPtr.Zero) return;
                if (slide.X != 0 || slide.Y != 0 || dragging) return;   // kayarken / surukleme sirasinda degil
                // simgeler buyurken degil: arkadaki ekranin yakalanip bulaniklastirilmasi pahali, animasyonu takildiriyordu.
                // (serit buyurken eldeki cam resmi esnetilir; buyume bitince serit eski boyuna doner, cam yeniden alinmaz)
                if (magFocus != null || DateTime.Now < magQuietUntil) { blurAt = magQuietUntil.AddMilliseconds(100); return; }
                Point p0 = bar.PointToScreen(new Point(0, 0)), p1 = bar.PointToScreen(new Point(bar.ActualWidth, bar.ActualHeight));
                int x = (int)Math.Round(p0.X), y = (int)Math.Round(p0.Y), w = (int)Math.Round(p1.X - p0.X), h = (int)Math.Round(p1.Y - p0.Y);
                if (w <= 0 || h <= 0) return;
                string key = x + "," + y + "," + w + "," + h + "," + Ui.Light + "," + WallpaperKey() + "," + BlurAmt() + "," + DockAlpha();
                if (key == glassKey && (DateTime.Now - glassAt).TotalSeconds < 4) return;
                glassBusy = true;
                if (key != glassKey) glassSum = 0;   // yer, boyut ya da renk degisti: arkadaki goruntu ayni olsa da yeniden ciz
                glassKey = key; glassAt = DateTime.Now;
                bool same;
                var ib = GlassBrush(new[] { Hwnd }, x, y, w, h, GlassTint(), BlurAmt() * 0.6, ref glassSum, out same);
                if (!same) bar.Background = ib ?? PlainBrush();   // arkadaki goruntu degismediyse eldeki cam kalir
            }
            catch (Exception ex) { Log.Write("Dock cami: " + ex.Message); bar.Background = PlainBrush(); }
            finally { glassBusy = false; }
        }

        // pencerelerin arkasindaki alanin (fiziksel piksel) bulanik + renkli goruntusu; alinamazsa null
        public static ImageBrush GlassBrush(IntPtr[] hide, int x, int y, int w, int h, Brush tint, double radius)
        {
            long sum = 0; bool same; return GlassBrush(hide, x, y, w, h, tint, radius, ref sum, out same);
        }
        // sum: onceki yakalamanin ozeti. Arkadaki goruntu degismediyse (same) bulaniklastirma yapilmaz, null doner.
        public static ImageBrush GlassBrush(IntPtr[] hide, int x, int y, int w, int h, Brush tint, double radius, ref long sum, out bool same)
        {
            same = false;
            int m = (int)Math.Max(GlassMargin, radius + 12); int cw = w + 2 * m, ch = h + 2 * m;
            byte[] px = KNative.CaptureBehindMany(hide, x - m, y - m, cw, ch);
            if (px == null) return null;
            long s = PixelSum(px);
            if (sum != 0 && s == sum) { same = true; return null; }
            sum = s;
            return BlurBrush(px, cw, ch, m, w, h, tint, radius, 0);
        }
        // bulaniklastirma yazilimla yapilir ve piksel sayisi x yaricapla pahalanir (1700 px'lik dock seridi 67 ms,
        // panel 146 ms suruyordu). Goruntu once f kat kucultulur, kucuk resim r/f ile bulaniklastirilir; firca
        // seridi kaplarken ekran karti buyutur. Buyuk yaricapli bulaniklikta fark gorunmez. (scale: olcum icin; 0 = otomatik)
        internal static ImageBrush BlurBrush(byte[] px, int cw, int ch, int m, int w, int h, Brush tint, double radius, int scale)
        {
            int f = scale > 0 ? scale : BlurScale(radius), sw, sh;
            byte[] small = Shrink(px, cw, ch, f, out sw, out sh);
            int sm = m / f, swi = Math.Max(1, w / f), shi = Math.Max(1, h / f);
            if (sm + swi > sw || sm + shi > sh) return null;
            var src = BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgr32, null, small, sw * 4);
            var g = new Grid { Width = sw, Height = sh };
            var img = new Image { Source = src, Stretch = Stretch.None };
            img.Effect = new BlurEffect { Radius = radius / f, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality };
            g.Children.Add(img); g.Children.Add(new Rectangle { Fill = tint });
            g.Measure(new Size(sw, sh)); g.Arrange(new Rect(0, 0, sw, sh));
            var rtb = new RenderTargetBitmap(sw, sh, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(g);
            var crop = new CroppedBitmap(rtb, new Int32Rect(sm, sm, swi, shi)); crop.Freeze();
            var ib = new ImageBrush(crop) { Stretch = Stretch.Fill }; ib.Freeze();
            return ib;
        }
        // kucultme orani: yaricap 6 px'te bir kat (en cok 4); kucuk yaricapta ayrintilar korunur
        internal static int BlurScale(double radius) { return (int)Math.Max(1, Math.Min(4, Math.Floor(radius / 6))); }
        // f x f bloklarin ortalamasi (Bgr32): kucultmede kirpilma ve titreme olmaz
        internal static byte[] Shrink(byte[] px, int w, int h, int f, out int sw, out int sh)
        {
            if (f <= 1) { sw = w; sh = h; return px; }
            sw = w / f; sh = h / f;
            var o = new byte[sw * sh * 4]; int ff = f * f, stride = w * 4;
            for (int y = 0; y < sh; y++)
                for (int x = 0; x < sw; x++)
                {
                    int b = 0, g = 0, r = 0, start = y * f * stride + x * f * 4;
                    for (int dy = 0; dy < f; dy++)
                    {
                        int i = start + dy * stride;
                        for (int dx = 0; dx < f; dx++, i += 4) { b += px[i]; g += px[i + 1]; r += px[i + 2]; }
                    }
                    int oi = (y * sw + x) * 4;
                    o[oi] = (byte)(b / ff); o[oi + 1] = (byte)(g / ff); o[oi + 2] = (byte)(r / ff); o[oi + 3] = 255;
                }
            return o;
        }
        // yakalanan goruntunun hizli ozeti (her 4. piksel); 0 olmaz
        internal static long PixelSum(byte[] px)
        {
            unchecked
            {
                long hsh = (long)1469598103934665603;
                for (int i = 0; i + 3 < px.Length; i += 16) hsh = (hsh ^ (px[i] | px[i + 1] << 8 | px[i + 2] << 16)) * 1099511628211;
                return hsh == 0 ? 1 : hsh;
            }
        }

        // ================================================================ surukle-birak siralama
        // sabitlenmis bolumun ogeleri basili tutulup 6 px'ten fazla kaydirilinca tasinir; birakinca yeni sira kaydedilir
        FrameworkElement dragCand; bool dragging; double dragX0; List<FrameworkElement> dragPins; double? dragLastX;
        static readonly string[] DragKinds = { "pin", "start", "ksettings", "group" };
        static readonly string[] OrderKinds = { "pin", "sep", "start", "space", "ksettings", "group" };

        double Axis(Point p) { return vert ? p.Y : p.X; }
        double Len(FrameworkElement el) { return vert ? el.ActualHeight + el.Margin.Top + el.Margin.Bottom : el.ActualWidth + el.Margin.Left + el.Margin.Right; }
        static TranslateTransform Tr(FrameworkElement el) { return (TranslateTransform)((TransformGroup)el.RenderTransform).Children[1]; }

        List<FrameworkElement> PinEls()
        {
            return items.Children.OfType<FrameworkElement>().Where(c => { if (!c.IsHitTestVisible || !(c.Tag is int)) return false; var it = ItemOf(c.Tag); return it != null && OrderKinds.Contains(it.Kind); }).ToList();
        }

        double Center(FrameworkElement el)
        {
            var tr = Tr(el);
            if (vert) return el.TranslatePoint(new Point(0, el.ActualHeight / 2), items).Y - tr.Y;
            return el.TranslatePoint(new Point(el.ActualWidth / 2, 0), items).X - tr.X;
        }

        void HookDrag(FrameworkElement g)
        {
            g.MouseLeftButtonDown += (s, e) =>
            {
                if (editMode) { dragCand = null; e.Handled = true; return; }   // duzenleme modunda yalnizca ayirici / bosluk tasinir
                var it = ItemOf(g.Tag);
                if (groupSel == null && it != null && DragKinds.Contains(it.Kind)) { dragCand = g; dragX0 = Axis(e.GetPosition(items)); } else dragCand = null;
            };
            g.MouseMove += (s, e) =>
            {
                if (dragCand != g || e.LeftButton != MouseButtonState.Pressed) return;
                double x = Axis(e.GetPosition(items));
                if (!dragging)
                {
                    if (Math.Abs(x - dragX0) < 6) return;
                    ResetMag();
                    dragging = true; dragPins = null; dragLastX = null; g.CaptureMouse();
                    g.Opacity = 0.8;
                    if (Ui.AnimOn) Ui.Anim(Tr(g), liftProp, 6 * liftSign, 200, Ui.SoftOut);   // tutulan simge kenardan hafifce kalkar
                }
                MoveDrag(g, x);
            };
        }

        void MoveDrag(FrameworkElement el, double x)
        {
            if (dragLastX.HasValue && Math.Abs(x - dragLastX.Value) < 0.5) return;
            dragLastX = x;
            if (dragPins == null) dragPins = PinEls();
            var pins = dragPins;
            var others = pins.Where(p => p != el).ToList();
            int n = others.Count(p => Center(p) < x);
            int cur = pins.IndexOf(el);
            if (n != cur && others.Count > 0)
            {
                double slot = Len(el);
                List<FrameworkElement> moved; double off;
                if (n > cur) { moved = others.GetRange(cur, n - cur); off = slot; } else { moved = others.GetRange(n, cur - n); off = -slot; }
                items.Children.Remove(el);
                int idx = n < others.Count ? items.Children.IndexOf(others[n]) : items.Children.IndexOf(others[others.Count - 1]) + 1;
                items.Children.Insert(idx, el);
                el.CaptureMouse();   // agactan cikarilinca fare yakalamasi kaybolur
                foreach (var mv in moved) Ui.Anim(Tr(mv), axisTf, off, 0, 260, Ui.SoftOut, false, null);
                el.UpdateLayout();
                var l = new List<FrameworkElement>(others); l.Insert(n, el); dragPins = l;
            }
            double slotC = Center(el);
            var tr = Tr(el); tr.BeginAnimation(axisTf, null);
            if (vert) tr.Y = x - slotC; else tr.X = x - slotC;
        }

        void EndDrag(FrameworkElement el)
        {
            dragging = false; dragCand = null; dragPins = null; dragLastX = null;
            el.ReleaseMouseCapture();
            TouchEdit();
            var tr = Tr(el);
            Ui.Anim(tr, TranslateTransform.XProperty, tr.X, 0, 260, Ui.SoftOut, false, null);
            Ui.Anim(tr, TranslateTransform.YProperty, tr.Y, 0, 260, Ui.SoftOut, false, null);
            el.Opacity = 1;
            var order = PinEls().Select(c => (object)ItemOf(c.Tag).Pin).ToList();
            var rest = RawPins().Where(p => !order.Any(o => ReferenceEquals(o, p)));
            S.Set("pinned", new ArrayList(order.Concat(rest).ToList())); S.Save();
            // animasyon bitince yeni siraya gore yeniden kur (anahtarlar ayni oldugu icin sicrama olmaz)
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
            t.Tick += delegate { t.Stop(); Update(true); };
            t.Start();
        }

        // ================================================================ yiginlar (Indirilenler ve gruplar)
        const string StackXaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Yığın' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ResizeMode='NoResize' SizeToContent='WidthAndHeight'
        FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='13' UseLayoutRounding='True'>
  <Border x:Name='StBox' Margin='14' CornerRadius='22' BorderThickness='1' Padding='12,10,12,12'>
    <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='2' Direction='270' Opacity='0.25' Color='Black'/></Border.Effect>
    <DockPanel>
      <Grid DockPanel.Dock='Top' Margin='4,0,4,8'>
        <TextBlock x:Name='StTitle' FontSize='14' FontWeight='Bold' VerticalAlignment='Center'/>
        <TextBlock x:Name='StOpen' HorizontalAlignment='Right' VerticalAlignment='Center' FontSize='12' Cursor='Hand' Margin='20,0,0,0' Text='Klasörde aç ›'/>
      </Grid>
      <ScrollViewer MaxHeight='430' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
        <StackPanel x:Name='StBody'/>
      </ScrollViewer>
    </DockPanel>
  </Border>
</Window>";

        class StackEntry { public string Name, Path, Args, Sub, Action; public BitmapSource Img; public FrameworkElement Visual; }
        Window stackWin; DateTime? dlPreviewUntil; DateTime? peekUntil;

        // yigin acikken (Indirilenler, grup) simgesi, uzerine gelinmis gibi buyuk kalir; kapaninca (fare uzerinde degilse) kuculur
        FrameworkElement stackFor;
        void CloseStack()
        {
            if (stackWin != null) { var w = stackWin; stackWin = null; try { w.Close(); } catch { } }
            var sf = stackFor; stackFor = null;
            if (sf != null && !sf.IsMouseOver && !(menuOpen && menuFor == sf)) SetHoverScale(sf, false);
            if (sf != null) refreshAt = DateTime.Now.AddMilliseconds(150);   // yigin acikken ertelenen yenileme
        }

        Rect BarRect()
        {
            Point a = bar.PointToScreen(new Point(0, 0)), z = bar.PointToScreen(new Point(bar.ActualWidth, bar.ActualHeight));
            return new Rect(new Point(Math.Min(a.X, z.X) / dpi, Math.Min(a.Y, z.Y) / dpi), new Point(Math.Max(a.X, z.X) / dpi, Math.Max(a.Y, z.Y) / dpi));
        }

        TextBlock Text(string s, double size, string color)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = Ui.Brush(color), VerticalAlignment = VerticalAlignment.Center };
        }

        void ShowStack(FrameworkElement el, string title, List<StackEntry> entries, string mode, string openPath, string message, bool preview)
        {
            CloseStack();
            var w = (Window)XamlReader.Parse(StackXaml);
            stackWin = w;
            var box = (Border)w.FindName("StBox");
            box.Background = PanelBrush(); box.BorderBrush = PanelBorder();
            box.CornerRadius = new CornerRadius(Math.Round(22 * dockScale, 1));
            w.Foreground = Ui.Brush(Fg());
            ((TextBlock)w.FindName("StTitle")).Text = title;
            var op = (TextBlock)w.FindName("StOpen"); op.Foreground = Ui.Brush(Ui.Accent);
            if (openPath != null) op.MouseLeftButtonUp += delegate { Shell("explorer.exe", "\"" + openPath + "\""); CloseStack(); };
            else op.Visibility = Visibility.Collapsed;
            var body = (StackPanel)w.FindName("StBody");
            string dim = Ui.Light ? "#99000000" : "#99FFFFFF", sub = Ui.Light ? "#88000000" : "#88FFFFFF", hover = Ui.Light ? "#14000000" : "#1FFFFFFF";
            if (entries.Count == 0)
            {
                var t = Text(message, 12.5, dim); t.Margin = new Thickness(4, 6, 4, 8); body.Children.Add(t);
            }
            else if (mode == "list")
            {
                foreach (var en in entries)
                {
                    var row = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(6, 5, 8, 5), Background = Brushes.Transparent, Cursor = Cursors.Hand, Width = 340, Tag = en, ToolTip = en.Name };
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var im = new Image { Width = 22, Height = 22, Source = en.Img, Margin = new Thickness(0, 0, 10, 0) };
                    RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                    var nm = Text(en.Name, 12.5, Fg()); nm.TextTrimming = TextTrimming.CharacterEllipsis; Grid.SetColumn(nm, 1);
                    var sb = Text(en.Sub ?? "", 11, sub); sb.Margin = new Thickness(10, 0, 0, 0); Grid.SetColumn(sb, 2);
                    g.Children.Add(im); g.Children.Add(nm); g.Children.Add(sb);
                    row.Child = g;
                    StackItemEvents(row, hover);
                    body.Children.Add(row);
                }
            }
            else
            {
                var wp = new WrapPanel { Width = 88 * Math.Min(5, Math.Max(1, entries.Count)) };
                foreach (var en in entries)
                {
                    var tile = new Border { Width = 84, Margin = new Thickness(2), Padding = new Thickness(4, 8, 4, 6), CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Cursor = Cursors.Hand, Tag = en, ToolTip = en.Name };
                    var sp = new StackPanel();
                    FrameworkElement im;
                    if (en.Img != null) { var i2 = new Image { Source = en.Img }; RenderOptions.SetBitmapScalingMode(i2, BitmapScalingMode.HighQuality); im = i2; }
                    else im = new Viewbox { Child = en.Visual };
                    im.Width = 46; im.Height = 46; im.HorizontalAlignment = HorizontalAlignment.Center;
                    var nm = Text(en.Name, 11.5, Fg()); nm.TextWrapping = TextWrapping.Wrap; nm.TextTrimming = TextTrimming.CharacterEllipsis; nm.TextAlignment = TextAlignment.Center;
                    nm.MaxHeight = 32; nm.Margin = new Thickness(0, 6, 0, 0); nm.HorizontalAlignment = HorizontalAlignment.Center;
                    sp.Children.Add(im); sp.Children.Add(nm); tile.Child = sp;
                    StackItemEvents(tile, hover);
                    wp.Children.Add(tile);
                }
                body.Children.Add(wp);
            }
            if (preview) { w.ShowActivated = false; w.IsHitTestVisible = false; }
            else w.Deactivated += delegate { if (stackWin == w) CloseStack(); };
            w.KeyDown += (s, e) => { if (e.Key == Key.Escape) CloseStack(); };
            w.Left = -10000; w.Top = -10000;
            w.Show(); w.UpdateLayout();
            // dock bu arada yeniden kurulduysa ayni anahtarli yeni oge (o da yoksa seridin ortasi)
            if (PresentationSource.FromVisual(el) == null)
            {
                var nu = items.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.Uid == el.Uid);
                el = nu ?? (FrameworkElement)bar;
            }
            Point c0 = el.PointToScreen(new Point(el.ActualWidth / 2, el.ActualHeight / 2));
            double cx = c0.X / dpi, cy = c0.Y / dpi;
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight, ww = w.ActualWidth, wh = w.ActualHeight;
            Rect r = BarRect(); double gap = 12, pad = 14, x, y;
            switch (edge)
            {
                case "left": x = r.Right + gap - pad; y = cy - wh / 2; break;
                case "right": x = r.Left - gap + pad - ww; y = cy - wh / 2; break;
                case "top": x = cx - ww / 2; y = r.Bottom + gap - pad; break;
                default: x = cx - ww / 2; y = r.Top - gap + pad - wh; break;
            }
            double top0 = S.Bool("menuBar", false) ? 32 : 0;
            w.Left = Math.Max(0, Math.Min(x, sw - ww)); w.Top = Math.Max(top0, Math.Min(y, sh - wh));
            if (PanelBlur() > 0 && !ShotMode) { w.UpdateLayout(); PanelGlass(box); }
            Ui.OpenAnim(w.Content as UIElement, edge);
            if (!preview) { stackFor = el; if (el != bar) SetHoverScale(el, true); w.Activate(); }
        }

        void StackItemEvents(Border b, string hover)
        {
            b.MouseEnter += delegate { b.Background = Ui.Brush(hover); };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += delegate
            {
                var en = (StackEntry)b.Tag; CloseStack();
                if (en.Action == "ksettings") { App.OpenSettings(); return; }
                try
                {
                    var psi = new ProcessStartInfo(en.Path) { UseShellExecute = true };
                    if (!string.IsNullOrEmpty(en.Args)) psi.Arguments = en.Args;
                    Process.Start(psi);
                }
                catch (Exception ex) { Log.Write("Yigin: " + ex.Message); }
            };
        }

        string DownloadsView() { string v = S.Str("downloadsView", "grid"); return v == "list" || v == "open" ? v : "grid"; }

        List<StackEntry> DownloadsEntries(int max)
        {
            var res = new List<StackEntry>();
            try
            {
                var tr = Lang.Culture;
                var di = new DirectoryInfo(DownloadsPath());
                foreach (var f in di.EnumerateFileSystemInfos().Where(f => (f.Attributes & FileAttributes.Hidden) == 0).OrderByDescending(f => f.LastWriteTime).Take(max))
                    res.Add(new StackEntry { Name = f.Name, Path = f.FullName, Sub = f.LastWriteTime.ToString("d MMM", tr), Img = Icons.ShellIcon(f.FullName, 64, "dl|" + f.FullName + "|" + f.LastWriteTime.Ticks) });
            }
            catch (Exception ex) { Log.Write("Indirilenler: " + ex.Message); }
            return res;
        }

        void OpenDownloads(FrameworkElement el)
        {
            string mode = DownloadsView();
            if (mode == "open") { Shell("explorer.exe", "\"" + DownloadsPath() + "\""); return; }
            if (stackWin != null && !dlPreviewUntil.HasValue) { CloseStack(); return; }
            dlPreviewUntil = null;
            ShowStack(el, "İndirilenler", DownloadsEntries(30), mode, DownloadsPath(), "Burada bir şey yok", false);
        }

        // Indirilenler'in davranisi degisince simgenin ustunde birkac saniyelik onizleme
        void DownloadsPreview()
        {
            if (!S.Bool("dockShowDownloads", true)) return;
            peekUntil = DateTime.Now.AddSeconds(3.5); ShowDock(true);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
            t.Tick += delegate
            {
                t.Stop();
                var el = items.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.Uid == "downloads"); if (el == null) return;
                string mode = DownloadsView();
                if (mode == "open") ShowStack(el, "İndirilenler", new List<StackEntry>(), "grid", null, "Tıklayınca İndirilenler klasörü açılır", true);
                else ShowStack(el, mode == "list" ? "İndirilenler · liste" : "İndirilenler · simge", DownloadsEntries(10), mode, null, "Burada bir şey yok", true);
                dlPreviewUntil = DateTime.Now.AddSeconds(2.6);
            };
            t.Start();
        }

        void ShowGroupStack(FrameworkElement el, DockItem it)
        {
            if (stackWin != null) { CloseStack(); return; }
            var entries = it.Items.Select(q => Str(q, "type") == "ksettings"
                ? new StackEntry { Name = "Kovan ayarları", Action = "ksettings", Visual = KSettingsVisual() }
                : new StackEntry { Name = Str(q, "name"), Path = Str(q, "path"), Args = Str(q, "args"), Visual = Visual(new DockItem { Name = Str(q, "name"), Path = Str(q, "path"), Target = Icons.ResolveTarget(Str(q, "path")), Glyph = Str(q, "glyph") }) }).ToList();
            ShowStack(el, it.Name, entries, "grid", null, "Burada bir şey yok", false);
        }

        // test: Indirilenler ya da ilk grup yiginini ekrana koymadan kurup resmini kaydet
        public void SaveStackShot(string kind, string file)
        {
            FrameworkElement el;
            if (kind == "group")
            {
                el = items.Children.OfType<FrameworkElement>().FirstOrDefault(c => { var it = ItemOf(c.Tag); return it != null && it.Kind == "group"; });
                if (el == null) { Log.Write("Test: dock'ta grup yok"); return; }
                ShowGroupStack(el, ItemOf(el.Tag));
            }
            else
            {
                el = items.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.Uid == "downloads");
                if (el == null) { Log.Write("Test: Indirilenler yok"); return; }
                ShowStack(el, "İndirilenler", DownloadsEntries(30), DownloadsView(), DownloadsPath(), "Burada bir şey yok", true);
            }
            var w = stackWin; w.Left = -30000;
            var root = (FrameworkElement)w.Content; root.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth + 28), (int)Math.Ceiling(root.ActualHeight + 28), 96, 96, PixelFormats.Pbgra32);
            rtb.Render(root);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(file)) enc.Save(fs);
            CloseStack();
        }

        // kendiliginden kapanan onizleme ve yigin acikken dock gorunur kalsin
        void StackTick()
        {
            if (dlPreviewUntil.HasValue && DateTime.Now >= dlPreviewUntil.Value) { dlPreviewUntil = null; CloseStack(); }
        }

        // ================================================================ grup yapma
        // sag tik -> "Grup yap…": tiklanan simgeler secilir (onay isareti); "Grup olustur" secilenleri ilk secilenin yerinde toplar
        const string GroupBarXaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Grup' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ShowActivated='False' ResizeMode='NoResize' SizeToContent='WidthAndHeight'
        FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='13' Foreground='White'>
  <Border x:Name='GbBox' Margin='12' CornerRadius='18' Background='#F51C1C20' BorderBrush='#1AFFFFFF' BorderThickness='1' Padding='16,12,12,12'>
    <Border.Effect><DropShadowEffect BlurRadius='16' ShadowDepth='2' Direction='270' Opacity='0.25' Color='Black'/></Border.Effect>
    <Grid>
      <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
      <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
      <TextBlock Text='Uygulamaları seç' FontWeight='SemiBold' FontSize='13.5' VerticalAlignment='Center' Margin='2,0,0,10'/>
      <TextBlock x:Name='GbText' Grid.Column='1' HorizontalAlignment='Right' VerticalAlignment='Center' Foreground='#AAFFFFFF' Margin='0,0,2,10'/>
      <Border Grid.Row='1' CornerRadius='13' Background='#26FFFFFF' Padding='10,0' Margin='0,0,16,0' VerticalAlignment='Center'>
        <Grid>
          <TextBlock x:Name='GbHint' Text='Grup adı' Foreground='#66FFFFFF' VerticalAlignment='Center' IsHitTestVisible='False'/>
          <TextBox x:Name='GbName' Width='170' Background='Transparent' BorderThickness='0' Foreground='White' CaretBrush='White' VerticalContentAlignment='Center' Padding='0,5' FontSize='13'/>
        </Grid>
      </Border>
      <StackPanel Grid.Row='1' Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
        <Border x:Name='GbCancel' CornerRadius='14' Background='#26FFFFFF' Padding='14,5' Cursor='Hand' Margin='0,0,6,0'><TextBlock Text='İptal'/></Border>
        <Border x:Name='GbOk' CornerRadius='14' Background='ACCENT' Padding='14,5' Cursor='Hand'><TextBlock Text='Grup oluştur' Foreground='#FF111111' FontWeight='SemiBold'/></Border>
      </StackPanel>
    </Grid>
  </Border>
</Window>";

        List<object> groupSel; Window groupBar;

        bool IsSelected(DockItem it) { return groupSel != null && it != null && groupSel.Any(p => ReferenceEquals(p, it.Pin)); }

        void StartGroupSelect(DockItem it)
        {
            CloseStack();
            groupSel = new List<object>();
            if (it != null && (it.Kind == "pin" || it.Kind == "ksettings")) groupSel.Add(it.Pin);
            BuildGroupBar();
            ((TextBox)groupBar.FindName("GbName")).Text = "";
            UpdateGroupBar();
            if (!groupBar.IsVisible) Ui.OpenAnim(groupBar.Content as UIElement, edge);   // yerine konduktan sonra baslar
            groupBar.Show();
            Update(true);
            MoveGroupBar();
        }

        // grup cubugu secili temanin renkleriyle kurulur (diger paneller ve sag tik menusuyle ayni arka plan)
        void BuildGroupBar()
        {
            if (groupBar != null) return;
            var w = (Window)XamlReader.Parse(GroupBarXaml.Replace("'ACCENT'", "'" + Ui.Accent + "'"));
            groupBar = w;
            if (Ui.Light) Theme.ConvertTree(w, true);
            var box = (Border)w.FindName("GbBox"); box.Background = PanelBrush(); box.BorderBrush = PanelBorder();
            var nb = (TextBox)w.FindName("GbName");
            nb.Foreground = Ui.Brush(Fg()); nb.CaretBrush = Ui.Brush(Fg());
            Lang.ConvertTree(w);
            ((Border)w.FindName("GbOk")).MouseLeftButtonUp += delegate { CompleteGroupSelect(); };
            ((Border)w.FindName("GbCancel")).MouseLeftButtonUp += delegate { StopGroupSelect(); };
            nb.TextChanged += delegate { ((TextBlock)w.FindName("GbHint")).Visibility = nb.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; };
            nb.KeyDown += (s, e) => { if (e.Key == Key.Return) CompleteGroupSelect(); else if (e.Key == Key.Escape) StopGroupSelect(); };
            w.SourceInitialized += delegate { KNative.MakeTool(new WindowInteropHelper(w).Handle, false); };
        }

        // test (--shot ... --group): grup cubugunu ekran disinda kurup resmini kaydet
        public void ShotGroupBar(string file)
        {
            BuildGroupBar();
            groupSel = new List<object> { new object(), new object() }; UpdateGroupBar(); groupSel = null;
            groupBar.Left = -30000; groupBar.Top = -30000; groupBar.Show(); groupBar.UpdateLayout();
            var c = (FrameworkElement)groupBar.Content;
            int w = (int)Math.Ceiling(c.ActualWidth + 24), h = (int)Math.Ceiling(c.ActualHeight + 24);
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(Ui.Brush("#FF5A6B7A"), null, new Rect(0, 0, w, h));
            rtb.Render(dv); rtb.Render(c);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = System.IO.File.Create(file)) enc.Save(fs);
            groupBar.Hide();
        }

        // canli tema degisimi: cubuk yeni renklerle yeniden kurulur; secim surerken acik kalir, yazilan ad korunur
        void RethemeGroupBar()
        {
            if (groupBar == null) return;
            bool vis = groupBar.IsVisible;
            string name = ((TextBox)groupBar.FindName("GbName")).Text;
            try { groupBar.Close(); } catch { }
            groupBar = null;
            if (!vis) return;
            BuildGroupBar();
            ((TextBox)groupBar.FindName("GbName")).Text = name;
            UpdateGroupBar();
            groupBar.Show();
            MoveGroupBar();
        }

        void UpdateGroupBar()
        {
            if (groupBar == null) return;
            int n = groupSel.Count;
            var gt = (TextBlock)groupBar.FindName("GbText"); gt.Text = n + " seçili"; Lang.ConvertTree(gt);
            var ok = (Border)groupBar.FindName("GbOk"); ok.IsEnabled = n >= 2; ok.Opacity = n >= 2 ? 1 : 0.45;
        }

        void MoveGroupBar()
        {
            if (groupBar == null) return;
            ((Border)groupBar.FindName("GbBox")).CornerRadius = new CornerRadius(Math.Round(22 * dockScale, 1));
            groupBar.UpdateLayout();
            Rect r = BarRect(); double gap = 12, pad = 12;
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight, w = groupBar.ActualWidth, h = groupBar.ActualHeight;
            switch (edge)
            {
                case "left": groupBar.Left = r.Right + gap - pad; groupBar.Top = Math.Max(0, Math.Min((r.Top + r.Bottom) / 2 - h / 2, sh - h)); break;
                case "right": groupBar.Left = r.Left - gap + pad - w; groupBar.Top = Math.Max(0, Math.Min((r.Top + r.Bottom) / 2 - h / 2, sh - h)); break;
                case "top": groupBar.Left = Math.Max(0, Math.Min((r.Left + r.Right) / 2 - w / 2, sw - w)); groupBar.Top = r.Bottom + gap - pad; break;
                default: groupBar.Left = Math.Max(0, Math.Min((r.Left + r.Right) / 2 - w / 2, sw - w)); groupBar.Top = r.Top - gap + pad - h; break;
            }
        }

        void ToggleGroupSelect(FrameworkElement el)
        {
            var it = ItemOf(el.Tag);
            if (it == null || (it.Kind != "pin" && it.Kind != "ksettings")) return;
            var hit = groupSel.FirstOrDefault(p => ReferenceEquals(p, it.Pin));
            if (hit != null) groupSel.Remove(hit); else groupSel.Add(it.Pin);
            UpdateGroupBar(); Update(true); MoveGroupBar();
        }

        void StopGroupSelect()
        {
            groupSel = null;
            if (groupBar != null) groupBar.Hide();
            Update(true);
        }

        void CompleteGroupSelect()
        {
            if (groupSel == null || groupSel.Count < 2) return;
            string name = ((TextBox)groupBar.FindName("GbName")).Text.Trim(); if (name == "") name = "Grup";
            var grpItems = new ArrayList();
            var grp = new Dictionary<string, object> { { "type", "group" }, { "name", name }, { "items", grpItems } };
            var outp = new List<object>(); bool placed = false;
            // Baslat / Kovan ayarlari dugmeleri ayar dosyasinda yoksa (yalnizca gorunumde) once listeye alinir
            var all = RawPins().ToList();
            foreach (var m in model) if (m.Pin != null && !all.Any(p => ReferenceEquals(p, m.Pin)) && groupSel.Any(p => ReferenceEquals(p, m.Pin))) all.Add(m.Pin);
            foreach (var p in all)
            {
                if (groupSel.Any(q => ReferenceEquals(q, p))) { grpItems.Add(p); if (!placed) { outp.Add(grp); placed = true; } continue; }
                outp.Add(p);
            }
            S.Set("pinned", new ArrayList(outp)); S.Save();
            StopGroupSelect();
        }

        // grup secimi gorunumu: secilen simge karartilir ve ortasinda onay isareti; gruplanamayanlar soluk
        void ApplyGroupSelLook(Grid g, FrameworkElement visual, object tag, string tip)
        {
            var gi = ItemOf(tag);
            bool selectable = gi != null && (gi.Kind == "pin" || gi.Kind == "ksettings");
            if (selectable && IsSelected(gi))
            {
                var wrap = new Grid { Width = 42, Height = 42, HorizontalAlignment = visual.HorizontalAlignment, VerticalAlignment = visual.VerticalAlignment, Margin = visual.Margin };
                g.Children.Remove(visual);
                visual.HorizontalAlignment = HorizontalAlignment.Center; visual.VerticalAlignment = VerticalAlignment.Center; visual.Margin = new Thickness(0);
                wrap.Children.Add(visual);
                wrap.Children.Add(new Border { CornerRadius = new CornerRadius(11), Background = Ui.Brush("#80000000") });
                var ck = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Ui.Brush("#B3000000"), BorderBrush = Ui.Brush("#33FFFFFF"), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                ck.Child = Ui.Glyph(0xE73E, 12, "#FFFFFFFF");
                wrap.Children.Add(ck);
                g.Children.Insert(0, wrap);
                g.ToolTip = tip + " (seçildi · kaldırmak için tıkla)";
            }
            else if (selectable) g.ToolTip = tip + " (gruba eklemek için tıkla)";
            else g.Opacity = 0.35;
        }
    }
}
