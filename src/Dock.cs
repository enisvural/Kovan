// Dock: PowerShell surumundeki "DOCK" bolumunun C# karsiligi.
// Tasinanlar: konum (alt/ust/sol/sag, kenar boyunca konum, kenar boslugu, boyut), sabitlenmis uygulamalar, Baslat,
// ayirici/bosluk, Kovan ayarlari dugmesi, gruplar, acik uygulamalar, Indirilenler, Geri Donusum Kutusu, acik uygulama
// noktalari, uzerine gelince buyume, ekleme/cikarma animasyonlari, sag tik menusu, Sabit/Akilli/Kenarda gorunurluk
// ve Sabit modda ekranda yer ayirma.
// Buzlu cam, surukle-birak siralama, yiginlar ve grup yapma DockMore.cs'te.
// Henuz tasinmayanlar: duzenleme modu (ayarlar penceresine bagli), menu cubugu ogeleri (menu cubugu kapaliyken).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Kovan
{
    public class DockItem
    {
        public string Kind;      // start | pin | sep | space | ksettings | group | run
        public string Name, Path, Args, Target, Glyph;
        public bool Frame;       // UWP (ApplicationFrameHost) penceresi
        public List<KWin> Windows = new List<KWin>();
        public Dictionary<string, object> Pin;
        public List<Dictionary<string, object>> Items;   // grup icerigi
    }

    public partial class Dock
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Dock' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ShowActivated='False' ResizeMode='NoResize'
        SizeToContent='Width' Height='118' FontFamily='Segoe UI Variable Text, Segoe UI' UseLayoutRounding='True'>
  <Grid>
    <Border Name='Bar' VerticalAlignment='Bottom' HorizontalAlignment='Center' Margin='16,0,16,8' Padding='8,3,8,3'
            CornerRadius='22' Background='#E6141416' BorderThickness='0' AllowDrop='True'>
      <Border.RenderTransform><TranslateTransform x:Name='Slide' Y='0'/></Border.RenderTransform>
      <StackPanel Name='Items' Orientation='Horizontal'/>
    </Border>
  </Grid>
</Window>";

        public Window Win;
        Border bar; TranslateTransform slide; StackPanel items; ScaleTransform scaleTf = new ScaleTransform(1, 1);
        readonly Settings S;
        public bool ShotMode;          // test: ekrana koymadan bir kez kur ve resmini kaydet
        public IntPtr Hwnd;

        string edge = "bottom"; bool vert; double dockScale = 1.0; double dpi = 1.0;
        DependencyProperty axisTf, sizeProp, liftProp; int liftSign = -1;
        List<DockItem> model = new List<DockItem>();
        string rawSig, sig;
        bool shown = true; DateTime? hideAt; bool menuOpen;
        DateTime refreshAt = DateTime.MinValue, nextUpdate = DateTime.MinValue;
        double? resEdge; string resKey, resSide;
        bool? recycleFull;
        DispatcherTimer timer;
        static readonly Dictionary<string, string> NameCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static readonly Dictionary<string, string> UriApps = new Dictionary<string, string> {
            { "ms-settings:", @"shell:AppsFolder\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel" } };
        const string RecycleBinShell = "::{645FF040-5081-101B-9F08-00AA002F954E}";
        // Windows 11'de bu exe'ler aslinda Store uygulamasini acar; uygulamanin kendi simgesi kullanilir
        static readonly Dictionary<string, string> AliasApps = new Dictionary<string, string> {
            { "wt", @"shell:AppsFolder\Microsoft.WindowsTerminal_8wekyb3d8bbwe!App" },
            { "windowsterminal", @"shell:AppsFolder\Microsoft.WindowsTerminal_8wekyb3d8bbwe!App" },
            { "notepad", @"shell:AppsFolder\Microsoft.WindowsNotepad_8wekyb3d8bbwe!App" } };

        public Dock(Settings s)
        {
            S = s;
            Win = (Window)XamlReader.Parse(Xaml);
            bar = (Border)Win.FindName("Bar"); slide = (TranslateTransform)Win.FindName("Slide"); items = (StackPanel)Win.FindName("Items");
            bar.LayoutTransform = scaleTf;
            if (Ui.Light) bar.Background = Ui.Brush("#E6F3F3F5");
            Ui.AnimOn = S.Bool("dockAnimations", true);
            dpi = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth;
            LoadHoverMag();
            SetLayout();
            userScale = S.Num("dockScale", 1.0, 0.6, 1.5); SetScale(userScale);
            Win.SourceInitialized += delegate { Hwnd = new WindowInteropHelper(Win).Handle; KNative.MakeTool(Hwnd, true); };
            Win.SizeChanged += delegate { SetPosition(); };
            bar.SizeChanged += delegate { FitScale(); SetPosition(); };   // serit uzayip kisalinca (oge, buyume) yeniden ortalanir; sigmazsa kuculur
            bar.DragOver += (o, e) => { e.Effects = DragDropEffects.Link; e.Handled = true; };
            bar.Drop += OnDrop;
            Update(true);
        }

        public void Show()
        {
            if (ShotMode) { Win.Left = -30000; Win.Top = BenchReal ? -30000 : 0; SetLayout(); }   // (ShotMode kurucudan sonra verilir: dock resimde icerik boyunda)
            Win.Show();
            Win.UpdateLayout();
            UpdateReserve();
            SetPosition();
            if (ShotMode) { UpdateBlur(); return; }   // (resimde buzlu cam yerine duz renk)
            InitGlass();
            HookShell();
            timer =new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        // Ayarlar penceresinden: konum, kenar, boyut, mod, cam ve ogeler yeniden uygulanir (dock yeniden kurulmaz)
        public void Reload()
        {
            Ui.AnimOn = S.Bool("dockAnimations", true);
            LoadHoverMag();
            SetLayout();
            userScale = S.Num("dockScale", 1.0, 0.6, 1.5); SetScale(userScale);
            shown = true;
            Update(true);
            Win.UpdateLayout();
            resKey = null; UpdateReserve();
            SetPosition();
            glassKey = ""; plainFor = null; UpdateBlur();
        }
        public void ReloadPosition() { SetPosition(); }
        // uykudan uyaninca: ekran ve calisma alani degismis olabilir; yer ayirma, konum, cam ve ogeler yeniden kurulur
        public void Resume()
        {
            if (!ShotMode)
            {
                try { dpi = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth; } catch { }
                resKey = null; UpdateReserve();
                SetPosition();
            }
            glassKey = ""; plainFor = null; UpdateBlur();
            Update(true);
        }
        public void ResetMenuStyles() { menuStyles = null; }
        public void ReloadGlass() { glassKey = ""; plainFor = null; UpdateBlur(); }
        // canli tema degisimi: simgeler, karolar ve cam yeni temayla yeniden kurulur
        public void ApplyTheme()
        {
            CloseStack();
            ResetMenuStyles();   // sag tik menusu de yeni temanin renkleriyle kurulsun
            RethemeGroupBar();
            bar.Background = Ui.Brush(Ui.Light ? "#E6F3F3F5" : "#E6141416");
            ReloadGlass();
            Update(true);
        }
        public void PreviewDownloads() { DownloadsPreview(); }
        public string EdgeName { get { return edge; } }

        public void Close()
        {
            CloseStack();
            KNative.UnhookShell(Hwnd);
            try { if (groupBar != null) groupBar.Close(); } catch { }
            try { if (timer != null) timer.Stop(); if (Hwnd != IntPtr.Zero && resSide != null) KNative.AppBarRemove(Hwnd); } catch { }
            try { Win.Close(); } catch { }
        }

        void Tick()
        {
            var now = DateTime.Now;
            if (now >= nextUpdate || (refreshAt != DateTime.MinValue && now >= refreshAt))
            {
                nextUpdate = now.AddSeconds(1); refreshAt = DateTime.MinValue;
                Update(false);
                UpdateBlur();   // (ayni yerde 4 saniyede bir yenilenir)
            }
            // calisma alani degisti (or. Sabit'ten Kenarda'ya geciste ayrilan yer Windows'ca gec birakilir): konumu yeniden hesapla.
            // Yoksa dock eski calisma alanina gore, ayrilan yer kadar yukarida kaliyordu.
            if (!ShotMode) { var wa = WorkArea(); if (wa != lastWa) { lastWa = wa; SetPosition(); } }
            UpdateVisibility();
            UpdateDsActive();
            CheckDsMore(now);
            UpdateEditIdle();
            StackTick();
            if (blurAt.HasValue && now >= blurAt.Value) { blurAt = null; UpdateBlur(); }
        }

        // ================================================================ yerlesim
        double Gap() { return S.Num("dockGap", 8, 0, 40); }
        // pencere, buyuyen simgeye yer kalacak kadar kalin (simge 56 px; buyume payi en az 46 px)
        double Thickness() { return Math.Ceiling(64 * dockScale + Math.Max(46, 56 * dockScale * (hoverMag - 1) + 14) + Gap()); }
        // uzerine gelince simgenin buyume orani (Ayarlar > Dock > Uzerine gelince buyume; 1 = kapali)
        static double hoverMag = 1.16;
        void LoadHoverMag() { hoverMag = S.Num("dockHover", 1.16, 1.0, 1.6); }
        string Edge()
        {
            string v = S.Str("dockEdge", "");
            if (v == "left" || v == "right") return v;
            if (v == "top" && !S.Bool("menuBar", false)) return "top";
            return "bottom";
        }
        double Pos()
        {
            if (S.Has("dockPos")) return S.Num("dockPos", 0.5, 0, 1);
            switch (S.Str("dockAlign", "")) { case "start": return 0; case "end": return 1; default: return 0.5; }
        }

        void SetLayout()
        {
            edge = Edge(); vert = edge == "left" || edge == "right";
            double gap = Gap();
            axisTf = vert ? TranslateTransform.YProperty : TranslateTransform.XProperty;
            sizeProp = vert ? FrameworkElement.HeightProperty : FrameworkElement.WidthProperty;
            liftProp = vert ? TranslateTransform.XProperty : TranslateTransform.YProperty;
            liftSign = (edge == "left" || edge == "top") ? 1 : -1;
            items.Orientation = vert ? Orientation.Vertical : Orientation.Horizontal;
            switch (edge)
            {
                case "left":
                    bar.HorizontalAlignment = HorizontalAlignment.Left; bar.VerticalAlignment = VerticalAlignment.Center;
                    bar.Margin = new Thickness(gap, 16, 0, 16); bar.Padding = new Thickness(3, 8, 3, 8); break;
                case "right":
                    bar.HorizontalAlignment = HorizontalAlignment.Right; bar.VerticalAlignment = VerticalAlignment.Center;
                    bar.Margin = new Thickness(0, 16, gap, 16); bar.Padding = new Thickness(3, 8, 3, 8); break;
                case "top":
                    bar.HorizontalAlignment = HorizontalAlignment.Center; bar.VerticalAlignment = VerticalAlignment.Top;
                    bar.Margin = new Thickness(16, gap, 16, 0); bar.Padding = new Thickness(8, 3, 8, 3); break;
                default:
                    bar.HorizontalAlignment = HorizontalAlignment.Center; bar.VerticalAlignment = VerticalAlignment.Bottom;
                    bar.Margin = new Thickness(16, 0, 16, gap); bar.Padding = new Thickness(8, 3, 8, 3); break;
            }
            slide.BeginAnimation(TranslateTransform.XProperty, null); slide.BeginAnimation(TranslateTransform.YProperty, null);
            slide.X = 0; slide.Y = 0;
            // yan dock: pencere ekran boyunda sabit, serit icinde konumlanir (oge eklenip cikarken pencere her karede
            // yeniden boyutlanip tasinmaz; takilma buydu). Resim modunda eskisi gibi icerige gore.
            // Alt/ust dock da ayni sekilde ekran genisliginde: uzerine gelince buyuyen simgelerle serit iki yana uzarken
            // pencere yeniden boyutlanmaz (pencerenin saydam kismi tiklamalari alttaki pencerelere gecirir).
            if (vert && !ShotMode) { Win.SizeToContent = SizeToContent.Manual; Win.Width = Thickness(); bar.VerticalAlignment = VerticalAlignment.Top; }
            else if (vert) { Win.SizeToContent = SizeToContent.Height; Win.Width = Thickness(); }
            else if (!ShotMode || BenchReal) { Win.SizeToContent = SizeToContent.Manual; Win.Height = Thickness(); bar.HorizontalAlignment = HorizontalAlignment.Left; }
            else { Win.SizeToContent = SizeToContent.Width; Win.Height = Thickness(); }
        }

        void SetScale(double s)
        {
            dockScale = s; scaleTf.ScaleX = s; scaleTf.ScaleY = s;
            if (vert) Win.Width = Thickness(); else Win.Height = Thickness();
        }

        // dock ekrana sigmiyorsa (cok oge: menu cubugu ve notch kapaliyken butun durum karolari dahil) butun ogeleri
        // kapsayacak kadar kuculur; yer acilinca ayarlardaki boyuta geri doner. Olcum buyumesiz serit uzerinden (titremez).
        double userScale = 1.0;
        void FitScale()
        {
            double raw = vert ? bar.ActualHeight : bar.ActualWidth; if (raw <= 0 || dockScale <= 0) return;
            double baseRaw = raw - MagExtra() / dockScale;
            Rect wa = WorkArea(); double waLen = vert ? wa.Height : wa.Width; if (waLen <= 0) return;
            double edgePad = 52 * Math.Max(0, hoverMag - 1) + 4;   // en bastaki/sondaki simge buyuyunce tasan kisim (olcekli)
            double fit = (waLen - 32) / (baseRaw + 2 * edgePad);
            double want = Math.Max(0.4, Math.Min(userScale, Math.Floor(fit * 100) / 100));
            if (Math.Abs(want - dockScale) < 0.005) return;
            SetScale(want);
            resKey = null; UpdateReserve();
        }

        double BarHeight()
        {
            double h = vert ? bar.ActualWidth : bar.ActualHeight;
            if (h <= 0) h = 64;
            return h * dockScale;
        }

        void SetPosition()
        {
            if (ShotMode && !BenchReal) { Win.Left = -30000; Win.Top = 0; return; }
            Rect wa = WorkArea();
            double pos = Pos();
            double? res = resEdge.HasValue ? resEdge.Value / dpi : (double?)null;
            // Kenar boyunca: pencere seridi ve iki yanda buyume payini kapsar. Serit buyurken (uzerine gelince) ya da biraz
            // uzayip kisalirken pencere yeniden boyutlanmaz, yalnizca serit pencerenin icinde kayar (kenar boslugu). Pencere,
            // ekranin tamami yerine yalnizca gereken kadar: saydam pencere her karede butunuyle yeniden cizildigi icin
            // ekran genisligindeki pencere animasyonlari agirlastiriyordu.
            double waStart = vert ? wa.Top : wa.Left, waLen = vert ? wa.Height : wa.Width, g = Gap();
            double len = (vert ? bar.ActualHeight : bar.ActualWidth) * dockScale;
            if (len > 0)
            {
                double baseLen = Math.Max(0, len - MagExtra());                       // buyumesiz serit
                double pad = 16 + 52 * dockScale * Math.Max(0, hoverMag - 1) + 4;   // en bastaki/sondaki simge buyuyunce tasan kisim
                double barStart = waStart + 16 + Math.Max(0, waLen - 32 - len) * pos;   // seridin ekrandaki yeri (su anki boyuyla)
                double baseStart = waStart + 16 + Math.Max(0, waLen - 32 - baseLen) * pos;
                double needA = Math.Max(waStart, baseStart - pad), needB = Math.Min(waStart + waLen, baseStart + baseLen + pad);
                double curA = vert ? Win.Top : Win.Left, curL = vert ? Win.Height : Win.Width;
                bool ok = !double.IsNaN(curL) && curA <= needA + 0.5 && curA + curL >= needB - 0.5 && curL <= (needB - needA) + 240
                    && curA >= waStart - 0.5 && curA + curL <= waStart + waLen + 0.5;
                if (!ok)
                {
                    double a = Math.Max(waStart, needA - 60), b = Math.Min(waStart + waLen, needB + 60);   // biraz fazlasi: kucuk degisimlerde yeniden boyutlanmasin
                    if (vert) { Win.Top = a; Win.Height = b - a; } else { Win.Left = a; Win.Width = b - a; }
                    curA = a;
                }
                double off = Math.Round(barStart - curA, 2);
                Thickness mg;
                switch (edge)
                {
                    case "left": mg = new Thickness(g, off, 0, 0); break;
                    case "right": mg = new Thickness(0, off, g, 0); break;
                    case "top": mg = new Thickness(off, g, 0, 0); break;
                    default: mg = new Thickness(off, 0, 0, g); break;
                }
                if (bar.Margin != mg) bar.Margin = mg;
            }
            else if (vert) { if (Win.Top != wa.Top) Win.Top = wa.Top; if (Win.Height != wa.Height) Win.Height = wa.Height; }
            else { if (Win.Left != wa.Left) Win.Left = wa.Left; if (Win.Width != wa.Width) Win.Width = wa.Width; }
            double off2 = ShotMode ? -30000 : 0;   // (test, --mag-bench-real: gercek yerlesim, ama ekranin disinda)
            if (edge == "left") Win.Left = res ?? wa.Left;
            else if (edge == "right") Win.Left = (res ?? wa.Right) - Win.Width;
            else if (edge == "top") Win.Top = (res ?? wa.Top) + off2;
            else Win.Top = (res ?? wa.Bottom) - Win.Height + off2;
        }
        public bool BenchReal;   // test: resim modunda gercek (ekran genisliginde) yerlesimle olc

        // buyuyen simgelerin seride eklettigi uzunluk (kenar bosluklari)
        double MagExtra()
        {
            double s = 0;
            foreach (UIElement c in items.Children)
            {
                var fe = c as FrameworkElement; if (fe == null || !magTiles.Contains(fe)) continue;
                var m = fe.Margin; s += vert ? m.Top + m.Bottom : m.Left + m.Right;
            }
            return s * dockScale;
        }

        // Sabit modda ekranin dock kenarinda dock kadar yer ayir (tam ekran pencereler dock'a kadar uzanir)
        void UpdateReserve()
        {
            if (Hwnd == IntPtr.Zero || ShotMode) return;
            bool want = S.Str("dockMode", "fixed") == "fixed";
            string key = want + "|" + edge + "|" + dpi + "|" + dockScale + "|" + (int)BarHeight();
            if (key == resKey) { SetPosition(); return; }
            resKey = key;
            try
            {
                if (resSide != null && resSide != edge) { KNative.AppBarRemove(Hwnd); resEdge = null; }
                if (want)
                {
                    var px = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                    int code = edge == "left" ? 0 : edge == "right" ? 2 : edge == "top" ? 1 : 3;
                    resEdge = KNative.AppBarEdge(Hwnd, code, px.Left, px.Top, px.Right, px.Bottom, (int)Math.Floor((BarHeight() + Gap()) * dpi));
                    resSide = edge;
                }
                else { KNative.AppBarRemove(Hwnd); resEdge = null; resSide = null; }
                SetPosition();
            }
            catch (Exception ex) { Log.Write("Dock yer ayirma: " + ex.Message); }
        }

        // ================================================================ gorunurluk (Sabit / Akilli / Kenarda)
        void ShowDock(bool show)
        {
            if (shown == show) return;
            shown = show;
            var prop = vert ? TranslateTransform.XProperty : TranslateTransform.YProperty;
            double hid = 130 + Gap();
            double off = (edge == "left" || edge == "top") ? -hid : hid;
            if (show) Ui.Anim(slide, prop, 0, 380, Ui.SoftOut); else Ui.Anim(slide, prop, off, 320, Ui.Soft);
            // buzlu cam: gizlenirken hemen gecersiz, gorunurken kayma bitince yeniden alinir
            if (!show) glassKey = ""; else blurAt = DateTime.Now.AddMilliseconds(400);
        }

        static uint myPid; Rect lastWa;
        // calisma alani her seferinde Windows'tan okunur (WPF'nin onbellegi ayrilan yer degisince gec yenilenebiliyor)
        Rect WorkArea()
        {
            try { var w = System.Windows.Forms.SystemInformation.WorkingArea; return new Rect(w.Left / dpi, w.Top / dpi, w.Width / dpi, w.Height / dpi); }
            catch { return SystemParameters.WorkArea; }
        }
        bool ForegroundCovers(int[] area)
        {
            IntPtr fg = KNative.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == Hwnd) return false;
            string c = KNative.ClassOf(fg);
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return false;
            if (KNative.IsIconic(fg) || !KNative.Visible(fg) || KNative.Cloaked(fg)) return false;
            // Kovan'in kendi pencereleri (Ayarlar, paneller, notch) dock'u gizlemez
            if (myPid == 0) myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            if (KNative.PidOf(fg) == myPid) return false;
            // gorunen sinir: gorunmez kenarlar yuzunden dock'a yalnizca yaklasan pencere onu gizlemesin (4 px pay)
            int[] r = KNative.VisibleRect(fg); if (r == null) return false;
            const int m = 4;
            return r[0] < area[2] - m && r[2] > area[0] + m && r[1] < area[3] - m && r[3] > area[1] + m;
        }

        void UpdateVisibility()
        {
            string mode = S.Str("dockMode", "fixed");
            // tam ekran uygulama (video, oyun): dock tamamen gizlenir, fare kenara gitse de gelmez (menu cubugu ve
            // notch da gizlenir). Yalnizca dock'tan acilmis bir menu / panel / yigin aciksa yerinde kalir.
            bool fs = !ShotMode && groupSel == null && !editMode && KNative.FullscreenFg();
            if (fs)
            {
                hideAt = null;
                if (menuOpen || stackWin != null || DsPanelOpen()) ShowDock(true);
                else if (shown) ShowDock(false);
                return;
            }
            if (mode == "fixed" || groupSel != null) { ShowDock(true); return; }
            var p = System.Windows.Forms.Cursor.Position;
            double x = p.X / dpi, y = p.Y / dpi;
            Rect wa = WorkArea();
            double bh = BarHeight() + Gap() - 8;
            bool over, atEdge; int[] area;
            if (vert)
            {
                double dt = Win.Top, db = dt + Win.ActualHeight;
                try { if (bar.ActualHeight > 0) { var br = BarRect(); dt = br.Top; db = br.Bottom; } } catch { }   // pencere ekran boyunda: seridin kendisi
                if (edge == "left")
                {
                    over = x <= wa.Left + bh + 20 && x >= wa.Left - 2 && y >= dt && y <= db;
                    atEdge = x <= wa.Left + 3 && y >= dt - 40 && y <= db + 40;
                    area = new[] { (int)(wa.Left * dpi), (int)(dt * dpi), (int)((wa.Left + bh + 12) * dpi), (int)(db * dpi) };
                }
                else
                {
                    over = x >= wa.Right - bh - 20 && x <= wa.Right + 2 && y >= dt && y <= db;
                    atEdge = x >= wa.Right - 3 && y >= dt - 40 && y <= db + 40;
                    area = new[] { (int)((wa.Right - bh - 12) * dpi), (int)(dt * dpi), (int)(wa.Right * dpi), (int)(db * dpi) };
                }
            }
            else
            {
                double dl = Win.Left, dr = dl + Win.ActualWidth;
                try { if (bar.ActualWidth > 0) { var br = BarRect(); dl = br.Left; dr = br.Right; } } catch { }   // pencere ekran genisliginde: seridin kendisi
                if (edge == "top")
                {
                    over = x >= dl && x <= dr && y <= wa.Top + bh + 20 && y >= wa.Top - 2;
                    atEdge = y <= wa.Top + 3 && x >= dl - 40 && x <= dr + 40;
                    area = new[] { (int)(dl * dpi), (int)(wa.Top * dpi), (int)(dr * dpi), (int)((wa.Top + bh + 12) * dpi) };
                }
                else
                {
                    over = x >= dl && x <= dr && y >= wa.Bottom - bh - 20 && y <= wa.Bottom + 2;
                    atEdge = y >= wa.Bottom - 3 && x >= dl - 40 && x <= dr + 40;
                    area = new[] { (int)(dl * dpi), (int)((wa.Bottom - bh - 12) * dpi), (int)(dr * dpi), (int)(wa.Bottom * dpi) };
                }
            }
            over = shown && over;
            bool want;
            if (menuOpen || over || atEdge || editMode || stackWin != null || DsPanelOpen() || (peekUntil.HasValue && DateTime.Now < peekUntil.Value)) want = true;
            else if (mode == "peek") want = false;
            else want = !ForegroundCovers(area);
            if (want) { hideAt = null; ShowDock(true); }
            else if (shown)
            {
                if (!hideAt.HasValue) hideAt = DateTime.Now.AddMilliseconds(450);
                else if (DateTime.Now >= hideAt.Value) { hideAt = null; ShowDock(false); }
            }
        }

        // ================================================================ model
        static string Str(Dictionary<string, object> d, string k)
        {
            object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : "";
        }
        static List<string> StrList(Dictionary<string, object> d, string k)
        {
            var res = new List<string>(); object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return res;
            if (v is string) { res.Add((string)v); return res; }
            var e = v as IEnumerable; if (e != null) foreach (var o in e) if (o != null) res.Add(Convert.ToString(o));
            return res;
        }
        static List<Dictionary<string, object>> DictList(object v)
        {
            var res = new List<Dictionary<string, object>>();
            var e = v as IEnumerable; if (e == null || v is string) return res;
            foreach (var o in e) { var d = o as Dictionary<string, object>; if (d != null) res.Add(d); }
            return res;
        }
        static string BaseName(string p) { try { return System.IO.Path.GetFileNameWithoutExtension(p).ToLowerInvariant(); } catch { return ""; } }
        static bool IsFrameHost(string p) { return p != null && p.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase); }

        static string AppName(string path)
        {
            string n;
            if (NameCache.TryGetValue(path, out n)) return n;
            n = System.IO.Path.GetFileNameWithoutExtension(path);
            try { string d = FileVersionInfo.GetVersionInfo(path).FileDescription; if (!string.IsNullOrEmpty(d) && d.Length < 40) n = d; } catch { }
            NameCache[path] = n; return n;
        }

        // sabitlenmis bir uygulamanin acik pencereleri (bulunanlar 'used'a islenir; baska ogeye sayilmaz)
        static List<KWin> FindPinWindows(Dictionary<string, object> p, List<KWin> wins, HashSet<long> used, out string target)
        {
            string path = Str(p, "path");
            target = Icons.ResolveTarget(path);
            var names = new List<string> { BaseName(target) };
            foreach (var m in StrList(p, "match")) names.Add(m.ToLowerInvariant());
            var titles = StrList(p, "titles");
            var mine = new List<KWin>();
            bool uri = path.StartsWith("ms-", StringComparison.OrdinalIgnoreCase) || path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);
            foreach (var w in wins)
            {
                long k = w.Handle.ToInt64();
                if (used.Contains(k) || string.IsNullOrEmpty(w.Path)) continue;
                bool hit = false;
                if (IsFrameHost(w.Path)) { if (titles.Count > 0 && titles.Contains(w.Title)) hit = true; }
                else if (!uri && (string.Equals(w.Path, target, StringComparison.OrdinalIgnoreCase) || names.Contains(BaseName(w.Path)))) hit = true;
                if (hit) { mine.Add(w); used.Add(k); }
            }
            return mine;
        }

        List<DockItem> BuildModel(List<KWin> wins)
        {
            var used = new HashSet<long>();
            var res = new List<DockItem>();
            var pins = S.List("pinned");
            // Baslat dugmesi listede yoksa en basa, Kovan ayarlari dugmesi yoksa sona (yalnizca gorunumde; ayar dosyasina yazilmaz)
            // (Ayarlar > Gorunum'den kaldirilabilir: o zaman Baslat menusu klavyedeki Windows tusuyla acilir)
            bool startOn = S.Bool("dockShowStart", true);
            if (startOn && !pins.Any(p => Str(p, "type") == "start")) pins.Insert(0, new Dictionary<string, object> { { "type", "start" } });
            bool kOn = S.Bool("dockSettingsBtn", true);
            bool inGrp = pins.Where(p => Str(p, "type") == "group").SelectMany(p => DictList(p.ContainsKey("items") ? p["items"] : null)).Any(q => Str(q, "type") == "ksettings");
            if (kOn && !inGrp && !pins.Any(p => Str(p, "type") == "ksettings")) pins.Add(new Dictionary<string, object> { { "type", "ksettings" } });
            foreach (var p in pins)
            {
                string pt = Str(p, "type");
                if (pt == "start") { if (startOn) res.Add(new DockItem { Kind = "start", Name = "Başlat", Pin = p }); continue; }
                if (pt == "sep") { res.Add(new DockItem { Kind = "sep", Name = "-", Pin = p }); continue; }
                if (pt == "space") { res.Add(new DockItem { Kind = "space", Name = " ", Pin = p }); continue; }
                if (pt == "ksettings") { if (kOn) res.Add(new DockItem { Kind = "ksettings", Name = "Kovan ayarları", Pin = p }); continue; }
                if (pt == "group")
                {
                    var gi = DictList(p.ContainsKey("items") ? p["items"] : null).Where(q => kOn || Str(q, "type") != "ksettings").ToList();
                    var gw = new List<KWin>(); string t;
                    foreach (var q in gi) if (Str(q, "path") != "") gw.AddRange(FindPinWindows(q, wins, used, out t));
                    string gn = Str(p, "name"); if (gn == "") gn = "Grup";
                    res.Add(new DockItem { Kind = "group", Name = gn, Windows = gw, Pin = p, Items = gi });
                    continue;
                }
                if (Str(p, "path") == "") continue;
                string target;
                var fw = FindPinWindows(p, wins, used, out target);
                res.Add(new DockItem { Kind = "pin", Name = Str(p, "name"), Path = Str(p, "path"), Args = Str(p, "args"), Target = target, Glyph = Str(p, "glyph"), Windows = fw, Pin = p });
            }
            // sabitlenmemis acik uygulamalar: yola gore gruplanir (UWP pencereleri tek tek)
            var order = new List<string>(); var groups = new Dictionary<string, List<KWin>>();
            foreach (var w in wins)
            {
                if (used.Contains(w.Handle.ToInt64())) continue;
                string key = !string.IsNullOrEmpty(w.Path) && !IsFrameHost(w.Path) ? w.Path.ToLowerInvariant() : "h" + w.Handle;
                if (!groups.ContainsKey(key)) { groups[key] = new List<KWin>(); order.Add(key); }
                groups[key].Add(w);
            }
            foreach (var key in order)
            {
                var ws = groups[key]; var w0 = ws[0];
                bool frame = string.IsNullOrEmpty(w0.Path) || IsFrameHost(w0.Path);
                res.Add(new DockItem { Kind = "run", Name = frame ? w0.Title : AppName(w0.Path), Path = frame ? null : w0.Path, Target = w0.Path, Windows = ws, Frame = frame });
            }
            return res;
        }

        DockItem ItemOf(object tag) { if (tag is int && (int)tag < model.Count) return model[(int)tag]; return null; }

        // ================================================================ gorseller
        FrameworkElement Tile(string bg, UIElement child)
        {
            var b = new Border(); b.Width = 42; b.Height = 42; b.CornerRadius = new CornerRadius(12); b.Background = Ui.Brush(bg); b.Child = child;
            return b;
        }

        FrameworkElement Visual(DockItem it)
        {
            string shellName = null;
            string path = it.Path ?? "";
            if (UriApps.ContainsKey(path.ToLowerInvariant())) shellName = UriApps[path.ToLowerInvariant()];
            else if (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || path.StartsWith("::{")) shellName = path;
            else if (it.Frame && it.Windows.Count > 0) { string au = KShellIcon.WindowAumid(it.Windows[0].Handle); if (!string.IsNullOrEmpty(au)) shellName = @"shell:AppsFolder\" + au; }
            else
            {
                string bn = BaseName(!string.IsNullOrEmpty(it.Target) ? it.Target : path);
                if (AliasApps.ContainsKey(bn)) shellName = AliasApps[bn];
                // Store uygulamasi (WindowsApps altindaki exe): exe'de cogu zaman simge yok (or. Hesap Makinesi), uygulamanin kendi simgesi
                else { string pa = PackagedAumid(path); if (pa != null) shellName = @"shell:AppsFolder\" + pa; }
            }
            if (shellName != null) { var ss = Icons.ShellIcon(shellName, 64, null); if (ss != null) return Icons.Image(ss); }
            if (!string.IsNullOrEmpty(it.Glyph))
            {
                try { return Tile("#FF2E2E34", Ui.Glyph(Convert.ToInt32(it.Glyph, 16), 20, "#FFFFFFFF")); } catch { }
            }
            // kisayolun kendi simgesi once (tarayici uygulamalarinin kisayollari ortak bir exe'yi gosterir, simgeleri kisayolda)
            BitmapSource src = !it.Frame && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? LnkIcon(path) : null;
            if (src == null) src = it.Frame ? null : Icons.FileIcon(it.Target);
            if (src == null && path != "" && path != it.Target) src = Icons.FileIcon(path);
            if (src != null) return Icons.Image(src);
            // paketli (Store) uygulama: exe simgesi okunamazsa uygulamanin kimliginden (AUMID) kabuk simgesi
            if (it.Windows.Count > 0)
            {
                string au = KShellIcon.WindowAumid(it.Windows[0].Handle);
                if (string.IsNullOrEmpty(au)) au = Icons.ProcessAumid(it.Windows[0].Pid);
                if (!string.IsNullOrEmpty(au)) { var ps = Icons.ShellIcon(@"shell:AppsFolder\" + au, 64, null); if (ps != null) return Icons.Image(ps); }
            }
            var t = new TextBlock { Text = string.IsNullOrEmpty(it.Name) ? "?" : it.Name.Substring(0, 1).ToUpper(), FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("#FFFFFFFF") };
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            return Tile("#FF3A3A42", t);
        }

        // kisayolda belirtilen simge dosyasi (IconLocation, or. tarayici uygulamasinin .ico'su); kisayolun kendisinin simgesi
        // kullanilmaz (kisayol oku cikiyordu). Belirtilmemisse null: hedefin simgesi kullanilir.
        static readonly Dictionary<string, string> LnkIconCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static BitmapSource LnkIcon(string lnk)
        {
            string ip;
            if (!LnkIconCache.TryGetValue(lnk, out ip))
            {
                ip = "";
                try
                {
                    dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    string loc = (string)sh.CreateShortcut(lnk).IconLocation ?? "";
                    int c = loc.LastIndexOf(','); if (c > 1) loc = loc.Substring(0, c);
                    loc = Environment.ExpandEnvironmentVariables(loc.Trim());
                    if (loc != "" && File.Exists(loc)) ip = loc;
                }
                catch { }
                LnkIconCache[lnk] = ip;
            }
            return ip == "" ? null : Icons.FileIcon(ip);
        }

        FrameworkElement StartVisual()
        {
            var sb = new Border { Width = 42, Height = 42, Background = Brushes.Transparent };
            var logo = new System.Windows.Shapes.Path();
            logo.Data = Geometry.Parse("M0,0 H13.6 V13.6 H0 Z M16.4,0 H30 V13.6 H16.4 Z M0,16.4 H13.6 V30 H0 Z M16.4,16.4 H30 V30 H16.4 Z");
            var gb = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            gb.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF6CD4FF"), 0));
            gb.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF0A84E8"), 0.55));
            gb.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF0063C6"), 1));
            gb.Freeze();
            logo.Fill = gb; logo.Width = Icons.IconBox - 4; logo.Height = Icons.IconBox - 4; logo.Stretch = Stretch.Uniform;
            logo.HorizontalAlignment = HorizontalAlignment.Center; logo.VerticalAlignment = VerticalAlignment.Center;
            sb.Child = logo;
            return sb;
        }

        static FrameworkElement KSettingsVisual()
        {
            var kb = new Grid { Width = 42, Height = 42, Background = Brushes.Transparent };
            var hex = new System.Windows.Shapes.Path();
            hex.Data = Geometry.Parse("M 50,0 L 93.3,25 L 93.3,75 L 50,100 L 6.7,75 L 6.7,25 Z"); hex.Stretch = Stretch.Uniform;
            hex.Width = Icons.IconBox - 6; hex.Height = Icons.IconBox - 6; hex.Fill = Ui.Brush(Ui.Accent);
            hex.HorizontalAlignment = HorizontalAlignment.Center; hex.VerticalAlignment = VerticalAlignment.Center;
            kb.Children.Add(hex);
            // disli: yazi olarak degil, sekli olcusune gore tam ortalanan geometri olarak (yazi tipinin ust/alt boslugu kaydirmasin)
            FrameworkElement gear;
            try
            {
                var ft = new FormattedText(char.ConvertFromUtf32(0xE713), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 15, Brushes.Black);
                var geo = ft.BuildGeometry(new Point(0, 0)); var bb = geo.Bounds;
                if (bb.IsEmpty || bb.Width <= 0) throw new Exception("bos");
                gear = new System.Windows.Shapes.Path { Data = geo, Fill = Ui.Brush("#FF1A1A1A"), Stretch = Stretch.Uniform, Width = bb.Width, Height = bb.Height,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            catch { gear = Ui.Glyph(0xE713, 15, "#FF1A1A1A"); }
            kb.Children.Add(gear);
            return kb;
        }

        FrameworkElement GroupVisual(DockItem m)
        {
            var b = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(11), Background = Ui.Brush("#33FFFFFF"), BorderBrush = Ui.Brush("#22FFFFFF"), BorderThickness = new Thickness(1) };
            var ug = new UniformGrid { Rows = 2, Columns = 2, Margin = new Thickness(4) };
            foreach (var q in m.Items.Take(4))
            {
                var vb = new Viewbox { Width = 15, Height = 15, Margin = new Thickness(1) };
                try
                {
                    vb.Child = Str(q, "type") == "ksettings" ? KSettingsVisual()
                        : Visual(new DockItem { Name = Str(q, "name"), Path = Str(q, "path"), Target = Icons.ResolveTarget(Str(q, "path")), Glyph = Str(q, "glyph") });
                }
                catch { }
                ug.Children.Add(vb);
            }
            b.Child = ug;
            return b;
        }

        static string DownloadsPath()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                {
                    string v = k == null ? null : k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}", null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    if (!string.IsNullOrEmpty(v)) { string p = Environment.ExpandEnvironmentVariables(v); if (Directory.Exists(p)) return p; }
                }
            }
            catch { }
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        FrameworkElement DownloadsVisual()
        {
            var src = Icons.ShellIcon(DownloadsPath(), 64, "downloads-folder");
            if (src != null) return Icons.Image(src);
            return Tile("#FF2E6BD8", Ui.Glyph(0xE896, 19, "#FFFFFFFF"));
        }

        FrameworkElement TrashVisual()
        {
            recycleFull = KShellIcon.RecycleCount() > 0;
            var rs = Icons.ShellIcon(RecycleBinShell, 64, "recycle|" + recycleFull.Value);
            if (rs != null) return Icons.Image(rs);
            return Tile("#FF2E2E34", Ui.Glyph(0xE74D, 19, "#FFFFFFFF"));
        }

        static TransformGroup NewTransforms()
        {
            var tg = new TransformGroup();
            tg.Children.Add(new ScaleTransform(1, 1)); tg.Children.Add(new TranslateTransform(0, 0));
            return tg;
        }

        FrameworkElement Sep()
        {
            var c = new Grid { Background = Brushes.Transparent };
            if (vert) c.Height = 13; else c.Width = 13;
            var b = new Border { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Background = Ui.Brush(Ui.Light ? "#26000000" : "#30FFFFFF") };
            if (vert) { b.Width = 34; b.Height = 1; } else { b.Height = 34; b.Width = 1; }
            c.Children.Add(b);
            c.RenderTransform = NewTransforms();
            return c;
        }

        FrameworkElement Space(int tag)
        {
            var c = new Grid { Background = Brushes.Transparent, Tag = tag };
            if (vert) { c.Height = 40; c.Width = 56; } else { c.Width = 40; c.Height = 56; }
            c.RenderTransform = NewTransforms();
            return c;
        }

        FrameworkElement Button(FrameworkElement visual, string tip, object tag, int dot)
        {
            var g = new Grid { Background = Brushes.Transparent, Tag = tag, ToolTip = tip };
            switch (edge)
            {
                case "left":
                    g.Width = 56; g.Height = 52; g.RenderTransformOrigin = new Point(0, 0.5);
                    visual.HorizontalAlignment = HorizontalAlignment.Right; visual.VerticalAlignment = VerticalAlignment.Center; visual.Margin = new Thickness(0, 0, 7, 0); break;
                case "right":
                    g.Width = 56; g.Height = 52; g.RenderTransformOrigin = new Point(1, 0.5);
                    visual.HorizontalAlignment = HorizontalAlignment.Left; visual.VerticalAlignment = VerticalAlignment.Center; visual.Margin = new Thickness(7, 0, 0, 0); break;
                case "top":
                    g.Width = 52; g.Height = 56; g.RenderTransformOrigin = new Point(0.5, 0);
                    visual.VerticalAlignment = VerticalAlignment.Bottom; visual.HorizontalAlignment = HorizontalAlignment.Center; visual.Margin = new Thickness(0, 0, 0, 7); break;
                default:
                    g.Width = 52; g.Height = 56; g.RenderTransformOrigin = new Point(0.5, 1);
                    visual.VerticalAlignment = VerticalAlignment.Top; visual.HorizontalAlignment = HorizontalAlignment.Center; visual.Margin = new Thickness(0, 7, 0, 0); break;
            }
            g.RenderTransform = NewTransforms();
            magTiles.Add(g);
            g.Children.Add(visual);
            if (editMode) ApplyEditLock(g, visual, tip);
            else if (groupSel != null) ApplyGroupSelLook(g, visual, tag, tip);
            if (dot > 0)
            {
                double lng = dot == 2 ? 14 : 4;
                var r = new Rectangle { RadiusX = 2, RadiusY = 2, Fill = Ui.Brush(dot == 2 ? Ui.Accent : (Ui.Light ? "#B0000000" : "#B0FFFFFF")) };
                switch (edge)
                {
                    case "left": r.Width = 4; r.Height = lng; r.HorizontalAlignment = HorizontalAlignment.Left; r.VerticalAlignment = VerticalAlignment.Center; break;
                    case "right": r.Width = 4; r.Height = lng; r.HorizontalAlignment = HorizontalAlignment.Right; r.VerticalAlignment = VerticalAlignment.Center; break;
                    case "top": r.Height = 4; r.Width = lng; r.VerticalAlignment = VerticalAlignment.Top; r.HorizontalAlignment = HorizontalAlignment.Center; break;
                    default: r.Height = 4; r.Width = lng; r.VerticalAlignment = VerticalAlignment.Bottom; r.HorizontalAlignment = HorizontalAlignment.Center; break;
                }
                g.Children.Add(r);
            }
            // uzerine gelince yumusak buyume
            g.MouseEnter += (s, e) => { if (!editMode) SetHoverScale(g, true); };
            g.MouseLeave += (s, e) => { if ((menuOpen && menuFor == g) || (stackFor == g && stackWin != null)) return; SetHoverScale(g, false); };   // sag tik menusu aciksa buyuk kalir
            HookDrag(g);
            g.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (dragging) { EndDrag(g); return; }
                dragCand = null;
                if (editMode) return;   // duzenleme modunda simgeler kilitli
                Click(g);
            };
            g.MouseRightButtonUp += (s, e) => { e.Handled = true; if (groupSel == null && !editMode) ShowMenu(g); };
            g.MouseDown += (s, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle || editMode) return;
                var it = ItemOf(g.Tag); if (it != null && !string.IsNullOrEmpty(it.Path)) StartApp(it, g);
            };
            return g;
        }

        void Add(FrameworkElement el, string key) { el.Uid = key; items.Children.Add(el); }

        // ================================================================ kurulum
        public void Update(bool force)
        {
            try
            {
                // sag tik menusu acikken dock yeniden kurulmaz (menunun ait oldugu oge yerinde kalsin); kapaninca hemen guncellenir
                if ((menuOpen || stackWin != null) && !force) return;
                // cop kutusu bos/dolu degisti mi (her guncellemede, saniyede bir): simgesi hemen degissin
                if (!force && recycleFull.HasValue && S.Bool("dockShowTrash", true))
                {
                    long rc = KShellIcon.RecycleCount();
                    if (rc >= 0 && (rc > 0) != recycleFull.Value) force = true;
                }
                var wins = KNative.GetWindows();
                int ks = SettingsWindow.OpenState();   // Kovan ayarlari simgesinin noktasi da imzada
                string raw = KNative.DockSig(wins) + "|ks" + ks;
                if (!force && raw == rawSig) return;
                rawSig = raw;
                var m = BuildModel(wins);
                long fg = KNative.GetForegroundWindow().ToInt64();
                // yapi (ogeler, pencere sayilari) ve etkin uygulama ayri imzalarda: yalnizca on plandaki uygulama degistiyse
                // dock bastan kurulmaz, noktalar yerinde guncellenir (her pencere gecisinde butun simgelerin yeniden kurulmasi yavasti)
                var sb = new StringBuilder("ks" + ks + "|"); var ab = new StringBuilder();
                foreach (var x in m)
                {
                    int act = x.Windows.Any(w => w.Handle.ToInt64() == fg) ? 1 : 0;
                    sb.Append(x.Kind).Append(':').Append(x.Name).Append(':').Append(x.Windows.Count).Append('|');
                    ab.Append(act);
                }
                string s = sb.ToString(), a = ab.ToString();
                model = m;
                if (!force && s == sig)
                {
                    if (a != actSig && !dragging) { actSig = a; if (!UpdateDots(fg)) { Rebuild(fg); } }
                    return;
                }
                if (dragging) return;   // surukleme sirasinda yeniden kurma
                sig = s; actSig = a;
                Rebuild(fg);
            }
            catch (Exception ex) { Log.Write("Dock: " + ex.Message); }
        }

        // acik uygulama noktalarini yerinde guncelle (kisa: acik, uzun vurgu renginde: on planda). Bir oge bulunamazsa false.
        string actSig = "";
        bool UpdateDots(long fg)
        {
            try
            {
                foreach (var c in items.Children.OfType<Grid>())
                {
                    if (!(c.Tag is int)) continue;
                    int i = (int)c.Tag; if (i < 0 || i >= model.Count) return false;
                    var m = model[i];
                    if (m.Kind == "group" || m.Kind == "ksettings" || m.Windows.Count == 0) continue;
                    var r = c.Children.OfType<Rectangle>().LastOrDefault(); if (r == null) return false;
                    bool on = m.Windows.Any(w => w.Handle.ToInt64() == fg);
                    double lng = on ? 14 : 4;
                    if (vert) r.Height = lng; else r.Width = lng;
                    r.Fill = Ui.Brush(on ? Ui.Accent : (Ui.Light ? "#B0000000" : "#B0FFFFFF"));
                }
                return true;
            }
            catch { return false; }
        }

        void Rebuild(long fg)
        {
            var oldEls = items.Children.OfType<FrameworkElement>().Where(c => c.IsHitTestVisible).ToList();
            var oldKeys = oldEls.Select(c => NormKey(c.Uid)).ToList();
            // eski yerler: yeri degisen oge (or. sabitlenen uygulama) eski yerinden yeni yerine kayarak gider
            var oldPos = new Dictionary<string, double>();
            for (int k = 0; k < oldEls.Count; k++)
                try { if (!oldPos.ContainsKey(oldKeys[k])) { var v = VisualTreeHelper.GetOffset(oldEls[k]); oldPos[oldKeys[k]] = vert ? v.Y : v.X; } } catch { }
            items.Children.Clear();

            bool sepDone = false; int sepN = 0, spcN = 0;
            for (int i = 0; i < model.Count; i++)
            {
                var m = model[i];
                if (m.Kind == "run" && !sepDone) { Add(Sep(), "sep:run"); sepDone = true; }
                switch (m.Kind)
                {
                    case "start": Add(Button(StartVisual(), "Başlat", i, 0), "start"); continue;
                    case "sep": Add(UserSep(i), "usersep#" + sepN); sepN++; continue;
                    case "space": Add(UserSpace(i), "userspace#" + spcN); spcN++; continue;
                    case "ksettings": Add(Button(KSettingsVisual(), "Kovan ayarları", i, SettingsWindow.OpenState()), "ksettings"); continue;   // Ayarlar acikken altinda nokta
                    case "group":
                        Add(Button(GroupVisual(m), m.Name + "  (" + m.Items.Count + " öğe)", i, m.Windows.Count > 0 ? 1 : 0),
                            "group|" + string.Join(";", m.Items.Select(q => Str(q, "path").ToLowerInvariant())));
                        continue;
                }
                int dot = 0;
                if (m.Windows.Count > 0) { dot = 1; if (m.Windows.Any(w => w.Handle.ToInt64() == fg)) dot = 2; }
                string tip = m.Name; if (m.Windows.Count > 1) tip += "  (" + m.Windows.Count + " pencere)";
                string key = m.Kind + "|" + (!string.IsNullOrEmpty(m.Path) ? m.Path.ToLowerInvariant() : m.Name);
                Add(Button(Visual(m), tip, i, dot), key);
            }
            bool showDl = S.Bool("dockShowDownloads", true), showTrash = S.Bool("dockShowTrash", true);
            if (showDl || showTrash) Add(Sep(), "sep:z");
            if (showDl) Add(Button(DownloadsVisual(), "İndirilenler", "downloads", 0), "downloads");
            if (showTrash) Add(Button(TrashVisual(), "Geri Dönüşüm Kutusu", "trash", 0), "trash");
            // menu cubugu kapaliyken menu cubugu ogeleri dock'ta, tek bir kapsulun icinde (src\DockStatus.cs)
            var ds = DsVisible();
            dsTiles.Clear(); dsGlyphs.Clear(); dsActive.Clear(); dsClock = null; dsCap = null; dsCapSp = null; dsMore = null; dsSlots.Clear();
            if (ds.Count > 0)
            {
                Add(Sep(), showDl || showTrash ? "sep:s" : "sep:z");
                Add(StatusCapsule(ds), "dscap|" + string.Join(",", ds.OrderBy(x => x)));   // anahtar siradan bagimsiz: siralayinca kapsul kaybolup yeniden belirmesin
                UpdateStatusTiles();
            }

            // yumusak gecis: yeni ogeler acilarak gelir, kaybolanlar eski yerlerinde daralarak gider (ilk kurulumda yok)
            if (oldKeys.Count == 0) return;
            var current = items.Children.OfType<FrameworkElement>().ToList();
            var newKeys = new HashSet<string>(current.Select(c => NormKey(c.Uid)));
            var oldSet = new HashSet<string>(oldKeys);
            foreach (var c in current) if (!oldSet.Contains(NormKey(c.Uid))) ShowIn(c);
            for (int k = 0; k < oldEls.Count; k++)
            {
                var o = oldEls[k]; if (newKeys.Contains(oldKeys[k])) continue;
                int at = 0;
                for (int j = k - 1; j >= 0; j--)
                {
                    int ix = -1;
                    for (int q = 0; q < items.Children.Count; q++) if (NormKey(((FrameworkElement)items.Children[q]).Uid) == oldKeys[j]) { ix = q; break; }
                    if (ix >= 0) { at = ix + 1; break; }
                }
                items.Children.Insert(at, o); HideOut(o);
            }
            if (!Ui.AnimOn) return;
            try
            {
                items.UpdateLayout();
                foreach (var c in current)
                {
                    double was; if (!oldPos.TryGetValue(NormKey(c.Uid), out was)) continue;
                    var v = VisualTreeHelper.GetOffset(c); double d = was - (vert ? v.Y : v.X);
                    if (Math.Abs(d) < 1) continue;
                    var tg = c.RenderTransform as TransformGroup; if (tg == null || tg.Children.Count < 2) continue;
                    Ui.Anim(tg.Children[1], axisTf, d, 0, 380, Ui.SoftOut, false, null);
                }
            }
            catch { }
        }

        // ayni uygulamanin acik (run) ve sabitlenmis (pin) hali ayni oge sayilir: sabitleyince kaybolup yeniden belirmez, yerine kayar
        static string NormKey(string uid)
        {
            if (uid == null) return "";
            if (uid.StartsWith("run|") || uid.StartsWith("pin|")) return "app|" + uid.Substring(4);
            return uid;
        }

        void ShowIn(FrameworkElement el)
        {
            double len = vert ? el.Height : el.Width;
            double w = len > 0 && !double.IsNaN(len) ? len : 52;
            el.ClipToBounds = true;
            Ui.Anim(el, sizeProp, 0, w, 380, Ui.SoftOut, false, delegate { el.ClipToBounds = false; });
            Ui.Anim(el, UIElement.OpacityProperty, 0, 1, 420, Ui.Soft, false, null);
        }

        void HideOut(FrameworkElement el)
        {
            el.IsHitTestVisible = false; el.ClipToBounds = true;
            double len = vert ? el.ActualHeight : el.ActualWidth;
            double w = len > 0 ? len : 52;
            Ui.Anim(el, UIElement.OpacityProperty, 1, 0, 260, Ui.Soft, false, null);
            Ui.Anim(el, sizeProp, w, 0, 340, Ui.Soft, false, delegate { items.Children.Remove(el); });
        }

        // ================================================================ tiklama
        // Store (paketli) uygulamalar: C:\Program Files\WindowsApps\<paket>\...\app.exe dogrudan baslatilamaz ("Access is denied"),
        // uygulama guncellenince de klasor adi (surum) degisir. Bunlar uygulama kimligiyle (AUMID) shell:AppsFolder uzerinden acilir.
        static readonly Dictionary<string, string> AumidCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal static string PackagedAumid(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            int i = path.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            string cached; if (AumidCache.TryGetValue(path, out cached)) return cached;
            string res = null;
            try
            {
                string rest = path.Substring(i + 13);
                int sl = rest.IndexOf('\\'); if (sl <= 0) return null;
                string full = rest.Substring(0, sl), exeRel = rest.Substring(sl + 1);
                var parts = full.Split('_');
                if (parts.Length >= 5)
                {
                    string name = parts[0], pub = parts[parts.Length - 1];
                    string root = path.Substring(0, i + 13) + full;
                    string manifest = System.IO.Path.Combine(root, "AppxManifest.xml");
                    string appId = null;
                    // guncellenmis paket: kayitli paketler arasindan ayni ad ve yayinciya sahip olanin klasoru
                    if (!File.Exists(manifest))
                    {
                        try
                        {
                            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                                if (k != null)
                                    foreach (var sk in k.GetSubKeyNames().Where(n => n.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase) && n.EndsWith("__" + pub, StringComparison.OrdinalIgnoreCase)).OrderBy(n => n))
                                        using (var pk = k.OpenSubKey(sk))
                                        {
                                            string pr = pk == null ? null : pk.GetValue("PackageRootFolder") as string;
                                            if (!string.IsNullOrEmpty(pr) && File.Exists(System.IO.Path.Combine(pr, "AppxManifest.xml"))) manifest = System.IO.Path.Combine(pr, "AppxManifest.xml");
                                            if (appId == null && pk != null) appId = pk.GetSubKeyNames().FirstOrDefault();
                                        }
                        }
                        catch { }
                    }
                    if (File.Exists(manifest))
                    {
                        var doc = new System.Xml.XmlDocument(); doc.Load(manifest);
                        string first = null;
                        foreach (System.Xml.XmlNode n in doc.GetElementsByTagName("Application"))
                        {
                            var idA = n.Attributes == null ? null : n.Attributes["Id"]; var exA = n.Attributes == null ? null : n.Attributes["Executable"];
                            if (idA == null) continue;
                            if (first == null) first = idA.Value;
                            if (exA != null && string.Equals(exA.Value.Replace('/', '\\'), exeRel, StringComparison.OrdinalIgnoreCase)) { appId = idA.Value; break; }
                        }
                        if (appId == null) appId = first;
                    }
                    if (appId != null) res = name + "_" + pub + "!" + appId;
                }
            }
            catch (Exception ex) { Log.Write("Paket kimligi: " + ex.Message); }
            AumidCache[path] = res;
            return res;
        }

        void StartApp(DockItem it, FrameworkElement el)
        {
            try
            {
                string aumid = PackagedAumid(it.Path);
                var psi = aumid != null ? new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + aumid) { UseShellExecute = true }
                                        : new ProcessStartInfo(it.Path) { UseShellExecute = true };
                if (!string.IsNullOrEmpty(it.Args) && aumid == null) psi.Arguments = it.Args;
                Process.Start(psi);
                if (el != null && Ui.AnimOn)
                {
                    var tr = (TranslateTransform)((TransformGroup)el.RenderTransform).Children[1];
                    Ui.Anim(tr, liftProp, null, 10 * liftSign, 340, Ui.Soft, true, null);   // acilirken kenardan yumusak bir zipla
                }
            }
            catch (Exception ex) { Log.Write("Baslatma: " + ex.Message); }
            refreshAt = DateTime.Now.AddMilliseconds(700);
        }

        static void Shell(string file, string args)
        {
            try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true }); } catch (Exception ex) { Log.Write("Acma: " + ex.Message); }
        }

        void Click(FrameworkElement el)
        {
            object tag = el.Tag;
            if (groupSel != null) { ToggleGroupSelect(el); return; }   // grup secimi: tiklama secer / secimi kaldirir
            if ("trash".Equals(tag)) { Shell("explorer.exe", "shell:RecycleBinFolder"); return; }
            if ("downloads".Equals(tag)) { OpenDownloads(el); return; }
            var it = ItemOf(tag); if (it == null) return;
            if (it.Kind == "start") { KNative.PressWin(); return; }
            if (it.Kind == "ksettings") { App.OpenSettings(); return; }
            if (it.Kind == "group") { ShowGroupStack(el, it); return; }
            var ws = it.Windows;
            if (ws.Count == 0) { if (!string.IsNullOrEmpty(it.Path)) StartApp(it, el); return; }
            // on plandaki uygulama bu ogeninse (penceresi, ona ait bir alt pencere ya da ayni surec) butun pencereleri simgesine kuculur;
            // degilse kucultulmus pencereleri geri gelir ve en ustteki one gelir (macOS'taki gibi)
            IntPtr fg = KNative.GetForegroundWindow();
            bool mine = ws.Any(w => w.Handle == fg && !KNative.IsIconic(w.Handle)) || OwnsForeground(ws, fg);
            if (mine)
            {
                foreach (var w in ws) if (!KNative.IsIconic(w.Handle)) KNative.ShowWindow(w.Handle, 6);   // SW_MINIMIZE: Windows simgenin yerine kuculur (bkz. ShellProc)
            }
            else
            {
                var top = ws.FirstOrDefault(w => !KNative.IsIconic(w.Handle)) ?? ws[0];   // (liste ekrandaki ust-alt sirasinda)
                // hepsi kucultulmusse (dock'tan kucultulduyse) hepsi geri gelir
                if (ws.All(w => KNative.IsIconic(w.Handle))) foreach (var w in ws) if (w != top) KNative.ShowWindow(w.Handle, 4);   // SW_SHOWNOACTIVATE
                KNative.Activate(top.Handle);
            }
            refreshAt = DateTime.Now.AddMilliseconds(300);
        }

        static bool OwnsForeground(List<KWin> ws, IntPtr fg)
        {
            if (fg == IntPtr.Zero) return false;
            IntPtr root = KNative.RootOwner(fg);
            if (ws.Any(w => w.Handle == root)) return true;
            string c = KNative.ClassOf(fg);
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c.StartsWith("Windows.UI.Core")) return false;
            int pid = (int)KNative.PidOf(fg);
            return pid > 0 && ws.Any(w => w.Pid == pid) && !IsFrameHost(ws[0].Path);
        }

        // ---- kuculme hedefi: Windows bir pencereyi kucultup buyuturken kabuktan simgesinin yerini sorar (HSHELL_GETMINRECT).
        // Dock'ta o pencerenin simgesi varsa yeri bildirilir; kuculme animasyonu gorev cubugu yerine dock simgesine gider.
        void HookShell()
        {
            try
            {
                if (!KNative.HookShell(Hwnd)) return;
                var src = HwndSource.FromHwnd(Hwnd);
                if (src != null) src.AddHook(ShellProc);
            }
            catch (Exception ex) { Log.Write("Kabuk kancasi: " + ex.Message); }
        }
        IntPtr ShellProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != KNative.ShellHookMsg || KNative.ShellHookMsg == 0 || (w.ToInt64() & 0x7FFF) != 5 || l == IntPtr.Zero) return IntPtr.Zero;
            try
            {
                IntPtr target = KNative.MinRectWindow(l);
                var el = TileFor(target);
                if (el == null) return IntPtr.Zero;
                Point a = el.PointToScreen(new Point(0, 0)), z = el.PointToScreen(new Point(el.ActualWidth, el.ActualHeight));
                KNative.SetMinRect(l, (int)Math.Min(a.X, z.X), (int)Math.Min(a.Y, z.Y), (int)Math.Max(a.X, z.X), (int)Math.Max(a.Y, z.Y));
                handled = true;
                return new IntPtr(1);
            }
            catch { return IntPtr.Zero; }
        }
        FrameworkElement TileFor(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            for (int i = 0; i < model.Count; i++)
            {
                if (!model[i].Windows.Any(x => x.Handle == hwnd)) continue;
                foreach (var c in items.Children.OfType<FrameworkElement>())
                    if (c.Tag is int && (int)c.Tag == i && c.IsHitTestVisible && PresentationSource.FromVisual(c) != null) return c;
            }
            return null;
        }

        void OnDrop(object sender, DragEventArgs e)
        {
            try
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                var list = S.Raw("pinned") as IEnumerable;
                var pins = new ArrayList(); if (list != null && !(list is string)) foreach (var o in list) pins.Add(o);
                foreach (string f in (string[])e.Data.GetData(DataFormats.FileDrop))
                    pins.Add(new Dictionary<string, object> { { "name", System.IO.Path.GetFileNameWithoutExtension(f) }, { "path", f } });
                S.Set("pinned", pins); S.Save(); Update(true);
            }
            catch (Exception ex) { Log.Write("Dock drop: " + ex.Message); }
        }

        // ================================================================ sag tik menusu (Kovan gorunumunde)
        ResourceDictionary menuStyles;
        ResourceDictionary MenuStyles()
        {
            if (menuStyles != null) return menuStyles;
            string BG = PanelHex(), FG = Ui.Light ? "#FF1C1C1E" : "#FFF2F2F4", HL = Ui.Light ? "#14000000" : "#24FFFFFF",
                   SEP = Ui.Light ? "#16000000" : "#1EFFFFFF", BD = Ui.Light ? "#14000000" : "#1AFFFFFF";
            string x = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='KCM' TargetType='ContextMenu'>
    <Setter Property='OverridesDefaultStyle' Value='True'/><Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='FontFamily' Value='Segoe UI Variable Text, Segoe UI'/><Setter Property='FontSize' Value='12.5'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
      <Border x:Name='CmBd' Background='BG' BorderBrush='BD' BorderThickness='1' CornerRadius='10' Padding='5' Margin='10' MinWidth='200'>
        <Border.Effect><DropShadowEffect BlurRadius='16' ShadowDepth='2' Direction='270' Opacity='0.28' Color='Black'/></Border.Effect>
        <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
      </Border>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='KMI' TargetType='MenuItem'>
    <Setter Property='OverridesDefaultStyle' Value='True'/><Setter Property='Foreground' Value='FG'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
      <Border x:Name='Bd' CornerRadius='6' Padding='8,6,16,6' Background='Transparent'>
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width='26'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
          <ContentPresenter ContentSource='Icon' VerticalAlignment='Center' HorizontalAlignment='Left'/>
          <ContentPresenter Grid.Column='1' ContentSource='Header' VerticalAlignment='Center' RecognizesAccessKey='False'/>
        </Grid>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Bd' Property='Background' Value='HL'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Bd' Property='Opacity' Value='0.4'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='KMH' TargetType='MenuItem'>
    <Setter Property='OverridesDefaultStyle' Value='True'/><Setter Property='IsHitTestVisible' Value='False'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
      <TextBlock Text='{TemplateBinding Header}' Margin='10,4,16,4' FontWeight='SemiBold' FontSize='12' Foreground='FG' Opacity='0.6' TextTrimming='CharacterEllipsis' MaxWidth='260'/>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='KSEP' TargetType='Separator'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'>
      <Border Height='1' Margin='8,4' Background='SEP'/>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
            x = x.Replace("'BG'", "'" + BG + "'").Replace("'FG'", "'" + FG + "'").Replace("'HL'", "'" + HL + "'").Replace("'SEP'", "'" + SEP + "'").Replace("'BD'", "'" + BD + "'");
            menuStyles = (ResourceDictionary)XamlReader.Parse(x);
            return menuStyles;
        }

        void MenuItem(ContextMenu cm, string text, int glyph, Action act)
        {
            var st = MenuStyles();
            var mi = new MenuItem { Header = text, Style = (Style)st["KMI"] };
            if (glyph != 0) mi.Icon = Ui.Glyph(glyph, 13, Ui.Light ? "#FF1C1C1E" : "#FFF2F2F4");
            mi.Click += delegate { try { act(); } catch (Exception ex) { Log.Write("Dock menu: " + ex.Message); } };
            cm.Items.Add(mi);
        }
        void MenuSep(ContextMenu cm) { cm.Items.Add(new Separator { Style = (Style)MenuStyles()["KSEP"] }); }
        void MenuHeader(ContextMenu cm, string text) { cm.Items.Add(new MenuItem { Header = text, Style = (Style)MenuStyles()["KMH"] }); }

        void SavePins(IEnumerable<object> pins) { S.Set("pinned", new ArrayList(pins.ToList())); S.Save(); Update(true); }
        IEnumerable<object> RawPins() { var l = S.Raw("pinned") as IEnumerable; return l == null || l is string ? new object[0] : l.Cast<object>(); }

        // acik (sabitlenmemis) uygulamayi sabitle: son sabitlenmis uygulamanin / grubun hemen arkasina eklenir
        // (Kovan ayarlari dugmesinin ya da ayiricilarin arkasina degil). Simge yeni yerine kayarak gider (bkz. Rebuild).
        void PinRunning(DockItem it)
        {
            var pins = RawPins().ToList();
            int at = -1;
            for (int i = 0; i < pins.Count; i++) { var d = pins[i] as Dictionary<string, object>; string t = Str(d, "type"); if ((t == "" && Str(d, "path") != "") || t == "group") at = i; }
            var np = new Dictionary<string, object> { { "name", it.Name }, { "path", it.Path } };
            if (at < 0) pins.Add(np); else pins.Insert(at + 1, np);
            SavePins(pins);
        }

        // ---- Windows gorev cubugundaki sabitler: Kovan acilinca dock'ta olmayanlar eklenir (gorev cubugundaki sirayla,
        // son sabitlenmis uygulamanin arkasina). Eklenen ya da dock'ta zaten bulunan her sabit "taskbarImported"a yazilir;
        // kullanici sonradan dock'tan kaldirirsa bir sonraki acilista geri gelmez. Kovan kapaliyken gorev cubuguna yeni
        // sabitlenenler bir sonraki acilista eklenir. Donus: eklenen sayisi.
        public int ImportTaskbarPins()
        {
            List<TaskbarPins.Entry> tb;
            try { tb = TaskbarPins.Read(); } catch (Exception ex) { Log.Write("Gorev cubugu sabitleri okunamadi: " + ex.Message); return 0; }
            var doneRaw = S.Raw("taskbarImported") as IEnumerable;
            var done = new List<string>();
            if (doneRaw != null && !(doneRaw is string)) foreach (var o in doneRaw) if (o != null) done.Add(o.ToString());
            var doneSet = new HashSet<string>(done, StringComparer.OrdinalIgnoreCase);
            var pins = RawPins().ToList();
            var flat = new List<Dictionary<string, object>>();
            foreach (var o in pins)
            {
                var d = o as Dictionary<string, object>; if (d == null) continue;
                flat.Add(d);
                if (Str(d, "type") == "group") flat.AddRange(DictList(d.ContainsKey("items") ? d["items"] : null));
            }
            int added = 0; bool changed = false;
            int at = -1;
            for (int i = 0; i < pins.Count; i++) { var d = pins[i] as Dictionary<string, object>; string t = Str(d, "type"); if ((t == "" && Str(d, "path") != "") || t == "group") at = i; }
            foreach (var e in tb)
            {
                if (doneSet.Contains(e.Key)) continue;
                doneSet.Add(e.Key); done.Add(e.Key); changed = true;
                if (flat.Any(p => SamePin(p, e))) continue;
                var np = new Dictionary<string, object> { { "name", e.Name }, { "path", e.Path } };
                if (at < 0) pins.Add(np); else pins.Insert(++at, np);
                flat.Add(np); added++;
                Log.Write("Gorev cubugundan dock'a eklendi: " + e.Name + " (" + e.Path + ")");
            }
            if (!changed) return 0;
            S.Set("taskbarImported", new ArrayList(done));
            if (added > 0) S.Set("pinned", new ArrayList(pins));
            S.Save();
            if (added > 0) Update(true);
            return added;
        }

        static bool SamePin(Dictionary<string, object> p, TaskbarPins.Entry e)
        {
            string pp = Str(p, "path"); if (pp == "") return false;
            if (string.Equals(Str(p, "name"), e.Name, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(pp, e.Path, StringComparison.OrdinalIgnoreCase)) return true;
            string pt = Icons.ResolveTarget(pp), et = Icons.ResolveTarget(e.Path);
            if (string.Equals(pt, et, StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(LnkArgs(pp)) && string.IsNullOrEmpty(LnkArgs(e.Path))) return true;
            // Store uygulamalari: ayni uygulama kimligi (surum klasoru farkli olabilir)
            string pa = AumidOf(pp), ea = AumidOf(e.Path);
            if (pa != null && ea != null && string.Equals(pa, ea, StringComparison.OrdinalIgnoreCase)) return true;
            // takma ad exe'leri (wt.exe -> Terminal uygulamasi)
            string alias; if (AliasApps.TryGetValue(BaseName(pt), out alias) && ea != null && alias.EndsWith("\\" + ea, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        static string AumidOf(string path)
        {
            if (path.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase)) return path.Substring(17);
            return PackagedAumid(path);
        }
        static string LnkArgs(string p)
        {
            if (p == null || !p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
            try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic sc = sh.CreateShortcut(p); return (string)sc.Arguments; } catch { return null; }
        }

        void ShowMenu(FrameworkElement el)
        {
            CloseStartMenu();
            var cm = BuildMenu(el);
            OpenMenu(cm, el);
        }

        ContextMenu BuildMenu(FrameworkElement el)
        {
            var cm = new ContextMenu { Style = (Style)MenuStyles()["KCM"] };
            var it = ItemOf(el.Tag);
            bool isStart = it != null && it.Kind == "start";
            if (isStart) it = null;
            bool grpOn = S.Bool("dockGrouping", false);
            CloseStack();
            if (it != null && it.Kind == "ksettings")
            {
                MenuHeader(cm, "Kovan");
                var ki = it;
                if (grpOn) MenuItem(cm, "Grup yap…", 0xE71D, () => StartGroupSelect(ki));
                MenuItem(cm, "Dock'tan kaldır", 0xE77A, () => { S.Set("dockSettingsBtn", false); S.Save(); Update(true); });
            }
            else if (it != null && it.Kind == "group")
            {
                MenuHeader(cm, it.Name);
                foreach (var q in it.Items)
                {
                    var qq = q;
                    if (Str(q, "type") == "ksettings") MenuItem(cm, "Kovan ayarları…", 0xE713, App.OpenSettings);
                    else MenuItem(cm, Str(q, "name"), 0xE8A7, () => StartApp(new DockItem { Name = Str(qq, "name"), Path = Str(qq, "path"), Args = Str(qq, "args") }, null));
                }
                MenuSep(cm);
                var gpin = it.Pin;
                // dagit: uygulamalar grubun yerine geri konur; kaldir: grup tamamen silinir
                MenuItem(cm, "Grubu dağıt", 0xE7A7, () => SavePins(RawPins().SelectMany(p => ReferenceEquals(p, gpin) ? DictList(gpin.ContainsKey("items") ? gpin["items"] : null).Cast<object>() : new[] { p })));
                MenuItem(cm, "Dock'tan kaldır", 0xE77A, () => SavePins(RawPins().Where(p => !ReferenceEquals(p, gpin))));
            }
            else if (it != null)
            {
                MenuHeader(cm, it.Name);
                foreach (var w in it.Windows)
                {
                    var h = w.Handle;
                    string t = KNative.TitleOf(h); if (string.IsNullOrEmpty(t)) t = w.Title; if (t.Length > 50) t = t.Substring(0, 50) + "…";
                    MenuItem(cm, t, 0xE737, () => KNative.Activate(h));
                }
                if (it.Windows.Count > 0) MenuSep(cm);
                if (!string.IsNullOrEmpty(it.Path)) MenuItem(cm, "Yeni pencere aç", 0xE710, () => StartApp(it, null));
                string file = new[] { it.Target, it.Path }.FirstOrDefault(p => !string.IsNullOrEmpty(p) && !p.StartsWith("ms-") && !p.StartsWith("shell:") && !Icons.IsRemote(p) && (File.Exists(p) || Directory.Exists(p)));
                if (file != null) MenuItem(cm, "Dosya konumunu aç", 0xE838, () => Shell("explorer.exe", "/select,\"" + file + "\""));
                MenuSep(cm);
                if (it.Kind == "pin")
                {
                    var pin = it.Pin; var pi = it;
                    if (grpOn) MenuItem(cm, "Grup yap…", 0xE71D, () => StartGroupSelect(pi));
                    MenuItem(cm, "Dock'tan kaldır", 0xE77A, () => SavePins(RawPins().Where(p => !ReferenceEquals(p, pin))));
                }
                else if (!string.IsNullOrEmpty(it.Path))
                    MenuItem(cm, "Dock'a sabitle", 0xE718, () => PinRunning(it));
                if (it.Windows.Count > 0)
                    MenuItem(cm, it.Windows.Count > 1 ? "Tüm pencereleri kapat (" + it.Windows.Count + ")" : "Kapat", 0xE711, () => { foreach (var w in it.Windows) KNative.Close(w.Handle); refreshAt = DateTime.Now.AddMilliseconds(500); });
            }
            else if ("trash".Equals(el.Tag))
            {
                MenuHeader(cm, "Geri Dönüşüm Kutusu");
                MenuItem(cm, "Aç", 0xE838, () => Shell("explorer.exe", "shell:RecycleBinFolder"));
                MenuItem(cm, "Geri Dönüşüm Kutusunu boşalt…", 0xE74D, () => { KNative.EmptyRecycleBin(); Update(true); });
                if (recycleFull != true) ((MenuItem)cm.Items[cm.Items.Count - 1]).IsEnabled = false;
                MenuSep(cm);
                MenuItem(cm, "Dock'tan kaldır", 0xE77A, () => { S.Set("dockShowTrash", false); S.Save(); Update(true); });
            }
            else if (el.Tag is string && ((string)el.Tag).StartsWith("ds:"))
            {
                string dk = ((string)el.Tag).Substring(3); var tile = el;
                MenuHeader(cm, DsName(dk));
                MenuItem(cm, "Aç", 0xE8A7, () => InvokeDs(dk, tile));
                // notch ozellikleri (medya, durum, zamanlayici, raf) yalnizca Ayarlar > Notch'tan duzenlenir;
                // sistem ogeleri (tepsi, Wi-Fi, ses, pil, saat) kaldirilamaz
                if (DsNotchFeature(dk)) { MenuSep(cm); MenuItem(cm, "Notch ayarlarında düzenle…", 0xE713, () => App.OpenSettings("notch")); }
            }
            else if ("downloads".Equals(el.Tag))
            {
                MenuHeader(cm, "İndirilenler");
                MenuItem(cm, "Klasörü aç", 0xE838, () => Shell("explorer.exe", "\"" + DownloadsPath() + "\""));
                MenuSep(cm);
                string dv = DownloadsView();
                foreach (var o in new[] { new[] { "grid", "Simge olarak göster" }, new[] { "list", "Liste olarak göster" }, new[] { "open", "Tıklayınca klasörü aç" } })
                {
                    string v = o[0];
                    MenuItem(cm, o[1], dv == v ? 0xE73E : 0, () => { S.Set("downloadsView", v); S.Save(); DownloadsPreview(); });
                }
                MenuSep(cm);
                MenuItem(cm, "Dock'tan kaldır", 0xE77A, () => { S.Set("dockShowDownloads", false); S.Save(); Update(true); });
            }
            else if (isStart)
            {
                MenuHeader(cm, "Başlat");
                MenuItem(cm, "Dock'tan kaldır", 0xE77A, () => { S.Set("dockShowStart", false); S.Save(); Update(true); });
            }
            else MenuHeader(cm, "Kovan");
            // dock'taki her sag tik menusunun en altinda: Kovan ayarlari, onun altinda Kovan'dan cik
            if (cm.Items.Count > 1 && !(cm.Items[cm.Items.Count - 1] is Separator)) MenuSep(cm);
            MenuItem(cm, "Kovan ayarları…", 0xE713, App.OpenSettings);
            MenuItem(cm, "Kovan'dan çık", 0xE7E8, App.Quit);
            return cm;
        }

        void OpenMenu(ContextMenu cm, FrameworkElement el)
        {
            // menunun yeri acilmadan once hesaplanir ve ekranda sabit verilir (Absolute). Ogeye bagli (Custom) yerlestirmede
            // WPF her duzen degisikliginde menuyu ogeye gore yeniden yerlestiriyordu: simge kuculurken ya da dock kendini
            // yeniledikce menu kayiyor, oge yerinden cikinca ekranin baska bir yerine atliyordu.
            Lang.ConvertTree(cm);
            Point at = MenuSpot(cm, el);
            cm.PlacementTarget = el;   // (yalnizca sahip pencere icin: menu dock'un ustunde kalir; yer Absolute ile sabit)
            cm.Placement = PlacementMode.Absolute;
            cm.HorizontalOffset = at.X; cm.VerticalOffset = at.Y;
            menuAt = new Point(at.X * dpi, at.Y * dpi);
            // acilis: Windows 11 Baslat menusu gibi dock tarafindan kayarak ve belirerek (yavaslayan egri).
            // Menu kendi penceresinin kenarindan cikar (pencere disinda kalan kisim gorunmez), saydamligi da birlikte artar.
            // (ayni zamanda saydam menu penceresinin ilk karedeki bos/siyah gorunusunu gizler)
            // (ortak acilis animasyonu: Ui.OpenAnim — paneller, yigin ve notch paneli de ayni)
            string sed = edge;
            cm.Opened += delegate
            {
                FixMenuPos(cm);
                // (Gorunum > arka plan bulanikligi acikken menunun arkasi buzlu cam olur)
                if (PanelBlur() > 0) PanelGlass(cm.Template == null ? null : cm.Template.FindName("CmBd", cm) as Border);
                Ui.OpenAnim(cm, sed);
            };
            // baska bir ogenin menusu aciksa once o kapanir (onun simgesi kuculur)
            if (openMenu != null && openMenu.IsOpen) openMenu.IsOpen = false;
            // menu acikken sag tiklanan simge buyuk kalir; menu kapaninca (fare uzerinde degilse) eski boyutuna doner
            menuFor = el; SetHoverScale(el, true);
            menuOpen = true;
            cm.Closed += delegate
            {
                bool current = openMenu == cm || openMenu == null;
                if (openMenu == cm) { openMenu = null; if (menuWatch != null) menuWatch.Stop(); }
                if (current) { menuOpen = false; refreshAt = DateTime.Now.AddMilliseconds(150); }
                if (menuFor == el) menuFor = null;
                if (menuFor != el && !el.IsMouseOver) SetHoverScale(el, false);
            };
            cm.Opacity = 0;
            cm.IsOpen = true;
            WatchMenu(cm);
        }

        FrameworkElement menuFor;   // sag tik menusu acik olan dock ogesi (buyuk kalir)

        // Windows'un Baslat menusu (ya da aramasi) aciksa kapat: dock etkinlesmedigi icin sag tik onu kendiliginden kapatmaz
        static void CloseStartMenu()
        {
            try
            {
                IntPtr fg = KNative.GetForegroundWindow(); if (fg == IntPtr.Zero) return;
                string exe = System.IO.Path.GetFileNameWithoutExtension(KNative.PathOf(KNative.PidOf(fg)) ?? "");
                if (exe.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) || exe.Equals("SearchHost", StringComparison.OrdinalIgnoreCase) || exe.Equals("SearchApp", StringComparison.OrdinalIgnoreCase))
                    KNative.Key(0x1B);
            }
            catch (Exception ex) { Log.Write("Baslat menusu: " + ex.Message); }
        }

        // menunun ekrandaki sol ust kosesi (DIP): ogenin buyumus haline (uzerine gelince 1.16) gore, dock'un karsi tarafinda,
        // ogenin ortasina hizali; ekrandan tasmaz. Simgenin buyume animasyonunun o anki haline bakilmaz.
        Point MenuSpot(ContextMenu cm, FrameworkElement el, bool clamp = true)
        {
            cm.ApplyTemplate();
            cm.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double mw = cm.DesiredSize.Width, mh = cm.DesiredSize.Height;   // (10 px saydam golge payi dahil)
            // ogenin kendi yeri (buyume donusumu haric): ebeveyninin ekran koordinati + ebeveyn icindeki kaymasi
            var par = VisualTreeHelper.GetParent(el) as Visual;
            Vector off = VisualTreeHelper.GetOffset(el);
            Point p0 = par != null ? par.PointToScreen(new Point(off.X, off.Y)) : el.PointToScreen(new Point(0, 0));
            // (oge boyutlari dock olcegiyle carpilir: dock kucukken menu simgeden uzakta kaliyordu)
            double x = p0.X / dpi, y = p0.Y / dpi, w = el.ActualWidth * dockScale, h = el.ActualHeight * dockScale;
            double k = Ui.AnimOn ? Math.Max(1, hoverMag) : 1;
            // menunun dayandigi cizgi: dock seridinin kenari ya da buyumus simgenin ucu (hangisi daha disardaysa).
            // Simge karonun dis kenarindan 7 px iceride baslar (karo 56 px, simge 7..49), buyume dock tarafindan disari dogru.
            double reach = 49 * dockScale * k;
            Rect br = new Rect(x, y, w, h);
            try { br = BarRect(); } catch { }
            const double gap = -4;   // golge payinin (10 px) bir kismi: menunun kutusu simgeden ~6 px uzakta, her boyutta ayni
            double left, top;
            switch (edge)
            {
                case "left": left = Math.Max(br.Right, x + reach) + gap; top = y + h / 2 - mh / 2; break;
                case "right": left = Math.Min(br.Left, x + w - reach) - mw - gap; top = y + h / 2 - mh / 2; break;
                case "top": left = x + w / 2 - mw / 2; top = Math.Max(br.Bottom, y + reach) + gap; break;
                default: left = x + w / 2 - mw / 2; top = Math.Min(br.Top, y + h - reach) - mh - gap; break;
            }
            if (!clamp) return new Point(left, top);
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            left = Math.Max(-10, Math.Min(sw - mw + 10, left));   // (golge payi ekran disina tasabilir)
            top = Math.Max(-10, Math.Min(sh - mh + 10, top));
            return new Point(Math.Round(left), Math.Round(top));
        }

        // ---- uzerine gelince buyume: yalnizca farenin altindaki simge buyur (ayarlanabilir oran), dock'un boyu degismez.
        // (Komsularin da buyudugu, dock'un uzadigi macOS tarzi denendi; kullanici begenmedi, geri alindi.)
        // Sag tik menusu ya da yigin acikken o simge odakta kalir.
        readonly HashSet<FrameworkElement> magTiles = new HashSet<FrameworkElement>();
        FrameworkElement magFocus;

        void SetHoverScale(FrameworkElement g, bool big)
        {
            if (big)
            {
                // baska bir simgenin menusu ya da yigini aciksa odak o simgede kalir
                if ((menuOpen && menuFor != null && menuFor != g) || (stackWin != null && stackFor != null && stackFor != g)) return;
                Magnify(g);
            }
            else if (magFocus == g) Magnify(null);
        }

        bool MagOn() { return Ui.AnimOn && hoverMag > 1.001 && !editMode && !dragging && groupSel == null; }

        DateTime magQuietUntil = DateTime.MinValue;   // buyume bitip simgeler eski boyuna donene kadar cam yenilenmez
        readonly Dictionary<FrameworkElement, double> magTarget = new Dictionary<FrameworkElement, double>();

        void Magnify(FrameworkElement focus)
        {
            if (focus == null && magFocus != null) magQuietUntil = DateTime.Now.AddMilliseconds(450);
            magFocus = focus;
            magTiles.RemoveWhere(t => t.Parent != items);
            foreach (var dead in magTarget.Keys.Where(t => t.Parent != items).ToList()) magTarget.Remove(dead);
            var kids = new List<FrameworkElement>();
            foreach (UIElement c in items.Children) { var fe = c as FrameworkElement; if (fe != null && magTiles.Contains(fe)) kids.Add(fe); }
            int fi = focus == null || !MagOn() ? -1 : kids.IndexOf(focus);
            for (int i = 0; i < kids.Count; i++)
            {
                double k = 1;
                if (fi >= 0 && i == fi) k = hoverMag;   // yalnizca farenin altindaki simge buyur; komsular ve dock'un boyu degismez
                MagTile(kids[i], k);
            }
        }

        void MagTile(FrameworkElement el, double k)
        {
            var tg = el.RenderTransform as TransformGroup; if (tg == null || tg.Children.Count == 0) return;
            var sc = tg.Children[0] as ScaleTransform; if (sc == null) return;
            // hedefi degismeyen simgeye yeni animasyon baslatilmaz (yoksa her seferinde butun simgeler yeniden yerlesirdi)
            if (!magInstant)
            {
                double old; double cur = magTarget.TryGetValue(el, out old) ? old : 1;
                if (Math.Abs(cur - k) < 0.0001) return;
            }
            magTarget[el] = k;
            // yalnizca simgenin kendisi buyur (cizimde); kapladigi yer, dolayisiyla dock'un boyu degismez
            if (magInstant)
            {
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, null); sc.BeginAnimation(ScaleTransform.ScaleYProperty, null); sc.ScaleX = k; sc.ScaleY = k;
                return;
            }
            bool grow = k > sc.ScaleX + 0.0001;
            int ms = grow ? 300 : 360; IEasingFunction ease = grow ? Ui.SoftOut : Ui.Soft;
            Ui.Anim(sc, ScaleTransform.ScaleXProperty, k, ms, ease);
            Ui.Anim(sc, ScaleTransform.ScaleYProperty, k, ms, ease);
        }

        // test (--menu-spot): her simgenin sag tik menusunun gorunen kutusu ile dock seridi arasindaki bosluk kovan.log'a
        public void TestMenuSpot()
        {
            Win.UpdateLayout();
            var kids = items.Children.OfType<FrameworkElement>().Where(c => magTiles.Contains(c)).Take(4).ToList();
            Rect br = BarRect();
            foreach (var el in kids)
            {
                var cm = BuildMenu(el); Lang.ConvertTree(cm);
                Point p = MenuSpot(cm, el, false);
                double boxBottom = p.Y + cm.DesiredSize.Height - 10;   // 10: golge payi
                // buyumus simgenin ust ucu (karonun altindan 49*olcek*buyume yukarida)
                var par = VisualTreeHelper.GetParent(el) as Visual; Vector off = VisualTreeHelper.GetOffset(el);
                double ty = par.PointToScreen(new Point(off.X, off.Y)).Y / dpi, tileBottom = ty + el.ActualHeight * dockScale;
                double iconTop = tileBottom - 49 * dockScale * Math.Max(1, hoverMag);
                Log.Write("Menu yeri (olcek " + dockScale + ", buyume " + hoverMag + "): kutu seritten " + (br.Top - boxBottom).ToString("0.0")
                    + " px, buyumus simgeden " + (iconTop - boxBottom).ToString("0.0") + " px uzakta; yer " + MenuSpot(cm, el) + ", serit " + br + ", oge " + par.PointToScreen(new Point(off.X, off.Y)) + ", dpi " + dpi);
            }
        }

        // test (--mag <sira>): dock'taki <sira>. simgenin uzerine gelinmis gibi aninda buyutur (resimde gorunsun diye animasyonsuz)
        bool magInstant;
        public void TestMagnify(int index)
        {
            var kids = items.Children.OfType<FrameworkElement>().Where(c => magTiles.Contains(c)).ToList();
            if (index < 0 || index >= kids.Count) return;
            magInstant = true; bool a = Ui.AnimOn; Ui.AnimOn = true;
            try { Magnify(kids[index]); } finally { magInstant = false; Ui.AnimOn = a; }
            Win.UpdateLayout();
        }

        // test (--mag-bench <ms>): fare simgeler uzerinde geziniyormus gibi odak 120 ms'de bir yan simgeye gecer;
        // kareler arasi sure olculup kovan.log'a yazilir (takilma: 25 ms'den uzun kare)
        public void MagBench(int ms)
        {
            var kids = items.Children.OfType<FrameworkElement>().Where(c => magTiles.Contains(c)).ToList();
            if (kids.Count == 0) return;
            var sw = Stopwatch.StartNew(); var gaps = new List<double>(); double last = -1;
            EventHandler h = (s, e) => { double t = sw.Elapsed.TotalMilliseconds; if (last >= 0) gaps.Add(t - last); last = t; };
            CompositionTarget.Rendering += h;
            var frame = new DispatcherFrame(); int i = 0, dir = 1;
            var tm = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            tm.Tick += delegate
            {
                if (sw.ElapsedMilliseconds > ms) { tm.Stop(); frame.Continue = false; return; }
                Magnify(kids[i]); i += dir; if (i >= kids.Count - 1 || i <= 0) dir = -dir; i = Math.Max(0, Math.Min(kids.Count - 1, i));
            };
            tm.Start(); Dispatcher.PushFrame(frame);
            CompositionTarget.Rendering -= h; ResetMag(); Win.UpdateLayout();
            if (gaps.Count == 0) { Log.Write("Buyume olcumu: kare yok"); return; }
            Log.Write("Buyume olcumu: " + gaps.Count + " kare, ortalama " + gaps.Average().ToString("0.0") + " ms, en uzun " + gaps.Max().ToString("0.0")
                + " ms, 25 ms ustu " + gaps.Count(x => x > 25) + ", 50 ms ustu " + gaps.Count(x => x > 50));
        }

        // surukleme baslarken: buyume aninda kalkar (yerlesim hesaplari kenar bosluksuz yapilir)
        void ResetMag()
        {
            magFocus = null; magTarget.Clear();
            foreach (UIElement c in items.Children)
            {
                var fe = c as FrameworkElement; if (fe == null || !magTiles.Contains(fe)) continue;
                fe.BeginAnimation(FrameworkElement.MarginProperty, null); fe.Margin = new Thickness(0);
                var tg = fe.RenderTransform as TransformGroup; var sc = tg != null && tg.Children.Count > 0 ? tg.Children[0] as ScaleTransform : null;
                if (sc != null) { sc.BeginAnimation(ScaleTransform.ScaleXProperty, null); sc.BeginAnimation(ScaleTransform.ScaleYProperty, null); sc.ScaleX = 1; sc.ScaleY = 1; }
            }
        }

        // dock etkinlesmeyen bir pencere oldugu icin menu disariya tiklaninca kendiliginden kapanmaz:
        // menu acikken fare kisa araliklarla yoklanir, menunun disinda bir tusa basilinca menu kapanir
        // WPF bazen (ozellikle ilk acilislarda) Absolute yerlestirilen menunun penceresini hesaplanan yere tasimayip ekranin
        // sol ust kosesinde (0,0) birakiyor; menu penceresi istenen yerden belirgin uzaktaysa yerine tasinir (fiziksel piksel).
        Point menuAt;
        void FixMenuPos(ContextMenu cm)
        {
            try
            {
                var src = PresentationSource.FromVisual(cm) as System.Windows.Interop.HwndSource;
                if (src == null) return;
                int[] r = KNative.Rect(src.Handle); if (r == null) return;
                int x = (int)Math.Round(menuAt.X), y = (int)Math.Round(menuAt.Y);
                if (Math.Abs(r[0] - x) > 20 || Math.Abs(r[1] - y) > 20) { KNative.MoveTo(src.Handle, x, y); Log.Write("Menu yeri duzeltildi: " + r[0] + "," + r[1] + " -> " + x + "," + y); }
            }
            catch (Exception ex) { Log.Write("Menu yeri: " + ex.Message); }
        }
        ContextMenu openMenu; DispatcherTimer menuWatch; bool menuPress;
        void WatchMenu(ContextMenu cm)
        {
            openMenu = cm;
            menuPress = KNative.MouseDown();   // menuyu acan sag tik hala basili olabilir: birakilana kadar sayma
            if (menuWatch == null)
            {
                menuWatch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(25) };
                menuWatch.Tick += delegate
                {
                    var m = openMenu;
                    if (m == null || !m.IsOpen) { menuWatch.Stop(); return; }
                    FixMenuPos(m);
                    bool down = KNative.MouseDown();
                    if (down && !menuPress)
                    {
                        var src = PresentationSource.FromVisual(m) as System.Windows.Interop.HwndSource;
                        int[] r = src != null ? KNative.Rect(src.Handle) : null;
                        var c = System.Windows.Forms.Cursor.Position;
                        bool inside = r != null && c.X >= r[0] && c.X < r[2] && c.Y >= r[1] && c.Y < r[3];
                        if (!inside) m.IsOpen = false;
                    }
                    menuPress = down;
                };
            }
            menuWatch.Stop(); menuWatch.Start();
        }

        // ================================================================ test: dock'un resmini kaydet
        public void SaveShot(string file)
        {
            var root = (FrameworkElement)Win.Content;
            Lang.ConvertTree(Win);
            root.UpdateLayout();
            int w = (int)Math.Ceiling(root.ActualWidth), h = (int)Math.Ceiling(root.ActualHeight);
            var rtb = new RenderTargetBitmap(Math.Max(1, w), Math.Max(1, h), 96, 96, PixelFormats.Pbgra32);
            rtb.Render(root);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(file)) enc.Save(fs);
        }
    }
}
