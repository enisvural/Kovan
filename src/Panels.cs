// Menu cubugu panelleri: ses, saat ve takvim, pil, Wi-Fi ve sistem tepsisi (PowerShell surumundeki ayni adli bolumler).
// Hepsi menu cubugundaki ogesinin altinda acilir, disariya tiklaninca (pencere etkinligini kaybedince) kapanir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Kovan
{
    // ===================================================================== ortak panel
    public abstract class MenuPanel
    {
        public Window Win;
        public FrameworkElement Anchor;      // menu cubugundaki ogesi (panel bunun altinda acilir)
        protected DateTime closedAt = DateTime.MinValue;
        protected static CultureInfo TR { get { return Lang.Culture; } }

        protected void Init(string xaml)
        {
            Win = (Window)Ui.ReadXaml(xaml);
            var bd = Win.Content as Border;
            if (bd != null) { bd.Background = Dock.PanelBrush(); bd.BorderBrush = Dock.PanelBorder(); bd.BorderThickness = new Thickness(1); }   // dock'un sag tik menusuyle ayni arka plan
            // bildirim merkezi gizlice acilip kapanirken (Focus.CenterPress) panel kapanmaz, islem bitince yeniden etkinlesir
            Win.Deactivated += delegate { if (Win.IsVisible && !Focus.Busy) { Win.Hide(); closedAt = DateTime.Now; } };
            Win.KeyDown += (s, e) => { if (e.Key == Key.Escape) Win.Hide(); };
            // icerik buyuyunce (ag listesi vb.) dock'un ustundeki panel dock'a tasmasin: yeniden yerlestir
            Win.SizeChanged += delegate { if (Win.IsVisible && Win.Left > -5000) { Place(); Glass(); } };
        }

        // arka plan: duz renk ya da (Gorunum > arka plan bulanikligi acikken) arkadaki ekranin bulanik goruntusu
        protected void Glass() { var bd = Win.Content as Border; if (bd != null) Dock.PanelGlass(bd); }
        // Ayarlar'da saydamlik / bulaniklik degisince
        public void RefreshBg()
        {
            var bd = Win == null ? null : Win.Content as Border; if (bd == null) return;
            if (Win.IsVisible && Win.Left > -5000) Dock.PanelGlass(bd); else bd.Background = Dock.PanelBrush();
        }

        // canli tema degisimi: acik panel kapanir (bir sonraki acilista icerik yeni temayla kurulur), duragan renkler cevrilir
        public virtual void ApplyTheme()
        {
            if (Win.IsVisible) { Win.Hide(); closedAt = DateTime.MinValue; }
            Theme.ConvertTree(Win, Ui.Light);
            var bd = Win.Content as Border;
            if (bd != null) { bd.Background = Dock.PanelBrush(); bd.BorderBrush = Dock.PanelBorder(); }
        }

        protected T El<T>(string name) where T : class { return Win.FindName(name) as T; }
        public bool IsOpen { get { return Win != null && Win.IsVisible; } }

        public virtual void Toggle()
        {
            if (Win.IsVisible) { Win.Hide(); return; }
            if ((DateTime.Now - closedAt).TotalMilliseconds < 350) return;   // bu tiklama zaten paneli kapatti
            Prepare();
            Lang.ConvertTree(Win);   // (gorunmeden once: cevrilen yazilar acilis sirasinda yerlesimi kaydirmasin)
            Win.Left = -10000; Win.Top = -10000;   // once ekran disinda acilir, olculup yerine konunca gorunur
            Win.Show(); Win.UpdateLayout();
            AfterShow();
            Place();
            Glass();
            Ui.OpenAnim(Win.Content as UIElement, openFrom);
            Win.Activate();
        }

        // on kurulum: pencere bir kez ekran disinda, etkinlesmeden gosterilip gizlenir (ilk cizim maliyeti acilisa kalmaz)
        public void Warm()
        {
            if (Win == null || Win.IsVisible) return;
            bool act = Win.ShowActivated;
            Win.ShowActivated = false; Win.Left = -30000; Win.Top = -30000;
            Win.Show(); Win.UpdateLayout(); Win.Hide();
            Win.ShowActivated = act;
        }

        // agir isler (WMI, aygit listesi, ag listesi) acilis animasyonu bittikten sonra: animasyon takilmasin
        bool shotting;
        protected void AfterAnim(Action a)
        {
            if (shotting) { Win.Dispatcher.BeginInvoke(a, DispatcherPriority.Background); return; }
            var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
            t.Tick += delegate { t.Stop(); if (!Win.IsVisible) return; try { a(); } catch (Exception ex) { Log.Write("Panel: " + ex.Message); } };
            t.Start();
        }

        // test: paneli ekran disinda, etkinlestirmeden kurup resmini kaydet
        public void SaveShot(string file)
        {
            shotting = true;
            Prepare();
            Win.ShowActivated = false; Win.Left = -30000; Win.Top = -30000;
            Win.Show(); Win.UpdateLayout();
            AfterShow();
            Win.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);   // gecikmeli cizimler bitsin
            Lang.ConvertTree(Win);
            var c = (FrameworkElement)Win.Content; c.UpdateLayout();
            int w = (int)Math.Ceiling(c.ActualWidth + 20), h = (int)Math.Ceiling(c.ActualHeight + 20);
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(Ui.Brush("#FF5A6B7A"), null, new Rect(0, 0, w, h));
            rtb.Render(dv); rtb.Render(c);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(file)) enc.Save(fs);
            Win.Hide();
        }

        protected virtual void Prepare() { }
        protected virtual void AfterShow() { }
        public virtual void Tick() { }        // yavas tik (panel acikken)
        public virtual void FastTick() { }    // hizli tik

        // panel acikken simgesi kayarsa (menu cubugundaki ogeler degisince) ya da boyutu gec degisirse panel simgenin altinda kalir
        string placedFor;
        public void Follow()
        {
            if (!Win.IsVisible || Win.Left < -5000) { placedFor = null; return; }
            string k = AnchorKey(); if (k != placedFor) Place();
        }
        string AnchorKey()
        {
            try
            {
                if (App.Dock != null) Anchor = App.Dock.FreshTile(Anchor);   // dock yeniden kurulduysa guncel karo
                if (Anchor == null || PresentationSource.FromVisual(Anchor) == null) return "-|" + Win.ActualWidth + "|" + Win.ActualHeight;
                var w = Window.GetWindow(Anchor); if (w == null) return "-";
                Point p = Anchor.TranslatePoint(new Point(Anchor.ActualWidth / 2, Anchor.ActualHeight / 2), w);
                return Math.Round(w.Left + p.X) + "|" + Math.Round(w.Top + p.Y) + "|" + Win.ActualWidth + "|" + Win.ActualHeight;
            }
            catch { return "?"; }
        }

        protected string openFrom = "top";   // acilis animasyonunun geldigi taraf (menu cubugu ya da dock kenari)
        protected void Place()
        {
            placedFor = AnchorKey();
            openFrom = "top";
            double sw = SystemParameters.PrimaryScreenWidth, ww = Win.ActualWidth;
            var mb = App.Menu;
            // menu cubugu kapaliyken dock'taki karodan: karonun ustunde (10: pencerenin golge payi)
            double dx, dy;
            if (App.Dock != null && App.Dock.PlaceBox(Anchor, ww - 20, Win.ActualHeight - 20, out dx, out dy)) { Win.Left = dx - 10; Win.Top = dy - 10; openFrom = App.Dock.EdgeName; return; }
            if (mb == null || !mb.On || Anchor == null || PresentationSource.FromVisual(Anchor) == null) { Win.Left = sw - ww; Win.Top = 0; return; }
            Point c = Anchor.TranslatePoint(new Point(Anchor.ActualWidth / 2, 0), mb.Win);
            Win.Left = Math.Max(0, Math.Min(c.X - ww / 2, sw - ww + 4));
            Win.Top = mb.Height - 6;
        }

        // ---- kucuk yardimcilar (renkler temaya gore cevrilir)
        protected static TextBlock Text(string s, double size, string color = "#FFFFFFFF", FontWeight? weight = null)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = Ui.TBrush(color), FontWeight = weight ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        }
        protected static TextBlock Glyph(int code, double size, string color = "#FFFFFFFF") { return Ui.Glyph(code, size, Ui.ThemeColor(color)); }
        protected static void Hover(Border b, string on = "#1AFFFFFF")
        {
            b.MouseEnter += delegate { b.Background = Ui.TBrush(on); };
            b.MouseLeave += delegate { b.Background = Ui.TBrush("#00FFFFFF"); };
        }
        protected static Grid Cols(params string[] widths)
        {
            var g = new Grid(); var conv = new GridLengthConverter();
            foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = (GridLength)conv.ConvertFromString(w) });
            return g;
        }
        protected static void Open(string uri) { try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch (Exception ex) { Log.Write("Acma: " + ex.Message); } }
    }

    // ===================================================================== SES
    public class SoundPanel : MenuPanel
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Ses' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ResizeMode='NoResize' Width='340' SizeToContent='Height'
        FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='13' Foreground='White' UseLayoutRounding='True'>
  <Border Margin='10' CornerRadius='12' Background='#F51C1C20'>
    <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='2' Direction='270' Opacity='0.22' Color='Black'/></Border.Effect>
    <StackPanel Margin='12,10,12,8'>
      <Grid Margin='4,0,4,8'>
        <TextBlock Text='Ses' FontSize='14' FontWeight='Bold' VerticalAlignment='Center'/>
        <TextBlock x:Name='SdPct' HorizontalAlignment='Right' VerticalAlignment='Center' FontSize='12' Foreground='#99FFFFFF' Typography.NumeralAlignment='Tabular'/>
      </Grid>
      <Grid Margin='2,0,4,4'>
        <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
        <Border x:Name='SdMute' Width='30' Height='30' CornerRadius='15' Background='#26FFFFFF' Cursor='Hand' ToolTip='Sesi kapat / aç'>
          <TextBlock x:Name='SdMuteGlyph' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='14' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border>
        <Grid x:Name='SdSlider' Grid.Column='1' Height='26' Margin='12,0,0,0' Background='Transparent' Cursor='Hand'>
          <Border Height='6' CornerRadius='3' Background='#33FFFFFF' VerticalAlignment='Center'/>
          <Border x:Name='SdFill' Height='6' CornerRadius='3' Background='#F5B83D' HorizontalAlignment='Left' VerticalAlignment='Center'/>
          <Ellipse x:Name='SdThumb' Width='18' Height='18' Fill='White' HorizontalAlignment='Left' VerticalAlignment='Center'>
            <Ellipse.Effect><DropShadowEffect BlurRadius='6' ShadowDepth='1' Opacity='0.45' Color='Black'/></Ellipse.Effect>
          </Ellipse>
        </Grid>
      </Grid>
      <TextBlock Text='Çıkış Aygıtı' FontSize='11.5' FontWeight='SemiBold' Foreground='#88FFFFFF' Margin='4,10,0,3'/>
      <StackPanel x:Name='SdDevices'/>
      <StackPanel x:Name='SdMedia' Visibility='Collapsed'>
        <Border Height='1' Background='#22FFFFFF' Margin='2,8,2,8'/>
        <Grid Margin='4,0,2,2'>
          <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
          <Border x:Name='SdArt' Width='42' Height='42' CornerRadius='8' Background='#26FFFFFF'>
            <TextBlock x:Name='SdArtGlyph' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' Text='&#xE8D6;' FontSize='16' Foreground='#77FFFFFF' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <StackPanel Grid.Column='1' Margin='10,0,8,0' VerticalAlignment='Center'>
            <TextBlock x:Name='SdTitle' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>
            <TextBlock x:Name='SdArtist' FontSize='11.5' Foreground='#99FFFFFF' TextTrimming='CharacterEllipsis'/>
          </StackPanel>
          <StackPanel x:Name='SdCtl' Grid.Column='2' Orientation='Horizontal' VerticalAlignment='Center'/>
        </Grid>
      </StackPanel>
      <Border Height='1' Background='#22FFFFFF' Margin='2,8,2,4'/>
      <Border x:Name='SdSettings' Padding='6,6' CornerRadius='6' Background='#00FFFFFF' Cursor='Hand'>
        <TextBlock Text='Ses Ayarları…' FontSize='13'/>
      </Border>
    </StackPanel>
  </Border>
