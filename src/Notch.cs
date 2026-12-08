// Notch: ekranin ustunde ortada siyah kapsul (ya da MacBook Pro centigi). Fare ustune gelince buyuyup acilir:
// medya, durum (islemci, bellek, disk, pil, ping, acik kalma), takvim + zamanlayici/kronometre ve raf (surukle-birak).
// Notch kapaliyken (ya da dock ekranin ustundeyken) ayni sayfalar menu cubugundaki simgelerin altinda panel olarak acilir.
// PowerShell surumundeki "NOTCH", "MEDYA", "DURUM", "TAKVIM + ZAMANLAYICI" ve "RAF" bolumlerinin C# karsiligi.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Kovan
{
    public partial class Notch
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Notch' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ShowActivated='False' ResizeMode='NoResize' Width='680' Height='270'
        FontFamily='Segoe UI Variable Text, Segoe UI' Foreground='White' UseLayoutRounding='True'>
  <StackPanel x:Name='Root' Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Top'>
    <Path x:Name='EarL' Data='M0,0 L8,0 L8,8 A8,8 0 0 0 0,0 Z' Fill='#FF000000' Width='8' Height='8' VerticalAlignment='Top' IsHitTestVisible='False'/>
    <Border x:Name='Island' VerticalAlignment='Top' Width='200' Height='28' Background='#FF000000' CornerRadius='0,0,10,10' AllowDrop='True' ClipToBounds='True'>
      <Grid>
        <Grid x:Name='Compact' Margin='9,0,9,0'>
          <StackPanel HorizontalAlignment='Center' VerticalAlignment='Center' Orientation='Horizontal'>
            <Ellipse x:Name='TimerDot' Width='6' Height='6' Fill='#F5B83D' Margin='0,0,6,0' Visibility='Collapsed'/>
            <TextBlock x:Name='CompactText' FontSize='12.5' FontWeight='SemiBold' Typography.NumeralAlignment='Tabular'/>
            <StackPanel x:Name='Bars' Orientation='Horizontal' VerticalAlignment='Center' Height='16' Visibility='Collapsed'>
              <Rectangle x:Name='Bar1' Width='3' Height='6' Margin='1,0' RadiusX='1.5' RadiusY='1.5' Fill='#F5B83D' VerticalAlignment='Center'/>
              <Rectangle x:Name='Bar2' Width='3' Height='10' Margin='1,0' RadiusX='1.5' RadiusY='1.5' Fill='#F5B83D' VerticalAlignment='Center'/>
              <Rectangle x:Name='Bar3' Width='3' Height='8' Margin='1,0' RadiusX='1.5' RadiusY='1.5' Fill='#F5B83D' VerticalAlignment='Center'/>
              <Rectangle x:Name='Bar4' Width='3' Height='5' Margin='1,0' RadiusX='1.5' RadiusY='1.5' Fill='#F5B83D' VerticalAlignment='Center'/>
            </StackPanel>
          </StackPanel>
        </Grid>

        <Grid x:Name='Expanded' Margin='20,8,20,14' Opacity='0' IsHitTestVisible='False'>
          <Grid.RowDefinitions><RowDefinition Height='30'/><RowDefinition Height='*'/></Grid.RowDefinitions>
          <StackPanel x:Name='Tabs' Orientation='Horizontal' VerticalAlignment='Center'/>
          <TextBlock x:Name='PanelTitle' FontSize='15' FontWeight='SemiBold' VerticalAlignment='Center' Visibility='Collapsed'/>
          <StackPanel Orientation='Horizontal' HorizontalAlignment='Right' VerticalAlignment='Center'>
            <TextBlock x:Name='HeadDate' Foreground='#99FFFFFF' FontSize='12' VerticalAlignment='Center' Margin='0,0,10,0'/>
            <TextBlock x:Name='HeadTime' FontSize='15' FontWeight='SemiBold' VerticalAlignment='Center'/>
          </StackPanel>
          <!-- ses (yalnizca medya sayfasinda): sekme simgeleriyle ayni hizada, en sagda yatay cubuk -->
          <StackPanel x:Name='MVolBox' Orientation='Horizontal' HorizontalAlignment='Right' VerticalAlignment='Center' Visibility='Collapsed'>
            <Border x:Name='MVolMute' Width='26' Height='26' CornerRadius='13' Background='#26FFFFFF' Cursor='Hand' VerticalAlignment='Center' ToolTip='Sesi kapat / aç'>
              <TextBlock x:Name='MVolGlyph' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='12' HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <Grid x:Name='MVolSlider' Width='150' Height='26' Margin='10,0,0,0' Background='Transparent' Cursor='Hand' VerticalAlignment='Center'>
              <Border Height='5' CornerRadius='2.5' Background='#33FFFFFF' VerticalAlignment='Center'/>
              <Border x:Name='MVolFill' Height='5' CornerRadius='2.5' Background='#F5B83D' HorizontalAlignment='Left' VerticalAlignment='Center'/>
              <Ellipse x:Name='MVolThumb' Width='14' Height='14' Fill='White' HorizontalAlignment='Left' VerticalAlignment='Center'>
                <Ellipse.Effect><DropShadowEffect BlurRadius='6' ShadowDepth='1' Opacity='0.45' Color='Black'/></Ellipse.Effect>
              </Ellipse>
            </Grid>
            <TextBlock x:Name='MVolPct' Width='36' Margin='6,0,0,0' FontSize='12' FontWeight='SemiBold' Foreground='#D9FFFFFF' TextAlignment='Right' VerticalAlignment='Center'/>
          </StackPanel>

          <Grid Grid.Row='1' Margin='0,8,0,0'>
            <Grid x:Name='PageMedia'>
              <Grid.ColumnDefinitions><ColumnDefinition Width='152'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
              <Border x:Name='Art' Width='140' Height='140' CornerRadius='18' Background='#1FFFFFFF' HorizontalAlignment='Left' VerticalAlignment='Center'>
                <TextBlock x:Name='ArtGlyph' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' Text='&#xE8D6;' FontSize='40' Foreground='#55FFFFFF' HorizontalAlignment='Center' VerticalAlignment='Center'/>
              </Border>
              <Grid x:Name='MRight' Grid.Column='1' Margin='10,0,0,0' Height='140' VerticalAlignment='Center'>
                <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
                <StackPanel x:Name='MSources' Orientation='Horizontal' Margin='0,0,0,7' Visibility='Collapsed'/>
                <TextBlock x:Name='MTitle' Grid.Row='1' FontSize='19' FontWeight='SemiBold' TextTrimming='CharacterEllipsis' Text='Şu an çalan bir şey yok'/>
                <TextBlock x:Name='MArtist' Grid.Row='2' FontSize='13' Foreground='#AAFFFFFF' TextTrimming='CharacterEllipsis' Margin='0,2,0,0' Text='Spotify, YouTube veya herhangi bir oynatıcıyı başlat'/>
                <!-- kapsul kontrol dugmeleri; yaninda kapsul icinde gecen sure (tiklayinca kalan sure) ve izleme cubugu -->
                <Grid Grid.Row='4' VerticalAlignment='Bottom'>
                  <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
                  <StackPanel x:Name='MControls' Orientation='Horizontal' VerticalAlignment='Center'/>
                  <Border x:Name='MProgCap' Grid.Column='1' Height='28' CornerRadius='14' Background='#1FFFFFFF' Padding='4,0,14,0' VerticalAlignment='Center'>
                    <Grid>
                      <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
                      <Border x:Name='MPosBtn' Height='22' MinWidth='46' CornerRadius='11' Padding='8,0' Background='#00FFFFFF' Cursor='Hand' VerticalAlignment='Center' ToolTip='Geçen / kalan süre'>
                        <TextBlock x:Name='MPos' FontSize='11.5' FontWeight='SemiBold' Typography.NumeralAlignment='Tabular' HorizontalAlignment='Center' VerticalAlignment='Center' Text='0:00'/>
                      </Border>
                      <Grid x:Name='MProg' Grid.Column='1' Height='20' Margin='6,0,0,0' Background='Transparent' Cursor='Hand' VerticalAlignment='Center'>
                        <Border Height='4' CornerRadius='2' Background='#33FFFFFF' VerticalAlignment='Center'/>
                        <Border x:Name='MProgFill' Height='4' CornerRadius='2' Background='#F5B83D' HorizontalAlignment='Left' VerticalAlignment='Center' Width='0'/>
                      </Grid>
                    </Grid>
                  </Border>
                </Grid>
              </Grid>
            </Grid>

            <Grid x:Name='PageStatus' Visibility='Collapsed'>
              <UniformGrid x:Name='StatusGrid' Rows='1'/>
            </Grid>

            <Grid x:Name='PageCal' Visibility='Collapsed'>
              <Grid.ColumnDefinitions><ColumnDefinition Width='250'/><ColumnDefinition Width='28'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
              <DockPanel x:Name='CalPart'>
                <Grid DockPanel.Dock='Top' Height='22'>
                  <TextBlock x:Name='CalTitle' FontWeight='SemiBold' FontSize='13' VerticalAlignment='Center'/>
                  <StackPanel Orientation='Horizontal' HorizontalAlignment='Right'>
                    <TextBlock x:Name='CalPrev' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' Text='&#xE76B;' FontSize='11' Padding='8,4' Cursor='Hand' Foreground='#CCFFFFFF' VerticalAlignment='Center' Background='Transparent'/>
                    <TextBlock x:Name='CalNext' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' Text='&#xE76C;' FontSize='11' Padding='8,4' Cursor='Hand' Foreground='#CCFFFFFF' VerticalAlignment='Center' Background='Transparent'/>
                  </StackPanel>
                </Grid>
                <UniformGrid x:Name='CalGrid' Columns='7'/>
              </DockPanel>
              <Border x:Name='CalSep' Grid.Column='1' Width='1' Background='#22FFFFFF' HorizontalAlignment='Center'/>
              <Grid Grid.Column='2'>
                <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='*'/></Grid.RowDefinitions>
                <StackPanel x:Name='ModeBar' Orientation='Horizontal'/>
                <!-- sure + yukari/asagi oklari + duzenle dugmesi; duzenlerken kutu surenin yerini ve boyunu aynen alir (satir yuksekligi degismez) -->
                <Grid Grid.Row='1' HorizontalAlignment='Left' Margin='0,2,0,0'>
                  <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
                  <TextBlock x:Name='TimerText' FontSize='40' FontWeight='SemiBold' Text='05:00' Typography.NumeralAlignment='Tabular' FontFamily='Segoe UI Variable Display, Segoe UI' Background='Transparent' Cursor='IBeam'/>
                  <TextBox x:Name='TimerEdit' FontSize='40' FontWeight='SemiBold' Padding='0' Typography.NumeralAlignment='Tabular' FontFamily='Segoe UI Variable Display, Segoe UI'
                           Background='Transparent' Foreground='White' BorderThickness='0,0,0,2' BorderBrush='#F5B83D' CaretBrush='#F5B83D' Visibility='Collapsed' MaxLength='4'
                           HorizontalAlignment='Left' VerticalAlignment='Top' VerticalContentAlignment='Center' InputMethod.IsInputMethodEnabled='False'/>
                  <StackPanel x:Name='TimerStep' Grid.Column='1' VerticalAlignment='Center' Margin='8,0,0,0'/>
                  <Border x:Name='TimerEditBtn' Grid.Column='2' Width='30' Height='30' CornerRadius='15' VerticalAlignment='Center' Margin='6,0,0,0' Cursor='Hand' Background='#1FFFFFFF'/>
                </Grid>
                <StackPanel x:Name='Presets' Grid.Row='2' Orientation='Horizontal'/>
                <!-- oynat / sifirla: takvimin son satiriyla ayni hizada (sutunun altinda) -->
                <StackPanel x:Name='TimerCtl' Grid.Row='3' Orientation='Horizontal' Margin='0,10,0,0' VerticalAlignment='Bottom'/>
              </Grid>
            </Grid>

            <Grid x:Name='PageShelf' Visibility='Collapsed'>
              <Rectangle x:Name='ShelfDash' RadiusX='16' RadiusY='16' Stroke='#33FFFFFF' StrokeThickness='1.2' StrokeDashArray='4 3'/>
              <TextBlock x:Name='ShelfHint' TextAlignment='Center' Foreground='#88FFFFFF' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='13'
                         Text='Dosya veya metni buraya sürükleyip bırak&#x0a;Sonra istediğin yere geri sürükle'/>
              <WrapPanel x:Name='ShelfPanel' Margin='4'/>
              <TextBlock x:Name='ShelfClear' Text='Rafı temizle' HorizontalAlignment='Right' VerticalAlignment='Bottom' Foreground='#99FFFFFF' FontSize='11' Cursor='Hand' Visibility='Collapsed' Background='Transparent' Padding='4'/>
            </Grid>
          </Grid>
        </Grid>
      </Grid>
    </Border>
    <Path x:Name='EarR' Data='M0,0 L8,0 A8,8 0 0 0 0,8 Z' Fill='#FF000000' Width='8' Height='8' VerticalAlignment='Top' IsHitTestVisible='False'/>
  </StackPanel>
</Window>";

        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        public Window Win;
        public IntPtr Hwnd;
        public bool On;          // notch modu (false: menu cubugundaki simgelerden acilan panel modu)
        public bool ShotMode;
        readonly Settings S;
        bool themed;    // panel modunda acik tema
        readonly Dictionary<string, FrameworkElement> E = new Dictionary<string, FrameworkElement>();
        Border island; Grid compact, expandedG; TextBlock compactText, headTime, headDate, panelTitle, mTitle, mArtist, timerText, calTitle;
        StackPanel tabs, mSources, mControls, modeBar, presets, timerCtl, bars; Border art, mVolMute, timerPlay, playBtn, modeTimer, modeSw;
        Grid mVolSlider; Border mVolFill; Ellipse mVolThumb; TextBlock mVolGlyph, artGlyph; UniformGrid statusGrid, calGrid; WrapPanel shelfPanel; Rectangle shelfDash;
        Grid[] pages; Border[] tabEls;

        bool expanded; int page; DateTime? collapseAt; DateTime holdUntil = DateTime.MinValue;
        const double ExpW = 600, ExpH = 236, TimerOnlyW = 330;
        int mbH, notchW, notchWBusy, notchH, notchTop, compactInner = 16; string style;
        CornerRadius rad, radOpen; double compactW; string compactKey = "";
        public FrameworkElement Anchor;   // panel modunda paneli acan menu cubugu ogesi
        double dpi = 1;
        DispatcherTimer fast, slow; DateTime vizAt = DateTime.MinValue; readonly Random rnd = new Random();
        static readonly string[] PanelTitles = { "Medya", "Durum", "Zamanlayıcı", "Raf" };

        public Notch(Settings s, double menuScale)
        {
            S = s;
            On = WantOn(s);
            themed = !On && Ui.Light;
            string x = Xaml.Replace("#F5B83D", Ui.Accent);
            Win = (Window)(themed ? Ui.ReadXaml(x) : XamlReader.Parse(x));   // notch hep siyah; panel modunda temaya uyar
            foreach (var n in new[] { "EarL", "EarR", "Island", "Compact", "TimerDot", "CompactText", "Bars", "Bar1", "Bar2", "Bar3", "Bar4", "Expanded", "Tabs", "PanelTitle", "HeadDate", "HeadTime",
                "PageMedia", "Art", "ArtGlyph", "MRight", "MSources", "MTitle", "MArtist", "MControls", "MVolBox", "MVolPct", "MVolMute", "MVolGlyph", "MVolSlider", "MVolFill", "MVolThumb", "MPos", "MPosBtn", "MProg", "MProgFill", "PageStatus", "StatusGrid",
                "PageCal", "CalPart", "CalSep", "CalTitle", "CalPrev", "CalNext", "CalGrid", "ModeBar", "TimerText", "Presets", "TimerCtl", "PageShelf", "ShelfDash", "ShelfHint", "ShelfPanel", "ShelfClear", "Root" })
                E[n] = (FrameworkElement)Win.FindName(n);
            island = (Border)E["Island"]; compact = (Grid)E["Compact"]; expandedG = (Grid)E["Expanded"]; compactText = (TextBlock)E["CompactText"];
            headTime = (TextBlock)E["HeadTime"]; headDate = (TextBlock)E["HeadDate"]; panelTitle = (TextBlock)E["PanelTitle"]; mTitle = (TextBlock)E["MTitle"]; mArtist = (TextBlock)E["MArtist"];
            timerText = (TextBlock)E["TimerText"]; calTitle = (TextBlock)E["CalTitle"]; tabs = (StackPanel)E["Tabs"]; mSources = (StackPanel)E["MSources"]; mControls = (StackPanel)E["MControls"];
            modeBar = (StackPanel)E["ModeBar"]; presets = (StackPanel)E["Presets"]; timerCtl = (StackPanel)E["TimerCtl"]; bars = (StackPanel)E["Bars"]; art = (Border)E["Art"]; artGlyph = (TextBlock)E["ArtGlyph"];
            mVolMute = (Border)E["MVolMute"]; mVolSlider = (Grid)E["MVolSlider"]; mVolFill = (Border)E["MVolFill"]; mVolThumb = (Ellipse)E["MVolThumb"]; mVolGlyph = (TextBlock)E["MVolGlyph"];
            statusGrid = (UniformGrid)E["StatusGrid"]; calGrid = (UniformGrid)E["CalGrid"]; shelfPanel = (WrapPanel)E["ShelfPanel"]; shelfDash = (Rectangle)E["ShelfDash"];
            pages = new[] { (Grid)E["PageMedia"], (Grid)E["PageStatus"], (Grid)E["PageCal"], (Grid)E["PageShelf"] };
            dpi = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth;

            // boyutlar: menu cubugu yuksekligi (32 px x olcek); kapsul stili ortada yuzer, MacBook Pro stili ust kenara yapisik
            mbH = (int)Math.Round(32 * menuScale);
            style = S.Str("notchStyle", "") == "notch" ? "notch" : "island";
            if (style == "notch") { notchW = 200; notchWBusy = 280; notchH = mbH; notchTop = 0; rad = new CornerRadius(0, 0, 10, 10); radOpen = new CornerRadius(0, 0, 22, 22); }
            else
            {
                // menu cubugu boyutu yalnizca yuksekligi degistirir: kapsul ayni boyda kalir, cubugun ortasinda durur
                notchH = 24; notchTop = (mbH - notchH) / 2;
                notchW = 60; notchWBusy = 120;
                rad = new CornerRadius(notchH / 2.0); radOpen = new CornerRadius(22);
            }
            compactW = notchW;
            SetCompactMediaSize();

            BuildTabs(); BuildMedia(); BuildStatus(); BuildTimer(); BuildShelf();
            HookIsland();
            ApplyMode();
            SetPage(0);
            Media.Changed += OnMedia;
            OnMedia();
            UpdateTimerUI();
            KNative.Cpu();
            Win.SourceInitialized += delegate
            {
                Hwnd = new WindowInteropHelper(Win).Handle; KNative.MakeTool(Hwnd, true);
                if (On) App.Notch = Hwnd;   // menu cubugu bulanikligi notch'u goruntuden ayiklar
            };
        }

        // canli tema degisimi: notch hep siyah kalir; notch kapaliyken acilan medya/durum/zamanlayici/raf paneli temaya uyar
        public void ApplyTheme()
        {
            bool want = !On && Ui.Light;
            if (want == themed) return;
            themed = want;
            Theme.ConvertTree(Win, want);
            if (!On) { island.Background = Dock.PanelBrush(); island.BorderBrush = Dock.PanelBorder(); }
        }

        // uykudan uyaninca: ekran genisligi degismis olabilir; notch ortaya geri konur, saat ve takvim yenilenir
        public void Resume()
        {
            if (On && !ShotMode) Win.Left = (SystemParameters.PrimaryScreenWidth - Win.Width) / 2;
            calKey = null; BuildMonth(true); SetHead();
        }

        // dil degisimi: tarih, takvim gun adlari ve durum kutulari yeni dilde yeniden kurulur
        public void ApplyLang()
        {
            calKey = null; BuildMonth(true); SetHead();
            try { UpdateStatus(); } catch { }
            OnMedia();
        }

        public static bool WantOn(Settings s) { return s.Bool("notch", true) && s.Str("dockEdge", "") != "top"; }
        public bool Expanded { get { return expanded; } }
        public int Page { get { return page; } }

        // ---- yardimcilar
        Brush NB(string hex) { return themed ? Ui.TBrush(hex) : Ui.Brush(hex); }
        Brush AccentB() { return Ui.Brush(Ui.Accent); }
        TextBlock NText(string s, double size, string color = "#FFFFFFFF", FontWeight? w = null)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = NB(color), FontWeight = w ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        }
        TextBlock NGlyph(int code, double size, string color = "#FFFFFFFF") { var t = Ui.Glyph(code, size, "#FFFFFFFF"); t.Foreground = NB(color); return t; }
        static string G(int c) { return char.ConvertFromUtf32(c); }
        static IEasingFunction Back() { var e = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut }; e.Freeze(); return e; }
        static IEasingFunction Cubic() { var e = new CubicEase { EasingMode = EasingMode.EaseOut }; e.Freeze(); return e; }
        static void A(IAnimatable t, DependencyProperty p, double to, int ms, IEasingFunction e = null, int delay = 0)
        {
            var a = new DoubleAnimation { To = to, Duration = new Duration(TimeSpan.FromMilliseconds(ms)), EasingFunction = e };
            if (delay > 0) a.BeginTime = TimeSpan.FromMilliseconds(delay);
            t.BeginAnimation(p, a);
        }

        Border RoundButton(int glyph, double size, double font, string bg, string tip, Action act)
        {
            bool acc = bg == "accent";
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = acc ? AccentB() : NB(bg), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 8, 0), ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
            b.Child = acc ? Ui.Glyph(glyph, font, "#FF111111") : NGlyph(glyph, font);
            b.MouseEnter += delegate { b.Opacity = 0.8; };
            b.MouseLeave += delegate { b.Opacity = 1; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; act(); };
            return b;
        }
        Border Chip(string text, Action act)
        {
            var b = new Border { Padding = new Thickness(10, 4, 10, 4), CornerRadius = new CornerRadius(10), Background = NB("#1AFFFFFF"), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 6, 0) };
            b.Child = NText(text, 11, "#DDFFFFFF", FontWeights.SemiBold);
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; act(); };
            return b;
        }

        void SetCompactMediaSize()
        {
            int inner = Math.Max(9, Math.Min(16, notchH - 8));
            compactInner = inner;
            bars.Height = inner;
            double bw = inner < 14 ? 2.5 : 3;
            foreach (var n in new[] { "Bar1", "Bar2", "Bar3", "Bar4" }) { var b = (Rectangle)E[n]; b.Width = bw; b.RadiusX = bw / 2; b.RadiusY = bw / 2; b.Height = Math.Min(b.Height, inner); }
            double pad = style == "notch" ? 9 : Math.Max(6, Math.Round(notchH / 2.0) - 1);
            compact.Margin = new Thickness(pad, 0, pad, 0);
        }

        // ================================================================ mod: notch / panel
        void ApplyMode()
        {
            if (On)
            {
                island.CornerRadius = rad; island.BorderThickness = new Thickness(0);
                var ev = style == "notch" ? Visibility.Visible : Visibility.Collapsed;
                E["EarL"].Visibility = ev; E["EarR"].Visibility = ev;
                island.Margin = new Thickness(0, notchTop, 0, 0);
                island.Width = compactW; island.Height = notchH;
                compact.Opacity = 1; expandedG.Opacity = 0; expandedG.IsHitTestVisible = false;
                tabs.Visibility = Visibility.Visible; panelTitle.Visibility = Visibility.Collapsed;
                island.Background = Ui.Brush("#FF000000"); island.Effect = null; island.ClipToBounds = true;
                Win.Left = (SystemParameters.PrimaryScreenWidth - Win.Width) / 2; Win.Top = 0;
            }
            else
            {
                // panel modu: diger menu cubugu panelleri gibi (temaya uyar, hafif golge)
                island.CornerRadius = new CornerRadius(12);
                island.Background = Dock.PanelBrush(); island.BorderBrush = Dock.PanelBorder(); island.BorderThickness = new Thickness(1);
                island.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Direction = 270, Opacity = 0.22, Color = Colors.Black };
                island.ClipToBounds = false;
                E["EarL"].Visibility = Visibility.Collapsed; E["EarR"].Visibility = Visibility.Collapsed;
                island.Margin = new Thickness(0, 10, 0, 0);
                island.Width = ExpW; island.Height = ExpH;
                compact.Opacity = 0; compact.Visibility = Visibility.Collapsed; expandedG.Opacity = 1; expandedG.IsHitTestVisible = true;
                tabs.Visibility = Visibility.Collapsed; panelTitle.Visibility = Visibility.Visible;
                // zamanlayici sayfasinda takvim yok (menu cubugundaki saat panelinde zaten var)
                var cols = ((Grid)E["PageCal"]).ColumnDefinitions; cols[0].Width = new GridLength(0); cols[1].Width = new GridLength(0);
                E["CalPart"].Visibility = Visibility.Collapsed; E["CalSep"].Visibility = Visibility.Collapsed;
            }
        }

        public void Show() { Show(true); }
        public void Show(bool hello)   // hello: acilista kisa "merhaba" (ayar degisikliginde yeniden kurulurken yok)
        {
            if (!On) return;
            if (ShotMode) { Win.Left = -30000; Win.Top = -30000; }
            Win.Show();
            fast = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
            fast.Tick += delegate { try { FastTick(); } catch (Exception ex) { Log.Write("Notch hizli tik: " + ex.Message); } };
            slow = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1000) };
            slow.Tick += delegate { try { SlowTick(); } catch (Exception ex) { Log.Write("Notch yavas tik: " + ex.Message); } };
            if (ShotMode) return;
            fast.Start(); slow.Start();
            if (!hello) return;
            // acilista kisa bir "merhaba"
            holdUntil = DateTime.Now.AddMilliseconds(1600);
            SetExpanded(true);
            collapseAt = DateTime.Now.AddMilliseconds(1600);
        }

        // panel modunda zamanlayicilar notch gorunmese de calisir (zamanlayici, menu cubugundaki canli bilgiler)
        public void StartTimers()
        {
            if (On || ShotMode || fast != null) return;
            fast = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
            fast.Tick += delegate { try { FastTick(); } catch (Exception ex) { Log.Write("Notch hizli tik: " + ex.Message); } };
            slow = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1000) };
            slow.Tick += delegate { try { SlowTick(); } catch (Exception ex) { Log.Write("Notch yavas tik: " + ex.Message); } };
            fast.Start(); slow.Start();
        }

        public void Close()
        {
            try { if (fast != null) fast.Stop(); if (slow != null) slow.Stop(); } catch { }
            Media.Changed -= OnMedia;   // (ayar degisikliginde yeniden kurulurken eski notch artik dinlemesin)
            try { Win.Close(); } catch { }
        }

        // ================================================================ sekmeler ve sayfalar
        static readonly int[] TabGlyphs = { 0xE8D6, 0xE9D9, 0xE787, 0xE7B8 };
        static readonly string[] TabTips = { "Medya", "Durum", "Takvim ve zamanlayıcı", "Raf" };
        void BuildTabs()
        {
            tabEls = new Border[4];
            for (int i = 0; i < 4; i++)
            {
                int k = i;
                var b = new Border { Width = 34, Height = 26, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand, ToolTip = TabTips[i], Background = NB("#00FFFFFF") };
                b.Child = NGlyph(TabGlyphs[i], 14);
                b.MouseLeftButtonUp += (s, e) => { e.Handled = true; SetPage(k); };
                tabs.Children.Add(b); tabEls[i] = b;
            }
        }

        void SetPage(int i)
        {
            page = (i + 4) % 4;
            for (int k = 0; k < 4; k++)
            {
                pages[k].Visibility = k == page ? Visibility.Visible : Visibility.Collapsed;
                tabEls[k].Background = k == page ? NB("#2EFFFFFF") : NB("#00FFFFFF");
                ((TextBlock)tabEls[k].Child).Foreground = k == page ? AccentB() : NB("#BBFFFFFF");
            }
            // medya sayfasinda sag ustte saat ve tarih yok (oynatici sade kalsin)
            var head = headTime.Parent as UIElement; if (head != null) head.Visibility = page == 0 ? Visibility.Collapsed : Visibility.Visible;
            E["MVolBox"].Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;   // ses cubugu saatin yerinde
            if (page == 2 && On) BuildMonth(false);
            if (page == 1 && (On || expanded)) UpdateStatus();
            if (page == 2) UpdateTimerUI();
            if (On) { pages[page].Opacity = 0; A(pages[page], UIElement.OpacityProperty, 1, 180); }
            else { pages[page].BeginAnimation(UIElement.OpacityProperty, null); pages[page].Opacity = 1; }
        }

        void SetHead() { var n = DateTime.Now; headTime.Text = n.ToString("HH:mm"); headDate.Text = n.ToString("dddd, d MMMM", Culture()); }
        CultureInfo Culture() { return Lang.Culture; }

        void SetExpanded(bool on)
        {
            if (expanded == on) return;
            if (!on && tmEditing) EndTimerEdit(true);   // kapanirken yazilan sure kaydedilir
            expanded = on;
            if (!On)
            {
                if (on)
                {
                    if (page == 1) UpdateStatus();
                    SetHead();
                    if (!Win.IsVisible) { Win.Left = -10000; Win.Top = -10000; Win.Show(); Win.UpdateLayout(); }
                    PlacePanel();
                    Ui.OpenAnim(island, panelFrom);
                    if (Hwnd != IntPtr.Zero) KNative.RaiseTop(Hwnd);
                }
                else { Win.Hide(); Anchor = null; }
                return;
            }
            island.CornerRadius = on ? radOpen : rad;
            if (on)
            {
                A(island, FrameworkElement.WidthProperty, ExpW, 420, Back());
                A(island, FrameworkElement.HeightProperty, ExpH, 420, Back());
                A(compact, UIElement.OpacityProperty, 0, 100);
                expandedG.IsHitTestVisible = true;
                A(expandedG, UIElement.OpacityProperty, 1, 220, null, 140);
                if (page == 1) UpdateStatus();
                SetHead();
                SetMediaVolVisual(KAudio.GetVolume(), KAudio.GetMute());
            }
            else
            {
                A(island, FrameworkElement.WidthProperty, compactW, 300, Cubic());
                A(island, FrameworkElement.HeightProperty, notchH, 300, Cubic());
                expandedG.IsHitTestVisible = false;
                A(expandedG, UIElement.OpacityProperty, 0, 120);
                A(compact, UIElement.OpacityProperty, 1, 200, null, 160);
            }
        }

        void SetCompactWidth(double w)
        {
            if (w == compactW) return;
            compactW = w;
            if (!expanded && On) A(island, FrameworkElement.WidthProperty, w, 360, Back());
        }

        double PanelW() { return !On && page == 2 ? TimerOnlyW : ExpW; }

        // panel modu: paneli acan menu cubugu ogesinin altina hizala (ekrandan tasmasin)
        string panelFrom = "top";   // acilis animasyonunun geldigi taraf
        void PlacePanel()
        {
            panelFrom = "top";
            double sw = SystemParameters.PrimaryScreenWidth, pw = PanelW();
            island.Width = pw;
            island.Height = page == 1 || page == 2 ? double.NaN : ExpH;   // durum ve zamanlayici icerik kadar
            double cx = sw - pw / 2 - 8;
            var mb = App.Menu;
            // menu cubugu kapaliyken dock'taki karodan: karonun ustunde (yan dock'ta yaninda)
            if (App.Dock != null && (mb == null || !mb.On))
            {
                Anchor = App.Dock.FreshTile(Anchor);   // dock yeniden kurulduysa guncel karo
                Win.UpdateLayout();
                double ih = island.ActualHeight > 0 ? island.ActualHeight : ExpH, dx, dy;
                if (App.Dock.PlaceBox(Anchor, pw, ih, out dx, out dy)) { Win.Left = dx - (Win.Width - pw) / 2; Win.Top = dy - 10; panelFrom = App.Dock.EdgeName; return; }
            }
            if (Anchor != null && mb != null && PresentationSource.FromVisual(Anchor) != null)
                try { cx = Anchor.TranslatePoint(new Point(Anchor.ActualWidth / 2, 0), mb.Win).X; } catch { }
            cx = Math.Max(pw / 2 + 8, Math.Min(sw - pw / 2 - 8, cx));
            Win.Left = cx - Win.Width / 2;
            Win.Top = (mb != null ? mb.Height : mbH) + 4 - 10;   // 10: golge payi (island ustten 10 px iceride)
        }

        // menu cubugundaki simgeden: ayni simgeye tekrar tiklamak paneli kapatir
        public void ShowPanel(int pg, FrameworkElement anchor)
        {
            if (On) { SetPage(pg); collapseAt = null; SetExpanded(true); holdUntil = DateTime.Now.AddMilliseconds(1500); return; }
            if (expanded && page == pg && anchor != null && Anchor == anchor) { SetExpanded(false); return; }
            if (App.Menu != null) App.Menu.HidePanels();
            Anchor = anchor;
            if (page != pg) SetPage(pg);
            panelTitle.Text = PanelTitles[pg];
            if (expanded) PlacePanel(); else SetExpanded(true);
        }
        public void ClosePanel() { if (!On && expanded) SetExpanded(false); }
        public bool PanelOpen(int pg) { return !On && expanded && page == pg; }

        // ================================================================ fare ve surukle-birak
        void HookIsland()
        {
            island.MouseEnter += delegate { if (!On) return; collapseAt = null; SetExpanded(true); };
            island.MouseLeave += delegate { if (!On) return; collapseAt = DateTime.Now.AddMilliseconds(380); };
            island.MouseWheel += (s, e) => { if (expanded && On) { SetPage(page + (e.Delta < 0 ? 1 : -1)); e.Handled = true; } };
            island.DragEnter += (s, e) => { collapseAt = null; SetExpanded(true); if (page != 3) SetPage(3); panelTitle.Text = PanelTitles[3]; e.Effects = DragDropEffects.Copy; };
            island.DragOver += (s, e) => { shelfDragUntil = DateTime.Now.AddSeconds(2); SetShelfDragFx(true); e.Effects = DragDropEffects.Copy; e.Handled = true; };
            island.DragLeave += delegate { collapseAt = DateTime.Now.AddMilliseconds(900); };
            island.Drop += (s, e) =>
            {
                SetShelfDragFx(false);
                try
                {
                    if (e.Data.GetDataPresent(DataFormats.FileDrop)) foreach (var f in (string[])e.Data.GetData(DataFormats.FileDrop)) AddShelf("file", f, true);
                    else if (e.Data.GetDataPresent(DataFormats.UnicodeText)) AddShelf("text", (string)e.Data.GetData(DataFormats.UnicodeText), true);
                }
                catch (Exception ex) { Log.Write("Birakma: " + ex.Message); }
                collapseAt = DateTime.Now.AddMilliseconds(1600);
            };
        }

        bool CursorInIsland()
        {
            if (island.Visibility != Visibility.Visible || !Win.IsVisible) return false;
            var p = System.Windows.Forms.Cursor.Position; double x = p.X / dpi, y = p.Y / dpi;
            double w = island.ActualWidth, l = Win.Left + (Win.Width - w) / 2, t = Win.Top + island.Margin.Top;
            return x >= l && x <= l + w && y >= Win.Top && y <= t + island.ActualHeight + 2;
        }

        // ================================================================ zamanlayicilar
        bool srcMenuOpen, shelfPressOut; DateTime? shelfDragUntil; DateTime? shelfFxUntil;
        string panelFor;
        void FastTick()
        {
            var now = DateTime.Now;
            bool inIsland = CursorInIsland() || srcMenuOpen;
            if (inIsland) collapseAt = null;
            if (collapseAt.HasValue && now >= collapseAt.Value && now >= holdUntil && !inIsland) { collapseAt = null; SetExpanded(false); }
            if (holdUntil > DateTime.MinValue && now >= holdUntil && !inIsland) { holdUntil = DateTime.MinValue; collapseAt = now; }
            // panel modu: panelin ve menu cubugunun disina tiklaninca kapat (pencere etkinlesmedigi icin Deactivated gelmez)
            if (!On && expanded && !inIsland && KNative.MouseDown())
            {
                double cy = System.Windows.Forms.Cursor.Position.Y / dpi;
                bool onBar = (App.Menu != null && App.Menu.On && cy <= App.Menu.Height) || (Anchor != null && Anchor.IsMouseOver);   // (ayni ogeye tiklama paneli kendisi kapatir)
                if (shelfDragUntil.HasValue && now < shelfDragUntil.Value) onBar = true;
                if (!onBar) { if (page == 3) shelfPressOut = true; else SetExpanded(false); }
            }
            // panel modu: simgesi kayarsa (menu cubugundaki ogeler degisince) panel simgenin altinda kalsin
            if (!On && expanded && Anchor != null && Win.IsVisible)
                try
                {
                    if (App.Dock != null && (App.Menu == null || !App.Menu.On)) Anchor = App.Dock.FreshTile(Anchor);
                    var aw = Window.GetWindow(Anchor);
                    if (aw != null && PresentationSource.FromVisual(Anchor) != null)
                    {
                        Point ap = Anchor.TranslatePoint(new Point(Anchor.ActualWidth / 2, Anchor.ActualHeight / 2), aw);
                        string k = Math.Round(aw.Left + ap.X) + "|" + Math.Round(aw.Top + ap.Y);
                        if (panelFor != null && k != panelFor) PlacePanel();
                        panelFor = k;
                    }
                }
                catch { }
            else panelFor = null;
            if (shelfFxOn && shelfFxUntil.HasValue && now >= shelfFxUntil.Value) SetShelfDragFx(false);
            if (shelfPressOut && !KNative.MouseDown())
            {
                shelfPressOut = false;
                if (expanded && !CursorInIsland()) SetExpanded(false);
            }
            var mi = Media.Cur;
            // ses cubuklari (notch kapaliyken ve muzik calarken)
            if (On && mi.Playing && !expanded && island.Visibility == Visibility.Visible && (now - vizAt).TotalMilliseconds >= 190)
            {
                vizAt = now;
                foreach (var n in new[] { "Bar1", "Bar2", "Bar3", "Bar4" }) A((Rectangle)E[n], FrameworkElement.HeightProperty, rnd.Next(3, compactInner), 180, Cubic());
            }
            if (page == 0 && Win.IsVisible && expandedG.Opacity > 0.01 && (now - progAt).TotalMilliseconds >= 250) { progAt = now; UpdateProgress(); }
            bool timerActive = tmRunning || (tmMode == "sw" && sw.IsRunning);
            if (timerActive || (expanded && page == 2) || tmDoneUntil > now) UpdateTimerUI();
            // kompakt notch: metin, renk ve genislik yalnizca degisince ayarlanir
            string ct; bool cAcc; bool dot;
            if (tmDoneUntil > now) { ct = "Süre doldu!"; cAcc = true; dot = false; }
            else if (timerActive) { ct = tmRunning ? FormatTimer(Remain()) : FormatSpan(sw.Elapsed, false); cAcc = true; dot = true; }
            else { ct = ""; cAcc = false; dot = false; }
            bool music = mi.Has && mi.Playing;
            double w = music || timerActive || tmDoneUntil > now ? notchWBusy : notchW;
            string ck = ct + "|" + cAcc + "|" + dot + "|" + music + "|" + w;
            if (ck != compactKey)
            {
                compactKey = ck;
                compactText.Text = ct;
                compactText.Foreground = cAcc ? AccentB() : Ui.Brush("#FFFFFFFF");
                E["TimerDot"].Visibility = dot ? Visibility.Visible : Visibility.Collapsed;
                bars.Visibility = music ? Visibility.Visible : Visibility.Collapsed;
                bars.Margin = music && ct != "" ? new Thickness(7, 0, 0, 0) : new Thickness(0);
                SetCompactWidth(w);
            }
        }

        int slowCount;
        void SlowTick()
        {
            slowCount++;
            if (expanded) SetHead();
            UpdatePing();
            if (slowCount % 2 == 0) { if (expanded && page == 1) UpdateStatus(); else KNative.Cpu(); }
            if (expanded && page == 0) SetMediaVolVisual(KAudio.GetVolume(), KAudio.GetMute());
            bool fs = Fullscreen();
            if (On)
            {
                var iv = fs && !expanded ? Visibility.Hidden : Visibility.Visible;   // tam ekranda notch gizlenir
                if (island.Visibility != iv)
                {
                    island.Visibility = iv;
                    var ev = style == "notch" ? iv : Visibility.Collapsed; E["EarL"].Visibility = ev; E["EarR"].Visibility = ev;
                }
                if (App.Menu != null && Hwnd != IntPtr.Zero && Win.IsVisible) KNative.RaiseTop(Hwnd);   // menu cubugunun altinda kalmasin
            }
            else if (fs && expanded) SetExpanded(false);
        }

        static bool Fullscreen()
        {
            return KNative.FullscreenFg();
        }

        // ================================================================ MEDYA
        BitmapImage artImg; string artKey;
        public BitmapImage ArtImage { get { return artImg; } }

        void BuildMedia()
        {
            // kapsul dugmeler: 5 sn geri, oynat / duraklat, 5 sn ileri
            // 5 sn simgesi: E97A (sola donen ok); ileri icin aynasi
            backBtn = CapsuleButton(0xE97A, -1, "#1FFFFFFF", "5 sn geri", () => Media.Seek(-5, false));
            mControls.Children.Add(backBtn);
            playBtn = CapsuleButton(0xE768, 0, "accent", "Oynat / Duraklat", () => Media.Control("play"));
            mControls.Children.Add(playBtn);
            fwdBtn = CapsuleButton(0xE97A, 1, "#1FFFFFFF", "5 sn ileri", () => Media.Seek(5, false));
            mControls.Children.Add(fwdBtn);
            // ilerleme cubugu: tikla ya da surukle, birakinca o konuma gider
            var prog = (Grid)E["MProg"];
            prog.MouseLeftButtonDown += (s, e) => { var m = Media.Cur; if (!m.Has || m.Dur <= 0) return; progDrag = true; prog.CaptureMouse(); ShowProgress(m, FracAt(e.GetPosition(prog).X) * m.Dur); e.Handled = true; };
            prog.MouseMove += (s, e) => { if (progDrag) ShowProgress(Media.Cur, FracAt(e.GetPosition(prog).X) * Media.Cur.Dur); };
            prog.MouseLeftButtonUp += (s, e) =>
            {
                if (!progDrag) return;
                progDrag = false; prog.ReleaseMouseCapture(); e.Handled = true;
                Media.Seek(FracAt(e.GetPosition(prog).X) * Media.Cur.Dur, true); UpdateProgress();
            };
            prog.LostMouseCapture += delegate { progDrag = false; };
            prog.SizeChanged += delegate { UpdateProgress(); };
            // kapsuldeki sure: tiklayinca gecen sure <-> kalan sure
            var posBtn = (Border)E["MPosBtn"];
            posBtn.MouseEnter += delegate { posBtn.Background = NB("#1FFFFFFF"); };
            posBtn.MouseLeave += delegate { posBtn.Background = NB("#00FFFFFF"); };
            posBtn.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            posBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; showRemain = !showRemain; UpdateProgress(); };
            bool drag = false;
            mVolSlider.MouseLeftButtonDown += (s, e) => { drag = true; mVolSlider.CaptureMouse(); SetMediaVolFromX(e.GetPosition(mVolSlider).X); e.Handled = true; };
            mVolSlider.MouseMove += (s, e) => { if (drag) SetMediaVolFromX(e.GetPosition(mVolSlider).X); };
            mVolSlider.MouseLeftButtonUp += (s, e) => { drag = false; mVolSlider.ReleaseMouseCapture(); e.Handled = true; };
            mVolSlider.MouseWheel += (s, e) =>
            {
                double v = Math.Max(0, Math.Min(1, KAudio.GetVolume() + (e.Delta > 0 ? 0.02 : -0.02)));
                SetMediaVolFromX(7 + v * (mVolSlider.ActualWidth - 14)); e.Handled = true;
            };
            mVolSlider.SizeChanged += delegate { try { SetMediaVolVisual(KAudio.GetVolume(), KAudio.GetMute()); } catch { } };
            mVolMute.MouseLeftButtonUp += (s, e) => { KAudio.SetMute(!KAudio.GetMute()); SetMediaVolVisual(KAudio.GetVolume(), KAudio.GetMute()); App.RefreshMenuStatus(); e.Handled = true; };
            ((FrameworkElement)E["MRight"]).SizeChanged += delegate { srcKey = ""; RenderSources(); };
        }

        Border backBtn, fwdBtn; bool progDrag, showRemain; DateTime progAt = DateTime.MinValue;
        // kapsul (yatay yuvarlak) dugme; skip -1 / 1: simgenin yaninda "5" yazar (geri: simge solda, ileri: sagda ve aynalanmis)
        Border CapsuleButton(int glyph, int skip, string bg, string tip, Action act)
        {
            bool acc = bg == "accent";
            var b = new Border { Width = 50, Height = 28, CornerRadius = new CornerRadius(14), Background = acc ? AccentB() : NB(bg), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 6, 0), ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
            var g = acc ? Ui.Glyph(glyph, 12, "#FF111111") : NGlyph(glyph, 12);
            if (skip != 0)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var n = NText("5", 11.5, "#FFFFFFFF", FontWeights.SemiBold); n.VerticalAlignment = VerticalAlignment.Center;
                bool fwd = skip > 0;
                if (fwd) { g.RenderTransformOrigin = new Point(0.5, 0.5); g.RenderTransform = new ScaleTransform(-1, 1); }
                g.Margin = fwd ? new Thickness(4, 0, 0, 0) : new Thickness(0, 0, 4, 0);
                if (fwd) { sp.Children.Add(n); sp.Children.Add(g); } else { sp.Children.Add(g); sp.Children.Add(n); }
                b.Child = sp;
            }
            else b.Child = g;
            b.MouseEnter += delegate { b.Opacity = 0.8; };
            b.MouseLeave += delegate { b.Opacity = b.Tag is string ? 0.4 : 1; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; act(); };
            return b;
        }

        double FracAt(double x) { var p = (FrameworkElement)E["MProg"]; double w = p.ActualWidth; return w <= 0 ? 0 : Math.Max(0, Math.Min(1, x / w)); }
        static string Clock(double sec)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, Math.Round(sec)));
            return t.TotalHours >= 1 ? ((int)t.TotalHours) + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00") : ((int)t.TotalMinutes) + ":" + t.Seconds.ToString("00");
        }
        // kapsul: gecen (ya da kalan) sure + izleme cubugu; sure bilinmiyorsa cubuk bos, yazi cizgi
        void ShowProgress(MediaInfo m, double pos)
        {
            var fill = (Border)E["MProgFill"]; var prog = (FrameworkElement)E["MProg"];
            bool has = m.Has && m.Dur > 0;
            ((TextBlock)E["MPos"]).Text = !has ? "-:--" : showRemain ? "-" + Clock(m.Dur - pos) : Clock(pos);
            E["MPosBtn"].ToolTip = has ? Lang.L("Toplam") + " " + Clock(m.Dur) + " · " + Lang.L("Tıkla: geçen / kalan süre") : null;
            double w = prog.ActualWidth;
            fill.Width = has && w > 0 ? Math.Max(4, w * pos / m.Dur) : 0;
            prog.Cursor = has && m.CanSeek ? Cursors.Hand : null;
            // atlama dugmeleri kaynak konum degistirmeye izin vermiyorsa soluk
            string dim = has && m.CanSeek ? null : "dim";
            foreach (var b in new[] { backBtn, fwdBtn }) if (b != null && !Equals(b.Tag, dim)) { b.Tag = dim; b.Opacity = dim != null ? 0.4 : 1; }
        }
        void UpdateProgress() { if (!progDrag) { var m = Media.Cur; ShowProgress(m, m.PosNow()); } }

        static int VolumeGlyph(double v, bool m) { return m || v < 0 ? 0xE74F : v < 0.01 ? 0xE992 : v < 0.34 ? 0xE993 : v < 0.67 ? 0xE994 : 0xE995; }
        void SetMediaVolVisual(double v, bool m)
        {
            v = Math.Max(0, Math.Min(1, v));
            double w = mVolSlider.ActualWidth;
            if (w > 0) { mVolFill.Width = Math.Max(5, v * w); mVolThumb.Margin = new Thickness(v * (w - 14), 0, 0, 0); }
            mVolFill.Opacity = m ? 0.35 : 1;
            mVolGlyph.Text = G(VolumeGlyph(v, m));
            mVolMute.Background = m ? AccentB() : NB("#26FFFFFF");
            mVolGlyph.Foreground = m ? Ui.Brush("#FF111111") : NB("#FFFFFFFF");
            mVolSlider.ToolTip = m ? "Ses: sessiz" : "Ses: %" + (int)Math.Round(v * 100);
            var pct = E["MVolPct"] as TextBlock;
            if (pct != null) { pct.Text = "%" + (int)Math.Round(v * 100); pct.Opacity = m ? 0.45 : 1; }
        }
        void SetMediaVolFromX(double x)
        {
            double w = mVolSlider.ActualWidth; if (w <= 14) return;
            double v = Math.Max(0, Math.Min(1, (x - 7) / (w - 14)));
            KAudio.SetVolume((float)v);
            if (KAudio.GetMute() && v > 0) KAudio.SetMute(false);
            SetMediaVolVisual(v, false);
            App.RefreshMenuStatus();
        }

        void OnMedia()
        {
            var mi = Media.Cur;
            if (!mi.Has)
            {
                mTitle.Text = "Şu an çalan bir şey yok";
                mArtist.Text = "Spotify, YouTube veya herhangi bir oynatıcıyı başlat";
                SetArt(null, null);
            }
            else
            {
                mTitle.Text = mi.Title; mArtist.Text = mi.Artist;
                if (mi.Key != artKey) SetArt(mi.Art, mi.Key);
            }
            ((TextBlock)playBtn.Child).Text = G(mi.Playing ? 0xE769 : 0xE768);
            UpdateProgress();
            RenderSources();
        }

        void SetArt(byte[] data, string key)
        {
            artKey = key; artImg = null;
            if (data != null && data.Length > 0)
                try { var img = new BitmapImage(); img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.StreamSource = new MemoryStream(data); img.DecodePixelWidth = 280; img.EndInit(); img.Freeze(); artImg = img; }
                catch { artImg = null; }
            if (artImg != null) { art.Background = new ImageBrush(artImg) { Stretch = Stretch.UniformToFill }; artGlyph.Visibility = Visibility.Collapsed; }
            else { art.Background = NB("#1FFFFFFF"); artGlyph.Visibility = Visibility.Visible; }
        }

        // kaynaklar (medya calan uygulamalar): basligin ustunde yan yana; sigmazsa tek acilir dugme
        string srcKey = "";
        void RenderSources()
        {
            var mi = Media.Cur;
            if (!mi.Has || mi.Names.Count == 0) { mSources.Visibility = Visibility.Collapsed; srcKey = ""; return; }
            double avail = ((FrameworkElement)E["MRight"]).ActualWidth;
            string key = string.Join("|", mi.Names) + "#" + mi.Sel + "#" + (int)avail;
            if (key == srcKey) return;
            srcKey = key;
            mSources.Children.Clear();
            var chips = new List<Border>();
            for (int i = 0; i < mi.Names.Count; i++) chips.Add(SrcChip(mi.Names[i], i == mi.Sel, i, false));
            double sum = 0; foreach (var c in chips) { c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); sum += c.DesiredSize.Width; }
            if (avail > 0 && sum > avail)
            {
                string sel = mi.Sel >= 0 ? mi.Names[mi.Sel] : mi.Names[0];
                mSources.Children.Add(SrcChip(sel + "  ·  " + mi.Names.Count + " kaynak", true, mi.Sel, true));
            }
            else foreach (var c in chips) mSources.Children.Add(c);
            mSources.Visibility = Visibility.Visible;
        }

        Border SrcChip(string text, bool sel, int idx, bool drop)
        {
            var b = new Border { Padding = new Thickness(10, 3, drop ? 8 : 10, 3), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Background = sel ? AccentB() : NB("#1AFFFFFF") };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var t = sel ? new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("#FF111111") } : NText(text, 11.5, "#AAFFFFFF");
            sp.Children.Add(t);
            if (drop) { var g = Ui.Glyph(0xE70D, 9, "#FF111111"); g.Margin = new Thickness(6, 1, 0, 0); sp.Children.Add(g); }
            b.Child = sp;
            b.MouseEnter += delegate { b.Opacity = 0.82; };
            b.MouseLeave += delegate { b.Opacity = 1; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (drop) ShowSrcMenu(b); else Media.Select(idx); };
            return b;
        }

        void ShowSrcMenu(FrameworkElement anchor)
        {
            var mi = Media.Cur;
            var cm = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            for (int i = 0; i < mi.Names.Count; i++)
            {
                int k = i;
                var it = new MenuItem { Header = mi.Names[i] };
                if (i == mi.Sel) { it.Icon = Ui.Glyph(0xE73E, 12, Ui.Accent); it.FontWeight = FontWeights.SemiBold; }
                it.Click += delegate { Media.Select(k); };
                cm.Items.Add(it);
            }
            cm.Opened += delegate { srcMenuOpen = true; };
            cm.Closed += delegate { srcMenuOpen = false; holdUntil = DateTime.Now.AddMilliseconds(1200); };
            Lang.ConvertTree(cm);
            cm.Opacity = 0;
            cm.Opened += delegate { Ui.OpenAnim(cm, "top"); };
            cm.IsOpen = true;
        }

        // ================================================================ DURUM
        class Tile { public TextBlock Value, Sub; public Border Fill, Track; }
        Tile tCpu, tRam, tDisk, tBat, tNet, tUp;
        DateTime boot; Task<PingReply> pingTask; Ping pingObj; int? pingMs; DateTime nextPing = DateTime.MinValue;

        void BuildStatus()
        {
            tCpu = NewTile(0xE950, "İşlemci"); tRam = NewTile(0xE964, "Bellek"); tDisk = NewTile(0xEDA2, "Disk C:");
            tBat = NewTile(0xE83F, "Pil"); tNet = NewTile(0xE774, "Ping"); tUp = NewTile(0xE823, "Açık kalma");
            boot = DateTime.Now - TimeSpan.FromMilliseconds(GetTickCount64());
        }

        Tile NewTile(int glyph, string label)
        {
            var b = new Border { Margin = new Thickness(4), Padding = new Thickness(12), CornerRadius = new CornerRadius(16), Background = NB("#14FFFFFF") };
            var g = new Grid();
            foreach (var h in new[] { "Auto", "*", "Auto", "Auto", "Auto", "*", "Auto" })
                g.RowDefinitions.Add(new RowDefinition { Height = h == "*" ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            var gl = Ui.Glyph(glyph, 22, Ui.Accent); gl.HorizontalAlignment = HorizontalAlignment.Left;
            var v = NText("—", 22, "#FFFFFFFF", FontWeights.SemiBold); v.Margin = new Thickness(0, 8, 0, 0);
            var l = NText(label, 11, "#99FFFFFF");
            var sub = NText("", 10, "#66FFFFFF"); sub.TextTrimming = TextTrimming.CharacterEllipsis;
            var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = NB("#22FFFFFF"), Margin = new Thickness(0, 8, 0, 0) };
            var fill = new Border { CornerRadius = new CornerRadius(2), Background = AccentB(), RenderTransformOrigin = new Point(0, 0.5), RenderTransform = new ScaleTransform(0, 1) };
            track.Child = fill;
            Grid.SetRow(gl, 0); Grid.SetRow(v, 2); Grid.SetRow(l, 3); Grid.SetRow(sub, 4); Grid.SetRow(track, 6);
            foreach (UIElement x in new UIElement[] { gl, v, l, sub, track }) g.Children.Add(x);
            b.Child = g;
            statusGrid.Children.Add(b);
            return new Tile { Value = v, Sub = sub, Fill = fill, Track = track };
        }

        void SetTile(Tile t, string value, string sub, double pct)
        {
            t.Value.Text = value; t.Sub.Text = sub;
            t.Value.FontSize = value.Length >= 6 ? 19 : 22;   // "6d 19h" gibi uzun degerler kutuya sigsin
            if (pct < 0) { t.Track.Visibility = Visibility.Hidden; return; }
            t.Track.Visibility = Visibility.Visible;
            double f = Math.Max(0, Math.Min(1, pct / 100.0));
            var st = (ScaleTransform)t.Fill.RenderTransform;
            if (ShotMode) { st.BeginAnimation(ScaleTransform.ScaleXProperty, null); st.ScaleX = f; }
            else A(st, ScaleTransform.ScaleXProperty, f, 400, Cubic());
            t.Fill.Background = pct >= 90 ? Ui.Brush("#FFFF6B5E") : AccentB();
        }

        void UpdateStatus()
        {
            try
            {
                bool en = Lang.En;
                double cpu = KNative.Cpu();
                SetTile(tCpu, string.Format("{0:0}%", cpu), Environment.ProcessorCount + " çekirdek", cpu);
                double[] m = KNative.Mem();
                SetTile(tRam, string.Format("{0:0}%", m[0]), string.Format(CultureInfo.CurrentCulture, "{0:0.0} / {1:0.0} GB", m[1] - m[2], m[1]), m[0]);
                var d = new DriveInfo("C");
                double used = 100 - d.AvailableFreeSpace * 100.0 / d.TotalSize;
                SetTile(tDisk, string.Format("{0:0}%", used), string.Format(en ? "{0:0} GB free" : "{0:0} GB boş", d.AvailableFreeSpace / 1073741824.0), used);
                var ps = System.Windows.Forms.SystemInformation.PowerStatus;
                if (((int)ps.BatteryChargeStatus & 128) != 0 || ps.BatteryLifePercent > 1) SetTile(tBat, "AC", "Pil yok", -1);
                else { int bp = (int)Math.Round(ps.BatteryLifePercent * 100); SetTile(tBat, bp + "%", ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online ? "Şarj oluyor" : "Pilde", bp); }
                if (pingMs.HasValue) { if (pingMs.Value < 0) SetTile(tNet, "Yok", "Bağlantı yok", -1); else SetTile(tNet, pingMs.Value + " ms", "1.1.1.1", -1); }
                else SetTile(tNet, "…", "ölçülüyor", -1);
                var u = DateTime.Now - boot;
                string txt = en ? (u.Days > 0 ? u.Days + "d " + u.Hours + "h" : u.Hours + "h " + u.Minutes + "m") : (u.Days > 0 ? u.Days + "g " + u.Hours + "s" : u.Hours + "s " + u.Minutes + "dk");
                SetTile(tUp, txt, (en ? "Since " : "Başlangıç ") + boot.ToString("HH:mm"), -1);
            }
            catch (Exception ex) { Log.Write("Durum: " + ex.Message); }
        }

        // ping yalnizca Durum sayfasi acikken olculur (arka planda surekli ag trafigi olmasin)
        void UpdatePing()
        {
            if (pingTask != null && pingTask.IsCompleted)
            {
                try { pingMs = pingTask.Status == TaskStatus.RanToCompletion && pingTask.Result.Status == IPStatus.Success ? (int)pingTask.Result.RoundtripTime : -1; } catch { pingMs = -1; }
                pingTask = null; if (pingObj != null) { pingObj.Dispose(); pingObj = null; }
            }
            if (!(expanded && page == 1)) return;
            if (pingTask == null && DateTime.Now >= nextPing)
            {
                nextPing = DateTime.Now.AddSeconds(5);
                try { pingObj = new Ping(); pingTask = pingObj.SendPingAsync("1.1.1.1", 1500); } catch { pingMs = -1; }
            }
        }

        // ================================================================ TAKVIM + ZAMANLAYICI
        DateTime calMonth = DateTime.Today.AddDays(1 - DateTime.Today.Day); string calKey;
        string tmMode = "timer"; TimeSpan tmTotal = TimeSpan.FromMinutes(5), tmRemain = TimeSpan.FromMinutes(5); bool tmRunning; DateTime tmEnd; DateTime tmDoneUntil = DateTime.MinValue;
        readonly Stopwatch sw = new Stopwatch();

        void BuildTimer()
        {
            ((TextBlock)E["CalPrev"]).MouseLeftButtonUp += (s, e) => { calMonth = calMonth.AddMonths(-1); BuildMonth(false); e.Handled = true; };
            ((TextBlock)E["CalNext"]).MouseLeftButtonUp += (s, e) => { calMonth = calMonth.AddMonths(1); BuildMonth(false); e.Handled = true; };
            modeTimer = Chip("Zamanlayıcı", () => { tmMode = "timer"; UpdateTimerUI(); });
            modeSw = Chip("Kronometre", () => { tmMode = "sw"; UpdateTimerUI(); });
            modeBar.Children.Add(modeTimer); modeBar.Children.Add(modeSw);
            foreach (int m in new[] { 1, 5, 10, 25 })
            {
                int mm = m;
                var c = Chip(m + " dk", () => { tmMode = "timer"; tmTotal = TimeSpan.FromMinutes(mm); tmRemain = tmTotal; tmRunning = false; UpdateTimerUI(); });
                c.Background = NB("#0FFFFFFF"); presets.Children.Add(c);
            }
            timerPlay = RoundButton(0xE768, 40, 15, "accent", "Başlat / Duraklat", () => TimerAction("toggle"));
            timerCtl.Children.Add(timerPlay);
            timerCtl.Children.Add(RoundButton(0xE72C, 40, 14, "#1FFFFFFF", "Sıfırla", () => TimerAction("reset")));
            // elle ayar: sureye tikla ve yaz (12 = 12 dk, 7:30, 1:00:00), ya da tekerlekle degistir (sol: dakika, sag: 15 sn)
            timerEdit = (TextBox)Win.FindName("TimerEdit");
            timerText.ToolTip = "Tıkla ve dakikayı yaz (ör. 12) · Tekerlekle ya da oklarla değiştir";
            timerText.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (tmMode == "timer") BeginTimerEdit(); };
            timerText.MouseWheel += (s, e) =>
            {
                if (tmMode != "timer") return;
                e.Handled = true;
                bool secs = e.GetPosition(timerText).X > timerText.ActualWidth / 2;
                StepTimer(TimeSpan.FromSeconds((secs ? 15 : 60) * Math.Sign(e.Delta)));
            };
            // yukari / asagi oklari: 1 dk ekler / cikarir; basili tutunca tekrarlar
            timerStep = (StackPanel)Win.FindName("TimerStep");
            timerStep.Children.Add(StepButton(0xE70E, "1 dk ekle", 1));
            timerStep.Children.Add(StepButton(0xE70D, "1 dk çıkar", -1));
            // duzenle dugmesi: kalem; duzenlerken onay isareti (tiklayinca kaydeder)
            timerEditBtn = (Border)Win.FindName("TimerEditBtn");
            timerEditBtn.Background = NB("#1FFFFFFF");
            timerEditBtn.Child = NGlyph(0xE70F, 13);
            timerEditBtn.ToolTip = "Süreyi düzenle";
            timerEditBtn.MouseEnter += delegate { timerEditBtn.Opacity = 0.8; };
            timerEditBtn.MouseLeave += delegate { timerEditBtn.Opacity = 1; };
            timerEditBtn.MouseLeftButtonDown += (s, e) => { e.Handled = true; if (tmMode != "timer") return; if (tmEditing) EndTimerEdit(true); else BeginTimerEdit(); };
            // kutuya yalnizca rakam yazilir (dakika); yapistirilan metindeki rakam olmayanlar atilir
            timerEdit.PreviewTextInput += (s, e) => { foreach (char ch in e.Text) if (ch < '0' || ch > '9') { e.Handled = true; return; } };
            timerEdit.PreviewKeyDown += (s, e) => { if (e.Key == Key.Space) e.Handled = true; };
            timerEdit.TextChanged += delegate
            {
                string d = new string(timerEdit.Text.Where(ch => ch >= '0' && ch <= '9').ToArray());
                if (d != timerEdit.Text) { int c = timerEdit.CaretIndex; timerEdit.Text = d; timerEdit.CaretIndex = Math.Min(c, d.Length); }
            };
            timerEdit.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; EndTimerEdit(true); }
                else if (e.Key == Key.Escape) { e.Handled = true; EndTimerEdit(false); }
            };
            timerEdit.LostKeyboardFocus += delegate { EndTimerEdit(true); };
        }

        TextBox timerEdit; bool tmEditing; StackPanel timerStep; Border timerEditBtn; DispatcherTimer stepRepeat;

        // sureyi degistirir (calisirken bitis zamani kayar); en az 1 sn, en cok 99 saat
        void StepTimer(TimeSpan step)
        {
            if (tmMode != "timer") return;
            if (tmEditing) EndTimerEdit(true);
            if (tmRunning) { if ((tmEnd + step - DateTime.Now).TotalSeconds >= 1) tmEnd += step; }
            else { var t = tmRemain + step; if (t.TotalSeconds >= 1 && t.TotalHours < 100) { tmRemain = t; tmTotal = t; } }
            UpdateTimerUI();
        }
        Border StepButton(int glyph, string tip, int dir)
        {
            var b = new Border { Width = 26, Height = 22, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip, Margin = new Thickness(0, 1, 0, 1) };
            b.Child = NGlyph(glyph, 11, "#CCFFFFFF");
            b.MouseEnter += delegate { b.Background = NB("#1FFFFFFF"); };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; if (stepRepeat != null) stepRepeat.Stop(); };
            b.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                StepTimer(TimeSpan.FromMinutes(dir));
                if (stepRepeat == null) stepRepeat = new DispatcherTimer();
                stepRepeat.Stop(); stepRepeat.Interval = TimeSpan.FromMilliseconds(400);
                stepRepeat.Tag = dir;
                stepRepeat.Tick -= StepRepeatTick; stepRepeat.Tick += StepRepeatTick;
                stepRepeat.Start();
                b.CaptureMouse();
            };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (stepRepeat != null) stepRepeat.Stop(); b.ReleaseMouseCapture(); };
            b.LostMouseCapture += delegate { if (stepRepeat != null) stepRepeat.Stop(); };
            return b;
        }
        void StepRepeatTick(object s, EventArgs e)
        {
            stepRepeat.Interval = TimeSpan.FromMilliseconds(110);
            StepTimer(TimeSpan.FromMinutes((int)stepRepeat.Tag));
        }
        void BeginTimerEdit()
        {
            if (tmEditing || Hwnd == IntPtr.Zero) return;
            tmEditing = true;
            if (tmRunning) { tmRemain = tmEnd - DateTime.Now; tmRunning = false; }   // yazarken durur
            // yalnizca rakam: dakika (tam dakika degilse yukari yuvarlanir)
            timerEdit.Text = ((int)Math.Max(1, Math.Ceiling(tmRemain.TotalMinutes - 1e-9))).ToString();
            // kutu surenin yerini ve boyunu aynen alir: satirin yuksekligi ve oklarin yeri degismez
            timerEdit.Width = Math.Max(1, timerText.ActualWidth); timerEdit.Height = Math.Max(1, timerText.ActualHeight);
            timerText.Visibility = Visibility.Hidden; timerEdit.Visibility = Visibility.Visible;
            ((TextBlock)timerEditBtn.Child).Text = G(0xE73E); timerEditBtn.ToolTip = "Kaydet";
            holdUntil = DateTime.Now.AddHours(1);   // yazarken notch kapanmasin
            // notch normalde etkinlesmeyen bir pencere: klavye girisi icin gecici olarak etkinlesebilir yapilir
            KNative.MakeTool(Hwnd, false);
            try { Win.Activate(); } catch { }
            timerEdit.Focus(); Keyboard.Focus(timerEdit); timerEdit.SelectAll();
            UpdateTimerUI();
        }
        void EndTimerEdit(bool commit)
        {
            if (!tmEditing) return;
            tmEditing = false;
            if (commit)
            {
                var t = ParseTimer(timerEdit.Text);
                if (t.HasValue) { tmTotal = t.Value; tmRemain = t.Value; tmRunning = false; }
            }
            timerEdit.Visibility = Visibility.Collapsed; timerText.Visibility = Visibility.Visible;
            ((TextBlock)timerEditBtn.Child).Text = G(0xE70F); timerEditBtn.ToolTip = "Süreyi düzenle";
            KNative.MakeTool(Hwnd, true);
            holdUntil = DateTime.Now.AddSeconds(1);
            UpdateTimerUI();
        }
        // "12" = 12 dk, "7:30" = 7 dk 30 sn, "1:00:00" = 1 saat; gecersizse null
        static TimeSpan? ParseTimer(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var p = s.Trim().Replace('.', ':').Replace(',', ':').Split(':');
            int[] v = new int[p.Length];
            for (int i = 0; i < p.Length; i++) { int n; if (!int.TryParse(p[i].Trim(), out n) || n < 0) return null; v[i] = n; }
            TimeSpan t;
            if (v.Length == 1) t = TimeSpan.FromMinutes(v[0]);
            else if (v.Length == 2) t = TimeSpan.FromMinutes(v[0]) + TimeSpan.FromSeconds(v[1]);
            else if (v.Length == 3) t = TimeSpan.FromHours(v[0]) + TimeSpan.FromMinutes(v[1]) + TimeSpan.FromSeconds(v[2]);
            else return null;
            if (t.TotalSeconds < 1 || t.TotalHours >= 100) return null;
            return t;
        }

        void BuildMonth(bool force)
        {
            string mk = calMonth.ToString("yyyyMM") + "|" + DateTime.Today.ToString("yyyyMMdd");
            if (!force && mk == calKey && calGrid.Children.Count > 0) return;
            calKey = mk;
            calGrid.Children.Clear();
            var tr = Culture();
            calTitle.Text = tr.TextInfo.ToTitleCase(calMonth.ToString("MMMM yyyy", tr));
            var abbr = Lang.DayAbbrs;
            foreach (var d in abbr) { var t = NText(d, 10, "#77FFFFFF", FontWeights.SemiBold); t.HorizontalAlignment = HorizontalAlignment.Center; calGrid.Children.Add(t); }
            int offset = ((int)calMonth.DayOfWeek + 6) % 7;
            var today = DateTime.Today;
            for (int i = 0; i < 42; i++)
            {
                var day = calMonth.AddDays(i - offset);
                if (i >= 35 && day.Month != calMonth.Month) break;
                var b = new Border { Width = 24, Height = 19, CornerRadius = new CornerRadius(9.5) };
                string col = day.Month != calMonth.Month ? "#44FFFFFF" : (day.DayOfWeek == DayOfWeek.Sunday || day.DayOfWeek == DayOfWeek.Saturday) ? "#AAFFFFFF" : "#EEFFFFFF";
                TextBlock t;
                if (day == today) { b.Background = AccentB(); t = new TextBlock { Text = day.Day.ToString(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Ui.Brush("#FF111111"), VerticalAlignment = VerticalAlignment.Center }; }
                else t = NText(day.Day.ToString(), 11, col);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                b.Child = t;
                calGrid.Children.Add(b);
            }
        }

        static string FormatSpan(TimeSpan t, bool tenths)
        {
            if (t.TotalSeconds < 0) t = TimeSpan.Zero;
            if (t.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)Math.Floor(t.TotalHours), t.Minutes, t.Seconds);
            if (tenths) return string.Format("{0:00}:{1:00}.{2}", t.Minutes, t.Seconds, t.Milliseconds / 100);
            return string.Format("{0:00}:{1:00}", t.Minutes, t.Seconds);
        }
        static string FormatTimer(TimeSpan t)
        {
            if (t.TotalSeconds < 0) t = TimeSpan.Zero;
            int sec = (int)Math.Ceiling(t.TotalSeconds); int h = sec / 3600, m = sec % 3600 / 60, s = sec % 60;
            return h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, s) : string.Format("{0:00}:{1:00}", m, s);
        }
        TimeSpan Remain() { return tmRunning ? tmEnd - DateTime.Now : tmRemain; }

        void UpdateTimerUI()
        {
            if (tmMode == "timer")
            {
                var r = Remain();
                if (tmRunning && r.TotalMilliseconds <= 0)
                {
                    // sure doldu: ses, notch acilir (panel modunda zamanlayici simgesinin altinda)
                    tmRunning = false; tmRemain = tmTotal; tmDoneUntil = DateTime.Now.AddSeconds(6);
                    try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
                    holdUntil = DateTime.Now.AddSeconds(4);
                    if (On) { SetExpanded(true); SetPage(2); }
                    else if (!(expanded && page == 2) && App.Menu != null) ShowPanel(2, App.Menu.AnchorFor("timer"));
                    r = tmTotal;
                }
                timerText.Text = FormatTimer(r);
                ((TextBlock)timerPlay.Child).Text = G(tmRunning ? 0xE769 : 0xE768);
            }
            else
            {
                timerText.Text = FormatSpan(sw.Elapsed, true);
                ((TextBlock)timerPlay.Child).Text = G(sw.IsRunning ? 0xE769 : 0xE768);
            }
            modeTimer.Background = tmMode == "timer" ? NB("#33FFFFFF") : NB("#0AFFFFFF");
            modeSw.Background = tmMode == "sw" ? NB("#33FFFFFF") : NB("#0AFFFFFF");
            presets.Visibility = tmMode == "timer" ? Visibility.Visible : Visibility.Hidden;
            // oklar ve duzenle dugmesi yalnizca zamanlayicida (kronometrede yer tutar, sure kaymaz)
            if (timerStep != null) timerStep.Visibility = tmMode == "timer" ? Visibility.Visible : Visibility.Hidden;
            if (timerEditBtn != null) timerEditBtn.Visibility = tmMode == "timer" ? Visibility.Visible : Visibility.Hidden;
        }

        void TimerAction(string a)
        {
            if (a == "toggle")
            {
                if (tmMode == "timer")
                {
                    if (tmRunning) { tmRemain = tmEnd - DateTime.Now; tmRunning = false; }
                    else { if (tmRemain.TotalSeconds <= 0) tmRemain = tmTotal; tmEnd = DateTime.Now + tmRemain; tmRunning = true; }
                }
                else { if (sw.IsRunning) sw.Stop(); else sw.Start(); }
            }
            else if (a == "reset") { if (tmMode == "timer") { tmRunning = false; tmRemain = tmTotal; } else sw.Reset(); }
            UpdateTimerUI();
        }

        // menu cubugundaki zamanlayici ogesinin metni ("" = calismiyor)
        public string TimerLiveText()
        {
            if (tmDoneUntil > DateTime.Now) return "Süre doldu";
            if (tmRunning) return FormatTimer(Remain());
            if (tmMode == "sw" && sw.IsRunning) return FormatSpan(sw.Elapsed, false);
            return "";
        }

        // ================================================================ RAF
        // Raf diske Windows DPAPI ile sifreli yazilir (rafa birakilan metinler sifre, kod vb. olabilir); dosya baska kullanicida acilmaz.
        class ShelfItem { public string Kind, Value; }
        readonly List<ShelfItem> shelf = new List<ShelfItem>();
        readonly HashSet<string> shelfFresh = new HashSet<string>();
        Point? dragStart;
        static readonly string[] RiskyExt = { ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".msi", ".msp", ".scr", ".pif", ".lnk", ".reg", ".cpl", ".jar", ".appref-ms", ".application" };
        string ShelfPath { get { return System.IO.Path.Combine(App.Root, "shelf.dat"); } }

        void BuildShelf()
        {
            ((TextBlock)E["ShelfClear"]).MouseLeftButtonUp += (s, e) => { shelf.Clear(); SaveShelf(); RenderShelf(); e.Handled = true; };
            try
            {
                string json = null;
                if (File.Exists(ShelfPath))
                    json = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(ShelfPath).Trim()), null, DataProtectionScope.CurrentUser));
                if (!string.IsNullOrEmpty(json))
                {
                    var arr = new JavaScriptSerializer().DeserializeObject(json);
                    var list = arr as object[] ?? new object[] { arr };
                    foreach (var o in list)
                    {
                        var d = o as Dictionary<string, object>; if (d == null) continue;
                        string k = Convert.ToString(d.ContainsKey("kind") ? d["kind"] : ""), v = Convert.ToString(d.ContainsKey("value") ? d["value"] : "");
                        if (k != "file" && k != "text") continue;
                        // ag yollarinin varligi kontrol edilmez (sunucuya baglanmamak icin); yerel dosya silindiyse raftan duser
                        if (k == "text" || Icons.IsRemote(v) || File.Exists(v) || Directory.Exists(v)) AddShelf(k, v, false);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Raf okunamadi: " + ex.Message); }
            RenderShelf();
        }

        // Ayarlar -> Sistem -> "Rafi temizle"
        public void ClearShelf() { shelf.Clear(); SaveShelf(); RenderShelf(); }

        void SaveShelf()
        {
            if (ShotMode) return;
            try
            {
                var arr = shelf.Select(x => new Dictionary<string, object> { { "kind", x.Kind }, { "value", x.Value } }).ToArray();
                string json = new JavaScriptSerializer().Serialize(arr);
                File.WriteAllText(ShelfPath, Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(json), null, DataProtectionScope.CurrentUser)), Encoding.ASCII);
            }
            catch (Exception ex) { Log.Write("Raf kaydedilemedi: " + ex.Message); }
        }

        void AddShelf(string kind, string value, bool save)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (shelf.Any(x => x.Kind == kind && x.Value == value)) return;
            if (shelf.Count >= 10) shelf.RemoveAt(0);
            shelf.Add(new ShelfItem { Kind = kind, Value = value });
            if (save) { shelfFresh.Add(value); SaveShelf(); RenderShelf(); }
        }

        static bool ConfirmOpen(string path)
        {
            string ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant();
            bool remote = Icons.IsRemote(path);
            if (!RiskyExt.Contains(ext) && !remote) return true;
            string why = Lang.L(remote ? "Bu dosya bir ağ konumunda." : "Bu bir program ya da betik dosyası (" + ext + ").");
            return MessageBox.Show(why + "\n\n" + path + "\n\n" + Lang.L("Çalıştırmak istediğinden emin misin?"), "Kovan", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        void RenderShelf()
        {
            shelfPanel.Children.Clear(); int fresh = 0;
            bool has = shelf.Count > 0;
            E["ShelfHint"].Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            shelfDash.Visibility = E["ShelfHint"].Visibility;
            E["ShelfClear"].Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < shelf.Count; i++)
            {
                var it = shelf[i];
                var b = new Border { Width = 76, Height = 80, Margin = new Thickness(2), CornerRadius = new CornerRadius(12), Background = NB("#00FFFFFF") };
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                string name;
                if (it.Kind == "file")
                {
                    name = System.IO.Path.GetFileName(it.Value.TrimEnd('\\')); if (string.IsNullOrEmpty(name)) name = it.Value;
                    BitmapSource src = null; try { src = Icons.FileIcon(it.Value); } catch { }
                    if (src != null) sp.Children.Add(new Image { Source = src, Width = 36, Height = 36 });
                    else sp.Children.Add(Ui.Glyph(0xE8B7, 30, Ui.Accent));
                    b.ToolTip = it.Value;
                }
                else
                {
                    name = Regex.Replace(it.Value, @"\s+", " ").Trim();
                    sp.Children.Add(Ui.Glyph(0xE8C8, 28, Ui.Accent));
                    b.ToolTip = it.Value.Substring(0, Math.Min(300, it.Value.Length));
                }
                var t = NText(name, 10, "#DDFFFFFF"); t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextAlignment = TextAlignment.Center;
                t.HorizontalAlignment = HorizontalAlignment.Center; t.MaxWidth = 70; t.Margin = new Thickness(0, 6, 0, 0);
                sp.Children.Add(t);
                b.Child = sp;
                b.MouseEnter += delegate { b.Background = NB("#1AFFFFFF"); };
                b.MouseLeave += delegate { b.Background = NB("#00FFFFFF"); };
                var item = it;
                b.MouseLeftButtonDown += (s, e) =>
                {
                    if (e.ClickCount >= 2)
                    {
                        try
                        {
                            if (item.Kind == "file") { if (ConfirmOpen(item.Value)) Process.Start(new ProcessStartInfo(item.Value) { UseShellExecute = true }); }
                            else Clipboard.SetText(item.Value);   // metin asla calistirilmaz, yalnizca panoya kopyalanir
                        }
                        catch (Exception ex) { Log.Write("Raf ac: " + ex.Message); }
                        dragStart = null;
                    }
                    else dragStart = e.GetPosition(b);
                    e.Handled = true;
                };
                b.MouseMove += (s, e) =>
                {
                    if (dragStart.HasValue && e.LeftButton == MouseButtonState.Pressed)
                    {
                        var p = e.GetPosition(b);
                        if (Math.Abs(p.X - dragStart.Value.X) + Math.Abs(p.Y - dragStart.Value.Y) > 5)
                        {
                            dragStart = null;
                            var data = new DataObject();
                            if (item.Kind == "file") data.SetData(DataFormats.FileDrop, new[] { item.Value }); else data.SetText(item.Value);
                            try { DragDrop.DoDragDrop(b, data, DragDropEffects.Copy | DragDropEffects.Move); } catch { }
                        }
                    }
                };
                b.MouseRightButtonUp += (s, e) => { shelf.Remove(item); SaveShelf(); RenderShelf(); e.Handled = true; };
                shelfPanel.Children.Add(b);
                if (shelfFresh.Contains(it.Value))
                {
                    // birakilan oge: kucukten buyuyerek, hafif esneyip yerine oturur
                    var pop = new BackEase { Amplitude = 0.55, EasingMode = EasingMode.EaseOut };
                    b.RenderTransformOrigin = new Point(0.5, 0.5);
                    var st = new ScaleTransform(0.3, 0.3); b.RenderTransform = st; b.Opacity = 0;
                    int dl = 60 * fresh++;
                    A(st, ScaleTransform.ScaleXProperty, 1, 420, pop, dl); A(st, ScaleTransform.ScaleYProperty, 1, 420, pop, dl);
                    A(b, UIElement.OpacityProperty, 1, 220, null, dl);
                }
            }
            shelfFresh.Clear();
        }

        // rafa surukleme suruyor: kesik cizgili alan vurgu renginde belirir ve nabiz gibi atar
        bool shelfFxOn; Brush shelfDashStroke;
        void SetShelfDragFx(bool on)
        {
            if (on)
            {
                shelfFxUntil = DateTime.Now.AddMilliseconds(400);
                if (shelfFxOn) return;
                shelfFxOn = true;
                if (shelfDashStroke == null) shelfDashStroke = shelfDash.Stroke;
                shelfDash.Stroke = AccentB(); shelfDash.StrokeThickness = 2;
                var fc = (Color)ColorConverter.ConvertFromString(Ui.Accent); fc.A = 0x1F;
                shelfDash.Fill = new SolidColorBrush(fc);
                shelfDash.Visibility = Visibility.Visible; shelfDash.Opacity = 1;
                var a = new DoubleAnimation(1, 0.45, new Duration(TimeSpan.FromMilliseconds(520))) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Ui.Soft };
                shelfDash.BeginAnimation(UIElement.OpacityProperty, a);
            }
            else
            {
                if (!shelfFxOn) return;
                shelfFxOn = false; shelfFxUntil = null;
                shelfDash.BeginAnimation(UIElement.OpacityProperty, null); shelfDash.Opacity = 1;
                if (shelfDashStroke != null) shelfDash.Stroke = shelfDashStroke;
                shelfDash.StrokeThickness = 1.2; shelfDash.Fill = null;
                shelfDash.Visibility = shelf.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        // dock'taki raf karosuna birakilan dosya / metin
        public void DropToShelf(IDataObject d)
        {
            SetShelfDragFx(false);
            try
            {
                if (d.GetDataPresent(DataFormats.FileDrop)) foreach (var f in (string[])d.GetData(DataFormats.FileDrop)) AddShelf("file", f, true);
                else if (d.GetDataPresent(DataFormats.UnicodeText)) AddShelf("text", (string)d.GetData(DataFormats.UnicodeText), true);
            }
            catch (Exception ex) { Log.Write("Raf karosu: " + ex.Message); }
            collapseAt = DateTime.Now.AddMilliseconds(1600);
        }

        // menu cubugundaki raf ogesine surukleyince raf paneli acilsin
        public void ShelfDragEnter(FrameworkElement anchor)
        {
            if (!(expanded && page == 3)) ShowPanel(3, anchor);
            collapseAt = DateTime.Now.AddMilliseconds(2500);
        }

        // ================================================================ test: resimler
        public void SaveShots(string prefix)
        {
            var root = (FrameworkElement)Win.Content;
            if (On)
            {
                Win.Left = -30000; Win.Top = -30000; if (!Win.IsVisible) Win.Show();
                Render(root, prefix + "-compact.png", Win.Width, 60);
                expanded = true; island.CornerRadius = radOpen;
                island.BeginAnimation(FrameworkElement.WidthProperty, null); island.BeginAnimation(FrameworkElement.HeightProperty, null);
                island.Width = ExpW; island.Height = ExpH;
                compact.BeginAnimation(UIElement.OpacityProperty, null); compact.Opacity = 0;
                expandedG.BeginAnimation(UIElement.OpacityProperty, null); expandedG.Opacity = 1;
                SetHead();
            }
            else
            {
                Win.Left = -30000; Win.Top = -30000; Win.Show(); expanded = true; SetHead();
            }
            string[] names = { "media", "status", "timer", "shelf" };
            for (int i = 0; i < 4; i++)
            {
                SetPage(i);
                if (!On) { panelTitle.Text = PanelTitles[i]; island.Width = PanelW(); island.Height = i == 1 || i == 2 ? double.NaN : ExpH; }
                pages[i].BeginAnimation(UIElement.OpacityProperty, null); pages[i].Opacity = 1;
                if (i == 1) { System.Threading.Thread.Sleep(300); UpdateStatus(); }   // islemci olcumu iki ornek arasindaki farka bakar
                Render(root, prefix + "-" + names[i] + ".png", Win.Width, Win.Height);
                if (i == 2)
                {
                    // duzenleme hali (pencere etkinlestirilmeden, yalnizca gorunus): yukseklik ve oklarin yeri degismemeli
                    timerEdit.Text = "12"; timerEdit.Width = timerText.ActualWidth; timerEdit.Height = timerText.ActualHeight;
                    timerText.Visibility = Visibility.Hidden; timerEdit.Visibility = Visibility.Visible; ((TextBlock)timerEditBtn.Child).Text = G(0xE73E);
                    Render(root, prefix + "-timer-edit.png", Win.Width, Win.Height);
                    timerEdit.Visibility = Visibility.Collapsed; timerText.Visibility = Visibility.Visible; ((TextBlock)timerEditBtn.Child).Text = G(0xE70F);
                }
            }
            Win.Hide();
        }

        static void Render(FrameworkElement el, string file, double w, double h)
        {
            Lang.ConvertTree(el);
            el.UpdateLayout();
            el.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);
            int W = (int)Math.Ceiling(w), H = (int)Math.Ceiling(h);
            var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(Ui.Brush("#FF5A6B7A"), null, new Rect(0, 0, W, H));
            rtb.Render(dv); rtb.Render(el);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(file)) enc.Save(fs);
        }
    }
}
