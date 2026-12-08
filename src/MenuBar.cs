// Menu cubugu (ust): PowerShell surumundeki "MENU CUBUGU" bolumunun C# karsiligi.
// Tasinanlar: ekranin ustunde yer ayirma, boyut, etkin uygulamanin adi, sistem tepsisi / Wi-Fi / ses / pil / saat ogeleri,
// duvar kagidina gore yazi rengi, siyah arka plan (koyuluk) ve bulaniklik.
// Ogeler Kovan'in kendi panellerini acar (src\Panels.cs).
// Notch kapaliyken notch'un ozellikleri (medya, durum, zamanlayici, raf) tepsi okunun sagindaki ogelerden acilir.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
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
    public partial class MenuBar
    {
        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Kovan Menü Çubuğu' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        Topmost='True' ShowInTaskbar='False' ShowActivated='False' ResizeMode='NoResize' Height='32'
        FontFamily='Segoe UI Variable Text, Segoe UI' Foreground='White' UseLayoutRounding='True'>
  <Border x:Name='MbRoot' Background='#01000000'>
    <Grid Margin='8,0,8,0'>
      <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
      <StackPanel x:Name='MbLeft' Orientation='Horizontal' VerticalAlignment='Center'>
        <TextBlock x:Name='MbApp' FontWeight='SemiBold' FontSize='13' Margin='8,0,0,0' VerticalAlignment='Center'/>
      </StackPanel>
      <StackPanel x:Name='MbRight' Grid.Column='2' Orientation='Horizontal' VerticalAlignment='Center'/>
    </Grid>
  </Border>
</Window>";

        public Window Win;
        public IntPtr Hwnd;
        public bool ShotMode;
        public bool On;
        readonly Settings S;
        Border root; StackPanel left, right; TextBlock app, tray, net, vol, bat, batText, clock; Border trayItem, quickItem, volItem, wifiItem, clockItem;
        readonly Dictionary<string, Border> extras = new Dictionary<string, Border>();
        // ek ogeler (hava durumu, Bluetooth, ucak modu ...): simgeleri ve panelleri (src\QuickPanels.cs)
        readonly Dictionary<string, Border> qItems = new Dictionary<string, Border>(); readonly Dictionary<string, TextBlock> qGlyphs = new Dictionary<string, TextBlock>();
        readonly Dictionary<string, MenuPanel> qPanels = new Dictionary<string, MenuPanel>(); TextBlock weatherText; WeatherIcon weatherIcon; TextBlock mediaGlyph, timerGlyph, timerText; bool? mediaShown; DateTime liveAt = DateTime.MinValue;
        readonly ScaleTransform scaleTf = new ScaleTransform(1, 1);
        double scale = 1, dpi = 1; int height = 32;
        bool? darkL, darkR;
        string wpKey, blurKey = "", clockKey, batKey, volKey;
        DateTime? lumaAt; DateTime appAt = DateTime.MinValue, slowAt = DateTime.MinValue; DateTime? overflowUntil;
        int slowCount;
        DispatcherTimer timer;
        static readonly int SelfPid = Process.GetCurrentProcess().Id;
        static readonly Dictionary<string, string> AppNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Brush FgLight = Ui.Brush("#FFFFFFFF"), FgDark = Ui.Brush("#FF161618");
        static readonly Brush HoverLight = Ui.Brush("#26FFFFFF"), HoverDark = Ui.Brush("#1F000000"), Clear = Ui.Brush("#00FFFFFF");

        public int Height { get { return height; } }

        public MenuBar(Settings s)
        {
            S = s;
            Win = (Window)XamlReader.Parse(Xaml);
            root = (Border)Win.FindName("MbRoot"); left = (StackPanel)Win.FindName("MbLeft"); right = (StackPanel)Win.FindName("MbRight"); app = (TextBlock)Win.FindName("MbApp");
            dpi = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth;
            scale = S.Num("menuScale", 1.0, 0.8, 1.5); height = (int)Math.Round(32 * scale);
            left.LayoutTransform = scaleTf; right.LayoutTransform = scaleTf;
            // boyut cubugun yuksekligini degistirir; simgeler ve yazilar da yukseklikle orantili buyur/kuculur, dikeyde ortalanir
            scaleTf.ScaleX = scale; scaleTf.ScaleY = scale; Win.Height = height;

            // gizli ogeler oku: gozu kapali ogeler bunun icindedir; uzerine gelince sola kayarak acilir
            moreItem = new Border { Height = 22, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(2, 0, 0, 0), CornerRadius = new CornerRadius(11), Background = Clear, Cursor = Cursors.Hand, ToolTip = "Gizli öğeler", Visibility = Visibility.Collapsed };
            moreIcon = MoreIcon(); moreItem.Child = moreIcon;   // dolgulu daire, icinde bos (oyuk) sola bakan ok
            // ayarlarin Notch ve Araclar sekmesi acikken acilmaz; diger ogeler gibi surukleyerek yeri degistirilir
            moreItem.MouseEnter += delegate { moreItem.Background = darkR == true ? HoverDark : HoverLight; if (!moreOpen && !ExtrasEdit) SetMore(true); };
            moreItem.MouseLeave += delegate { moreItem.Background = moreOpen || ExtrasEdit ? (darkR == true ? HoverDark : HoverLight) : Clear; };
            moreItem.MouseLeftButtonUp += (s2, e) => { e.Handled = true; if (!ExtrasEdit) SetMore(!moreOpen); };
            right.Children.Add(moreItem);
            // sistem tepsisi | Wi-Fi | ses | pil | tarih-saat
            trayItem = Item("tray", "Sistem tepsisi"); tray = Glyph(0xE70D, 12); Panel(trayItem).Children.Add(tray);
            // notch kapaliyken notch'un ozellikleri tepsi okunun sagindaki simgelerle acilir (her biri ayarlardan acilip kapatilabilir)
            extras["media"] = Item("xmedia", "Medya"); mediaGlyph = Glyph(0xEC4F, 16); Panel(extras["media"]).Children.Add(mediaGlyph);
            extras["status"] = Item("xstatus", "Durum: işlemci, bellek, disk, ağ"); Panel(extras["status"]).Children.Add(Glyph(0xE9D9, 16));
            extras["timer"] = Item("xtimer", "Zamanlayıcı"); timerGlyph = Glyph(0xE916, 16); Panel(extras["timer"]).Children.Add(timerGlyph);
            timerText = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            timerText.Typography.NumeralAlignment = FontNumeralAlignment.Tabular; Panel(extras["timer"]).Children.Add(timerText);
            extras["shelf"] = Item("xshelf", "Raf (dosya veya metni buraya sürükle)"); Panel(extras["shelf"]).Children.Add(Glyph(0xE7B8, 16));
            var shelfItem = extras["shelf"]; shelfItem.AllowDrop = true;
            shelfItem.DragEnter += (o, e) => { if (App.NotchUi != null) App.NotchUi.ShelfDragEnter(shelfItem); e.Effects = DragDropEffects.Copy; };
            shelfItem.DragOver += (o, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
            foreach (var k in Quick.Keys)
            {
                var qi = qItems[k] = Item(k, Quick.Name(k));
                if (k != "weather") { var qg = qGlyphs[k] = Glyph(Quick.Glyph(k), 16); Quick.ApplyFont(qg, k); Panel(qi).Children.Add(qg); }
                else
                {
                    // hava durumu: diger simgelerle ayni ince cizgi stilinde vektor simge (gece ay, gunduz gunes ...)
                    weatherIcon = new WeatherIcon(16) { VerticalAlignment = VerticalAlignment.Center };
                    Panel(qi).Children.Add(weatherIcon);
                    weatherText = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
                    Panel(qi).Children.Add(weatherText);
                }
            }
            UpdateExtras();
            var wi = wifiItem = Item("wifi", "Wi-Fi ağları"); net = Glyph(0xE701, 16); Panel(wi).Children.Add(net);
            volItem = Item("sound", "Ses"); vol = Glyph(0xE995, 16); Panel(volItem).Children.Add(vol);
            quickItem = Item("quick", "Pil, güç modu ve parlaklık"); bat = Glyph(0xEBAA, 16); Panel(quickItem).Children.Add(bat);
            batText = new TextBlock { FontSize = 12, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; Panel(quickItem).Children.Add(batText);
            var ci = clockItem = Item("clock", "Saat ve takvim");
            clock = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            clock.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
            Panel(ci).Children.Add(clock);
            UpdateExtras();     // butun ogeler kuruldu: dock'la ortak sira
            HookExtrasDrag();

            SetSideColor("L", Ui.Light); SetSideColor("R", Ui.Light);
            darkL = null; darkR = null;   // ilk olcumde esik ortadan baslasin
            SetBg();
            KNative.HookNet();
            Win.SourceInitialized += delegate { Hwnd = new WindowInteropHelper(Win).Handle; KNative.MakeTool(Hwnd, true); };
        }

        static TextBlock Glyph(int code, double size)
        {
            // renk verilmez: menu cubugunun yazi rengini miras alir
            return new TextBlock { FontFamily = Ui.IconFont, Text = char.ConvertFromUtf32(code), FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
        static StackPanel Panel(Border b) { return (StackPanel)b.Child; }

        Border Item(string tag, string tip)
        {
            var b = new Border { Height = 22, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(2, 0, 0, 0), CornerRadius = new CornerRadius(11), Background = Clear, Cursor = Cursors.Hand, Tag = tag, ToolTip = tip };
            b.Child = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            b.MouseEnter += delegate { b.Background = darkR == true ? HoverDark : HoverLight; };
            b.MouseLeave += delegate { b.Background = ExtrasEdit ? (darkR == true ? HoverDark : HoverLight) : Clear; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (ExtrasEdit && Dock.DsKeys.Contains(KeyFor(b))) return; Invoke(tag); };   // ayarlarda siralarken panel acilmaz
            right.Children.Add(b);
            return b;
        }

        // ================================================================ acma / kapama
        public void Show()
        {
            On = true;
            SetPosition();
            if (ShotMode) { Win.Top = -30000; }
            Win.Show();
            if (!ShotMode)
            {
                var px = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                KNative.AppBarTop(Hwnd, px.Left, px.Right, (int)Math.Ceiling(height * dpi));
                SetPosition();
            }
            UpdateStatus(); UpdateApp();
            if (ShotMode) return;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate { Tick(); };
            timer.Start();
            ScheduleWarm();
        }

        // menu cubugu kapaliyken: pencere gosterilmez ama durum (ses, pil, Wi-Fi) ve paneller calisir; ogeler dock'ta durur
        public void StartHidden()
        {
            On = false;
            UpdateStatus();
            if (ShotMode) return;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate { Tick(); };
            timer.Start();
            ScheduleWarm();
        }

        public void Close()
        {
            try { if (warmTimer != null) warmTimer.Stop(); } catch { }
            try { if (timer != null) timer.Stop(); if (Hwnd != IntPtr.Zero && !ShotMode) KNative.AppBarRemove(Hwnd); } catch { }
            foreach (var p in Panels()) try { if (p.Win != null) p.Win.Close(); } catch { }   // panel pencereleri de (yeniden kurulurken eskileri kalmasin)
            try { Win.Close(); } catch { }
            On = false;
        }

        // uykudan uyaninca: ekranin ustundeki yer yeniden ayrilir, konum, yazi rengi ve bulaniklik yenilenir
        public void Resume()
        {
            if (On && !ShotMode && Hwnd != IntPtr.Zero)
            {
                try { dpi = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth; } catch { }
                var px = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                KNative.AppBarTop(Hwnd, px.Left, px.Right, (int)Math.Ceiling(height * dpi));
                SetPosition();
            }
            darkL = null; darkR = null; wpKey = null; lumaAt = null;
            SetBg();
            UpdateBlur(true);
            UpdateStatus();
        }

        // tam ekran uygulama (video, oyun) ondeyken menu cubugu gizlenir (dock ve notch da); cikinca geri gelir.
        // Ekranin ustunde ayrilan yer (AppBar) kalir: tam ekran pencere zaten butun ekrani kaplar.
        bool fsHidden;
        void UpdateFullscreen()
        {
            if (!On || ShotMode || Win == null) return;
            bool fs = KNative.FullscreenFg();
            if (fs == fsHidden) return;
            fsHidden = fs;
            try
            {
                if (fs) { HidePanels(); Win.Hide(); }
                else { Win.ShowActivated = false; Win.Show(); SetPosition(); UpdateApp(); }
            }
            catch (Exception ex) { Log.Write("Menu cubugu tam ekran: " + ex.Message); }
        }

        void SetPosition()
        {
            Win.Left = 0; Win.Top = ShotMode ? -30000 : 0;
            Win.Width = SystemParameters.PrimaryScreenWidth;
        }

        void Tick()
        {
            var now = DateTime.Now;
            if (On && (now - appAt).TotalMilliseconds >= 380) { appAt = now; UpdateFullscreen(); if (!fsHidden) UpdateApp(); }
            if (overflowUntil.HasValue) { if (now < overflowUntil.Value) MoveTrayOverflow(); else overflowUntil = null; }
            foreach (var p in Panels()) try { p.FastTick(); p.Follow(); } catch (Exception ex) { Log.Write("Panel: " + ex.Message); }
            CheckMore(now);
            if ((now - liveAt).TotalMilliseconds >= 240) { liveAt = now; try { UpdateExtrasLive(); } catch (Exception ex) { Log.Write("Menu ogeleri: " + ex.Message); } }
            if ((now - slowAt).TotalMilliseconds >= 1000)
            {
                slowAt = now; slowCount++;
                if (KNative.Resumed) { KNative.Resumed = false; App.OnResume(); }
                UpdateStatus();
                if (slowCount % 3 == 0) try { Theme.CheckSystem(S); } catch (Exception ex) { Log.Write("Tema: " + ex.Message); }
                if (!On && App.Dock != null) App.Dock.UpdateStatusTiles();   // menu cubugu kapaliyken dock'taki karolar guncel kalir
                foreach (var p in Panels()) if (p.IsOpen) try { p.Tick(); } catch (Exception ex) { Log.Write("Panel: " + ex.Message); }
                try { Quick.StateTick(S, false); Weather.Tick(S, false); } catch (Exception ex) { Log.Write("Ek ogeler: " + ex.Message); }
                try { UpdateContrast(); } catch (Exception ex) { Log.Write("Menu kontrast: " + ex.Message); }
                UpdateBlur(false);
            }
        }

        // ================================================================ ogeler
        // Kovan'in kendi panelleri: ilk tiklamada kurulur
        SoundPanel soundP; ClockPanel clockP; BatteryPanel batP; WifiPanel wifiP; TrayPanel trayP;
        // panelleri bosta onceden kur ve bir kez ekran disinda ciz: ilk acilis (XAML ayrıştırma, ilk cizim) takilmasin
        // ek ogelerin (hava durumu, Bluetooth ...) panelleri de: gorunur olanlar; ayarlardan sonradan acilan da kurulur.
        // Verisi arka planda okunan paneller (Bluetooth cihazlari, etkin nokta ...) ilk acilista dolu gelsin diye Preload.
        DispatcherTimer warmTimer;
        readonly HashSet<string> warmed = new HashSet<string>();
        void ScheduleWarm() { ScheduleWarm(4000); }
        void ScheduleWarm(int delayMs)
        {
            if (ShotMode) return;
            if (warmTimer != null && warmTimer.IsEnabled) return;
            warmTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(delayMs) };
            warmTimer.Tick += delegate
            {
                warmTimer.Interval = TimeSpan.FromMilliseconds(400);
                Quick.RefreshProcs();
                string tag = new[] { "clock", "sound", "quick", "wifi" }.Concat(Quick.Keys.Where(k => Quick.Visible(S, k))).FirstOrDefault(k => !warmed.Contains(k));
                if (tag == null) { warmTimer.Stop(); return; }
                warmed.Add(tag);
                try
                {
                    var p = PanelFor(tag);
                    if (p != null && !p.IsOpen) { p.Warm(); var qp = p as QuickPanel; if (qp != null) qp.Preload(); }
                }
                catch (Exception ex) { Log.Write("Panel on kurulum (" + tag + "): " + ex.Message); }
            };
            warmTimer.Start();
        }

        public MenuPanel PanelFor(string tag)
        {
            switch (tag)
            {
                case "sound": if (soundP == null) soundP = new SoundPanel { Anchor = volItem }; return soundP;
                case "clock": if (clockP == null) clockP = new ClockPanel { Anchor = clockItem }; return clockP;
                case "quick": if (batP == null) batP = new BatteryPanel { Anchor = quickItem }; return batP;
                case "wifi": if (wifiP == null) wifiP = new WifiPanel { Anchor = wifiItem }; return wifiP;
                case "tray": if (trayP == null) trayP = new TrayPanel { Anchor = trayItem, Fallback = OpenTrayOverflow }; return trayP;
            }
            if (Quick.Is(tag))
            {
                MenuPanel qp;
                if (!qPanels.TryGetValue(tag, out qp)) { qp = Quick.Create(tag); if (qp == null) return null; qp.Anchor = qItems[tag]; qPanels[tag] = qp; }
                return qp;
            }
            return null;
        }
        // canli tema degisimi: menu cubugu duvar kagidina gore renklenir, yalnizca paneller cevrilir
        // dil degisimi: saat (gun/ay adlari), pil yuzdesi ve ses ipucu yeni dilde yeniden yazilir; acik panel kapanir
        public void ApplyLang()
        {
            clockKey = null; volKey = null; batKey = null; UpdateStatus();
            foreach (var p in Panels()) if (p.IsOpen) p.Win.Hide();
        }
        public void ApplyTheme() { foreach (var p in Panels()) try { p.ApplyTheme(); } catch (Exception ex) { Log.Write("Panel temasi: " + ex.Message); } }
        public void RefreshPanelBg() { foreach (var p in Panels()) try { p.RefreshBg(); } catch (Exception ex) { Log.Write("Panel arka plani: " + ex.Message); } }
        IEnumerable<MenuPanel> Panels() { return new MenuPanel[] { soundP, clockP, batP, wifiP, trayP }.Concat(qPanels.Values).Where(p => p != null).ToList(); }

        static readonly string[] ExtraKeys = { "media", "status", "timer", "shelf" };
        static readonly string[] ExtraTags = { "xmedia", "xstatus", "xtimer", "xshelf" };
        void Invoke(string tag) { InvokeFrom(tag, null); }

        // paneli ac / kapat; anchor: panelin hizalanacagi oge (menu cubugu kapaliyken dock'taki karo)
        public void InvokeFrom(string tag, FrameworkElement anchor)
        {
            try
            {
                // menu cubugu kapaliyken (kisayol vb. ile) acilan panel dock'taki karonun yaninda
                if (anchor == null && !On && App.Dock != null) anchor = App.Dock.FreshTileFor(tag);
                int xi = Array.IndexOf(ExtraTags, tag);
                if (xi >= 0) { if (App.NotchUi != null) App.NotchUi.ShowPanel(xi, anchor ?? extras[ExtraKeys[xi]]); return; }
                if (App.NotchUi != null) App.NotchUi.ClosePanel();
                if (Quick.Direct(tag)) { HidePanels(); Quick.InvokeDirect(tag); return; }
                var p = PanelFor(tag); if (p == null) return;
                p.Anchor = anchor ?? DefaultAnchor(tag);
                p.Toggle();
            }
            catch (Exception ex) { Log.Write("Menu cubugu paneli (" + tag + "): " + ex); }
        }

        FrameworkElement DefaultAnchor(string tag)
        {
            Border qb; if (qItems.TryGetValue(tag, out qb)) return qb;
            switch (tag) { case "sound": return volItem; case "clock": return clockItem; case "quick": return quickItem; case "wifi": return wifiItem; default: return trayItem; }
        }

        public bool PanelOpenFor(string tag)
        {
            int xi = Array.IndexOf(ExtraTags, tag);
            if (xi >= 0) return App.NotchUi != null && App.NotchUi.PanelOpen(xi);
            MenuPanel p = null;
            switch (tag) { case "sound": p = soundP; break; case "clock": p = clockP; break; case "quick": p = batP; break; case "wifi": p = wifiP; break; case "tray": p = trayP; break; default: qPanels.TryGetValue(tag, out p); break; }
            return p != null && p.IsOpen;
        }

        // notch ozelliginin paneli icin hizalanacak oge: menu cubugundaki simge ya da (menu cubugu kapaliyken) dock'taki karo
        public FrameworkElement AnchorFor(string key)
        {
            if (On) return ExtraItem(key);
            return App.Dock != null ? App.Dock.StatusTile(key) : null;
        }

        // dock karolari icin menu cubugundaki simgenin durumu
        public bool HasBattery { get { return hasBattery; } }
        public void TileState(string k, out string glyph, out double opacity, out string tip)
        {
            glyph = null; opacity = 1; tip = null;
            switch (k)
            {
                case "wifi": glyph = net.Text; opacity = net.Opacity; tip = "Wi-Fi"; break;
                case "sound": glyph = vol.Text; tip = volItem.ToolTip as string; break;
                case "battery": glyph = bat.Text; tip = "Pil · " + batText.Text; break;
            }
        }

        // notch paneli acilinca menu cubugunun diger panelleri kapanir
        public void HidePanels()
        {
            foreach (var p in Panels())
                if (p.IsOpen) { var tp = p as TrayPanel; if (tp != null) tp.Close(); else p.Win.Hide(); }
        }
        public Border ExtraItem(string key) { Border b; return extras.TryGetValue(key, out b) ? b : null; }

        // menu cubugu ogelerinin sirasi dock'la ortaktir (Dock.DsOrder: tepsi, Wi-Fi, ses, pil, saat ve notch ozellikleri);
        // notch ozelliklerinin gorunurlugu: notch kapaliysa, mbMedia/mbStatus/mbTimer/mbShelf
        public void UpdateExtras()
        {
            SyncSlots();
            var col = Dock.Collapsed(S);
            bool gather = col.Count > 0;   // ayarlarda goz kapatilinca menu cubugunda aninda okun icine girer
            if (reorder == null || !reorder.Active)
            {
                var normal = new List<Border>();
                foreach (var k in Dock.DsOrder(S)) { var el = ItemFor(k); if (el != null && right.Children.Contains(el)) normal.Add(el); }
                // gizli ogeler okun hemen sagina toplanir: acilinca ok sola kayar, ogeler onun yerinde belirir
                var els = new List<Border>();
                // simgenin yeri: mbMoreBefore = sagindaki ilk ogenin anahtari ("" en sagda, yoksa en solda)
                var vis = normal.Where(b => !col.Contains(KeyFor(b))).ToList();
                int pos = MorePos(vis);
                els.AddRange(vis.Take(pos));
                if (moreItem != null) els.Add(moreItem);
                els.AddRange(normal.Where(b => col.Contains(KeyFor(b))));
                els.AddRange(vis.Skip(pos));
                var now = right.Children.OfType<Border>().Where(els.Contains).ToList();
                if (els.Count > 0 && !now.SequenceEqual(els))
                {
                    int at = els.Min(x => right.Children.IndexOf(x));
                    foreach (var x in els) right.Children.Remove(x);
                    for (int i = 0; i < els.Count; i++) right.Children.Insert(at + i, els[i]);
                }
            }
            ApplyVisibility();
            if (warmed.Count > 0 && Quick.Keys.Any(k => Quick.Visible(S, k) && !warmed.Contains(k))) ScheduleWarm(1500);   // ayarlardan yeni acilan oge
            // menu cubugu kapaliyken ayni ogeler dock'taki kapsulde: goz, anahtar, ayirici / bosluk degisiklikleri orada da aninda
            if (App.Menu == this && !On && App.Dock != null) App.Dock.ReorderStatusTiles();
        }
        // ---- ayirici ve bosluklar (Ayarlar > Notch ve Araclar): sirada "msep:N" / "mspace:N". Ayarlarin o sekmesi
        // acikken kesikli cerceveyle gorunur, diger ogeler gibi surukleyerek tasinir; uzerine gelince cikan X ile silinir.
        readonly Dictionary<string, Border> slots = new Dictionary<string, Border>();
        readonly Dictionary<string, FrameworkElement[]> slotEdit = new Dictionary<string, FrameworkElement[]>();
        void SyncSlots()
        {
            if (right == null) return;
            var want = Dock.DsOrder(S).Where(Dock.IsSlot).ToList();
            foreach (var k in slots.Keys.Where(k => !want.Contains(k)).ToList()) { right.Children.Remove(slots[k]); slots.Remove(k); slotEdit.Remove(k); }
            foreach (var k in want) if (!slots.ContainsKey(k)) { var b = MakeSlot(k); slots[k] = b; right.Children.Add(b); }
            RefreshSlotEdit();
        }
        Border MakeSlot(string key)
        {
            bool sep = key.StartsWith("msep:");
            var b = new Border { Height = 22, Width = sep ? 13 : 26, Margin = new Thickness(2, 0, 0, 0), CornerRadius = new CornerRadius(6), Background = Clear, Tag = key };
            var g = new Grid(); b.Child = g;
            var fg = new System.Windows.Data.Binding("(TextElement.Foreground)") { RelativeSource = System.Windows.Data.RelativeSource.Self };
            if (sep)
            {
                var line = new Rectangle { Width = 1.4, Height = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.5 };
                line.SetBinding(Shape.FillProperty, fg); g.Children.Add(line);
            }
            var outline = new Rectangle { RadiusX = 5, RadiusY = 5, StrokeThickness = 1, StrokeDashArray = DoubleCollection.Parse("3 2"), Opacity = 0.7, Visibility = Visibility.Collapsed };
            outline.SetBinding(Shape.StrokeProperty, fg); g.Children.Add(outline);
            var x = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(6.5), Background = Ui.Brush("#FFE5484D"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -5, -5, 0), Cursor = Cursors.Hand, Visibility = Visibility.Collapsed, ToolTip = sep ? "Bu ayırıcıyı sil" : "Bu boşluğu sil" };
            x.Child = new TextBlock { FontFamily = Ui.IconFont, Text = char.ConvertFromUtf32(0xE711), FontSize = 7, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            x.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (ExtrasEdit) Dock.RemoveSlot(key); };
            g.Children.Add(x);
            b.ToolTip = sep ? "Ayırıcı" : "Boşluk";
            b.MouseEnter += delegate { if (ExtrasEdit) x.Visibility = Visibility.Visible; };
            b.MouseLeave += delegate { x.Visibility = Visibility.Collapsed; };
            b.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!ExtrasEdit || reorder == null || reorder.Active) return;
                var src = e.OriginalSource as DependencyObject;
                if (src != null && (src == x || x.IsAncestorOf(src))) return;   // X: silme
                reorder.Start(b, e); e.Handled = true;
            };
            slotEdit[key] = new FrameworkElement[] { outline, x };
            return b;
        }
        void RefreshSlotEdit()
        {
            foreach (var kv in slots)
            {
                var ed = slotEdit[kv.Key];
                ed[0].Visibility = ExtrasEdit ? Visibility.Visible : Visibility.Collapsed;
                if (!ExtrasEdit) ed[1].Visibility = Visibility.Collapsed;
                kv.Value.Cursor = ExtrasEdit ? Cursors.SizeWE : null;
                kv.Value.ToolTip = ExtrasEdit ? (kv.Key.StartsWith("msep:") ? "Ayırıcı · Sürükle: taşı · X: sil" : "Boşluk · Sürükle: taşı · X: sil") : null;
            }
        }
        int MorePos(List<Border> vis)
        {
            string mb = S.Str("mbMoreBefore", null);
            if (mb == null) return 0;
            if (mb == "") return vis.Count;
            var ord = Dock.DsOrder(S); int at = ord.IndexOf(mb); if (at < 0) return 0;
            return vis.Count(b => ord.IndexOf(KeyFor(b)) < at);
        }
        // sistem ogeleri ayarlardan gizlenebilir; pil ayrica pili olmayan bilgisayarda hic gorunmez
        bool hasBattery = true;
        // oge menu cubugunda yer alir mi (anahtari acik mi); gizli ogeler okunun icinde olsa da
        bool BaseVisible(string k)
        {
            if (Dock.SysKeys.Contains(k)) return Dock.SysVisible(S, k) && (k != "battery" || hasBattery);
            if (ExtraKeys.Contains(k)) return !Notch.WantOn(S) && S.Bool("mb" + char.ToUpper(k[0]) + k.Substring(1), true);
            return Quick.Visible(S, k);
        }
        List<Border> CollapsedEls()
        {
            var res = new List<Border>();
            foreach (var k in Dock.Collapsed(S)) { var el = ItemFor(k); if (el != null && BaseVisible(k)) res.Add(el); }
            return res;
        }
        void ApplyVisibility()
        {
            var col = Dock.Collapsed(S);
            bool any = false;
            foreach (var k in Dock.DsKeys)
            {
                var el = ItemFor(k); if (el == null) continue;
                bool bv = BaseVisible(k), c = col.Contains(k);
                if (bv && c) any = true;
                if (bv && c && el.HasAnimatedProperties) continue;   // acilip kapanma animasyonu suruyor
                el.BeginAnimation(FrameworkElement.MaxWidthProperty, null); el.BeginAnimation(UIElement.OpacityProperty, null);
                el.Visibility = bv && (!c || moreOpen) ? Visibility.Visible : Visibility.Collapsed;
            }
            if (moreItem == null) return;
            if (!any) moreOpen = false;
            moreItem.Background = moreOpen || moreItem.IsMouseOver ? (darkR == true ? HoverDark : HoverLight) : Clear;
            moreItem.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }
        // gizli ogeleri ac / kapat: ogelerin genisligi 0'dan acilir (simge sola kayar), kapanirken geri daralir.
        // Simge: uc nokta (tepsi okuyla karismasin); acikken vurgulu zeminde kalir
        Border moreItem; System.Windows.Shapes.Path moreIcon; bool moreOpen; DateTime moreOverAt;
        // 15 px dolgulu daire; ok cizgisi daireden oyulur (arkadaki zemin gorunur). Renk menu cubugunun yazi rengi.
        // Acikken ok yarim tur doner (saga bakar): kapatmak icin
        internal static System.Windows.Shapes.Path MoreIcon()
        {
            var chev = new PathGeometry();
            var fig = new PathFigure { StartPoint = new Point(8.6, 4.2), IsClosed = false };
            fig.Segments.Add(new LineSegment(new Point(5.6, 7.5), true));
            fig.Segments.Add(new LineSegment(new Point(8.6, 10.8), true));
            chev.Figures.Add(fig);
            var pen = new Pen(Brushes.Black, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var g = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(7.5, 7.5), 7.5, 7.5), chev.GetWidenedPathGeometry(pen));
            g.Freeze();
            var p = new System.Windows.Shapes.Path { Data = g, Width = 15, Height = 15, Stretch = Stretch.None, VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(0) };
            p.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding("(TextElement.Foreground)") { RelativeSource = System.Windows.Data.RelativeSource.Self });
            return p;
        }
        void SetMore(bool open)
        {
            if (moreOpen == open) return;
            moreOpen = open; moreOverAt = DateTime.Now;
            moreItem.ToolTip = open ? null : "Gizli öğeler";
            moreItem.Background = open || moreItem.IsMouseOver ? (darkR == true ? HoverDark : HoverLight) : Clear;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var rt = moreIcon.RenderTransform as RotateTransform;
            if (rt != null) rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open ? 180 : 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = ease });
            foreach (var el0 in CollapsedEls())
            {
                var el = el0;
                if (open)
                {
                    el.BeginAnimation(FrameworkElement.MaxWidthProperty, null);
                    el.Visibility = Visibility.Visible;
                    el.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    double w = Math.Max(1, el.DesiredSize.Width);
                    var a = new DoubleAnimation(0, w, TimeSpan.FromMilliseconds(230)) { EasingFunction = ease };
                    a.Completed += delegate { if (moreOpen) el.BeginAnimation(FrameworkElement.MaxWidthProperty, null); };
                    el.BeginAnimation(FrameworkElement.MaxWidthProperty, a);
                    el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(230)));
                }
                else
                {
                    double w = el.ActualWidth;
                    var a = new DoubleAnimation(w, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease };
                    a.Completed += delegate
                    {
                        if (moreOpen) return;
                        el.Visibility = Visibility.Collapsed;
                        el.BeginAnimation(FrameworkElement.MaxWidthProperty, null); el.BeginAnimation(UIElement.OpacityProperty, null);
                    };
                    el.BeginAnimation(FrameworkElement.MaxWidthProperty, a);
                    el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160)));
                }
            }
        }
        // fare ok ve acilan ogelerden ayrilinca (ve onlardan acilmis panel yoksa) kisa sure sonra kapanir
        void CheckMore(DateTime now)
        {
            if (!moreOpen || moreItem == null || ExtrasEdit) return;
            // notch ozelliklerinin (medya, durum, zamanlayici, raf) panelleri notch penceresinde acilir: onlar da sayilir
            bool notchOpen = false;
            if (App.NotchUi != null) for (int i = 0; i < ExtraTags.Length && !notchOpen; i++) notchOpen = App.NotchUi.PanelOpen(i);
            bool over = moreItem.IsMouseOver || CollapsedEls().Any(b => b.IsMouseOver) || Panels().Any(p => p.IsOpen) || notchOpen;
            if (over) moreOverAt = now;
            else if ((now - moreOverAt).TotalMilliseconds > 900) SetMore(false);
        }
        // test (--shot): ok animasyonsuz acik; gizli oge yoksa false
        public bool TestOpenMore()
        {
            if (moreItem == null || moreItem.Visibility != Visibility.Visible) return false;
            moreOpen = true; ApplyVisibility(); Win.UpdateLayout(); return true;
        }
        Border ItemFor(string k)
        {
            switch (k)
            {
                case "tray": return trayItem; case "wifi": return wifiItem; case "sound": return volItem;
                case "battery": return quickItem; case "clock": return clockItem;
                default: Border b; return extras.TryGetValue(k, out b) ? b : qItems.TryGetValue(k, out b) ? b : slots.TryGetValue(k ?? "", out b) ? b : null;
            }
        }
        string KeyFor(Border b)
        {
            foreach (var k in Dock.DsKeys) if (ItemFor(k) == b) return k;
            foreach (var kv in slots) if (kv.Value == b) return kv.Key;
            return null;
        }

        // ---- ayarlarin Notch -> Menu cubugundaki simgeler bolumu acikken: menu cubugunun sagindaki ogeler (tepsi, notch
        // ozellikleri, Wi-Fi, ses, pil, saat) vurgulu (uzerine gelinmis gibi) durur ve fareyle surukleyerek siralanir.
        // Animasyon dock'taki simgelerin suruklenmesiyle ayni (SlideReorder). Sira dock'la ortaktir (Dock.SaveStatusOrder).
        public static bool ExtrasEdit;
        SlideReorder reorder;
        public void SetExtrasEdit(bool on)
        {
            if (ExtrasEdit == on) return;
            ExtrasEdit = on;
            if (!on && reorder != null && reorder.Active) reorder.End(false);
            if (on && moreOpen)
            {
                moreOpen = false;
                var rt = moreIcon.RenderTransform as RotateTransform; if (rt != null) { rt.BeginAnimation(RotateTransform.AngleProperty, null); rt.Angle = 0; }
            }
            UpdateExtras();
            RefreshExtrasEdit();
        }
        void RefreshExtrasEdit()
        {
            foreach (var k in Dock.DsKeys)
            {
                var b = ItemFor(k); if (b == null) continue;
                b.Background = ExtrasEdit || b.IsMouseOver ? (darkR == true ? HoverDark : HoverLight) : Clear;
            }
            RefreshSlotEdit();
            if (moreItem != null) moreItem.Background = ExtrasEdit || moreOpen || moreItem.IsMouseOver ? (darkR == true ? HoverDark : HoverLight) : Clear;
        }
        void HookExtrasDrag()
        {
            reorder = new SlideReorder(right, () => false, 5, el => el is Border && (el == moreItem || KeyFor((Border)el) != null));
            reorder.Ended = (el, moved, click) =>
            {
                if (moved)
                {
                    var kids = right.Children.OfType<Border>().Where(b => b.Visibility == Visibility.Visible).ToList();
                    // gizli ogeler simgesinin yeni yeri: sagindaki ilk ogenin anahtari
                    int mi = kids.IndexOf(moreItem);
                    if (mi >= 0)
                    {
                        string nb = "";
                        for (int i = mi + 1; i < kids.Count; i++) { var k = KeyFor(kids[i]); if (k != null) { nb = k; break; } }
                        S.Set("mbMoreBefore", nb);
                    }
                    var order = kids.Select(KeyFor).Where(k => k != null).ToList();
                    Dock.SaveStatusOrder(order);
                }
                // duzenleme sirasinda tiklama panel acmaz; yalnizca siralama
            };
            moreItem.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!ExtrasEdit || reorder.Active) return;
                reorder.Start(moreItem, e); e.Handled = true;
            };
            foreach (var k in Dock.DsKeys)
            {
                var b = ItemFor(k); if (b == null) continue;
                b.Background = ExtrasEdit ? HoverLight : Clear;
                b.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    if (!ExtrasEdit || reorder.Active) return;
                    reorder.Start(b, e); e.Handled = true;
                };
            }
        }
        // canli bilgi: calan muzik (vurgu rengi) ve calisan zamanlayicinin kalan suresi
        void UpdateExtrasLive()
        {
            UpdateQuickLive();
            var n = App.NotchUi; if (n == null || n.On) return;
            var mi = Media.Cur; bool playing = mi.Has && mi.Playing;
            if (playing != mediaShown)
            {
                mediaShown = playing;
                if (playing) mediaGlyph.Foreground = Ui.Brush(Ui.Accent); else mediaGlyph.ClearValue(TextBlock.ForegroundProperty);
            }
            string tip = playing ? mi.Title + " — " + mi.Artist : "Medya";
            if (!Equals(extras["media"].ToolTip, tip)) extras["media"].ToolTip = tip;
            string txt = n.TimerLiveText();
            if (timerText.Text != txt)
            {
                timerText.Text = txt;
                timerText.Visibility = txt != "" ? Visibility.Visible : Visibility.Collapsed;
                if (txt != "") timerGlyph.Foreground = Ui.Brush(Ui.Accent); else timerGlyph.ClearValue(TextBlock.ForegroundProperty);
            }
        }

        // ek ogeler: hava durumu simgesi ve sicaklik; acik olan ozellikler vurgu renginde, kapali olanlar soluk
        void UpdateQuickLive()
        {
            if (!On) return;
            var w = Weather.Cur;
            weatherIcon.Set(w != null ? w.Code : -1, w == null || w.IsDay);
            string wt = w != null ? Weather.Deg(w.Temp) : "";
            if (weatherText.Text != wt) { weatherText.Text = wt; weatherText.Visibility = wt != "" ? Visibility.Visible : Visibility.Collapsed; }
            string wtip = w != null ? Lang.L("Hava durumu") + " · " + Weather.City(S) + " · " + Lang.L(Weather.Text(w.Code)) : Lang.L("Hava durumu");
            if (!Equals(qItems["weather"].ToolTip, wtip)) qItems["weather"].ToolTip = wtip;
            foreach (var k in Quick.Keys)
            {
                if (k == "weather") continue;
                int st = Quick.State(k); var g = qGlyphs[k];
                if (k == "notifications") Quick.SyncNotifGlyph(g);
                double op = st < 0 ? 0.45 : 1; if (g.Opacity != op) g.Opacity = op;
                bool acc = st > 0;
                if (acc && !(g.Tag is string)) { g.Foreground = Ui.Brush(Ui.Accent); g.Tag = "acc"; }
                else if (!acc && g.Tag is string) { g.ClearValue(TextBlock.ForegroundProperty); g.Tag = null; }
            }
        }

        public void RefreshStatus() { volKey = null; batKey = null; UpdateStatus(); }

        // Windows'un "gizli simgeler" panelini UI Automation ile acar, sonra menu cubugunun altina tasir (Kovan'in tepsi paneli simgeleri okuyamazsa)
        void OpenTrayOverflow()
        {
            IntPtr br = KNative.ChildOf(KNative.FindTop("Shell_TrayWnd"), "Windows.UI.Composition.DesktopWindowContentBridge");
            if (br == IntPtr.Zero) { Log.Write("Tepsi bulunamadi"); return; }
            var rootEl = AutomationElement.FromHandle(br);
            var btns = rootEl.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.NormalButton"));
            AutomationElement chev = null;
            foreach (AutomationElement b in btns) if (Regex.IsMatch(b.Current.Name ?? "", "Hidden|Gizli")) { chev = b; break; }
            if (chev == null && btns.Count > 0) chev = btns[0];
            if (chev == null) { Log.Write("Gizli simgeler dugmesi bulunamadi"); return; }
            ((InvokePattern)chev.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            overflowUntil = DateTime.Now.AddMilliseconds(1500);
        }

        void MoveTrayOverflow()
        {
            if (!On) return;   // menu cubugu kapaliyken Windows paneli kendi yerinde kalir
            IntPtr o = KNative.FindTop("TopLevelWindowForOverflowXamlIsland");
            if (!KNative.Visible(o)) return;
            int[] r = KNative.Rect(o); if (r == null) return;
            int w = r[2] - r[0];
            Point p = trayItem.PointToScreen(new Point(trayItem.ActualWidth / 2, 0));
            int sw = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Right;
            int x = (int)Math.Min(p.X - w / 2.0, sw - w - 6);
            int y = (int)((height + 6) * dpi);
            if (r[0] != x || r[1] != y) KNative.MoveTo(o, x, y);
        }

        // ================================================================ etkin uygulama
        static string AppName(string path)
        {
            string n;
            if (AppNames.TryGetValue(path, out n)) return n;
            n = null;
            try { n = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
            if (string.IsNullOrEmpty(n) || n.Length > 40) { n = System.IO.Path.GetFileNameWithoutExtension(path); if (n.Length > 0) n = n.Substring(0, 1).ToUpper() + n.Substring(1); }
            if (n == "Windows Explorer") n = "Dosya Gezgini";
            AppNames[path] = n;
            return n;
        }

        static readonly string[] PopupClasses = { "TopLevelWindowForOverflowXamlIsland", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "NotifyIconOverflowWindow", "#32768", "ControlCenterWindow" };
        static readonly string[] DesktopClasses = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

        static readonly Regex ShellHostRx = new Regex(@"\\(ShellHost|ShellExperienceHost|StartMenuExperienceHost|SearchHost|SearchApp|LockApp)\.exe$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        void UpdateApp()
        {
            IntPtr fg = KNative.GetForegroundWindow();
            string name = "Masaüstü";
            if (fg != IntPtr.Zero)
            {
                string c = KNative.ClassOf(fg);
                // Windows'un acilir panelleri (tepsi, Baslat, hizli ayarlar, menuler) etkin uygulamayi degistirmesin
                if (PopupClasses.Contains(c)) return;
                if (!DesktopClasses.Contains(c))
                {
                    string title = KNative.TitleOf(fg);
                    int fpid = (int)KNative.PidOf(fg);
                    if (fpid == SelfPid) return;   // Kovan'in kendi pencereleri (dock, menuler) etkin uygulamayi degistirmez
                    string path = KNative.CachedPath((uint)fpid);   // (380 ms'de bir: surec yolu onbellekten)
                    if (path != null && ShellHostRx.IsMatch(path)) return;
                    if (path != null && path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) name = title;
                    else if (path != null) name = AppName(path);
                    else if (!string.IsNullOrEmpty(title)) name = title;
                }
            }
            if (app.Text != name) app.Text = name;
        }

        // ================================================================ saat, ses, pil, ag
        static int VolumeGlyph(double v, bool mute)
        {
            if (mute || v < 0) return 0xE74F; if (v < 0.01) return 0xE992; if (v < 0.34) return 0xE993; if (v < 0.67) return 0xE994; return 0xE995;
        }
        static int SignalGlyph(int s) { return s >= 75 ? 0xE701 : s >= 50 ? 0xE874 : s >= 25 ? 0xE873 : 0xE872; }
        CultureInfo Culture() { return Lang.Culture; }

        bool netWireless;
        void UpdateStatus()
        {
            var now = DateTime.Now;
            string mk = now.ToString("yyyyMMddHHmm");
            if (mk != clockKey) { clockKey = mk; clock.Text = now.ToString("ddd d MMM   HH:mm", Culture()); }
            try
            {
                bool m; float v = KAudio.GetState(out m);
                string k = v + "|" + m;
                if (k != volKey)
                {
                    volKey = k;
                    vol.Text = char.ConvertFromUtf32(VolumeGlyph(v, m));
                    volItem.ToolTip = v < 0 ? "Ses" : m ? "Ses: sessiz" : "Ses: %" + (int)Math.Round(v * 100);
                }
            }
            catch { }
            try
            {
                var ps = System.Windows.Forms.SystemInformation.PowerStatus;
                string k = ps.BatteryChargeStatus + "|" + ps.BatteryLifePercent + "|" + ps.PowerLineStatus;
                if (k != batKey)
                {
                    batKey = k;
                    if (((int)ps.BatteryChargeStatus & 128) != 0 || ps.BatteryLifePercent > 1) { hasBattery = false; ApplyVisibility(); }   // pil yok
                    else
                    {
                        int pct = (int)Math.Round(ps.BatteryLifePercent * 100);
                        int lvl = Math.Min(10, pct / 10);
                        bool charging = ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
                        bat.Text = char.ConvertFromUtf32((charging ? 0xEBAB : 0xEBA0) + lvl);
                        batText.Text = Lang.Pct(pct);
                        if (!hasBattery) { hasBattery = true; ApplyVisibility(); }
                    }
                }
            }
            catch { }
            // ag simgesi: ag degisince hemen, Wi-Fi sinyal gucu icin de 15 saniyede bir
            // (ag arayuzlerini listelemek ~8 ms, Wi-Fi aglari ~10 ms: periyodik yenilemede yalnizca Wi-Fi bagliyken ve
            // yalnizca sinyal gucu okunur; arayuzler ancak Windows bir ag degisikligi bildirince yeniden listelenir)
            bool netChanged = KNative.NetChanged;
            if (!netChanged && slowCount % 15 == 1 && netWireless)
            {
                try { var cn = KWlan.Networks().FirstOrDefault(n => n.Connected); if (cn != null) net.Text = char.ConvertFromUtf32(SignalGlyph(cn.Signal)); else KNative.NetChanged = true; }
                catch { }
            }
            else if (netChanged || (slowCount % 60 == 1))
            {
                KNative.NetChanged = false;
                try
                {
                    var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel).ToList();
                    netWireless = up.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
                    if (netWireless)
                    {
                        var cn = KWlan.Networks().FirstOrDefault(n => n.Connected);
                        net.Text = char.ConvertFromUtf32(cn != null ? SignalGlyph(cn.Signal) : 0xE701); net.Opacity = 1;
                    }
                    else if (up.Count > 0) { net.Text = char.ConvertFromUtf32(0xE839); net.Opacity = 1; }
                    else { net.Text = char.ConvertFromUtf32(0xE701); net.Opacity = 0.35; }
                }
                catch { }
            }
        }

        // ================================================================ yazi rengi (duvar kagidina gore)
        void SetSideColor(string side, bool dark)
        {
            if (side == "L") { if (darkL == dark) return; darkL = dark; } else { if (darkR == dark) return; darkR = dark; }
            var panel = side == "L" ? left : right;
            panel.SetValue(TextElement.ForegroundProperty, dark ? FgDark : FgLight);
            var fx = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0 };
            // koyu yazida beyaz hare daha hafif (kalin yaziyi bulaniklastirmasin)
            if (dark) { fx.Color = Colors.White; fx.Opacity = 0.45; fx.BlurRadius = 4; } else { fx.Color = Colors.Black; fx.Opacity = 0.85; }
            panel.Effect = fx;
            if (side == "R") RefreshExtrasEdit();
        }

        // ekranin en ust 2 piksel satirinin parlakligi: duvar kagidi degisince ya da 10 saniyede bir olculur
        void UpdateContrast()
        {
            if (!On || BgDark()) return;
            string wk = Dock.WallpaperKey();
            bool due = wk != wpKey || !lumaAt.HasValue || (DateTime.Now - lumaAt.Value).TotalSeconds >= 10;
            if (!due) return;
            wpKey = wk; lumaAt = DateTime.Now;
            double lum = KNative.TopLuma(System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width)[1];
            if (lum < 0) return;
            // esikte titremesin diye histerezis: 0.62 ustu koyu yazi, 0.52 alti beyaz yazi
            bool dark = !darkR.HasValue ? lum > 0.57 : darkR.Value ? lum > 0.52 : lum > 0.62;
            SetSideColor("R", dark); SetSideColor("L", dark);
        }

        // ================================================================ arka plan (siyah serit, koyuluk, bulaniklik)
        double BgAmt() { return S.Num("menuBarBgAmt", 100, 10, 100); }
        double BlurAmt() { return S.Num("menuBarBlurAmt", 50, 10, 100); }
        bool BgDark() { return S.Bool("menuBarBg", false) && BgAmt() >= 50; }
        bool BlurOn() { return S.Bool("menuBarBg", false) && S.Bool("menuBarBlur", false) && S.Bool("glassEffects", true); }
        Brush Tint() { var b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(BgAmt() * 255 / 100), 0, 0, 0)); b.Freeze(); return b; }

        public void SetBg()
        {
            if (BlurOn()) UpdateBlur(true);
            else if (S.Bool("menuBarBg", false)) { blurKey = ""; root.Background = Tint(); }
            else { blurKey = ""; root.Background = Ui.Brush("#01000000"); }
            if (BgDark()) { darkL = null; darkR = null; SetSideColor("L", false); SetSideColor("R", false); }
            else lumaAt = null;   // bir sonraki tikte zemine gore yeniden olc
        }

        void UpdateBlur(bool force)
        {
            if (!BlurOn() || !On || !Win.IsVisible || ShotMode) { blurKey = ""; return; }
            string key = Dock.WallpaperKey() + "|" + Win.ActualHeight + "|" + BgAmt() + "|" + BlurAmt();
            if (!force && key == blurKey) return;
            blurKey = key;
            try { var b = GlassBrush(Tint()); if (b != null) root.Background = b; }
            catch (Exception ex) { Log.Write("Menu cubugu bulanikligi: " + ex.Message); }
        }

        // yalnizca menu cubugunun kendi alani alinir; bulanikligin kenarlari kararmasin diye goruntu her yone aynalanir
        ImageBrush GlassBrush(Brush tint)
        {
            int W = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width;
            int H = (int)Math.Ceiling(Win.ActualHeight * dpi); if (H <= 0) return null;
            var hides = new List<IntPtr> { Hwnd }; if (App.Notch != IntPtr.Zero) hides.Add(App.Notch);
            byte[] px = KNative.CaptureBehindMany(hides.ToArray(), 0, 0, W, H);
            if (px == null) return null;
            double rad = BlurAmt() * 0.6;
            // dock'taki gibi: once kucult, kucuk resmi bulaniklastir (yazilimla bulaniklastirma ekran genisliginde pahali)
            int f = Dock.BlurScale(rad), Ws, Hs;
            byte[] small = Dock.Shrink(px, W, H, f, out Ws, out Hs);
            if (Ws < 1 || Hs < 1) return null;
            var src = BitmapSource.Create(Ws, Hs, 96, 96, PixelFormats.Bgr32, null, small, Ws * 4);
            double r0 = rad / f;
            int m = (int)Math.Max(30.0 / f, r0 + 12); int cw = Ws + 2 * m, ch = Hs + 2 * m;
            var ib = new ImageBrush(src) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(m, m, Ws, Hs), TileMode = TileMode.FlipXY, Stretch = Stretch.Fill };
            var g = new Grid { Width = cw, Height = ch };
            var r = new Rectangle { Fill = ib, Effect = new BlurEffect { Radius = r0, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality } };
            g.Children.Add(r); g.Children.Add(new Rectangle { Fill = tint });
            g.Measure(new Size(cw, ch)); g.Arrange(new Rect(0, 0, cw, ch));
            var rtb = new RenderTargetBitmap(cw, ch, 96, 96, PixelFormats.Pbgra32); rtb.Render(g);
            var crop = new CroppedBitmap(rtb, new Int32Rect(m, m, Ws, Hs)); crop.Freeze();
            var outp = new ImageBrush(crop) { Stretch = Stretch.Fill }; outp.Freeze();
            return outp;
        }

        // ================================================================ test: resmini kaydet (sag yarisi)
        public void SaveShot(string file)
        {
            var c = (FrameworkElement)Win.Content; Lang.ConvertTree(Win); c.UpdateLayout();
            int w = (int)Math.Ceiling(c.ActualWidth), h = (int)Math.Ceiling(c.ActualHeight);
            var rtb = new RenderTargetBitmap(Math.Max(1, w), Math.Max(1, h), 96, 96, PixelFormats.Pbgra32);
            // duvar kagidi yerine gri zemin: yazilar okunsun
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(Ui.Brush("#FF5A6B7A"), null, new Rect(0, 0, w, h));
            rtb.Render(dv); rtb.Render(c);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(file)) enc.Save(fs);
        }
    }
}