</Window>";

        TextBlock pct, muteGlyph; Border mute, fill; Grid slider; Ellipse thumb; StackPanel devices;
        bool dragging;

        public SoundPanel()
        {
            Init(Xaml);
            pct = El<TextBlock>("SdPct"); muteGlyph = El<TextBlock>("SdMuteGlyph"); mute = El<Border>("SdMute"); fill = El<Border>("SdFill");
            slider = El<Grid>("SdSlider"); thumb = El<Ellipse>("SdThumb"); devices = El<StackPanel>("SdDevices");
            slider.MouseLeftButtonDown += (s, e) => { dragging = true; slider.CaptureMouse(); SetFromX(e.GetPosition(slider).X); e.Handled = true; };
            slider.MouseMove += (s, e) => { if (dragging) SetFromX(e.GetPosition(slider).X); };
            slider.MouseLeftButtonUp += (s, e) => { dragging = false; slider.ReleaseMouseCapture(); };
            slider.MouseWheel += (s, e) =>
            {
                double v = Math.Max(0, Math.Min(1, KAudio.GetVolume() + (e.Delta > 0 ? 0.02 : -0.02)));
                SetFromX(9 + v * (slider.ActualWidth - 18));
            };
            slider.SizeChanged += delegate { SetVisual(KAudio.GetVolume(), KAudio.GetMute()); };
            mute.MouseLeftButtonUp += delegate { KAudio.SetMute(!KAudio.GetMute()); SetVisual(KAudio.GetVolume(), KAudio.GetMute()); App.RefreshMenuStatus(); };
            var st = El<Border>("SdSettings"); Hover(st);
            st.MouseLeftButtonUp += delegate { Win.Hide(); Open("ms-settings:sound"); };
            // calan parca: onceki / oynat-duraklat / sonraki
            var ctl = El<StackPanel>("SdCtl");
            foreach (var d in new object[][] { new object[] { 0xE892, "prev" }, new object[] { 0xE768, "play" }, new object[] { 0xE893, "next" } })
            {
                string what = (string)d[1];
                var b = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Ui.TBrush("#00FFFFFF"), Cursor = Cursors.Hand };
                b.Child = Glyph((int)d[0], 13);
                Hover(b, "#26FFFFFF");
                b.MouseLeftButtonUp += delegate { Media.Control(what); };
                ctl.Children.Add(b);
                if (what == "play") sdPlay = b;
            }
            Media.Changed += delegate { if (Win.IsVisible) RenderMedia(); };
        }
        Border sdPlay;

        void RenderMedia()
        {
            var mi = Media.Cur; var box = El<StackPanel>("SdMedia");
            if (!mi.Has) { box.Visibility = Visibility.Collapsed; return; }
            box.Visibility = Visibility.Visible;
            El<TextBlock>("SdTitle").Text = mi.Title; El<TextBlock>("SdArtist").Text = mi.Artist;
            ((TextBlock)sdPlay.Child).Text = char.ConvertFromUtf32(mi.Playing ? 0xE769 : 0xE768);
            var img = App.NotchUi != null ? App.NotchUi.ArtImage : null;
            var art = El<Border>("SdArt");
            if (img != null) { art.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }; El<TextBlock>("SdArtGlyph").Visibility = Visibility.Collapsed; }
            else { art.Background = Ui.TBrush("#26FFFFFF"); El<TextBlock>("SdArtGlyph").Visibility = Visibility.Visible; }
        }

        void SetVisual(double v, bool m)
        {
            v = Math.Max(0, Math.Min(1, v));
            double w = slider.ActualWidth;
            if (w > 0) { fill.Width = Math.Max(6, v * w); thumb.Margin = new Thickness(v * (w - 18), 0, 0, 0); }
            fill.Opacity = m ? 0.35 : 1;
            pct.Text = m ? "Sessiz" : Lang.Pct((int)Math.Round(v * 100));
            int g = m || v < 0 ? 0xE74F : v < 0.01 ? 0xE992 : v < 0.34 ? 0xE993 : v < 0.67 ? 0xE994 : 0xE995;
            muteGlyph.Text = char.ConvertFromUtf32(g);
            mute.Background = m ? Ui.Brush(Ui.Accent) : Ui.TBrush("#26FFFFFF");
            muteGlyph.Foreground = m ? Ui.Brush("#FF111111") : Ui.TBrush("#FFFFFFFF");
        }

        void SetFromX(double x)
        {
            double w = slider.ActualWidth; if (w <= 18) return;
            double v = Math.Max(0, Math.Min(1, (x - 9) / (w - 18)));
            KAudio.SetVolume((float)v);
            if (KAudio.GetMute() && v > 0) KAudio.SetMute(false);
            SetVisual(v, false);
            App.RefreshMenuStatus();
        }

        void RenderDevices()
        {
            devices.Children.Clear();
            foreach (var d in KAudio.Devices())
            {
                var row = new Border { Padding = new Thickness(5, 4, 6, 4), CornerRadius = new CornerRadius(7), Background = Ui.TBrush("#00FFFFFF"), Cursor = Cursors.Hand };
                Hover(row);
                string id = d.Id;
                row.MouseLeftButtonUp += delegate
                {
                    if (!KAudio.SetDefault(id)) Log.Write("Ses aygiti degistirilemedi");
                    RenderDevices(); SetVisual(KAudio.GetVolume(), KAudio.GetMute()); App.RefreshMenuStatus();
                };
                var g = Cols("Auto", "*", "Auto");
                var ic = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = d.IsDefault ? Ui.Brush(Ui.Accent) : Ui.TBrush("#26FFFFFF") };
                int glyph = Regex.IsMatch(d.Name ?? "", "Head|Kulak|Earphone|Buds|AirPods|Headset") ? 0xE7F6 : 0xE7F5;
                ic.Child = d.IsDefault ? Ui.Glyph(glyph, 13, "#FF111111") : Glyph(glyph, 13);
                g.Children.Add(ic);
                var t = Text(d.Name, 13); t.Margin = new Thickness(10, 0, 6, 0); t.TextTrimming = TextTrimming.CharacterEllipsis;
                Grid.SetColumn(t, 1); g.Children.Add(t);
                if (d.IsDefault) { var ck = Ui.Glyph(0xE73E, 12, Ui.AccentText()); Grid.SetColumn(ck, 2); g.Children.Add(ck); }
                row.Child = g;
                devices.Children.Add(row);
            }
            if (devices.Children.Count == 0) { var t = Text("Ses çıkış aygıtı bulunamadı", 12, "#99FFFFFF"); t.Margin = new Thickness(4, 2, 0, 2); devices.Children.Add(t); }
        }

        // cikis aygitlari ilk acilista hemen; sonrakilerde onceki listeyle acilir, guncel liste animasyondan sonra
        bool devRendered;
        protected override void Prepare()
        {
            if (!devRendered) { RenderDevices(); devRendered = true; } else AfterAnim(() => { RenderDevices(); Lang.ConvertTree(Win); });
            RenderMedia();
        }
        protected override void AfterShow() { SetVisual(KAudio.GetVolume(), KAudio.GetMute()); }
        public override void Tick() { if (Win.IsVisible && !dragging) SetVisual(KAudio.GetVolume(), KAudio.GetMute()); }   // disaridan yapilan degisiklikler
    }

    // ===================================================================== SAAT VE TAKVIM
    public class ClockPanel : MenuPanel
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Saat' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ResizeMode='NoResize' Width='320' SizeToContent='Height'
        FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='13' Foreground='White' UseLayoutRounding='True'>
  <Border Margin='10' CornerRadius='12' Background='#F51C1C20'>
    <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='2' Direction='270' Opacity='0.22' Color='Black'/></Border.Effect>
    <StackPanel Margin='14,10,14,8'>
      <StackPanel Orientation='Horizontal' Margin='2,0,0,0'>
        <TextBlock x:Name='CkTime' FontFamily='Segoe UI Variable Display, Segoe UI' FontSize='40' FontWeight='SemiBold' Typography.NumeralAlignment='Tabular'/>
        <TextBlock x:Name='CkSec' FontFamily='Segoe UI Variable Display, Segoe UI' FontSize='18' Foreground='#88FFFFFF' Margin='4,0,0,8' VerticalAlignment='Bottom' Typography.NumeralAlignment='Tabular'/>
      </StackPanel>
      <TextBlock x:Name='CkDate' FontSize='13' Foreground='#CCFFFFFF' Margin='3,-2,0,0'/>
      <Border Height='1' Background='#22FFFFFF' Margin='0,10,0,8'/>
      <Grid Margin='2,0,0,6'>
        <TextBlock x:Name='CkMonth' FontSize='14' FontWeight='Bold' VerticalAlignment='Center'/>
        <StackPanel Orientation='Horizontal' HorizontalAlignment='Right'>
          <Border x:Name='CkToday' Padding='8,2' CornerRadius='10' Background='#00FFFFFF' Cursor='Hand' VerticalAlignment='Center' ToolTip='Bugüne dön'>
            <TextBlock Text='Bugün' FontSize='11.5' Foreground='#CCFFFFFF'/>
          </Border>
          <Border x:Name='CkPrev' Width='26' Height='26' CornerRadius='13' Background='#00FFFFFF' Cursor='Hand' ToolTip='Önceki ay'>
            <TextBlock FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' Text='&#xE76B;' FontSize='11' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <Border x:Name='CkNext' Width='26' Height='26' CornerRadius='13' Background='#00FFFFFF' Cursor='Hand' ToolTip='Sonraki ay'>
            <TextBlock FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' Text='&#xE76C;' FontSize='11' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
        </StackPanel>
      </Grid>
      <UniformGrid x:Name='CkGrid' Columns='7' Background='Transparent'/>
      <TextBlock x:Name='CkInfo' FontSize='12' Foreground='#AAFFFFFF' Margin='3,8,0,0' TextWrapping='Wrap'/>
      <Border Height='1' Background='#22FFFFFF' Margin='0,10,0,4'/>
      <Border x:Name='CkNotif' Padding='6,6' CornerRadius='6' Background='#00FFFFFF' Cursor='Hand'>
        <TextBlock Text='Bildirimler…' FontSize='13'/>
      </Border>
      <Border x:Name='CkSettings' Padding='6,6' CornerRadius='6' Background='#00FFFFFF' Cursor='Hand'>
        <TextBlock Text='Tarih ve Saat Ayarları…' FontSize='13'/>
      </Border>
    </StackPanel>
  </Border>
</Window>";

        // sabit tarihli resmi tatiller (dini bayramlar her yil degistigi icin yok)
        static readonly Dictionary<string, string> Holidays = new Dictionary<string, string> {
            { "01-01", "Yılbaşı" }, { "04-23", "Ulusal Egemenlik ve Çocuk Bayramı" }, { "05-01", "Emek ve Dayanışma Günü" },
            { "05-19", "Atatürk'ü Anma, Gençlik ve Spor Bayramı" }, { "07-15", "Demokrasi ve Millî Birlik Günü" },
            { "08-30", "Zafer Bayramı" }, { "10-29", "Cumhuriyet Bayramı" } };
        static readonly string[] DayAbbr = { "Pt", "Sa", "Ça", "Pe", "Cu", "Ct", "Pz" };

        TextBlock time, sec, date, month, info; UniformGrid grid;
        DateTime monthStart, sel; DateTime? lastDay; string renderKey;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        public ClockPanel()
        {
            Init(Xaml);
            time = El<TextBlock>("CkTime"); sec = El<TextBlock>("CkSec"); date = El<TextBlock>("CkDate"); month = El<TextBlock>("CkMonth");
            info = El<TextBlock>("CkInfo"); grid = El<UniformGrid>("CkGrid");
            foreach (var n in new[] { "CkPrev", "CkNext", "CkToday", "CkNotif", "CkSettings" }) Hover(El<Border>(n));
            El<Border>("CkPrev").MouseLeftButtonUp += delegate { Move(-1); };
            El<Border>("CkNext").MouseLeftButtonUp += delegate { Move(1); };
            El<Border>("CkToday").MouseLeftButtonUp += delegate { sel = DateTime.Today; monthStart = sel.AddDays(1 - sel.Day); Render(); };
            grid.MouseWheel += (s, e) => { Move(e.Delta > 0 ? -1 : 1); e.Handled = true; };
            El<Border>("CkNotif").MouseLeftButtonUp += delegate { Win.Hide(); KNative.Combo(new byte[] { 0x5B, 0x4E }); };   // Win+N
            El<Border>("CkSettings").MouseLeftButtonUp += delegate { Win.Hide(); Open("ms-settings:dateandtime"); };
            Win.KeyDown += (s, e) => { if (e.Key == Key.Left) Move(-1); else if (e.Key == Key.Right) Move(1); };
            timer.Tick += delegate { try { UpdateTime(); } catch { } };
            Win.IsVisibleChanged += delegate { if (!Win.IsVisible) timer.Stop(); };
            sel = DateTime.Today; monthStart = sel.AddDays(1 - sel.Day);
        }

        void Move(int n) { monthStart = monthStart.AddMonths(n); Render(); }

        void UpdateTime()
        {
            var now = DateTime.Now;
            time.Text = now.ToString("HH:mm"); sec.Text = now.ToString(":ss");
            date.Text = now.ToString(Lang.En ? "dddd, MMMM d, yyyy" : "d MMMM yyyy, dddd", TR);
            if (lastDay != now.Date) { lastDay = now.Date; Render(); }
        }

        void RenderInfo()
        {
            int diff = (int)(sel - DateTime.Today).TotalDays;
            string rel = diff == 0 ? "Bugün" : diff == 1 ? "Yarın" : diff == -1 ? "Dün" : diff > 0 ? diff + " gün sonra" : (-diff) + " gün önce";
            int week = TR.Calendar.GetWeekOfYear(sel, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
            string txt = Lang.En ? sel.ToString("dddd, d MMMM", TR) + " · " + Lang.L(rel) + " · week " + week + ", day " + sel.DayOfYear + " of the year"
                : sel.ToString("d MMMM dddd", TR) + " · " + rel + " · " + week + ". hafta, yılın " + sel.DayOfYear + ". günü";
            string h; if (Holidays.TryGetValue(sel.ToString("MM-dd"), out h)) txt += "\n" + Lang.L(h);
            info.Text = txt;
        }

        void Render()
        {
            // ay, secili gun, bugun ve tema degismediyse takvim yeniden cizilmez
            string rk = monthStart.ToString("yyyyMM") + "|" + sel.ToString("yyyyMMdd") + "|" + DateTime.Today.ToString("yyyyMMdd") + "|" + Ui.Light + "|" + Lang.En;
            if (rk == renderKey && grid.Children.Count > 0) { RenderInfo(); return; }
            renderKey = rk;
            grid.Children.Clear();
            month.Text = TR.TextInfo.ToTitleCase(monthStart.ToString("MMMM yyyy", TR));
            foreach (var d in Lang.DayAbbrs) { var t = Text(d, 11, "#77FFFFFF", FontWeights.SemiBold); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 0, 0, 4); grid.Children.Add(t); }
            int offset = ((int)monthStart.DayOfWeek + 6) % 7;
            var today = DateTime.Today;
            for (int i = 0; i < 42; i++)
            {
                var day = monthStart.AddDays(i - offset);
                if (i >= 35 && day.Month != monthStart.Month) break;
                bool isToday = day == today, isSel = day == sel, hol = Holidays.ContainsKey(day.ToString("MM-dd"));
                var b = new Border { Width = 34, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(1), Cursor = Cursors.Hand };
                string col = day.Month != monthStart.Month ? Ui.ThemeColor("#44FFFFFF") : hol ? Ui.AccentText()
                    : (day.DayOfWeek == DayOfWeek.Sunday || day.DayOfWeek == DayOfWeek.Saturday) ? Ui.ThemeColor("#99FFFFFF") : Ui.ThemeColor("#EEFFFFFF");
                if (isToday) { b.Background = Ui.Brush(Ui.Accent); col = "#FF111111"; }
                else if (isSel) b.Background = Ui.TBrush("#33FFFFFF");
                else b.Background = Ui.TBrush("#00FFFFFF");
                var sp = new Grid();
                var t = new TextBlock { Text = day.Day.ToString(), FontSize = 12.5, Foreground = Ui.Brush(col), FontWeight = isToday || isSel ? FontWeights.Bold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(t);
                if (hol && day.Month == monthStart.Month)
                    sp.Children.Add(new Ellipse { Width = 4, Height = 4, Fill = Ui.Brush(isToday ? "#FF111111" : Ui.Accent), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) });
                b.Child = sp;
                if (!isToday && !isSel) Hover(b);
                var dd = day;
                b.MouseLeftButtonUp += delegate
                {
                    sel = dd;
                    if (sel.Month != monthStart.Month || sel.Year != monthStart.Year) monthStart = sel.AddDays(1 - sel.Day);
                    Render();
                };
                grid.Children.Add(b);
            }
            RenderInfo();
        }

        protected override void Prepare() { sel = DateTime.Today; monthStart = sel.AddDays(1 - sel.Day); lastDay = null; UpdateTime(); }
        protected override void AfterShow() { timer.Start(); }
    }

    // ===================================================================== PIL
    public class BatteryPanel : MenuPanel
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Pil' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ResizeMode='NoResize' Width='320' SizeToContent='Height'
        FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='13' Foreground='White' UseLayoutRounding='True'>
  <Border Margin='10' CornerRadius='12' Background='#F51C1C20'>
    <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='2' Direction='270' Opacity='0.22' Color='Black'/></Border.Effect>
    <StackPanel Margin='12,10,12,8'>
      <Grid Margin='4,0,4,8'>
        <TextBlock Text='Pil' FontSize='14' FontWeight='Bold' VerticalAlignment='Center'/>
        <TextBlock x:Name='BtPct' HorizontalAlignment='Right' VerticalAlignment='Center' FontSize='12' Foreground='#99FFFFFF' Typography.NumeralAlignment='Tabular'/>
      </Grid>
      <Grid Margin='4,0,4,0'>
        <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
        <Border x:Name='BtIcon' Width='34' Height='34' CornerRadius='17' Background='#26FFFFFF'>
          <TextBlock x:Name='BtGlyph' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='16' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border>
        <StackPanel Grid.Column='1' Margin='11,0,0,0' VerticalAlignment='Center'>
          <TextBlock x:Name='BtState' FontWeight='SemiBold'/>
          <TextBlock x:Name='BtTime' FontSize='11.5' Foreground='#99FFFFFF' TextTrimming='CharacterEllipsis'/>
        </StackPanel>
      </Grid>
      <Grid x:Name='BtBar' Height='8' Margin='4,10,4,2'>
        <Border CornerRadius='4' Background='#26FFFFFF'/>
        <Border x:Name='BtFill' CornerRadius='4' Background='#F5B83D' HorizontalAlignment='Left'/>
      </Grid>
      <TextBlock x:Name='BtSaver' Visibility='Collapsed' FontSize='11.5' Foreground='#F5B83D' Margin='4,6,0,0' Text='Enerji tasarrufu açık'/>
      <TextBlock Text='Güç Modu' FontSize='11.5' FontWeight='SemiBold' Foreground='#88FFFFFF' Margin='4,12,0,5'/>
      <Border CornerRadius='8' Background='#1AFFFFFF' Padding='3' Margin='2,0,2,0'>
        <UniformGrid x:Name='BtModes' Rows='1'/>
      </Border>
      <TextBlock x:Name='BtModeNote' Visibility='Collapsed' FontSize='11' Foreground='#99FFFFFF' TextWrapping='Wrap' Margin='4,5,4,0'/>
      <StackPanel x:Name='BtBright' Visibility='Collapsed'>
        <TextBlock Text='Parlaklık' FontSize='11.5' FontWeight='SemiBold' Foreground='#88FFFFFF' Margin='4,12,0,3'/>
        <Grid Margin='2,0,4,0'>
          <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
          <TextBlock FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' Text='&#xE706;' FontSize='14' VerticalAlignment='Center' Margin='4,0,0,0'/>
          <Grid x:Name='BtSlider' Grid.Column='1' Height='26' Margin='12,0,10,0' Background='Transparent' Cursor='Hand'>
            <Border Height='6' CornerRadius='3' Background='#33FFFFFF' VerticalAlignment='Center'/>
            <Border x:Name='BtSFill' Height='6' CornerRadius='3' Background='#F5B83D' HorizontalAlignment='Left' VerticalAlignment='Center'/>
            <Ellipse x:Name='BtThumb' Width='18' Height='18' Fill='White' HorizontalAlignment='Left' VerticalAlignment='Center'>
              <Ellipse.Effect><DropShadowEffect BlurRadius='6' ShadowDepth='1' Opacity='0.45' Color='Black'/></Ellipse.Effect>
            </Ellipse>
          </Grid>
          <TextBlock x:Name='BtBrPct' Grid.Column='2' Width='34' TextAlignment='Right' FontSize='12' Foreground='#99FFFFFF' VerticalAlignment='Center' Typography.NumeralAlignment='Tabular'/>
        </Grid>
      </StackPanel>
      <Border Height='1' Background='#22FFFFFF' Margin='2,10,2,4'/>
      <Border x:Name='BtSettings' Padding='6,6' CornerRadius='6' Background='#00FFFFFF' Cursor='Hand'>
        <TextBlock Text='Pil Ayarları…' FontSize='13'/>
      </Border>
      <Border x:Name='BtQuick' Padding='6,6' CornerRadius='6' Background='#00FFFFFF' Cursor='Hand'>
        <TextBlock Text='Windows Hızlı Ayarlar…' FontSize='13'/>
      </Border>
    </StackPanel>
  </Border>
</Window>";

        TextBlock pctT, glyph, state, timeT, saver, note, brPct; Border icon, fillB, sfill; Grid barG, slider; UniformGrid modes; StackPanel bright; Ellipse thumb;
        bool dragging; ManagementObject brM; int brValue = -1; bool brQueried; DateTime brSentAt = DateTime.MinValue, wmiAt = DateTime.MinValue; double? chargeEta; int modeShown = -2;
        static readonly object[][] ModeDefs = { new object[] { 0, "Verimli", "En iyi güç verimliliği" }, new object[] { 1, "Dengeli", "Dengeli" }, new object[] { 2, "Performans", "En iyi performans" } };

        public BatteryPanel()
        {
            Init(Xaml);
            pctT = El<TextBlock>("BtPct"); glyph = El<TextBlock>("BtGlyph"); state = El<TextBlock>("BtState"); timeT = El<TextBlock>("BtTime");
            saver = El<TextBlock>("BtSaver"); note = El<TextBlock>("BtModeNote"); brPct = El<TextBlock>("BtBrPct");
            icon = El<Border>("BtIcon"); fillB = El<Border>("BtFill"); sfill = El<Border>("BtSFill"); barG = El<Grid>("BtBar"); slider = El<Grid>("BtSlider");
            modes = El<UniformGrid>("BtModes"); bright = El<StackPanel>("BtBright"); thumb = El<Ellipse>("BtThumb");
            saver.Foreground = Ui.Brush(Ui.AccentText());
            slider.MouseLeftButtonDown += (s, e) => { dragging = true; slider.CaptureMouse(); SetFromX(e.GetPosition(slider).X, true); e.Handled = true; };
            slider.MouseMove += (s, e) => { if (dragging) SetFromX(e.GetPosition(slider).X, false); };
            slider.MouseLeftButtonUp += (s, e) => { dragging = false; slider.ReleaseMouseCapture(); SetFromX(e.GetPosition(slider).X, true); };
            slider.MouseWheel += (s, e) => { int v = Math.Max(0, Math.Min(100, brValue + (e.Delta > 0 ? 5 : -5))); brValue = v; SetBrightVisual(v); SendBrightness(v, true); };
            slider.SizeChanged += delegate { if (brValue >= 0) SetBrightVisual(brValue); };
            barG.SizeChanged += delegate { RenderStatus(); };
            var st = El<Border>("BtSettings"); var qk = El<Border>("BtQuick"); Hover(st); Hover(qk);
            st.MouseLeftButtonUp += delegate { Win.Hide(); Open("ms-settings:batterysaver"); };
            qk.MouseLeftButtonUp += delegate { Win.Hide(); KNative.Combo(new byte[] { 0x5B, 0x41 }); };
        }

        static string Duration(double sec)
        {
            int m = (int)Math.Round(sec / 60);
            if (m < 1) return "1 dakikadan az";
            int h = m / 60; m %= 60;
            return h > 0 && m > 0 ? h + " sa " + m + " dk" : h > 0 ? h + " sa" : m + " dk";
        }

        static ManagementObject First(string cls)
        {
            using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM " + cls))
                foreach (ManagementObject o in s.Get()) return o;
            return null;
        }

        // sarj olurken tam dolma suresi (WMI, 5 sn'de bir)
        void UpdateChargeEta()
        {
            if ((DateTime.Now - wmiAt).TotalSeconds < 5) return;
            wmiAt = DateTime.Now; chargeEta = null;
            try
            {
                var bs = First("BatteryStatus"); var fc = First("BatteryFullChargedCapacity");
                if (bs == null || fc == null) return;
                bool charging = (bool)bs["Charging"]; double rate = Convert.ToDouble(bs["ChargeRate"]), rem = Convert.ToDouble(bs["RemainingCapacity"]), full = Convert.ToDouble(fc["FullChargedCapacity"]);
                if (charging && rate > 0 && full > rem) chargeEta = (full - rem) / rate * 3600;
            }
            catch { }
        }

        void RenderModes()
        {
            modes.Children.Clear();
            int cur = KPower.Mode(); modeShown = cur;
            foreach (var d in ModeDefs)
            {
                int i = (int)d[0]; bool on = cur == i;
                var b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(0, 5, 0, 5), Cursor = Cursors.Hand, ToolTip = d[2], Background = on ? Ui.Brush(Ui.Accent) : Ui.TBrush("#00FFFFFF") };
                var t = on ? new TextBlock { Text = (string)d[1], FontSize = 12, Foreground = Ui.Brush("#FF111111"), FontWeight = FontWeights.SemiBold } : Text((string)d[1], 12);
                t.HorizontalAlignment = HorizontalAlignment.Center; b.Child = t;
                if (!on) Hover(b);
                b.MouseLeftButtonUp += delegate
                {
                    bool ok = KPower.SetMode(i);
                    if (!ok || KPower.Mode() != i) { note.Text = "Güç modu değiştirilemedi. Windows bunu yalnızca \"Dengeli\" güç planında izin veriyor."; note.Visibility = Visibility.Visible; }
                    else note.Visibility = Visibility.Collapsed;
                    RenderModes();
                };
                modes.Children.Add(b);
            }
        }

        void RenderStatus()
        {
            var ps = System.Windows.Forms.SystemInformation.PowerStatus;
            bool noBat = ((int)ps.BatteryChargeStatus & 128) != 0 || ps.BatteryLifePercent > 1;
            bool online = ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            if (noBat)
            {
                pctT.Text = ""; glyph.Text = char.ConvertFromUtf32(0xE83E); state.Text = "Pil yok"; timeT.Text = "Güç kaynağına bağlı";
                barG.Visibility = Visibility.Collapsed;
            }
            else
            {
                int pct = (int)Math.Round(ps.BatteryLifePercent * 100); int lvl = Math.Min(10, pct / 10);
                bool charging = online && ((int)ps.BatteryChargeStatus & 8) != 0;
                pctT.Text = Lang.Pct(pct);
                glyph.Text = char.ConvertFromUtf32(online ? 0xEBAB + lvl : 0xEBA0 + lvl);
                if (online && pct >= 100) { state.Text = "Tam dolu"; timeT.Text = "Güç kaynağına bağlı"; }
                else if (online)
                {
                    state.Text = charging || pct < 100 ? "Şarj oluyor" : "Güç kaynağına bağlı";
                    UpdateChargeEta();
                    timeT.Text = chargeEta.HasValue ? "Tam dolmasına yaklaşık " + Duration(chargeEta.Value) : "Güç kaynağına bağlı";
                }
                else
                {
                    state.Text = "Pil gücüyle";
                    timeT.Text = ps.BatteryLifeRemaining > 0 ? "Yaklaşık " + Duration(ps.BatteryLifeRemaining) + " kaldı" : "Kalan süre hesaplanıyor…";
                }
                barG.Visibility = Visibility.Visible;
                double w = barG.ActualWidth;
                if (w > 0) fillB.Width = Math.Max(8, w * pct / 100.0);
                fillB.Background = online ? Ui.Brush("#FF34C759") : pct <= 20 ? Ui.Brush("#FFFF453A") : Ui.Brush(Ui.Accent);
            }
            icon.Background = online && !noBat ? Ui.Brush("#4034C759") : Ui.TBrush("#26FFFFFF");
            saver.Visibility = KPower.Saver() ? Visibility.Visible : Visibility.Collapsed;
        }

        // parlaklik (yalnizca dahili ekranda, WMI ile)
        int GetBrightness()
        {
            try
            {
                var b = First("WmiMonitorBrightness"); if (b == null) return -1;
                if (brM == null) brM = First("WmiMonitorBrightnessMethods");
                return Convert.ToInt32(b["CurrentBrightness"]);
            }
            catch { return -1; }
        }
        void SetBrightVisual(int v)
        {
            double w = slider.ActualWidth;
            if (w > 0) { double f = Math.Max(0, Math.Min(1, v / 100.0)); sfill.Width = Math.Max(6, f * w); thumb.Margin = new Thickness(f * (w - 18), 0, 0, 0); }
            brPct.Text = Lang.Pct(v);
        }
        void SendBrightness(int v, bool force)
        {
            if (brM == null) return;
            if (!force && (DateTime.Now - brSentAt).TotalMilliseconds < 90) return;
            brSentAt = DateTime.Now;
            try { brM.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)v }); }
            catch (Exception ex) { Log.Write("Parlaklik ayarlanamadi: " + ex.Message); }
        }
        void SetFromX(double x, bool force)
        {
            double w = slider.ActualWidth; if (w <= 18) return;
            int v = (int)Math.Round(Math.Max(0, Math.Min(1, (x - 9) / (w - 18))) * 100);
            brValue = v; SetBrightVisual(v); SendBrightness(v, force);
        }

        protected override void Prepare()
        {
            note.Visibility = Visibility.Collapsed;
            // yavas WMI sorgulari yalnizca ilk acilista beklenir; sonrakilerde son degerlerle hemen acilir
            if (!brQueried) { brQueried = true; wmiAt = DateTime.MinValue; brValue = GetBrightness(); }
            RenderStatus(); RenderModes();
            bright.Visibility = brValue >= 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        protected override void AfterShow()
        {
            if (brValue >= 0) SetBrightVisual(brValue);
            AfterAnim(() =>
            {
                wmiAt = DateTime.MinValue; RenderStatus();
                brValue = GetBrightness();
                bright.Visibility = brValue >= 0 ? Visibility.Visible : Visibility.Collapsed;
                if (brValue >= 0) SetBrightVisual(brValue);
            });
        }
        public override void Tick()
        {
            if (!Win.IsVisible || dragging) return;
            RenderStatus();
            if (KPower.Mode() != modeShown) RenderModes();
            if (bright.Visibility == Visibility.Visible && (DateTime.Now - brSentAt).TotalSeconds > 2)
            {
                int v = GetBrightness(); if (v >= 0 && v != brValue) { brValue = v; SetBrightVisual(v); }
            }
        }
    }

    // ===================================================================== WI-FI
    public class WifiPanel : MenuPanel
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Wi-Fi' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ResizeMode='NoResize' Width='340' SizeToContent='Height'
        FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='13' Foreground='White' UseLayoutRounding='True'>
  <Border Margin='10' CornerRadius='12' Background='#F51C1C20'>
    <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='2' Direction='270' Opacity='0.22' Color='Black'/></Border.Effect>
    <StackPanel Margin='12,10,12,8'>
      <Grid Margin='4,0,2,6'>
        <TextBlock Text='Wi-Fi' FontSize='14' FontWeight='Bold' VerticalAlignment='Center'/>
        <StackPanel Orientation='Horizontal' HorizontalAlignment='Right' VerticalAlignment='Center'>
          <TextBlock x:Name='WfRefresh' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' Text='&#xE72C;' FontSize='12' Foreground='#99FFFFFF'
                     Cursor='Hand' Background='Transparent' Padding='6' Margin='0,0,6,0' VerticalAlignment='Center' ToolTip='Yeniden tara'/>
          <Border x:Name='WfToggle' Width='38' Height='21' CornerRadius='10.5' Cursor='Hand' VerticalAlignment='Center' ToolTip=""Wi-Fi'yi aç/kapat"">
            <Ellipse x:Name='WfKnob' Width='15' Height='15' Fill='White' Margin='3,0'/>
          </Border>
        </StackPanel>
      </Grid>
      <TextBlock x:Name='WfStatus' Margin='4,0,4,6' FontSize='12' Foreground='#AAFFFFFF' TextWrapping='Wrap' Visibility='Collapsed'/>
      <StackPanel x:Name='WfBody'>
        <StackPanel x:Name='WfConnected'/>
        <TextBlock x:Name='WfKnownHead' Text='Bilinen Ağlar' FontSize='11.5' FontWeight='SemiBold' Foreground='#88FFFFFF' Margin='4,8,0,3'/>
        <StackPanel x:Name='WfKnown'/>
        <TextBlock x:Name='WfOtherHead' Text='Diğer Ağlar' FontSize='11.5' FontWeight='SemiBold' Foreground='#88FFFFFF' Margin='4,8,0,3'/>
        <ScrollViewer MaxHeight='300' VerticalScrollBarVisibility='Auto'>
          <StackPanel x:Name='WfOther'/>
        </ScrollViewer>
      </StackPanel>
      <Border Height='1' Background='#22FFFFFF' Margin='2,8,2,4'/>
      <Border x:Name='WfSettings' Padding='6,6' CornerRadius='6' Background='#00FFFFFF' Cursor='Hand'>
        <TextBlock Text='Wi-Fi Ayarları…' FontSize='13'/>
      </Border>
    </StackPanel>
  </Border>
</Window>";

        class Net { public string Ssid, Profile; public int Signal, Auth, Cipher; public bool Secure, Connected, HasProfile; }

        Border toggle; Ellipse knob; TextBlock status, knownHead, otherHead; StackPanel body, connected, known, other;
        List<Net> nets = new List<Net>();
        string expanded; string pendingSsid; DateTime pendingUntil; DateTime rescanAt = DateTime.MinValue; DateTime? renderAt;
        PasswordBox passBox; bool rendered;

        public WifiPanel()
        {
            Init(Xaml);
            toggle = El<Border>("WfToggle"); knob = El<Ellipse>("WfKnob"); status = El<TextBlock>("WfStatus");
            knownHead = El<TextBlock>("WfKnownHead"); otherHead = El<TextBlock>("WfOtherHead");
            body = El<StackPanel>("WfBody"); connected = El<StackPanel>("WfConnected"); known = El<StackPanel>("WfKnown"); other = El<StackPanel>("WfOther");
            El<TextBlock>("WfRefresh").MouseLeftButtonUp += delegate { KWlan.Scan(); SetStatus("Ağ aranıyor…", null, null); renderAt = DateTime.Now.AddSeconds(3); rescanAt = DateTime.Now.AddSeconds(10); };
            toggle.MouseLeftButtonUp += delegate
            {
                bool on = KWlan.Radio() != 2;
                int rc = KWlan.SetRadio(!on);
                if (rc != 0) SetStatus("Wi-Fi buradan açılıp kapatılamadı.", "Windows ayarlarını aç", "ms-settings:network-wifi");
                else
                {
                    System.Threading.Thread.Sleep(400);
                    if (!on) { KWlan.Scan(); renderAt = DateTime.Now.AddSeconds(3); }
                    Render();
                }
            };
            var st = El<Border>("WfSettings"); Hover(st);
            st.MouseLeftButtonUp += delegate { Win.Hide(); Open("ms-settings:network-wifi"); };
            Win.SourceInitialized += delegate { if (!Ui.Light) KNative.DarkTitle(new WindowInteropHelper(Win).Handle); };
        }

        static int SignalGlyph(int s) { return s >= 75 ? 0xE701 : s >= 50 ? 0xE874 : s >= 25 ? 0xE873 : 0xE872; }

        List<Net> GetList()
        {
            var groups = new Dictionary<string, Net>();
            foreach (var n in KWlan.Networks())
            {
                if (string.IsNullOrEmpty(n.Ssid)) continue;
                Net g;
                if (!groups.TryGetValue(n.Ssid, out g)) { g = new Net { Ssid = n.Ssid, Profile = "", Secure = n.Secure, Auth = n.Auth, Cipher = n.Cipher }; groups[n.Ssid] = g; }
                if (n.Signal > g.Signal) g.Signal = n.Signal;
                if (n.Connected) { g.Connected = true; if (!string.IsNullOrEmpty(n.Profile)) g.Profile = n.Profile; }
                if (n.HasProfile) { g.HasProfile = true; if (string.IsNullOrEmpty(g.Profile)) g.Profile = n.Profile; }
            }
            return groups.Values.OrderByDescending(g => g.Signal).ThenBy(g => g.Ssid).ToList();
        }

        void SetStatus(string text, string linkText, string linkUri)
        {
            status.Inlines.Clear();
            if (string.IsNullOrEmpty(text)) { status.Visibility = Visibility.Collapsed; return; }
            status.Inlines.Add(new Run(text));
            if (linkText != null)
            {
                var h = new Hyperlink(new Run(" " + linkText)) { Foreground = Ui.Brush(Ui.AccentText()) };
                h.Click += delegate { Open(linkUri); Win.Hide(); };
                status.Inlines.Add(h);
            }
            status.Visibility = Visibility.Visible;
        }
        string StatusText() { return new TextRange(status.ContentStart, status.ContentEnd).Text; }

        Border Row(Net n)
        {
            var row = new Border { Padding = new Thickness(5, 4, 6, 4), CornerRadius = new CornerRadius(7), Background = Ui.TBrush("#00FFFFFF"), Cursor = Cursors.Hand };
            Hover(row);
            string ssid = n.Ssid;
            row.MouseLeftButtonUp += (s, e) => { Invoke(ssid); e.Handled = true; };
            var sp = new StackPanel(); row.Child = sp;
            var g = Cols("Auto", "*", "Auto");
            var ic = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = n.Connected ? Ui.Brush(Ui.Accent) : Ui.TBrush("#26FFFFFF") };
            ic.Child = n.Connected ? Ui.Glyph(SignalGlyph(n.Signal), 13, "#FF111111") : Glyph(SignalGlyph(n.Signal), 13);
            g.Children.Add(ic);
            var txt = new StackPanel { Margin = new Thickness(10, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(txt, 1);
            var nm = Text(n.Ssid, 13); nm.TextTrimming = TextTrimming.CharacterEllipsis; txt.Children.Add(nm);
            if (n.Connected) txt.Children.Add(Text("Bağlı", 11, "#99FFFFFF"));
            else if (pendingSsid == n.Ssid) txt.Children.Add(new TextBlock { Text = "Bağlanıyor…", FontSize = 11, Foreground = Ui.Brush(Ui.AccentText()) });
            g.Children.Add(txt);
            if (n.Secure) { var lk = Glyph(0xE72E, 11, "#77FFFFFF"); Grid.SetColumn(lk, 2); g.Children.Add(lk); }
            sp.Children.Add(g);
            // acilir kisim: bagli ag icin "Baglantiyi kes", sifreli yeni ag icin sifre kutusu
            if (expanded == n.Ssid)
            {
                var ex = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(36, 8, 0, 2) };
                if (n.Connected) ex.Children.Add(Button("Bağlantıyı kes", false, () => { KWlan.Disconnect(); expanded = null; SetStatus("", null, null); rescanAt = DateTime.Now.AddSeconds(1.5); Render(); }));
                else
                {
                    var pb = new PasswordBox { Width = 160, Height = 26, Padding = new Thickness(6, 3, 6, 3), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Ağ şifresi",
                        Background = Ui.TBrush("#FF2A2A30"), Foreground = Ui.TBrush("#FFFFFFFF"), BorderBrush = Ui.TBrush("#44FFFFFF"), CaretBrush = Ui.TBrush("#FFFFFFFF") };
                    pb.KeyDown += (s, e) => { if (e.Key == Key.Return) { ConnectNew(ssid, pb.Password); e.Handled = true; } };
                    passBox = pb;
                    ex.Children.Add(pb);
                    var b = Button("Bağlan", true, () => ConnectNew(ssid, pb.Password)); b.Margin = new Thickness(8, 0, 0, 0);
                    ex.Children.Add(b);
                }
                sp.Children.Add(ex);
            }
            return row;
        }

        Border Button(string text, bool primary, Action act)
        {
            var b = new Border { Padding = new Thickness(12, 4, 12, 4), CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, Background = primary ? Ui.Brush(Ui.Accent) : Ui.TBrush("#33FFFFFF") };
            b.Child = primary ? new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("#FF111111") } : Text(text, 12, "#FFFFFFFF", FontWeights.SemiBold);
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; act(); };
            return b;
        }

        void Invoke(string ssid)
        {
            var n = nets.FirstOrDefault(x => x.Ssid == ssid); if (n == null) return;
            SetStatus("", null, null);
            if (n.Connected) { expanded = expanded == ssid ? null : ssid; Render(); return; }
            if (n.HasProfile && !string.IsNullOrEmpty(n.Profile)) { Connect(ssid, n.Profile); return; }
            if (!n.Secure) { ConnectNew(ssid, ""); return; }
            expanded = expanded == ssid ? null : ssid;
            Render();
            if (expanded != null && passBox != null) passBox.Focus();
        }

        void Connect(string ssid, string profile)
        {
            int rc = KWlan.Connect(profile);
            if (rc != 0) { SetStatus("Bağlanılamadı (" + rc + ").", null, null); return; }
            expanded = null; pendingSsid = ssid; pendingUntil = DateTime.Now.AddSeconds(15);
            Render();
        }

        // daha once baglanilmamis ag: profil olustur, sonra baglan
        void ConnectNew(string ssid, string pass)
        {
            var n = nets.FirstOrDefault(x => x.Ssid == ssid); if (n == null) return;
            string auth = null, enc = "AES";
            switch (n.Auth)
            {
                case 1: auth = "open"; enc = "none"; break;
                case 4: auth = "WPAPSK"; enc = n.Cipher == 2 ? "TKIP" : "AES"; break;
                case 7: auth = "WPA2PSK"; enc = n.Cipher == 2 ? "TKIP" : "AES"; break;
                case 9: auth = "WPA3SAE"; enc = "AES"; break;
            }
            if (auth == null || (n.Secure && auth == "open")) { SetStatus("Bu ağ türü burada desteklenmiyor.", "Windows ile bağlan", "ms-availablenetworks:"); return; }
            if (auth != "open" && (pass ?? "").Length < 8) { SetStatus("Şifre en az 8 karakter olmalı.", null, null); return; }
            // sifresiz (acik) aglar otomatik baglanmaz: ayni adla kurulmus sahte bir aga ileride kendiliginden baglanilmasin
            string cmode = auth == "open" ? "manual" : "auto";
            string esc = SecurityElement.Escape(ssid);
            string hex = string.Concat(Encoding.UTF8.GetBytes(ssid).Select(b => b.ToString("X2")));
            string key = auth == "open" ? "" : "<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>" + SecurityElement.Escape(pass) + "</keyMaterial></sharedKey>";
            string xml = "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>" + esc + "</name><SSIDConfig><SSID><hex>" + hex + "</hex><name>" + esc +
                "</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>" + cmode + "</connectionMode><MSM><security><authEncryption><authentication>" + auth +
                "</authentication><encryption>" + enc + "</encryption><useOneX>false</useOneX></authEncryption>" + key + "</security></MSM></WLANProfile>";
            int rc = KWlan.SetProfile(xml);
            if (rc != 0) { SetStatus("Ağ profili oluşturulamadı (" + rc + ").", null, null); return; }
            Connect(ssid, ssid);
        }

        void Render()
        {
            bool on = KWlan.Radio() != 2;
            toggle.Background = on ? Ui.Brush(Ui.Accent) : Ui.TBrush("#44FFFFFF");
            Ui.SetKnob(toggle, knob, on);
            connected.Children.Clear(); known.Children.Clear(); other.Children.Clear();
            passBox = null;
            if (!KWlan.HasAdapter()) { body.Visibility = Visibility.Collapsed; SetStatus("Wi-Fi bağdaştırıcısı bulunamadı.", null, null); return; }
            if (!on) { body.Visibility = Visibility.Collapsed; SetStatus("Wi-Fi kapalı.", null, null); return; }
            var list = GetList();
            if (KWlan.LastCode == 5)
            {
                body.Visibility = Visibility.Collapsed;
                SetStatus("Yakındaki ağları görmek için Windows konum izni açık olmalı.", "Konum ayarlarını aç", "ms-settings:privacy-location"); return;
            }
            nets = list;
            body.Visibility = Visibility.Visible;
            var kn = list.Where(n => !n.Connected && n.HasProfile).ToList(); var ot = list.Where(n => !n.Connected && !n.HasProfile).ToList();
            foreach (var n in list.Where(n => n.Connected)) connected.Children.Add(Row(n));
            foreach (var n in kn) known.Children.Add(Row(n));
            foreach (var n in ot) other.Children.Add(Row(n));
            knownHead.Visibility = kn.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            otherHead.Visibility = ot.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (list.Count == 0) SetStatus("Ağ aranıyor…", null, null);
            else if (StatusText() == "Ağ aranıyor…") SetStatus("", null, null);
        }

        protected override void Prepare()
        {
            expanded = null; SetStatus("", null, null);
            KWlan.Scan(); rescanAt = DateTime.Now.AddSeconds(10); renderAt = DateTime.Now.AddSeconds(2.5);
            // ilk acilista liste hemen; sonrakilerde onceki liste ile acilir, guncel liste panel gorundukten sonra cizilir
            if (!rendered) { Render(); rendered = true; }
            else AfterAnim(Render);
        }

        public override void Tick()
        {
            if (!Win.IsVisible) return;
            var now = DateTime.Now;
            if (pendingSsid != null)
            {
                if (GetList().Any(n => n.Connected && n.Ssid == pendingSsid)) { pendingSsid = null; SetStatus("", null, null); Render(); return; }
                if (now > pendingUntil) { string s = pendingSsid; pendingSsid = null; Render(); SetStatus("“" + s + "” ağına bağlanılamadı. Şifreyi kontrol edip tekrar dene.", null, null); return; }
            }
            if (now >= rescanAt) { KWlan.Scan(); rescanAt = now.AddSeconds(10); renderAt = now.AddSeconds(3); }
            if (renderAt.HasValue && now >= renderAt.Value && !(expanded != null && passBox != null)) { renderAt = null; Render(); }
        }
    }

    // ===================================================================== SISTEM TEPSISI
    // Windows'un "gizli simgeler" panelini ekran disinda acar, simgeleri (UI Automation + PrintWindow) okur ve Kovan'in kendi
    // panelinde gosterir. Tiklamalar ekran disindaki Windows paneline iletilir. Kovan paneli etkinlesmez (Windows paneli acik kalsin).
    public class TrayPanel : MenuPanel
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Tepsi' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ShowActivated='False' ResizeMode='NoResize' SizeToContent='WidthAndHeight'
        FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='13' Foreground='White' UseLayoutRounding='True'>
  <Border Margin='10' CornerRadius='12' Background='#F51C1C20'>
    <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='2' Direction='270' Opacity='0.22' Color='Black'/></Border.Effect>
    <StackPanel Margin='12,10,12,10'>
      <Grid Margin='2,0,2,8'><TextBlock Text='Sistem Tepsisi' FontSize='14' FontWeight='Bold' VerticalAlignment='Center'/></Grid>
      <WrapPanel x:Name='TrGrid' Width='276'/>
    </StackPanel>
  </Border>
</Window>";
        const string OverflowCls = "TopLevelWindowForOverflowXamlIsland";

        class Item { public string Name; public AutomationElement El; public BitmapSource Img; public bool Promoted; }
        WrapPanel grid; List<Item> items = new List<Item>(); List<AutomationElement> promoted = new List<AutomationElement>();
        IntPtr overflow, alphaHwnd; DateTime? buildAt, parkAt; int retry; double dpi;
        readonly DispatcherTimer buildTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        public Action Fallback;   // Windows'un panelini dogrudan ac (simgeler okunamazsa)

        public TrayPanel()
        {
            Win = (Window)Ui.ReadXaml(Xaml);
            var bd = (Border)Win.Content; bd.Background = Dock.PanelBrush(); bd.BorderBrush = Dock.PanelBorder(); bd.BorderThickness = new Thickness(1);
            grid = El<WrapPanel>("TrGrid");
            Win.SourceInitialized += delegate { KNative.MakeTool(new WindowInteropHelper(Win).Handle, true); };
            dpi = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth;
            buildTimer.Tick += delegate { buildTimer.Stop(); if (buildAt.HasValue) { buildAt = null; Build(); } };
            ResetAlpha();
        }

        static IntPtr TrayBridge() { return KNative.ChildOf(KNative.FindTop("Shell_TrayWnd"), "Windows.UI.Composition.DesktopWindowContentBridge"); }
        static readonly PropertyCondition BtnCond = new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.NormalButton");

        AutomationElement Chevron()
        {
            IntPtr br = TrayBridge(); if (br == IntPtr.Zero) return null;
            var btns = AutomationElement.FromHandle(br).FindAll(TreeScope.Descendants, BtnCond).Cast<AutomationElement>().ToList();
            var chev = btns.FirstOrDefault(b => Regex.IsMatch(b.Current.Name ?? "", "Hidden|Gizli"));
            promoted = btns.Where(b => b != chev).ToList();   // gorev cubugunda sabit duran tepsi simgeleri
            return chev;
        }

        public override void Toggle()
        {
            if (Win.IsVisible) { Close(); return; }
            try
            {
                var chev = Chevron();
                if (chev == null) { if (Fallback != null) Fallback(); return; }
                // Windows'un tepsi penceresi zaten aciksa ok'a basmak onu kapatir: oldugu gibi kullan
                IntPtr o = KNative.FindTop(OverflowCls);
                if (KNative.Visible(o)) KNative.MoveTo(o, -6000, -6000);
                else
                {
                    ((InvokePattern)chev.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    o = KNative.WaitWindow(OverflowCls, 1500, -6000, -6000);
                }
                if (items.Count > 0) Render();   // onceki simgelerle hemen ac; guncel liste Windows paneli okununca gelir
                if (o == IntPtr.Zero) { Log.Write("Tepsi paneli acilmadi"); return; }
                overflow = o;
                buildAt = DateTime.Now.AddMilliseconds(120);
                buildTimer.Stop(); buildTimer.Start();
            }
            catch (Exception ex) { Log.Write("Tepsi: " + ex.Message); }
        }

        public void Close()
        {
            Win.Hide(); buildAt = null;
            if (KNative.Visible(KNative.FindTop(OverflowCls))) KNative.Key(0x1B);   // Windows panelini Esc ile kapat
        }

        // gorev cubugundaki sabit simgeler icin kayit defterindeki IconSnapshot (PNG)
        static BitmapSource Snapshot(string name)
        {
            try
            {
                string n = name.ToLowerInvariant();
                using (var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                {
                    if (root == null) return null;
                    foreach (var sk in root.GetSubKeyNames())
                        using (var k = root.OpenSubKey(sk))
                        {
                            var snap = k.GetValue("IconSnapshot") as byte[]; if (snap == null) continue;
                            string tip = Convert.ToString(k.GetValue("InitialTooltip") ?? "").ToLowerInvariant();
                            string exe = Regex.Replace(System.IO.Path.GetFileNameWithoutExtension(Convert.ToString(k.GetValue("ExecutablePath") ?? "")).ToLowerInvariant(), @"\.root$", "");
                            if ((tip != "" && (n.StartsWith(tip) || tip.StartsWith(n))) || (exe.Length > 2 && n.Replace(" ", "").Contains(exe.Replace(" ", ""))))
                            {
                                var img = new BitmapImage(); img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.StreamSource = new MemoryStream(snap); img.EndInit(); img.Freeze();
                                return img;
                            }
                        }
                }
            }
            catch { }
            return null;
        }

        void Build()
        {
            IntPtr o = overflow;
            if (!KNative.Visible(o) || KNative.FindTop(OverflowCls) != o)
            {
                // Windows paneli hemen kapandi (ac/kapa durumu karisti): bir kez daha dene
                if (retry < 1) { retry++; Toggle(); } else { retry = 0; Log.Write("Tepsi paneli acik kalmadi"); }
                return;
            }
            retry = 0;
            var list = new List<Item>();
            try
            {
                IntPtr ob = KNative.ChildOf(o, "Windows.UI.Composition.DesktopWindowContentBridge"); if (ob == IntPtr.Zero) ob = o;
                var els = AutomationElement.FromHandle(ob).FindAll(TreeScope.Descendants, BtnCond);
                int[] r = KNative.Rect(o); int w = r[2] - r[0], h = r[3] - r[1];
                using (var bmp = new System.Drawing.Bitmap(w, h))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp)) { IntPtr hdc = g.GetHdc(); KNative.PrintWindow(o, hdc, 2); g.ReleaseHdc(hdc); }
                    foreach (AutomationElement el in els)
                    {
                        Rect b = el.Current.BoundingRectangle;
                        int x = (int)(b.X - r[0]), y = (int)(b.Y - r[1]), bw = (int)b.Width, bh = (int)b.Height;
                        // odak cercevesi / alt cizgi dugmenin kenarlarinda: kenarlardan iceriden kes
                        int ins = (int)Math.Max(4, Math.Round(Math.Min(bw, bh) * 0.16));
                        if (bw > 2 * ins + 8 && bh > 2 * ins + 8) { x += ins; y += ins; bw -= 2 * ins; bh -= 2 * ins; }
                        BitmapSource src = null;
                        if (bw > 4 && x >= 0 && y >= 0 && x + bw <= w && y + bh <= h)
                        {
                            var bd = bmp.LockBits(new System.Drawing.Rectangle(x, y, bw, bh), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            var px = new byte[bd.Stride * bh]; System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, px, 0, px.Length); int st = bd.Stride;
                            bmp.UnlockBits(bd);
                            KShellIcon.KeyOutBg(px, bw, bh, st);   // Windows panelinin zeminini saydam yap
                            src = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Bgra32, null, px, st); src.Freeze();
                        }
                        list.Add(new Item { Name = (el.Current.Name ?? "").Trim(), El = el, Img = src });
                    }
                }
                foreach (var el in promoted) { string nm = (el.Current.Name ?? "").Trim(); list.Add(new Item { Name = nm, El = el, Img = Snapshot(nm), Promoted = true }); }
            }
            catch (Exception ex) { Log.Write("Tepsi okunamadi: " + ex.Message); }
            if (list.Count == 0) { Close(); if (Fallback != null) Fallback(); return; }
            items = list;
            Render();
        }

        void Render()
        {
            grid.Children.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var t = new Border { Width = 40, Height = 40, Margin = new Thickness(3), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand, ClipToBounds = true, Background = Ui.TBrush("#00FFFFFF"), ToolTip = it.Name };
                if (it.Img != null)
                {
                    var im = new Image { Source = it.Img, Stretch = Stretch.Uniform };
                    if (it.Promoted) { im.Width = 18; im.Height = 18; }
                    else { im.Width = Math.Min(40, it.Img.PixelWidth / dpi); im.Height = Math.Min(40, it.Img.PixelHeight / dpi); }   // ekrandaki gercek boyutunda
                    RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); t.Child = im;
                }
                else { var tx = Text(it.Name.Length > 0 ? it.Name.Substring(0, 1).ToUpper() : "?", 15, "#FFFFFFFF", FontWeights.SemiBold); tx.HorizontalAlignment = HorizontalAlignment.Center; t.Child = tx; }
                Hover(t, "#1FFFFFFF");
                int idx = i;
                t.MouseLeftButtonUp += (s, e) => { e.Handled = true; InvokeItem(idx, false); };
                t.MouseRightButtonUp += (s, e) => { e.Handled = true; InvokeItem(idx, true); };
                grid.Children.Add(t);
            }
            bool was = Win.IsVisible && Win.Left > -5000;   // yeniden cizimde animasyon yok
            Win.Left = -10000; Win.Top = -10000;
            Win.Show(); Win.UpdateLayout();
            Place();
            Glass();
            if (!was) Ui.OpenAnim(Win.Content as UIElement, openFrom);
        }

        // Windows paneli (bir simgeye tiklandiktan sonra) kendiliginden kapandiysa: ekran disinda yeniden ac, ogeleri tazele
        bool Reopen()
        {
            IntPtr o = KNative.FindTop(OverflowCls);
            if (KNative.Visible(o)) { overflow = o; return true; }
            var chev = Chevron(); if (chev == null) return false;
            ((InvokePattern)chev.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            o = KNative.WaitWindow(OverflowCls, 1500, -6000, -6000);
            if (o == IntPtr.Zero) return false;
            overflow = o;
            System.Threading.Thread.Sleep(200);   // Windows paneli cizilsin
            IntPtr ob = KNative.ChildOf(o, "Windows.UI.Composition.DesktopWindowContentBridge"); if (ob == IntPtr.Zero) ob = o;
            var byName = new Dictionary<string, AutomationElement>();
            foreach (AutomationElement el in AutomationElement.FromHandle(ob).FindAll(TreeScope.Descendants, BtnCond)) byName[(el.Current.Name ?? "").Trim()] = el;
            foreach (var x in items) if (!x.Promoted && byName.ContainsKey(x.Name)) x.El = byName[x.Name];
            return true;
        }

        void InvokeItem(int i, bool right)
        {
            if (i >= items.Count) return;
            var it = items[i];
            try
            {
                if (!it.Promoted && !Reopen()) { Log.Write("Tepsi: Windows paneli yeniden acilamadi"); return; }
                if (!it.Promoted)
                {
                    // Windows panelini gorunmez yapip tiklanan simgeyi farenin altina getir: uygulamalar menulerini simgenin yerinde acar
                    IntPtr o = overflow;
                    KNative.SetAlpha(o, 0); alphaHwnd = o;
                    Rect b = it.El.Current.BoundingRectangle; int[] r = KNative.Rect(o);
                    var cur = System.Windows.Forms.Cursor.Position;
                    KNative.MoveTo(o, (int)(r[0] + cur.X - (b.X + b.Width / 2)), (int)(r[1] + cur.Y - (b.Y + b.Height / 2)));
                }
                if (right && !it.Promoted) { it.El.SetFocus(); KNative.Key(0x5D); }   // odak + "menu" tusu = sag tik
                else ((InvokePattern)it.El.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            }
            catch (Exception ex) { Log.Write("Tepsi tiklama (" + it.Name + "): " + ex.Message); }
            // gorunmez Windows paneli farenin altinda kalirsa sonraki tiklamalari yutar: menu acildiktan sonra ekran disina geri al
            parkAt = DateTime.Now.AddMilliseconds(600);
            if (!right)
            {
                // sol tik: uygulama acilir, tepsi paneli kapanir (sag tikta acilan menu icin panel acik kalir).
                // Panel kapaliyken hizli tik calismadigi icin park etme ve saydamligi geri alma burada zamanlanir.
                try { Win.Hide(); } catch { }
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
                t.Tick += delegate
                {
                    t.Stop(); parkAt = null;
                    try { if (KNative.Visible(overflow)) KNative.MoveTo(overflow, -6000, -6000); } catch { }
                    UpdateAlpha(true);
                };
                t.Start();
            }
        }

        // Windows ayni pencereyi kendi tepsi oku icin de kullanir: kapaninca saydamlik mutlaka geri alinir
        void UpdateAlpha(bool now)
        {
            if (alphaHwnd == IntPtr.Zero) return;
            if (now || !KNative.Visible(alphaHwnd)) { try { KNative.RestoreAlpha(alphaHwnd); } catch { } alphaHwnd = IntPtr.Zero; }
        }
        public void ResetAlpha() { try { KNative.RestoreAlpha(KNative.FindTop(OverflowCls)); } catch { } alphaHwnd = IntPtr.Zero; }

        // hizli tik: simgeye tiklamak paneli kapatmaz; yalnizca disariya tiklaninca (ya da tepsi okuyla) kapanir
        public override void FastTick()
        {
            UpdateAlpha(false);
            if (parkAt.HasValue && DateTime.Now >= parkAt.Value)
            {
                parkAt = null;
                if (KNative.Visible(overflow)) KNative.MoveTo(overflow, -6000, -6000);
            }
            if (Win.IsVisible && KNative.MouseDown())
            {
                var cp = System.Windows.Forms.Cursor.Position; double cx = cp.X / dpi, cy = cp.Y / dpi;
                bool inPanel = cx >= Win.Left && cx <= Win.Left + Win.ActualWidth && cy >= Win.Top && cy <= Win.Top + Win.ActualHeight;
                bool onBar = Anchor != null && Anchor.IsMouseOver;
                if (!inPanel && !onBar)
                {
                    Win.Hide(); buildAt = null; parkAt = null;
                    IntPtr o = KNative.FindTop(OverflowCls);
                    if (KNative.Visible(o) && KNative.GetForegroundWindow() == o) KNative.Key(0x1B);
                }
            }
        }
    }
}
