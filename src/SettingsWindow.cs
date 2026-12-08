// Ayarlar penceresi: PowerShell surumundeki pencerenin aynisi (XAML exe'nin icine gomulu: src\SettingsWindow.xaml).
// Degisiklikler hemen uygulanir. Menu cubugunu ya da notch'u acip kapatmak, menu cubugu boyutu, tema ve vurgu rengi
// butun pencerelere islendigi icin Kovan'i birkac saniyeliğine yeniden baslatir; pencere ayni sekmede geri acilir.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Kovan
{
    public class SettingsWindow
    {
        // ---- tek pencere
        static SettingsWindow current;
        // dock'taki Kovan ayarlari simgesinin noktasi: 0 kapali, 1 acik, 2 acik ve on planda
        public static int OpenState()
        {
            var c = current;
            if (c == null || c.Win == null || !c.Win.IsVisible) return 0;
            try { return c.Win.IsActive ? 2 : 1; } catch { return 1; }
        }
        public static void Open(string tab, bool resume)
        {
            if (current != null && current.Win.IsVisible) { current.Win.Activate(); if (tab != null) current.SelectTab(tab); return; }
            try
            {
                current = new SettingsWindow(tab, resume, false);
                if (reopenAt.HasValue) { current.Win.WindowStartupLocation = WindowStartupLocation.Manual; current.Win.Left = reopenAt.Value.X; current.Win.Top = reopenAt.Value.Y; }
                current.Win.Show(); current.Win.Activate();
            }
            catch (Exception ex) { Log.Write("Ayarlar penceresi: " + ex); }
            finally { reopenAt = null; }
        }

        static readonly string[] TabKeys = { "menu", "notch", "dock", "look", "system", "about" };
        static readonly string[] TabPages = { "PgMenu", "PgNotch", "PgDock", "PgLook", "PgSystem", "PgAbout" };
        static readonly int[] TabGlyphs = { 0xE700, 0xE7F4, 0xE8A9, 0xE790, 0xE770, 0xE946 };
        static readonly string[] TabTexts = { "Menü Çubuğu", "Notch ve Araçlar", "Dock", "Görünüm", "Sistem", "Hakkında" };
        static readonly string[] AccentPresets = { "#F5B83D", "#FF8A3D", "#FF5E7E", "#B57CFF", "#5E5CE6", "#4CC2FF", "#3DDC97" };
        static readonly Dictionary<string, string[]> TabDefaults = new Dictionary<string, string[]> {
            { "menu", new[] { "menuBar", "menuBarBg", "menuBarBgAmt", "menuBarBlur", "menuBarBlurAmt", "menuScale" } },
            // dsNotchOrder / dsNotchHidden: dock'taki notch ozelliklerinin (medya, durum, zamanlayici, raf) sirasi ve gizlenenleri.
            // Ayar dosyasinda dockStatusOrder / dockStatusHidden icinde sistem ogeleriyle birlikte durur (bkz. MergeDs)
            { "notch", new[] { "notch", "notchStyle", "mbMedia", "mbStatus", "mbTimer", "mbShelf", "mbOrder", "dsNotchOrder", "dsNotchHidden",
                // menu ogeleri (hava durumu, Bluetooth ...)
                "mbTray", "mbWifi", "mbSound", "mbBattery", "mbClock", "mbCollapsed", "mbWeather", "mbBluetooth", "mbAirplane", "mbNightlight", "mbAccess", "mbCaptions", "mbHotspot", "mbNearby", "mbCast", "mbProject" } },
            { "dock", new[] { "dockEdge", "dockPos", "dockGap", "dockMode", "dockScale", "dockHover", "dockSettingsBtn", "dockShowTrash", "dockShowDownloads", "downloadsView", "dockGrouping", "dockShowStart" } },
            { "look", new[] { "theme", "accent", "dockTransparency", "dockBlurAmt", "panelTransparency", "panelBlurOn", "panelBlur", "screenCorners", "screenCornerRadius" } },
            { "system", new[] { "glassEffects", "dockAnimations" } } };
        const string DevName = "Enis Vural", DevMail = "eenisvural@gmail.com", SupportUrl = "https://buymeacoffee.com/enisvural";
        static CultureInfo TR { get { return Lang.Culture; } }

        public Window Win;
        readonly Settings S;
        readonly bool shot;
        bool loading = true, dirty, restarting, uiSync;
        string tab = "menu";
        readonly Dictionary<string, Border> tabEls = new Dictionary<string, Border>();
        readonly List<Button> restoreBtns = new List<Button>();
        Border accMenuSize, accDockBlur, accMenuBlur, accMenuBgAmt, accMenuBg, accDl, accPanelBlur, accCorners;
        DispatcherTimer accentTimer, scaleTimer, dockTimer, scrTimer;
        double? scrTarget;
        Border mbDragRow;

        static string UndoPath { get { return Path.Combine(App.Root, "settings.undo.json"); } }
        static string UserDefaultsPath { get { return Path.Combine(App.Root, "user-defaults.json"); } }
        // PowerShell surumunun kisayolundan (Kovan.lnk) ayri: ikisi birbirini bozmaz
        public static string StartupLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Kovan C#.lnk"); } }

        T El<T>(string n) where T : class { var o = Win.FindName(n) as T; if (o == null) throw new Exception("Ayarlar: " + n + " yok"); return o; }
        CheckBox Chk(string n) { return El<CheckBox>(n); }
        RadioButton Rb(string n) { return El<RadioButton>(n); }
        Slider Sl(string n) { return El<Slider>(n); }
        TextBlock Tx(string n) { return El<TextBlock>(n); }
        Button Btn(string n) { return El<Button>(n); }
        static bool Is(bool? b) { return b == true; }

        // ayarlardaki anahtarlar (CheckBox sablonu: Track + Knob): acilip kapanirken topuz saga / sola kayar.
        // Sablonun tetikleyicisi topuzu aninda yeni yerine koyar; burada eski yerinden kaydirilarak getirilir.
        static bool switchHooked;
        static void HookSwitchAnim()
        {
            if (switchHooked) return; switchHooked = true;
            var h = new RoutedEventHandler(OnSwitchChanged);
            EventManager.RegisterClassHandler(typeof(CheckBox), System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, h);
            EventManager.RegisterClassHandler(typeof(CheckBox), System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent, h);
        }
        static void OnSwitchChanged(object sender, RoutedEventArgs e)
        {
            var cb = sender as CheckBox;
            if (cb == null || e.OriginalSource != cb || !cb.IsLoaded || !cb.IsVisible || cb.Template == null) return;   // acilista kayma olmasin
            var k = cb.Template.FindName("Knob", cb) as FrameworkElement; var tr = cb.Template.FindName("Track", cb) as FrameworkElement;
            if (k == null || tr == null) return;
            double travel = tr.Width - k.Width - 6;
            if (double.IsNaN(travel) || travel <= 0) return;
            Ui.SlideKnob(k, Is(cb.IsChecked) ? -travel : travel);
        }

        public SettingsWindow(string startTab, bool resume, bool shotMode)
        {
            S = App.Settings; shot = shotMode;
            HookSwitchAnim();
            string x;
            using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("Kovan.SettingsWindow.xaml"))
            using (var r = new StreamReader(st, Encoding.UTF8)) x = r.ReadToEnd();
            Win = (Window)Ui.ReadXaml(x.Replace("ACCENTTXT", Ui.AccentText()));
            if (shot) { Win.WindowStartupLocation = WindowStartupLocation.Manual; Win.Left = -30000; Win.Top = 0; Win.ShowActivated = false; Win.ShowInTaskbar = false; }

            BuildAbout();
            MakeBubbles();
            Win.PreviewKeyDown += OnKey;
            try { var ic = App.TrayIconSource(); if (ic != null) Win.Icon = ic; } catch { }
            Win.SourceInitialized += delegate { if (!Ui.Light) try { KNative.DarkTitle(new WindowInteropHelper(Win).Handle); } catch { } };

            // Vazgec icin: pencere acildigindaki ayarlarin kopyasi (yeniden baslatmadan sonra geri acilinca eski kopya korunur)
            if (!shot)
            {
                if (!resume || !File.Exists(UndoPath))
                {
                    try
                    {
                        string cur = File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath, Encoding.UTF8) : "{}";
                        var u = new Dictionary<string, object> { { "settings", cur }, { "startup", File.Exists(StartupLnk) } };
                        File.WriteAllText(UndoPath, new JavaScriptSerializer().Serialize(u), new UTF8Encoding(false));
                    }
                    catch (Exception ex) { Log.Write("Ayarlar yedegi: " + ex.Message); }
                    dirty = false;
                }
                else dirty = true;
            }

            BuildTabs();
            BuildSeparators();
            // akordeonlar (ayirici cizgiler eklendikten sonra: cizgi de bolumle birlikte kapanir)
            accMenuSize = AccWrap(Section((FrameworkElement)Sl("MenuSize").Parent, 2, 1));
            accDockBlur = AccWrap(new List<UIElement> { El<Grid>("DockBlurRow") });
            accPanelBlur = AccWrap(new List<UIElement> { El<Grid>("PanelBlurRow") });
            accCorners = AccWrap(new List<UIElement> { El<Grid>("CornerRow") });
            accMenuBlur = AccWrap(new List<UIElement> { El<Grid>("MenuBlurRow") });
            accMenuBgAmt = AccWrap(new List<UIElement> { El<StackPanel>("MenuBgOpts") });
            accMenuBg = AccWrap(Section(Chk("ChkMenuBg"), 2, 2));
            accDl = AccWrap(new List<UIElement> { El<StackPanel>("DlViews") });
            // Notch sekmesinde menu cubugu acikken yalnizca menu cubugu simgeleri, kapaliyken yalnizca dock simgeleri gorunur (SyncNotchUI).
            BuildTabFooters();
            LoadValues();
            SyncAcc(false);
            Hook();

            // pencere fareyle boyutlandirilabilir; son boyut settings.window.txt'de saklanir
            if (!shot) LoadSize();
            if (!shot && lastSize.Width > 0)
            {
                var wa = SystemParameters.WorkArea;
                Win.Width = Math.Min(lastSize.Width, wa.Width); Win.Height = Math.Min(lastSize.Height, wa.Height);
            }
            if (!shot)
            {
                // ekranin ortasina degil, kullanilabilir alanin (menu cubugu ve sabit dock disi) ortasina: alt kismi dock'un
                // altinda kalip sayfanin sonu ve dugmeler gorunmez olmasin
                var wa = SystemParameters.WorkArea;
                Win.Width = Math.Min(Win.Width, wa.Width); Win.Height = Math.Min(Win.Height, wa.Height);
                Win.WindowStartupLocation = WindowStartupLocation.Manual;
                Win.Left = wa.Left + (wa.Width - Win.Width) / 2; Win.Top = wa.Top + (wa.Height - Win.Height) / 2;
            }
            Win.Closed += delegate
            {
                if (!shot) SaveSize(Win.WindowState == WindowState.Normal ? new Size(Win.ActualWidth, Win.ActualHeight)
                                                                         : new Size(Win.RestoreBounds.Width, Win.RestoreBounds.Height));
                if (!restarting && !shot) try { File.Delete(UndoPath); } catch { }
                if (current == this) current = null;
                if (!shot && App.Dock != null) App.Dock.SetEditMode(false);
                closedWin = true; SyncBarEdit();
            };
            SelectTab(TabKeys.Contains(startTab) ? startTab : "menu");
            loading = false;
        }

        // son pencere boyutu ayri bir dosyada ("1000x600"): settings.json'a yazilsa Vazgec onu da geri alirdi
        static Size lastSize;
        static string SizePath { get { return Path.Combine(App.Root, "settings.window.txt"); } }
        static void LoadSize()
        {
            if (lastSize.Width > 0) return;
            try
            {
                if (!File.Exists(SizePath)) return;
                var p = File.ReadAllText(SizePath).Trim().Split('x');
                double w, h;
                if (p.Length == 2 && double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out w)
                    && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out h) && w > 0 && h > 0)
                    lastSize = new Size(w, h);
            }
            catch { }
        }
        static void SaveSize(Size s)
        {
            if (s.Width <= 0 || s.Height <= 0) return;
            lastSize = s;
            try { File.WriteAllText(SizePath, Math.Round(s.Width).ToString(CultureInfo.InvariantCulture) + "x" + Math.Round(s.Height).ToString(CultureInfo.InvariantCulture)); }
            catch (Exception ex) { Log.Write("Ayarlar boyutu: " + ex.Message); }
        }
        static string SettingsPath { get { return Path.Combine(App.Root, "settings.json"); } }

        // ================================================================ kurulum
        void BuildAbout()
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            Tx("AboutTitle").Text = Lang.En ? "Kovan (C#) · " + File.GetLastWriteTime(exe).ToString("MMMM d, yyyy", TR) + " version" : "Kovan (C#) · " + File.GetLastWriteTime(exe).ToString("d MMMM yyyy", TR) + " sürümü";
            Tx("AboutPath").Text = App.Root; Tx("AboutPath").ToolTip = App.Root;
            Tx("DevName").Text = DevName; Tx("DevMail").Text = DevMail;
            Tx("DevMail").MouseLeftButtonUp += delegate { Run("mailto:" + DevMail + "?subject=Kovan", null); };
            Btn("BtnCopyMail").Click += delegate { try { Clipboard.SetText(DevMail); Btn("BtnCopyMail").Content = "Kopyalandı ✓"; } catch { } };
            El<Border>("BtnCoffee").MouseLeftButtonUp += delegate { Run(SupportUrl, null); };
            Btn("BtnFolder").Click += delegate { Run("explorer.exe", "\"" + App.Root + "\""); };
            Btn("BtnRestart").Click += delegate { restarting = true; Win.Close(); App.Restart(null); };
            Btn("BtnQuit").Click += delegate { Win.Close(); App.Quit(); };
            Btn("BtnQuitSys").Click += delegate { Win.Close(); App.Quit(); };
        }

        static void Run(string file, string args)
        {
            try { if (args == null) Process.Start(file); else Process.Start(file, args); }
            catch (Exception ex) { Log.Write("Acilamadi (" + file + "): " + ex.Message); }
        }

        void BuildTabs()
        {
            var list = El<StackPanel>("TabList");
            for (int i = 0; i < TabKeys.Length; i++)
            {
                var b = new Border { CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(0, 8, 10, 8), Cursor = Cursors.Hand, Tag = TabKeys[i], Background = Ui.TBrush("#00FFFFFF") };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                var bar = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 9, 0) };
                var ic = Ui.Glyph(TabGlyphs[i], 15, Ui.ThemeColor("#CCFFFFFF")); Grid.SetColumn(ic, 1); ic.Margin = new Thickness(0, 0, 10, 0);
                ic.Visibility = Visibility.Collapsed;   // sekme adlarinin basinda simge yok (yalnizca vurgu cizgisi ve ad)
                var tx = new TextBlock { Text = TabTexts[i], FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(tx, 2);
                g.Children.Add(bar); g.Children.Add(ic); g.Children.Add(tx);
                b.Child = g;
                b.MouseLeftButtonUp += (s, e) => SelectTab((string)((Border)s).Tag);
                b.MouseEnter += (s, e) => { var o = (Border)s; if ((string)o.Tag != tab) o.Background = Ui.TBrush("#12FFFFFF"); };
                b.MouseLeave += (s, e) => { var o = (Border)s; if ((string)o.Tag != tab) o.Background = Ui.TBrush("#00FFFFFF"); };
                list.Children.Add(b); tabEls[TabKeys[i]] = b;
            }
        }

        public void SelectTab(string key)
        {
            tab = key;
            if (key != "dock" && !shot && App.Dock != null) App.Dock.SetEditMode(false);
            SyncBarEdit();   // Notch sekmesindeyken menu cubugu / dock simgeleri fareyle siralanabilir
            string at = Ui.AccentText();
            for (int i = 0; i < TabKeys.Length; i++)
            {
                bool on = TabKeys[i] == key;
                El<StackPanel>(TabPages[i]).Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                var b = tabEls[TabKeys[i]]; var g = (Grid)b.Child;
                b.Background = Ui.TBrush(on ? "#24FFFFFF" : "#00FFFFFF");
                ((Border)g.Children[0]).Background = on ? Ui.Brush(Ui.Accent) : Ui.TBrush("#00FFFFFF");   // soldaki vurgu cizgisi
                ((TextBlock)g.Children[1]).Foreground = on ? Ui.Brush(at) : Ui.TBrush("#CCFFFFFF");
                var tx = (TextBlock)g.Children[2];
                tx.Foreground = on ? Ui.Brush(at) : Ui.TBrush("#FFFFFFFF");
                tx.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
            scrTarget = null; El<ScrollViewer>("SetScroll").ScrollToTop();   // her sekme en ustten baslar
        }

        // bolum basliklari (GENEL, BOYUT, NOTCH...) arasina ince ayirici cizgi: ilk baslik haric her basligin ustune
        void BuildSeparators()
        {
            var head = Win.Resources["Head"] as Style;
            foreach (var pn in TabPages)
            {
                var pg = El<StackPanel>(pn); bool first = true;
                foreach (var ch in pg.Children.OfType<UIElement>().ToList())
                {
                    var t = ch as TextBlock;
                    if (t == null || t.Style != head) continue;
                    if (first) { first = false; continue; }
                    var sl = new Border { Height = 1, Background = Ui.TBrush("#1AFFFFFF"), Margin = new Thickness(0, 20, 0, 0) };
                    pg.Children.Insert(pg.Children.IndexOf(t), sl);
                    t.Margin = new Thickness(0, 16, 0, 8);
                }
            }
        }

        // her sekmenin altinda: solda "Ayarlari Sifirla", sagda "Varsayilana Don" ve "Varsayilan Olarak Ayarla"
        void BuildTabFooters()
        {
            for (int i = 0; i < TabKeys.Length; i++)
            {
                string key = TabKeys[i];
                if (!TabDefaults.ContainsKey(key)) continue;   // (Hakkinda sekmesinde ayar yok)
                if (key == "system") continue;   // Sistem sekmesinde zaten "Butun ayarlari sifirla" var
                var pg = El<StackPanel>(TabPages[i]);
                var ln = new Border { Height = 1, Background = Ui.TBrush("#1AFFFFFF"), Margin = new Thickness(0, 22, 0, 12) };
                var row = new DockPanel { LastChildFill = false };
                var bReset = FooterButton("Ayarları Sıfırla", key, "Bu sekmeyi Kovan'ın ilk kurulum değerlerine döndürür");
                bReset.Click += (s, e) => ResetTab(key);
                DockPanel.SetDock(bReset, System.Windows.Controls.Dock.Left); row.Children.Add(bReset);
                var right = new StackPanel { Orientation = Orientation.Horizontal };
                DockPanel.SetDock(right, System.Windows.Controls.Dock.Right);
                var bRestore = FooterButton("Varsayılana Dön", key, "");
                bRestore.Click += (s, e) => RestoreUserDefaults(key);
                var bSave = FooterButton("Varsayılan Olarak Ayarla", key, "Bu sekmenin şu anki ayarlarını varsayılanın olarak kaydeder");
                bSave.Click += (s, e) => SaveUserDefaults(key, (Button)s);
                right.Children.Add(bRestore); right.Children.Add(bSave);
                row.Children.Add(right);
                pg.Children.Add(ln); pg.Children.Add(row);
                restoreBtns.Add(bRestore);
            }
            SyncDefaultButtons();
        }

        static Button FooterButton(string text, string key, string tip)
        {
            var b = new Button { Tag = key, Content = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } };
            if (tip != "") b.ToolTip = tip;
            return b;
        }

        // ---- akordeon: ayni paneldeki art arda ogeleri ClipToBounds'lu bir kaba tasir
        static Border AccWrap(List<UIElement> els)
        {
            els = els.Where(e => e != null).ToList();
            if (els.Count == 0) return null;
            var par = (Panel)((FrameworkElement)els[0]).Parent;
            int idx = par.Children.IndexOf(els[0]);
            var b = new Border { ClipToBounds = true };
            var sp = new StackPanel();
            foreach (var e in els) { par.Children.Remove(e); sp.Children.Add(e); }
            b.Child = sp;
            par.Children.Insert(idx, b);
            return b;
        }

        // bir ogenin bolumu: ustundeki $before oge (ayirici, baslik), kendisi ve altindaki $after oge
        static List<UIElement> Section(FrameworkElement el, int before, int after)
        {
            var par = (Panel)el.Parent; int i = par.Children.IndexOf(el);
            var res = new List<UIElement>();
            for (int j = i - before; j <= i + after; j++) if (j >= 0 && j < par.Children.Count) res.Add(par.Children[j]);
            return res;
        }

        static void SetAccOpen(Border w, bool open, bool animate)
        {
            if (w == null) return;
            var c = (FrameworkElement)w.Child;
            if (w.Tag is bool && (bool)w.Tag == open && !w.HasAnimatedProperties) return;
            w.Tag = open;
            if (!animate || !w.IsLoaded || !w.IsVisible)
            {
                w.BeginAnimation(FrameworkElement.HeightProperty, null); c.BeginAnimation(UIElement.OpacityProperty, null);
                w.Height = open ? double.NaN : 0; c.Opacity = open ? 1 : 0;
                return;
            }
            c.Measure(new Size(w.ActualWidth, double.PositiveInfinity));
            double full = c.DesiredSize.Height, from = w.ActualHeight, to = open ? full : 0;
            var dur = new Duration(TimeSpan.FromMilliseconds(260));
            var a = new DoubleAnimation(from, to, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
            // acildiysa yukseklik yeniden otomatik olsun (icerik degisince sigsin)
            a.Completed += delegate { if (w.Tag is bool && (bool)w.Tag) { w.BeginAnimation(FrameworkElement.HeightProperty, null); w.Height = double.NaN; } };
            w.Height = from;
            w.BeginAnimation(FrameworkElement.HeightProperty, a);
            c.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(c.Opacity, open ? 1 : 0, dur));
        }

        void SyncAcc(bool animate)
        {
            bool mb = S.Bool("menuBar", false);
            SetAccOpen(accMenuSize, mb, animate);   // menu cubugu kapaliyken boyutu anlamsiz
            SetAccOpen(accMenuBg, mb, animate);
            SetAccOpen(accMenuBgAmt, S.Bool("menuBarBg", false), animate);
            SetAccOpen(accDockBlur, S.Bool("glassEffects", true), animate);
            SetAccOpen(accMenuBlur, S.Bool("menuBarBlur", false), animate);
            SetAccOpen(accDl, Is(Chk("ChkDownloads").IsChecked), animate);
            SetAccOpen(accPanelBlur, S.Bool("panelBlurOn", false), animate);
            SetAccOpen(accCorners, ScreenCorners.On(S), animate);
            // dock / panel saydamligi ve bulanikligi yalnizca Siyah ya da Beyaz tema secilince gorunur
            SetAccOpen(El<Border>("ThemeOptsWrap"), S.Str("theme", "dark") != "system", animate);
        }

        void SyncNotchUI(bool animate)
        {
            bool on = Is(Chk("ChkNotch").IsChecked), mb = S.Bool("menuBar", false);
            SetAccOpen(El<Border>("NotchStylesWrap"), on, animate);
            // notch araclari tek liste: menu cubugu ve dock (menu cubugu kapaliyken) ayni anahtarlari, sirayi ve gozu kullanir.
            // Notch acikken bu ogeler notch'tan acildigi icin liste soluk ve pasif.
            SetAccOpen(El<Border>("NotchMbWrap"), true, animate);
            SetAccOpen(El<Border>("NotchDsWrap"), false, animate);   // eski ayri dock listesi
            SetListActive(El<StackPanel>("NotchExtrasBox"), !on);
            SetListActive(El<StackPanel>("DsNotchBox"), !on && !mb);
            bool was = uiSync; uiSync = true;
            try { Chk("ChkNotchMenuBar").IsChecked = mb; } finally { uiSync = was; }
            SyncBarEdit();
        }
        // Notch sekmesinde simge bolumu acikken menu cubugundaki / dock'taki notch ogeleri vurgulanir ve fareyle siralanir
        bool closedWin;
        void SyncBarEdit()
        {
            if (shot) return;
            bool on = Is(Chk("ChkNotch").IsChecked), mb = S.Bool("menuBar", false), here = !closedWin && tab == "notch";   // sekme acilinca simgeler hemen siralanabilir (notch acikken de)
            if (App.Menu != null) App.Menu.SetExtrasEdit(here && mb);
            if (App.Dock != null) App.Dock.SetDsEdit(here && !mb);
            MenuBar.ExtrasEdit = here && mb; Dock.DsEdit = here && !mb;   // yeniden kurulan menu cubugu / dock da bilsin
        }
        // menu cubugunda ya da dock'ta fareyle siralaninca acik ayarlar penceresindeki listeler de esitlenir
        public static void NotchOrderChanged()
        {
            var c = current; if (c == null || c.shot || c.closedWin) return;
            c.dirty = true;
            if (c.mbDragRow == null) c.SyncMbOrderRows();
            if (c.dsDragRow == null) c.SyncDsRows();
            if (c.qDragRow == null) c.SyncQuickRows();
        }
        void SetMenuBar(bool on)
        {
            SetVal("menuBar", on); SyncAcc(true); SyncDockEdgeUI(); SyncNotchUI(true); SyncDsRows();
            ApplySoon(false);
        }
        static void SetListActive(FrameworkElement el, bool on) { el.IsEnabled = on; el.Opacity = on ? 1 : 0.45; }

        // ================================================================ degerler
        double DockPosValue()
        {
            if (S.Has("dockPos")) return S.Num("dockPos", 0.5, 0, 1);
            switch (S.Str("dockAlign", "")) { case "start": return 0; case "end": return 1; default: return 0.5; }
        }
        string DockEdgeValue()
        {
            string v = S.Str("dockEdge", "");
            if (v == "left" || v == "right") return v;
            if (v == "top" && !S.Bool("menuBar", false)) return "top";
            return "bottom";
        }
        static string Pct(double v) { return Lang.Pct((int)Math.Round(v)); }
        static string HoverText(int v) { return v <= 0 ? Lang.L("Kapalı") : "+" + Lang.Pct(v); }

        void LoadValues()
        {
            switch (S.Str("dockMode", "fixed")) { case "fixed": Rb("RbFixed").IsChecked = true; break; case "peek": Rb("RbPeek").IsChecked = true; break; default: Rb("RbSmart").IsChecked = true; break; }
            SyncDockEdgeUI();
            Sl("DockPos").Value = Math.Round(DockPosValue() * 100);
            SyncDockAlignLabels();
            SyncDockSettingsUI();
            Sl("DockGap").Value = S.Num("dockGap", 8, 0, 40); Tx("DockGapText").Text = (int)Sl("DockGap").Value + " px";
            Sl("DockSize").Value = Math.Round(S.Num("dockScale", 1.0, 0.6, 1.5) * 100); Tx("DockSizeText").Text = Pct(Sl("DockSize").Value);
            Sl("DockHover").Value = Math.Round((S.Num("dockHover", 1.16, 1.0, 1.6) - 1) * 100); Tx("DockHoverText").Text = HoverText((int)Sl("DockHover").Value);
            Sl("MenuSize").Value = Math.Round(S.Num("menuScale", 1.0, 0.8, 1.5) * 100); Tx("MenuSizeText").Text = Pct(Sl("MenuSize").Value);
            Chk("ChkStartup").IsChecked = File.Exists(StartupLnk);
            bool glass = S.Bool("glassEffects", true);
            Chk("ChkGlass").IsChecked = glass; Chk("ChkDockGlass").IsChecked = glass;
            Sl("DockBlurAmt").Value = S.Num("dockBlurAmt", 45, 10, 100); Tx("DockBlurAmtText").Text = Pct(Sl("DockBlurAmt").Value);
            Chk("ChkDockAnim").IsChecked = S.Bool("dockAnimations", true);
            switch (S.Str("language", "auto")) { case "en": Rb("RbLangEn").IsChecked = true; break; case "tr": Rb("RbLangTr").IsChecked = true; break; default: Rb("RbLangAuto").IsChecked = true; break; }
            Chk("ChkMenuBar").IsChecked = S.Bool("menuBar", false);
            Chk("ChkMenuBg").IsChecked = S.Bool("menuBarBg", false);
            Chk("ChkMenuBlur").IsChecked = S.Bool("menuBarBlur", false);
            Sl("MenuBlurAmt").Value = S.Num("menuBarBlurAmt", 50, 10, 100); Tx("MenuBlurAmtText").Text = Pct(Sl("MenuBlurAmt").Value);
            Sl("MenuBgAmt").Value = S.Num("menuBarBgAmt", 100, 10, 100); Tx("MenuBgAmtText").Text = Pct(Sl("MenuBgAmt").Value);
            string thm = S.Str("theme", "dark");
            Rb(thm == "system" ? "RbThemeSystem" : thm == "light" ? "RbThemeLight" : thm == "auto" ? "RbThemeAuto" : "RbThemeDark").IsChecked = true;
            int ptv = (int)S.Num("panelTransparency", 4, 0, 70), pbv = (int)S.Num("panelBlur", 50, 10, 100), dtv = (int)S.Num("dockTransparency", 15, 0, 90);
            Sl("PanelTrans").Value = ptv; Tx("PanelTransText").Text = ptv <= 0 ? Lang.L("Opak") : Lang.Pct(ptv);
            Sl("PanelBlur").Value = pbv; Tx("PanelBlurText").Text = Lang.Pct(pbv);
            Chk("ChkPanelBlur").IsChecked = S.Bool("panelBlurOn", false);
            Chk("ChkCorners").IsChecked = ScreenCorners.On(S);
            Sl("CornerRadius").Value = ScreenCorners.Radius(S); Tx("CornerRadiusText").Text = (int)Sl("CornerRadius").Value + " px";
            Sl("DockTrans").Value = dtv; Tx("DockTransText").Text = dtv <= 0 ? Lang.L("Opak") : Lang.Pct(dtv);
            Chk("ChkStartBtn").IsChecked = S.Bool("dockShowStart", true);
            Chk("ChkNotch").IsChecked = S.Bool("notch", true);
            if (S.Str("notchStyle", "island") == "notch") Rb("RbStyleNotch").IsChecked = true; else Rb("RbStyleIsland").IsChecked = true;
            foreach (var k in new[] { "Media", "Status", "Timer", "Shelf" }) Chk("ChkMb" + k).IsChecked = S.Bool("mb" + k, true);
            SyncMbOrderRows();
            SyncNotchUI(false);
            El<TextBox>("AccentBox").Text = Ui.Accent; El<Border>("AccentPreview").Background = Ui.Brush(Ui.Accent);
            RenderSwatches();
            SyncSepClearBtn();
            SyncDsRows();
            eyeSyncs.Clear(); AddNotchEyes();
            foreach (var row in El<StackPanel>("NotchExtras").Children.OfType<Border>()) { var g = row.Child as Grid; if (g == null) continue; var old = g.Children.OfType<Border>().FirstOrDefault(x => Grid.GetColumn(x) == 2); if (old != null) { g.Children.Remove(old); var eye = EyeButton((string)row.Tag); Grid.SetColumn(eye, 2); g.Children.Add(eye); } }
            SyncQuickRows();
        }

        // Notch ve Araclar -> Menu araclari: sistem ogeleri (tepsi, Wi-Fi, ses, pil, saat) ve ek ogeler (hava durumu,
        // Bluetooth ...) ortak sirada (dockStatusOrder). Her satir simge, ad, siralama tutamaci ve anahtar.
        Border qDragRow; bool qDragDirty;
        void SyncQuickRows()
        {
            var box = El<StackPanel>("QuickRows"); if (box == null) return;
            box.Children.Clear();
            foreach (var k0 in Dock.DsOrder(S))
            {
                if (IsNotchDs(k0) || Dock.IsSlot(k0)) continue;   // ayirici / bosluk listede yok

                string k = k0; bool sys = !Quick.Is(k);
                string key = Quick.SettingKey(k);
                var row = new Border { Tag = k, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, MinHeight = 34 };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var eye = EyeButton(k); Grid.SetColumn(eye, 2);
                FrameworkElement ic;
                if (k == "weather") { var wi = new WeatherIcon(15); wi.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, Ui.Brush(Ui.ThemeColor("#FFFFFFFF"))); ic = wi; }
                else { var tg = Ui.Glyph(sys ? DsRowGlyphs[Array.IndexOf(Dock.DsKeys, k)] : Quick.Glyph(k), 15, Ui.ThemeColor("#FFFFFFFF")); Quick.ApplyFont(tg, k); ic = tg; }
                ic.HorizontalAlignment = HorizontalAlignment.Left; ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(4, 0, 0, 0);
                var tx = new TextBlock { Text = Lang.L(sys ? Dock.DsName(k) : Quick.Name(k)), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, Background = Brushes.Transparent }; Grid.SetColumn(tx, 1);
                var gr = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Cursor = Cursors.SizeNS, ToolTip = "Sürükleyerek sırala", Margin = new Thickness(0, 0, -4, 0) };
                gr.Child = Ui.Glyph(0xE76F, 14, Ui.ThemeColor("#88FFFFFF")); Grid.SetColumn(gr, 3);
                var cb = new CheckBox { IsChecked = sys ? Dock.SysVisible(S, k) : Quick.Visible(S, k), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(cb, 4);
                Action apply = () =>
                {
                    SetVal(key, Is(cb.IsChecked));
                    if (App.Menu != null) App.Menu.UpdateExtras();
                    if (App.Menu != null && !App.Menu.On) DockUpdate();
                };
                cb.Click += delegate { apply(); };
                tx.MouseLeftButtonUp += delegate { cb.IsChecked = !Is(cb.IsChecked); apply(); };
                gr.MouseEnter += delegate { if (qDragRow == null) gr.Background = Ui.TBrush("#1AFFFFFF"); };
                gr.MouseLeave += delegate { gr.Background = Brushes.Transparent; };
                gr.MouseLeftButtonDown += (s, e) => { qDragRow = row; row.Background = Ui.TBrush("#1FFFFFFF"); gr.CaptureMouse(); e.Handled = true; };
                gr.MouseMove += (s, e) => { if (qDragRow != null && gr.IsMouseCaptured) MoveQuickDrag(e); };
                gr.MouseLeftButtonUp += delegate { EndQuickDrag(); gr.ReleaseMouseCapture(); };
                gr.LostMouseCapture += delegate { if (qDragRow == row) EndQuickDrag(); };
                g.Children.Add(ic); g.Children.Add(tx); g.Children.Add(eye); g.Children.Add(gr); g.Children.Add(cb);
                row.Child = g;
                box.Children.Add(row);
            }
        }
        // goz: acik = menu cubugunda gorunur, kapali = menu cubugundaki "gizli ogeler" okunun icinde (uzerine gelince acilir)
        readonly List<Action> eyeSyncs = new List<Action>();
        Border EyeButton(string key)
        {
            var b = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            if (!Dock.CanCollapse(key)) { b.Cursor = null; return b; }   // sistem tepsisi gizlenemez: goz yok (hizalama icin bos yer)
            Action sync = () =>
            {
                bool hid = Dock.Collapsed(S).Contains(key);
                b.Child = Ui.Glyph(hid ? 0xED1A : 0xE7B3, 14, Ui.ThemeColor(hid ? "#66FFFFFF" : "#CCFFFFFF"));
                b.ToolTip = Lang.L(hid ? "Gizli: menü çubuğunda okun içinde. Tıkla: göster" : "Menü çubuğunda görünür. Tıkla: gizle (okun içine al)");
            };
            sync(); eyeSyncs.Add(sync);
            b.MouseEnter += delegate { b.Background = Ui.TBrush("#1AFFFFFF"); };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                var c = Dock.Collapsed(S); if (!c.Remove(key)) c.Add(key);
                SetVal("mbCollapsed", new ArrayList(c)); sync();
                if (App.Menu != null) App.Menu.UpdateExtras();
            };
            return b;
        }
        void AddNotchEyes()
        {
            foreach (var row in El<StackPanel>("NotchExtras").Children.OfType<Border>())
            {
                var g = row.Child as Grid; if (g == null || g.ColumnDefinitions.Count >= 5) continue;
                g.ColumnDefinitions.Insert(2, new ColumnDefinition { Width = GridLength.Auto });
                foreach (UIElement c in g.Children) { int col = Grid.GetColumn(c); if (col >= 2) Grid.SetColumn(c, col + 1); }
                var eye = EyeButton((string)row.Tag); Grid.SetColumn(eye, 2); g.Children.Add(eye);
            }
        }
        void AddMbSlot(string type)
        {
            var o = Dock.DsOrder(S); int n = 1;
            while (o.Contains(type + ":" + n)) n++;
            o.Insert(0, type + ":" + n);
            SetVal("dockStatusOrder", new ArrayList(o));
            if (App.Menu != null) App.Menu.UpdateExtras();
        }
        // menu araclarinin yeni sirasi ortak siraya yazilir; notch ozellikleri kendi yuvalarinda kalir
        void MoveQuickDrag(MouseEventArgs e)
        {
            var row = qDragRow; var box = (StackPanel)row.Parent;
            if (!DragRowTo(box, row, e.GetPosition(box).Y)) return;
            var sub = box.Children.OfType<Border>().Select(r => (string)r.Tag).ToList();
            var full = Dock.DsOrder(S); int oi = 0;
            for (int i = 0; i < full.Count && oi < sub.Count; i++) if (sub.Contains(full[i])) full[i] = sub[oi++];
            SetVal("dockStatusOrder", new ArrayList(full));
            qDragDirty = true;
        }
        void EndQuickDrag()
        {
            if (qDragRow != null) qDragRow.Background = Brushes.Transparent;
            qDragRow = null;
            if (qDragDirty) { qDragDirty = false; if (App.Menu != null) App.Menu.UpdateExtras(); if (App.Dock != null) App.Dock.ReorderStatusTiles(); }
        }

        // Notch -> Dock'taki simgeler: her satir simge, ad, siralama tutamaci ve anahtar
        static readonly int[] DsRowGlyphs = { 0xE70E, 0xE701, 0xE767, 0xEBA9, 0xE787, 0xEC4F, 0xE9D9, 0xE916, 0xE7B8 };
        Border dsDragRow;
        // notch ozellikleri (medya, durum, zamanlayici, raf); geri kalanlar sistem ogeleri
        static bool IsNotchDs(string k) { return Dock.NotchKeys.Contains(k); }
        void SyncDsRows()
        {
            // (sistem ogeleri -- tepsi, Wi-Fi, ses, pil, saat -- ayarlarda yok: menu cubugu kapaliyken dock'ta hep gorunur)
            var notchBox = El<StackPanel>("DsNotchRows"); notchBox.Children.Clear();
            var hidden = Dock.DsHidden(S);
            foreach (var k in Dock.DsOrder(S))
            {
                if (!IsNotchDs(k)) continue;
                string key = k;
                var box = notchBox;
                var row = new Border { Tag = k, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var ic = Ui.Glyph(DsRowGlyphs[Array.IndexOf(Dock.DsKeys, k)], 15, Ui.ThemeColor("#FFFFFFFF")); ic.HorizontalAlignment = HorizontalAlignment.Left; ic.Margin = new Thickness(4, 0, 0, 0);
                var tx = new TextBlock { Text = Dock.DsName(k), FontSize = 13, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(tx, 1);
                var gr = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Cursor = Cursors.SizeNS, ToolTip = "Sürükleyerek sırala", Margin = new Thickness(0, 0, -4, 0) };
                gr.Child = Ui.Glyph(0xE76F, 14, Ui.ThemeColor("#88FFFFFF")); Grid.SetColumn(gr, 2);
                var cb = new CheckBox { IsChecked = !hidden.Contains(k) }; Grid.SetColumn(cb, 3);
                cb.Click += delegate
                {
                    var h = Dock.DsHidden(S); h.Remove(key);
                    if (!Is(cb.IsChecked)) h.Add(key);
                    SetVal("dockStatusHidden", new ArrayList(h)); DockUpdate();
                };
                gr.MouseEnter += delegate { if (dsDragRow == null) gr.Background = Ui.TBrush("#1AFFFFFF"); };
                gr.MouseLeave += delegate { gr.Background = Brushes.Transparent; };
                gr.MouseLeftButtonDown += (s, e) => { dsDragRow = row; row.Background = Ui.TBrush("#1FFFFFFF"); gr.CaptureMouse(); e.Handled = true; };
                gr.MouseMove += (s, e) => { if (dsDragRow != null && gr.IsMouseCaptured) MoveDsDrag(e); };
                gr.MouseLeftButtonUp += delegate { EndDsDrag(); gr.ReleaseMouseCapture(); };
                gr.LostMouseCapture += delegate { if (dsDragRow == row) EndDsDrag(); };
                g.Children.Add(ic); g.Children.Add(tx); g.Children.Add(gr); g.Children.Add(cb);
                row.Child = g;
                box.Children.Add(row);
            }
        }

        // satir surukleme: suruklenen satir yerinde kalir, komsulari yer degistirir (fare yakalamasi kopmasin); dock aninda guncellenir
        void MoveDsDrag(MouseEventArgs e)
        {
            var row = dsDragRow; var box = (StackPanel)row.Parent;
            if (!DragRowTo(box, row, e.GetPosition(box).Y)) return;
            // notch ozelliklerinin sirasi menu cubuguyla ortak (mbOrder); dock'taki yuvalari dockStatusOrder'da
            var sub = box.Children.OfType<Border>().Select(r => (string)r.Tag).ToList();
            SetVal("mbOrder", new ArrayList(sub));
            SetVal("dockStatusOrder", new ArrayList(Dock.DsOrder(S)));
            dsDragDirty = true;   // dock birakinca bir kez guncellenir (her adimda yeniden kurulmasi takilma yapiyordu)
        }
        bool dsDragDirty;
        void EndDsDrag()
        {
            if (dsDragRow != null) dsDragRow.Background = Brushes.Transparent;
            dsDragRow = null;
            // dock bastan kurulmaz, yalnizca karolarin yeri degisir (menu cubugundaki gibi takilmasiz)
            if (dsDragDirty) { dsDragDirty = false; if (App.Dock != null) App.Dock.ReorderStatusTiles(); if (App.Menu != null) App.Menu.UpdateExtras(); SyncMbOrderRows(); }
        }

        // surukleme: fare komsu satirin ortasini gecince yer degistirilir (kenarda titreme olmaz); yer degistiren komsu
        // eski yerinden yeni yerine kayarak gider. Suruklenen satir agactan cikarilmaz (fare yakalamasi kopmasin).
        static bool DragRowTo(StackPanel box, Border row, double y)
        {
            var kids = box.Children; int cur = kids.IndexOf(row); bool moved = false;
            while (true)
            {
                int nb = -1;
                if (cur + 1 < kids.Count) { var n = (FrameworkElement)kids[cur + 1]; double mid = n.TranslatePoint(new Point(0, n.ActualHeight / 2), box).Y - SlideY(n); if (y > mid) nb = cur + 1; }
                if (nb < 0 && cur > 0) { var p = (FrameworkElement)kids[cur - 1]; double mid = p.TranslatePoint(new Point(0, p.ActualHeight / 2), box).Y - SlideY(p); if (y < mid) nb = cur - 1; }
                if (nb < 0) break;
                var other = (FrameworkElement)kids[nb];
                double d = (nb > cur ? 1 : -1) * row.ActualHeight;   // komsu bu kadar kayar
                kids.RemoveAt(nb); kids.Insert(cur, other); cur = nb; moved = true;
                var tt = other.RenderTransform as TranslateTransform;
                if (tt == null) { tt = new TranslateTransform(); other.RenderTransform = tt; }
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(d + tt.Y, 0, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                box.UpdateLayout();
            }
            return moved;
        }
        static double SlideY(FrameworkElement el) { var tt = el.RenderTransform as TranslateTransform; return tt != null ? tt.Y : 0; }

        void SyncDockEdgeUI()
        {
            bool mbOff = !S.Bool("menuBar", false);
            // menu cubugu acikken dock ustte olamaz: secenek hic gosterilmez (Dock sekmesinde menu cubuguyla ilgili bir sey olmasin)
            Rb("RbEdgeTop").IsEnabled = mbOff;
            Rb("RbEdgeTop").Visibility = mbOff ? Visibility.Visible : Visibility.Collapsed;
            bool was = uiSync; uiSync = true;
            try
            {
                switch (DockEdgeValue()) { case "left": Rb("RbEdgeLeft").IsChecked = true; break; case "right": Rb("RbEdgeRight").IsChecked = true; break; case "top": Rb("RbEdgeTop").IsChecked = true; break; default: Rb("RbEdgeBottom").IsChecked = true; break; }
            }
            finally { uiSync = was; }
        }

        void SyncDockSettingsUI()
        {
            bool was = uiSync; uiSync = true;
            try
            {
                Chk("ChkDockBtn").IsChecked = S.Bool("dockSettingsBtn", true);
                Chk("ChkTrash").IsChecked = S.Bool("dockShowTrash", true);
                Chk("ChkDownloads").IsChecked = S.Bool("dockShowDownloads", true);
                Chk("ChkGrouping").IsChecked = S.Bool("dockGrouping", false);
                switch (S.Str("downloadsView", "grid")) { case "list": Rb("RbDlList").IsChecked = true; break; case "open": Rb("RbDlOpen").IsChecked = true; break; default: Rb("RbDlGrid").IsChecked = true; break; }
            }
            finally { uiSync = was; }
        }

        void SyncDockAlignLabels()
        {
            bool side = Is(Rb("RbEdgeLeft").IsChecked) || Is(Rb("RbEdgeRight").IsChecked);
            Tx("DockPosMin").Text = side ? "Üst" : "Sol";
            Tx("DockPosMax").Text = side ? "Alt" : "Sağ";
            int v = (int)Sl("DockPos").Value;
            Tx("DockPosText").Text = v == 50 ? "Orta" : Pct(v);
            SyncDockPosBubble();
        }

        // ---- kaydiricilarin degeri (yuzde, px): sagdaki sutun yerine tutamacin ustunde, tutamakla birlikte kayan bir balonda
        // (DockPos'taki "Orta" balonu gibi). Balon icin kaydiricinin ustunde 24 px yer acilir.
        static readonly string[] BubbleSliders = { "MenuSize", "MenuBgAmt", "MenuBlurAmt", "DockSize", "DockHover", "DockGap", "DockBlurAmt", "DockTrans", "PanelTrans", "PanelBlur", "CornerRadius" };
        readonly List<KeyValuePair<Slider, Border>> bubbles = new List<KeyValuePair<Slider, Border>>();
        void MakeBubbles()
        {
            var proto = El<Border>("DockPosBubble");
            foreach (var n in BubbleSliders)
            {
                var sl = Sl(n); var tx = Tx(n + "Text"); var g = sl == null ? null : sl.Parent as Grid;
                if (g == null || tx == null || tx.Parent != g) continue;
                g.Children.Remove(tx);
                if (g.ColumnDefinitions.Count >= 4) g.ColumnDefinitions[3].Width = new GridLength(0);
                Grid.SetColumn(tx, 0); Grid.SetRow(tx, 0);
                tx.FontSize = 11.5; tx.TextAlignment = TextAlignment.Center; tx.Margin = new Thickness(0);
                var bb = new Border { Padding = proto.Padding, CornerRadius = proto.CornerRadius, Background = proto.Background, Child = tx, IsHitTestVisible = false };
                var cv = new Canvas { ClipToBounds = false, IsHitTestVisible = false };
                Grid.SetColumn(cv, Grid.GetColumn(sl)); Grid.SetRow(cv, Grid.GetRow(sl));
                cv.Children.Add(bb);
                g.Children.Add(cv);
                g.Margin = new Thickness(g.Margin.Left, g.Margin.Top + 24, g.Margin.Right, g.Margin.Bottom);
                var s2 = sl; var b2 = bb;
                bubbles.Add(new KeyValuePair<Slider, Border>(sl, bb));
                sl.SizeChanged += delegate { PlaceBubble(s2, b2); };
                sl.ValueChanged += delegate { PlaceBubble(s2, b2); };
                bb.SizeChanged += delegate { PlaceBubble(s2, b2); };   // yazi degisince (or. %9 -> %10) yeniden ortalanir
            }
        }
        void SyncBubbles() { foreach (var kv in bubbles) PlaceBubble(kv.Key, kv.Value); }

        // balon, tutamacin (18 px) merkezinin tam ustunde; kaydiricinin satirinin 26 px yukarisinda
        static void PlaceBubble(Slider sl, Border bb)
        {
            if (sl.ActualWidth <= 0) return;
            double frac = sl.Maximum > sl.Minimum ? (sl.Value - sl.Minimum) / (sl.Maximum - sl.Minimum) : 0;
            double bw = bb.ActualWidth > 0 ? bb.ActualWidth : bb.DesiredSize.Width;
            Canvas.SetLeft(bb, Math.Round(9 + frac * (sl.ActualWidth - 18) - bw / 2));
            Canvas.SetTop(bb, -24);   // (kaydiricinin satiri 24 px; balon ustteki 24 px'lik bosluga oturur)
        }

        // deger balonu tutamacin (18 px) merkezinin tam ustunde
        void SyncDockPosBubble()
        {
            var sl = Sl("DockPos"); var bb = El<Border>("DockPosBubble");
            if (sl.ActualWidth <= 0) return;
            bb.UpdateLayout();
            double frac = (sl.Value - sl.Minimum) / (sl.Maximum - sl.Minimum);
            Canvas.SetLeft(bb, 9 + frac * (sl.ActualWidth - 18) - bb.ActualWidth / 2);
            Canvas.SetTop(bb, 2);
        }

        static readonly string[] MbKeys = { "media", "status", "timer", "shelf" };
        List<string> MbOrder()
        {
            var res = new List<string>();
            var raw = S.Raw("mbOrder") as IEnumerable;
            if (raw != null && !(raw is string)) foreach (var o in raw) { string k = Convert.ToString(o); if (MbKeys.Contains(k) && !res.Contains(k)) res.Add(k); }
            foreach (var k in MbKeys) if (!res.Contains(k)) res.Add(k);
            return res;
        }

        void SyncMbOrderRows()
        {
            AddNotchEyes();
            var box = El<StackPanel>("NotchExtras");
            var rows = box.Children.OfType<Border>().ToDictionary(r => (string)r.Tag);
            box.Children.Clear();
            foreach (var k in MbOrder()) box.Children.Add(rows[k]);
        }

        void RenderSwatches()
        {
            var wp = El<WrapPanel>("Swatches"); wp.Children.Clear();
            string cur = El<TextBox>("AccentBox").Text.Trim();
            foreach (var c in AccentPresets)
            {
                var b = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(0, 0, 10, 0), Background = Ui.Brush(c), Cursor = Cursors.Hand, Tag = c, BorderBrush = Ui.TBrush("#FFFFFFFF") };
                b.BorderThickness = new Thickness(string.Equals(c, cur, StringComparison.OrdinalIgnoreCase) ? 3 : 0);
                b.MouseLeftButtonUp += (s, e) => { El<TextBox>("AccentBox").Text = (string)((Border)s).Tag; };
                wp.Children.Add(b);
            }
        }

        ArrayList RawPins()
        {
            var l = S.Raw("pinned") as IEnumerable;
            return l == null || l is string ? new ArrayList() : new ArrayList(l.Cast<object>().ToList());
        }
        static string PinType(object p) { var d = p as Dictionary<string, object>; object t; return d != null && d.TryGetValue("type", out t) ? Convert.ToString(t) : ""; }

        void SyncSepClearBtn()
        {
            var pins = RawPins().Cast<object>().ToList();
            bool anySep = pins.Any(p => PinType(p) == "sep"), anySpace = pins.Any(p => PinType(p) == "space");
            Btn("BtnSepClear").IsEnabled = anySep; Btn("BtnSepEdit").IsEnabled = anySep;
            Btn("BtnSpaceClear").IsEnabled = anySpace; Btn("BtnSpaceEdit").IsEnabled = anySpace;
            // duzenle / kaldir yalnizca dock'ta ayirici (bosluk) varken gorunur
            var sv = anySep ? Visibility.Visible : Visibility.Collapsed; Btn("BtnSepEdit").Visibility = sv; Btn("BtnSepClear").Visibility = sv;
            var pv = anySpace ? Visibility.Visible : Visibility.Collapsed; Btn("BtnSpaceEdit").Visibility = pv; Btn("BtnSpaceClear").Visibility = pv;
        }

        // ================================================================ uygulama
        void SetVal(string key, object v) { if (shot) return; S.Set(key, v); S.Save(); dirty = true; }
        static void DockUpdate() { if (App.Dock != null) App.Dock.Update(true); }
        static void MenuBg() { if (App.Menu != null) App.Menu.SetBg(); }
        DispatcherTimer panelTimer;
        void RefreshPanelsSoon()
        {
            if (shot) return;
            if (panelTimer == null)
            {
                panelTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                panelTimer.Tick += delegate
                {
                    panelTimer.Stop();
                    if (App.Dock != null) App.Dock.ResetMenuStyles();
                    if (App.Menu != null) App.Menu.RefreshPanelBg();
                };
            }
            panelTimer.Stop(); panelTimer.Start();
        }
        // kaydiricilar art arda olay gonderir: dock'u en fazla 80 ms'de bir yeniden yerlestir
        void DockReloadSoon()
        {
            if (dockTimer == null)
            {
                dockTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
                dockTimer.Tick += delegate { dockTimer.Stop(); if (App.Dock != null) App.Dock.Reload(); };
            }
            if (!dockTimer.IsEnabled) dockTimer.Start();
        }

        // menu cubugu, notch, notch stili, menu cubugu boyutu ve vurgu rengi butun parcalara islendigi icin dock, menu cubugu ve notch
        // ayni surecte yeniden kurulur (Kovan kapanip acilmaz, bu pencere acik kalir). Art arda degisiklikler tek seferde uygulanir.
        // reopen: bu pencerenin kendisi de etkilendiyse (vurgu rengi) ayni sekmede yeniden kurulur; Vazgec kaydi korunur
        DispatcherTimer applyTimer; bool applyReopen;
        void ApplySoon(bool reopen)
        {
            if (shot) return;
            applyReopen |= reopen;
            if (applyTimer == null)
            {
                applyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                applyTimer.Tick += delegate
                {
                    applyTimer.Stop();
                    App.Rebuild();
                    if (applyReopen) { applyReopen = false; Rethemed(); }
                    else if (Win.IsVisible) Win.Activate();
                };
            }
            applyTimer.Stop(); applyTimer.Start();
        }

        public static void SetStartup(bool on)
        {
            try
            {
                if (!on) { if (File.Exists(StartupLnk)) File.Delete(StartupLnk); return; }
                if (File.Exists(StartupLnk)) return;
                string exe = Assembly.GetExecutingAssembly().Location;
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic sc = sh.CreateShortcut(StartupLnk);
                sc.TargetPath = exe; sc.WorkingDirectory = Path.GetDirectoryName(exe); sc.Description = "Kovan (C#)";
                sc.Save();
            }
            catch (Exception ex) { Log.Write("Baslangic: " + ex.Message); }
        }

        void Hook()
        {
            foreach (var n in new[] { "RbFixed", "RbSmart", "RbPeek" })
                Rb(n).Checked += delegate
                {
                    if (loading) return;
                    SetVal("dockMode", Is(Rb("RbFixed").IsChecked) ? "fixed" : Is(Rb("RbPeek").IsChecked) ? "peek" : "smart");
                    if (App.Dock != null) App.Dock.Reload();
                };
            foreach (var n in new[] { "RbEdgeBottom", "RbEdgeLeft", "RbEdgeRight", "RbEdgeTop" })
                Rb(n).Checked += delegate
                {
                    if (loading || uiSync) return;
                    string v = Is(Rb("RbEdgeLeft").IsChecked) ? "left" : Is(Rb("RbEdgeRight").IsChecked) ? "right" : Is(Rb("RbEdgeTop").IsChecked) ? "top" : "bottom";
                    bool notchWas = Notch.WantOn(S);
                    SetVal("dockEdge", v); SyncDockAlignLabels();
                    // dock ustteyken notch yerine menu cubugu ogeleri kullanilir: notch acilip kapanacaksa parcalar yeniden kurulur
                    if (Notch.WantOn(S) != notchWas) ApplySoon(false);
                    else if (App.Dock != null) App.Dock.Reload();
                };
            // kenar boyunca konum: kaydirirken dock hemen yer degistirir; ortaya yaklasinca (±4) tam ortaya yapisir
            Sl("DockPos").SizeChanged += delegate { SyncDockPosBubble(); };
            Sl("DockPos").ValueChanged += delegate
            {
                var sl = Sl("DockPos"); double v = sl.Value;
                if (v != 50 && Math.Abs(v - 50) <= 2) { sl.Dispatcher.BeginInvoke(new Action(() => sl.Value = 50), DispatcherPriority.Input); return; }   // ortaya hafifce yapisir
                SyncDockAlignLabels();
                if (loading) return;
                double pv = Math.Round(v) / 100;
                if (pv == S.Num("dockPos", -1, -1, 1)) return;
                SetVal("dockPos", pv);
                if (App.Dock != null) App.Dock.ReloadPosition();
            };
            Chk("ChkGlass").Click += delegate { SetGlass(Is(Chk("ChkGlass").IsChecked)); };
            Chk("ChkDockGlass").Click += delegate { SetGlass(Is(Chk("ChkDockGlass").IsChecked)); };
            Sl("DockBlurAmt").ValueChanged += delegate
            {
                if (loading) return;
                Tx("DockBlurAmtText").Text = Pct(Sl("DockBlurAmt").Value);
                int bv = (int)Math.Round(Sl("DockBlurAmt").Value);
                if (bv == (int)S.Num("dockBlurAmt", 45, 10, 100)) return;   // (kaydirici artik adima yapismiyor: ayni tamsayida tekrar yapma)
                SetVal("dockBlurAmt", bv);
                if (App.Dock != null) App.Dock.ReloadGlass();
            };
            // yumusak kaydirma: tekerlegin her adimi 56 px'lik bir hedef belirler, icerik oraya yavaslayarak kayar
            var sv = El<ScrollViewer>("SetScroll");
            scrTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(12) };
            scrTimer.Tick += delegate
            {
                if (!scrTarget.HasValue) { scrTimer.Stop(); return; }
                double cur = sv.VerticalOffset, d = scrTarget.Value - cur;
                if (Math.Abs(d) < 0.6) { sv.ScrollToVerticalOffset(scrTarget.Value); scrTarget = null; scrTimer.Stop(); return; }
                sv.ScrollToVerticalOffset(cur + d * 0.22);
            };
            sv.PreviewMouseWheel += (s, e) =>
            {
                e.Handled = true;
                double bas = scrTarget.HasValue ? scrTarget.Value : sv.VerticalOffset;
                scrTarget = Math.Max(0, Math.Min(sv.ScrollableHeight, bas - 56 * (e.Delta / 120.0)));
                if (!scrTimer.IsEnabled) scrTimer.Start();
            };
            // tani: kaydirma calismiyor bildirimi icin (kovan.log, pencere basina en fazla 60 satir)
            int diag = 0;
            Action<string> dlog = m =>
            {
                if (shot || diag++ >= 60) return;
                var cap = Mouse.Captured as FrameworkElement; var over = Mouse.DirectlyOver as FrameworkElement;
                Log.Write("ayar-kaydirma " + m + " | win " + Math.Round(Win.ActualWidth) + "x" + Math.Round(Win.ActualHeight) + " " + Win.WindowState
                    + " | sv vp " + Math.Round(sv.ViewportHeight) + " ext " + Math.Round(sv.ExtentHeight) + " kay " + Math.Round(sv.ScrollableHeight) + " ofs " + Math.Round(sv.VerticalOffset)
                    + " vis " + sv.ComputedVerticalScrollBarVisibility + " | over " + (over != null ? over.GetType().Name + ":" + over.Name : "-") + " cap " + (cap != null ? cap.GetType().Name + ":" + cap.Name : "-"));
            };
            Win.PreviewMouseWheel += (s, e) => dlog("tekerlek " + e.Delta + " kaynak " + e.OriginalSource.GetType().Name + " hedef " + (scrTarget.HasValue ? Math.Round(scrTarget.Value).ToString() : "-"));
            Win.PreviewMouseLeftButtonDown += (s, e) => { var p = e.GetPosition(sv); if (p.X > sv.ActualWidth - 30 && p.X <= sv.ActualWidth + 2) dlog("sag kenar tik " + e.OriginalSource.GetType().Name + " x " + Math.Round(p.X)); };
            DateTime scLog = DateTime.MinValue;
            sv.ScrollChanged += (s, e) =>
            {
                bool size = e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0;
                if (!size && (e.VerticalChange == 0 || (DateTime.Now - scLog).TotalMilliseconds < 400)) return;
                scLog = DateTime.Now; dlog("degisti dv " + Math.Round(e.VerticalChange));
            };
            Chk("ChkDockAnim").Click += delegate { SetVal("dockAnimations", Is(Chk("ChkDockAnim").IsChecked)); if (App.Dock != null) App.Dock.Reload(); };
            foreach (var n in new[] { "RbLangAuto", "RbLangTr", "RbLangEn" })
                Rb(n).Checked += delegate
                {
                    if (loading) return;
                    string v = Is(Rb("RbLangEn").IsChecked) ? "en" : Is(Rb("RbLangTr").IsChecked) ? "tr" : "auto";
                    SetVal("language", v);
                    string lg = Lang.Resolve(v);
                    if ((lg == "en") == Lang.En || shot) return;
                    // yeniden baslatmadan uygulanir; bu pencere kendi olayi bittikten sonra yeni dilde ayni sekmede yeniden acilir
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                    t.Tick += delegate { t.Stop(); Lang.Set(lg); };
                    t.Start();
                };
            Btn("BtnResetAll").Click += delegate { ResetAll(); };
            Chk("ChkDockBtn").Click += delegate { SetVal("dockSettingsBtn", Is(Chk("ChkDockBtn").IsChecked)); DockUpdate(); };
            Chk("ChkTrash").Click += delegate { SetVal("dockShowTrash", Is(Chk("ChkTrash").IsChecked)); DockUpdate(); };
            Chk("ChkDownloads").Click += delegate { SetVal("dockShowDownloads", Is(Chk("ChkDownloads").IsChecked)); SetAccOpen(accDl, Is(Chk("ChkDownloads").IsChecked), true); DockUpdate(); };
            Chk("ChkGrouping").Click += delegate { SetVal("dockGrouping", Is(Chk("ChkGrouping").IsChecked)); };
            foreach (var n in new[] { "RbDlGrid", "RbDlList", "RbDlOpen" })
                Rb(n).Checked += delegate
                {
                    if (loading || uiSync) return;
                    SetVal("downloadsView", Is(Rb("RbDlList").IsChecked) ? "list" : Is(Rb("RbDlOpen").IsChecked) ? "open" : "grid");
                    if (App.Dock != null) App.Dock.PreviewDownloads();   // yeni davranis dock'ta kisa bir sure gosterilir
                };
            Btn("BtnSepAdd").Click += delegate { AddPin("sep", "Ayırıcı"); };
            // menu cubugu: yeni ayirici / bosluk en solda; sekme acik oldugu icin hemen surukleyerek tasinabilir
            Btn("BtnMbSepAdd").Click += delegate { AddMbSlot("msep"); };
            Btn("BtnMbSpaceAdd").Click += delegate { AddMbSlot("mspace"); };
            Btn("BtnMbSlotClear").Click += delegate
            {
                SetVal("dockStatusOrder", new ArrayList(Dock.DsOrder(S).Where(k => !Dock.IsSlot(k)).ToList()));
                if (App.Menu != null) App.Menu.UpdateExtras();
            };
            Btn("BtnSpaceAdd").Click += delegate { AddPin("space", "Boşluk"); };
            Btn("BtnSepClear").Click += delegate { ClearPins("sep"); };
            // dock'taki ayiricilari / bosluklari sonradan duzenleme: duzenleme modu acilir (surukle, X ile sil)
            Btn("BtnSepEdit").Click += delegate { if (App.Dock != null) App.Dock.StartEditSession(); };
            Btn("BtnSpaceEdit").Click += delegate { if (App.Dock != null) App.Dock.StartEditSession(); };
            Btn("BtnSpaceClear").Click += delegate { ClearPins("space"); };
            Sl("DockGap").ValueChanged += delegate
            {
                int gv = (int)Math.Round(Sl("DockGap").Value);
                Tx("DockGapText").Text = gv + " px";
                if (loading || gv == (int)S.Num("dockGap", 8, 0, 40)) return;
                SetVal("dockGap", gv); DockReloadSoon();
            };
            Sl("DockSize").ValueChanged += delegate
            {
                if (loading) return;
                Tx("DockSizeText").Text = Pct(Sl("DockSize").Value);
                double dv = Math.Round(Sl("DockSize").Value) / 100;
                if (dv == S.Num("dockScale", 1.0, 0.6, 1.5)) return;
                SetVal("dockScale", dv); DockReloadSoon();
            };
            // Gorunum > Tema: panellerin saydamligi ve arkalarinin bulanikligi (acik paneller hemen guncellenir)
            Sl("PanelTrans").ValueChanged += delegate
            {
                int v = (int)Math.Round(Sl("PanelTrans").Value);
                Tx("PanelTransText").Text = v <= 0 ? Lang.L("Opak") : Lang.Pct(v);
                if (loading || v == (int)S.Num("panelTransparency", 4, 0, 70)) return;
                SetVal("panelTransparency", v); RefreshPanelsSoon();
            };
            Chk("ChkPanelBlur").Click += delegate
            {
                SetVal("panelBlurOn", Is(Chk("ChkPanelBlur").IsChecked));
                SetAccOpen(accPanelBlur, Is(Chk("ChkPanelBlur").IsChecked), true); RefreshPanelsSoon();
            };
            Sl("PanelBlur").ValueChanged += delegate
            {
                int v = (int)Math.Round(Sl("PanelBlur").Value);
                Tx("PanelBlurText").Text = Lang.Pct(v);
                if (loading || v == (int)S.Num("panelBlur", 50, 10, 100)) return;
                SetVal("panelBlur", v); RefreshPanelsSoon();
            };
            // Gorunum > Ekran koseleri: koseler hemen konur / kaldirilir, yaricap kaydirdikca uygulanir
            Chk("ChkCorners").Click += delegate
            {
                SetVal("screenCorners", Is(Chk("ChkCorners").IsChecked));
                SetAccOpen(accCorners, Is(Chk("ChkCorners").IsChecked), true);
                if (!shot) ScreenCorners.Apply();
            };
            Sl("CornerRadius").ValueChanged += delegate
            {
                int v = (int)Math.Round(Sl("CornerRadius").Value);
                Tx("CornerRadiusText").Text = v + " px";
                if (loading || v == (int)ScreenCorners.Radius(S)) return;
                SetVal("screenCornerRadius", v);
                if (!shot) ScreenCorners.Apply();
            };
            // Gorunum > Tema > Dock saydamligi: dock seridi hemen yeni renkle cizilir (cam acikken yeniden alinir)
            Sl("DockTrans").ValueChanged += delegate
            {
                int v = (int)Math.Round(Sl("DockTrans").Value);
                Tx("DockTransText").Text = v <= 0 ? Lang.L("Opak") : Lang.Pct(v);
                if (loading || v == (int)S.Num("dockTransparency", 15, 0, 90)) return;
                SetVal("dockTransparency", v);
                if (App.Dock != null) App.Dock.ReloadGlass();
            };
            Chk("ChkStartBtn").Click += delegate { SetVal("dockShowStart", Is(Chk("ChkStartBtn").IsChecked)); DockUpdate(); };
            Sl("DockHover").ValueChanged += delegate
            {
                int hv = (int)Math.Round(Sl("DockHover").Value);
                Tx("DockHoverText").Text = HoverText(hv);
                if (loading) return;
                double m = 1 + hv / 100.0;
                if (Math.Abs(m - S.Num("dockHover", 1.16, 1.0, 1.6)) < 0.001) return;
                SetVal("dockHover", m); DockReloadSoon();
            };
            // menu cubugu boyutu: birakildiktan sonra Kovan yeniden baslar (menu cubugu, notch ve paneller yeni boya gore kurulur)
            scaleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            scaleTimer.Tick += delegate
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed) return;   // hala surukleniyor
                scaleTimer.Stop();
                ApplySoon(false);
            };
            Sl("MenuSize").ValueChanged += delegate
            {
                if (loading) return;
                Tx("MenuSizeText").Text = Pct(Sl("MenuSize").Value);
                double mv = Math.Round(Sl("MenuSize").Value) / 100;
                if (mv == S.Num("menuScale", 1.0, 0.8, 1.5)) return;
                SetVal("menuScale", mv);
                scaleTimer.Stop(); scaleTimer.Start();
            };
            Chk("ChkStartup").Click += delegate { SetStartup(Is(Chk("ChkStartup").IsChecked)); dirty = true; };
            Chk("ChkMenuBg").Click += delegate { SetVal("menuBarBg", Is(Chk("ChkMenuBg").IsChecked)); MenuBg(); SyncAcc(true); };
            Chk("ChkMenuBlur").Click += delegate { SetVal("menuBarBlur", Is(Chk("ChkMenuBlur").IsChecked)); MenuBg(); SyncAcc(true); };
            Sl("MenuBlurAmt").ValueChanged += delegate
            {
                if (loading) return;
                Tx("MenuBlurAmtText").Text = Pct(Sl("MenuBlurAmt").Value);
                int v = (int)Math.Round(Sl("MenuBlurAmt").Value);
                if (v == (int)S.Num("menuBarBlurAmt", 50, 10, 100)) return;
                SetVal("menuBarBlurAmt", v); MenuBg();
            };
            Sl("MenuBgAmt").ValueChanged += delegate
            {
                if (loading) return;
                Tx("MenuBgAmtText").Text = Pct(Sl("MenuBgAmt").Value);
                int v = (int)Math.Round(Sl("MenuBgAmt").Value);
                if (v == (int)S.Num("menuBarBgAmt", 100, 10, 100)) return;
                SetVal("menuBarBgAmt", v); MenuBg();
            };
            Chk("ChkMenuBar").Click += delegate { SetMenuBar(Is(Chk("ChkMenuBar").IsChecked)); };
            // Notch sekmesindeki kisayol: Menu Cubugu sekmesindeki anahtarla ayni
            Chk("ChkNotchMenuBar").Click += delegate { bool on = Is(Chk("ChkNotchMenuBar").IsChecked); Chk("ChkMenuBar").IsChecked = on; SetMenuBar(on); };
            Chk("ChkNotch").Click += delegate
            {
                SetVal("notch", Is(Chk("ChkNotch").IsChecked)); SyncNotchUI(true);
                ApplySoon(false);
            };
            foreach (var n in new[] { "RbStyleIsland", "RbStyleNotch" })
                Rb(n).Checked += delegate
                {
                    if (loading) return;
                    string st = Is(Rb("RbStyleNotch").IsChecked) ? "notch" : "island";
                    if (st == S.Str("notchStyle", "island")) return;
                    SetVal("notchStyle", st);
                    if (Notch.WantOn(S)) ApplySoon(false);
                };
            foreach (var k in new[] { "Media", "Status", "Timer", "Shelf" })
            {
                var cb = Chk("ChkMb" + k); string key = "mb" + k;
                cb.Click += delegate { SetVal(key, Is(cb.IsChecked)); if (App.Menu != null) App.Menu.UpdateExtras(); };
                // satirdaki yaziya tiklamak da anahtari degistirir (yazi ile anahtar arasinda siralama tutamaci var)
                var lbl = ((Grid)cb.Parent).Children[1] as TextBlock;
                if (lbl != null) lbl.MouseLeftButtonUp += delegate { cb.IsChecked = !Is(cb.IsChecked); SetVal(key, Is(cb.IsChecked)); if (App.Menu != null) App.Menu.UpdateExtras(); };
                var grip = El<Border>("GripMb" + k);
                grip.MouseEnter += delegate { if (mbDragRow == null) grip.Background = Ui.TBrush("#1AFFFFFF"); };
                grip.MouseLeave += delegate { grip.Background = Brushes.Transparent; };
                grip.MouseLeftButtonDown += (s, e) => StartMbDrag(grip, e);
                grip.MouseMove += (s, e) => { if (mbDragRow != null && grip.IsMouseCaptured) MoveMbDrag(e); };
                grip.MouseLeftButtonUp += delegate { EndMbDrag(grip); };
                grip.LostMouseCapture += delegate { if (mbDragRow != null) EndMbDrag(null); };
            }
            foreach (var n in new[] { "RbThemeDark", "RbThemeLight", "RbThemeAuto", "RbThemeSystem" })
                Rb(n).Checked += delegate
                {
                    if (loading || restarting) return;
                    string th = Is(Rb("RbThemeSystem").IsChecked) ? "system" : Is(Rb("RbThemeLight").IsChecked) ? "light" : Is(Rb("RbThemeAuto").IsChecked) ? "auto" : "dark";
                    if (th == S.Str("theme", "dark")) return;
                    SetVal("theme", th);
                    SetAccOpen(El<Border>("ThemeOptsWrap"), th != "system", true);   // saydamlik / bulaniklik ayarlari
                    // "Windows temasina uy"da bu ayarlar varsayilana doner (kayitli degerler korunur, Siyah/Beyaz'da yine gecerli)
                    if (!shot) { if (App.Dock != null) App.Dock.ReloadGlass(); RefreshPanelsSoon(); }
                    bool wantLight = Ui.ThemeLight(S);
                    if (wantLight == Ui.Light || shot) return;
                    // yeniden baslatmadan uygulanir; bu pencere kendi olayi bittikten sonra yeni temayla ayni sekmede yeniden acilir
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                    t.Tick += delegate { t.Stop(); Theme.Apply(wantLight); };
                    t.Start();
                };
            // vurgu rengi: gecerli bir renk secilince kisa bir beklemeden sonra uygulanir (art arda tiklamalarda tek yeniden baslatma)
            accentTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
            accentTimer.Tick += delegate
            {
                accentTimer.Stop();
                string h = El<TextBox>("AccentBox").Text.Trim().ToUpperInvariant();
                if (!IsHex(h) || h == Ui.Accent.ToUpperInvariant() || restarting) return;
                SetVal("accent", h);
                ApplySoon(true);
            };
            El<TextBox>("AccentBox").TextChanged += delegate
            {
                string h = El<TextBox>("AccentBox").Text.Trim();
                if (IsHex(h)) El<Border>("AccentPreview").Background = Ui.Brush(h);
                RenderSwatches();
                if (!loading) { accentTimer.Stop(); accentTimer.Start(); }
            };
            Btn("BtnJson").Click += delegate { Run("notepad.exe", "\"" + SettingsPath + "\""); };
            Btn("BtnShelf").Click += delegate
            {
                if (App.NotchUi != null) App.NotchUi.ClearShelf();
                Btn("BtnShelf").Content = "Raf temizlendi"; Btn("BtnShelf").IsEnabled = false;
            };
            Btn("BtnClose").Click += delegate { Win.Close(); };
            Btn("BtnRevert").Click += delegate { Undo(); };
        }

        static bool IsHex(string h) { return Regex.IsMatch(h ?? "", "^#[0-9A-Fa-f]{6}$"); }

        void SetGlass(bool on)
        {
            SetVal("glassEffects", on);
            Chk("ChkGlass").IsChecked = on; Chk("ChkDockGlass").IsChecked = on;   // Dock sekmesi ve Sistem -> Performans ayni ayar
            if (App.Dock != null) App.Dock.ReloadGlass();
            MenuBg();
            SyncAcc(true);
        }

        void AddPin(string type, string name)
        {
            var pins = RawPins();
            pins.Add(new Dictionary<string, object> { { "type", type }, { "name", name }, { "path", "" } });
            SetVal("pinned", pins); SyncSepClearBtn();
            // dock duzenleme moduna gecer: ayirici/bosluk suruklenip X ile silinebilir, diger simgeler kilitli
            if (App.Dock == null || shot) return;
            if (App.Dock.EditMode) { App.Dock.TouchEdit(); DockUpdate(); } else App.Dock.StartEditSession();
        }

        // canli tema degisimi: acik pencere ayni sekmede yeni temayla yeniden kurulur (Vazgec kaydi korunur)
        public static void Rethemed()
        {
            var c = current;
            if (c == null || c.shot || !c.Win.IsVisible) return;
            c.Reopen(c.tab);
        }
        // pencereyi verilen sekmede, ayni yerde yeniden kur (degerler ayar dosyasindan yeniden okunur; Vazgec kaydi korunur)
        void Reopen(string t)
        {
            if (shot || !Win.IsVisible) return;
            double l = Win.Left, tp = Win.Top; var st = Win.WindowState;
            restarting = true; Win.Close();
            if (st == WindowState.Normal) reopenAt = new Point(l, tp);
            Open(t, true);
        }
        static Point? reopenAt;

        // dock'ta X ile ayirici/bosluk silinince "Tumunu kaldir" dugmeleri guncellenir
        public static void PinsChanged() { if (current != null) current.SyncSepClearBtn(); }

        void ClearPins(string type)
        {
            var pins = new ArrayList(RawPins().Cast<object>().Where(p => PinType(p) != type).ToList());
            SetVal("pinned", pins); DockUpdate(); SyncSepClearBtn();
        }

        // ---- menu cubugu ogelerini tutamactan surukleyerek siralama
        void StartMbDrag(Border grip, MouseButtonEventArgs e)
        {
            var box = El<StackPanel>("NotchExtras");
            DependencyObject row = grip;
            while (row != null && !(row is Border && ((Border)row).Parent == box)) row = VisualTreeHelper.GetParent(row);
            if (row == null) return;
            mbDragRow = (Border)row;
            mbDragRow.Background = Ui.TBrush("#1FFFFFFF");
            grip.CaptureMouse(); e.Handled = true;
        }

        void MoveMbDrag(MouseEventArgs e)
        {
            var box = El<StackPanel>("NotchExtras"); var kids = box.Children; var row = mbDragRow;
            if (!DragRowTo(box, row, e.GetPosition(box).Y)) return;
            SetVal("mbOrder", new ArrayList(kids.OfType<Border>().Select(r => (object)(string)r.Tag).ToList()));
            SetVal("dockStatusOrder", new ArrayList(Dock.DsOrder(S)));   // dock da ayni sirayi kullanir
            mbDragDirty = true;
        }
        bool mbDragDirty;

        void EndMbDrag(Border grip)
        {
            if (mbDragRow != null) mbDragRow.Background = Brushes.Transparent;
            mbDragRow = null;
            if (mbDragDirty) { mbDragDirty = false; if (App.Menu != null) App.Menu.UpdateExtras(); if (App.Dock != null) App.Dock.ReorderStatusTiles(); SyncDsRows(); }
            if (grip != null && grip.IsMouseCaptured) grip.ReleaseMouseCapture();
        }

        void OnKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { Win.Close(); e.Handled = true; return; }
            if (e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                int i = Array.IndexOf(TabKeys, tab), d = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1;
                SelectTab(TabKeys[(i + d + TabKeys.Length) % TabKeys.Length]); e.Handled = true;
            }
        }

        // ---- Vazgec: pencere acildigindaki ayar dosyasi ve "Windows ile baslat" durumu geri yazilir, Kovan yeniden baslar
        void Undo()
        {
            try
            {
                if (!dirty || !File.Exists(UndoPath)) { Win.Close(); return; }
                var u = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(UndoPath, Encoding.UTF8)) as Dictionary<string, object>;
                if (u == null || !(u["settings"] is string)) { Win.Close(); return; }
                File.WriteAllText(SettingsPath, (string)u["settings"], new UTF8Encoding(false));
                S.Load();
                if (u.ContainsKey("startup") && u["startup"] is bool) SetStartup((bool)u["startup"]);
                try { File.Delete(UndoPath); } catch { }
                // Kovan kapanip acilmaz: pencere kapanir, parcalar eski ayarlarla yeniden kurulur; dil de eski haline doner
                restarting = true; Win.Close();
                Lang.Set(Lang.Resolve(S.Str("language", "auto")));
                App.Rebuild();
            }
            catch (Exception ex) { Log.Write("Vazgec: " + ex.Message); Win.Close(); }
        }

        // ================================================================ sekme varsayilanlari
        // ilk acilis (ayar dosyasi yokken): Kovan'in standart ayarlari dosyaya yazilir. Bu degerlere yalnizca "Butun ayarlari
        // sifirla" (ya da sekmenin "Ayarlari Sifirla" dugmesi) doner; var olan ayar dosyasina dokunulmaz, eksik anahtarlar
        // kodun eski varsayilanlarini kullanir (guncelleme kullanicinin ayarlarini degistirmesin). "Windows ile baslat" eklenmez.
        public static void SeedDefaults(Settings s)
        {
            foreach (var k in TabDefaults.Keys) foreach (var kv in Factory(k)) if (kv.Key != "startup" && !s.Has(kv.Key)) s.Set(kv.Key, kv.Value);
        }

        static Dictionary<string, object> Factory(string key)
        {
            var all = new Dictionary<string, object> {
                { "menuBar", true }, { "menuBarBg", false }, { "menuBarBgAmt", 100 }, { "menuBarBlur", false }, { "menuBarBlurAmt", 50 }, { "menuScale", 1.0 },
                { "mbCollapsed", new ArrayList() }, { "mbTray", true }, { "mbWifi", true }, { "mbSound", true }, { "mbBattery", true }, { "mbClock", true },
                { "mbWeather", true }, { "mbBluetooth", true }, { "mbAirplane", false }, { "mbNightlight", false }, { "mbAccess", false }, { "mbCaptions", false }, { "mbHotspot", false }, { "mbNearby", false }, { "mbCast", false }, { "mbProject", false },
                { "notch", true }, { "notchStyle", "island" }, { "mbMedia", true }, { "mbStatus", true }, { "mbTimer", true }, { "mbShelf", true },
                { "mbOrder", new ArrayList { "media", "status", "timer", "shelf" } },
                { "dsNotchOrder", new ArrayList { "media", "status", "timer", "shelf" } }, { "dsNotchHidden", new ArrayList() },
                { "dockEdge", "bottom" }, { "dockPos", 0.5 }, { "dockGap", 8 }, { "dockMode", "fixed" }, { "dockScale", 1.0 }, { "dockHover", 1.16 }, { "dockSettingsBtn", true },
                { "dockShowTrash", true }, { "dockShowDownloads", true }, { "downloadsView", "grid" }, { "dockGrouping", false },
                { "dockStatusOrder", new ArrayList(Dock.DefaultDsOrder) }, { "dockStatusHidden", new ArrayList() }, { "dockBlurAmt", 45 },
                { "theme", "system" }, { "accent", "#F5B83D" }, { "dockTransparency", 15 }, { "panelTransparency", 4 }, { "panelBlurOn", false }, { "panelBlur", 50 }, { "screenCorners", true }, { "screenCornerRadius", 12 }, { "dockShowStart", true },
                { "glassEffects", true }, { "dockAnimations", true } };
            var o = new Dictionary<string, object>();
            foreach (var k in TabDefaults[key]) o[k] = all[k];
            if (key == "system") o["startup"] = true;   // varsayilan: Windows ile baslar
            return o;
        }

        Dictionary<string, object> CurrentValues(string key)
        {
            var o = new Dictionary<string, object>();
            foreach (var k in TabDefaults[key]) o[k] = S.Raw(k);
            if (key == "dock")
            {
                o["dockPos"] = DockPosValue(); o["dockGap"] = S.Num("dockGap", 8, 0, 40); o["dockEdge"] = DockEdgeValue();
            }
            if (key == "notch")
            {
                o["dsNotchOrder"] = new ArrayList(Dock.DsOrder(S).Where(IsNotchDs).ToList());
                o["dsNotchHidden"] = new ArrayList(Dock.DsHidden(S).Where(IsNotchDs).ToList());
            }
            if (key == "system") o["startup"] = File.Exists(StartupLnk);
            return o;
        }

        static Dictionary<string, object> UserDefaults()
        {
            try
            {
                if (File.Exists(UserDefaultsPath))
                {
                    var d = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(UserDefaultsPath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null) return d;
                }
            }
            catch (Exception ex) { Log.Write("Kullanici varsayilanlari okunamadi: " + ex.Message); }
            return new Dictionary<string, object>();
        }

        static string TabTitle(string key) { int i = Array.IndexOf(TabKeys, key); return i < 0 ? key : TabTexts[i]; }

        bool Confirm(string text, string title) { return MessageBox.Show(Win, Lang.L(text), Lang.L(title), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes; }

        // verilen degerleri kaydet; Kovan ayni sekmede yeniden baslar (tum parcalar yeni degerlerle kurulur)
        void ApplyValues(string key, Dictionary<string, object> values)
        {
            try
            {
                MergeDs(values);
                foreach (var kv in values)
                {
                    if (kv.Key == "startup") { SetStartup(kv.Value is bool && (bool)kv.Value); continue; }
                    if (kv.Key == "dockStatusOrder" || kv.Key == "dockStatusHidden" || kv.Key == "dsNotchOrder" || kv.Key == "dsNotchHidden") continue;   // MergeDs yazdi
                    S.Set(kv.Key, kv.Value);
                }
                if (key == "dock") S.Remove("dockAlign");
                S.Save(); dirty = true;
                if (shot) return;
                // Kovan kapanip acilmaz: parcalar yeni degerlerle yeniden kurulur, bu pencere ayni sekmede yeni degerleri gosterir
                // vurgu rengi ya da tema degismediyse pencere kapanip acilmaz, degerler yerinde yeniden okunur
                restarting = true;
                string acc0 = Ui.Accent; bool light0 = Ui.Light;
                Win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    App.Rebuild();
                    if (Ui.Accent != acc0 || Ui.Light != light0) { Reopen(key); return; }
                    restarting = false;
                    loading = true;
                    try { LoadValues(); } catch (Exception ex) { Log.Write("Ayarlar yeniden okunamadi: " + ex.Message); }
                    finally { loading = false; }
                    try { Win.Activate(); } catch { }
                }), DispatcherPriority.Background);
            }
            catch (Exception ex) { Log.Write("Sekme ayarlari uygulanamadi: " + ex.Message); }
        }

        // dock'taki ogeler: sistem ogeleri (tepsi, Wi-Fi, ses, pil, saat) ayarlarda yok (eski kayitli varsayilanlar icin hala birlestirilir),
        // notch ozellikleri (medya, durum, zamanlayici, raf) Notch sekmesinde. Ikisi de dockStatusOrder / dockStatusHidden'da durur.
        // Sekme degerleri yalnizca kendi altkumesini degistirir; digerinin sirasi, yerleri ve gizlenenleri korunur.
        void MergeDs(Dictionary<string, object> values)
        {
            object v;
            List<string> sysOrder = values.TryGetValue("dockStatusOrder", out v) ? KeyList(v).Where(k => !IsNotchDs(k)).ToList() : null;
            List<string> notchOrder = values.TryGetValue("dsNotchOrder", out v) ? KeyList(v).Where(IsNotchDs).ToList() : null;
            List<string> sysHidden = values.TryGetValue("dockStatusHidden", out v) ? KeyList(v).Where(k => !IsNotchDs(k)).ToList() : null;
            List<string> notchHidden = values.TryGetValue("dsNotchHidden", out v) ? KeyList(v).Where(IsNotchDs).ToList() : null;
            if (sysOrder != null || notchOrder != null)
            {
                var cur = Dock.DsOrder(S);
                var sq = Fill(sysOrder, cur.Where(k => !IsNotchDs(k)).ToList());
                var nq = Fill(notchOrder, cur.Where(IsNotchDs).ToList());
                int si = 0, ni = 0;
                // her altkume, sirali listede kendi yuvalarina yerlesir
                var res = cur.Select(k => IsNotchDs(k) ? nq[ni++] : sq[si++]).ToList();
                S.Set("dockStatusOrder", new ArrayList(res));
            }
            if (sysHidden != null || notchHidden != null)
            {
                var cur = Dock.DsHidden(S).Where(k => Dock.DsKeys.Contains(k)).ToList();
                var h = (sysHidden ?? cur.Where(k => !IsNotchDs(k)).ToList()).Concat(notchHidden ?? cur.Where(IsNotchDs).ToList()).Distinct().ToList();
                S.Set("dockStatusHidden", new ArrayList(h));
            }
        }
        static List<string> KeyList(object v)
        {
            var o = new List<string>(); var e = v as IEnumerable;
            if (e != null && !(e is string)) foreach (var x in e) { string k = Convert.ToString(x); if ((Dock.DsKeys.Contains(k) || Dock.IsSlot(k)) && !o.Contains(k)) o.Add(k); }
            return o;
        }
        // istenen sira (eksik ogeler mevcut siralarıyla sona eklenir); istenmediyse mevcut sira
        static List<string> Fill(List<string> want, List<string> cur)
        {
            if (want == null) return cur;
            var r = new List<string>(want); foreach (var k in cur) if (!r.Contains(k)) r.Add(k);
            return r;
        }

        // test (--shot ... --reset-tab <sekme>): onay sormadan sekmeyi ilk kurulum degerlerine dondurur (yalnizca shot modunda)
        public static void TestReset(string key)
        {
            var w = new SettingsWindow(key, false, true);
            w.ApplyValues(key, Factory(key));
            try { w.Win.Close(); } catch { }
        }

        void ResetTab(string key)
        {
            // onay sorulmaz: kullanici ne yaptigini biliyor, Vazgec ile geri alinabilir
            ApplyValues(key, Factory(key));
        }

        void ResetAll()
        {
            // onay sorulmaz: kullanici ne yaptigini biliyor, Vazgec ile geri alinabilir
            var all = new Dictionary<string, object>();
            foreach (var k in TabDefaults.Keys) foreach (var kv in Factory(k)) all[kv.Key] = kv.Value;
            S.Remove("dockAlign");
            // menu cubugu / dock ogelerinin sirasi da ilk kurulum sirasina doner (tepsi, notch ozellikleri, ek ogeler, Wi-Fi, ses, pil, saat)
            S.Remove("dockStatusOrder"); S.Remove("dockStatusHidden"); S.Remove("mbMoreBefore");
            ApplyValues("system", all);
        }

        void RestoreUserDefaults(string key)
        {
            var ud = UserDefaults(); object o;
            var d = ud.TryGetValue(key, out o) ? o as Dictionary<string, object> : null;
            if (d == null) return;
            // onay sorulmaz: kullanici ne yaptigini biliyor, Vazgec ile geri alinabilir
            var v = new Dictionary<string, object>();
            foreach (var kv in d) if (TabDefaults[key].Contains(kv.Key) || kv.Key == "startup") v[kv.Key] = kv.Value;
            ApplyValues(key, v);
        }

        void SaveUserDefaults(string key, Button btn)
        {
            try
            {
                var ud = UserDefaults();
                ud[key] = CurrentValues(key);
                File.WriteAllText(UserDefaultsPath, Json.Indent(new JavaScriptSerializer().Serialize(ud)), new UTF8Encoding(false));
                SyncDefaultButtons();
                // kisa bir onay: dugme yazisi 2 sn "Kaydedildi" olur
                var tx = btn.Content as TextBlock;
                if (tx != null)
                {
                    string old = tx.Text; tx.Text = "Kaydedildi ✓";
                    var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                    t.Tick += delegate { t.Stop(); tx.Text = old; };
                    t.Start();
                }
            }
            catch (Exception ex) { Log.Write("Varsayilan kaydedilemedi: " + ex.Message); }
        }

        // "Varsayilana Don" yalnizca o sekme icin kayitli bir varsayilan varsa etkin
        void SyncDefaultButtons()
        {
            var ud = UserDefaults();
            foreach (var b in restoreBtns)
            {
                bool has = ud.ContainsKey((string)b.Tag);
                b.IsEnabled = has;
                b.ToolTip = has ? "Bu sekmeyi varsayılan olarak kaydettiğin değerlere döndür" : "Henüz bu sekme için bir varsayılan kaydetmedin";
            }
        }

        // ================================================================ test (--shot ... --settings-shot)
        // her sekmenin resmi (sayfanin tamami, kaydirmadan): <onek>-<sekme>.png
        public void SaveShots(string prefix)
        {
            var sv = El<ScrollViewer>("SetScroll");
            // --settings-w <genislik>: dar / genis pencere denemesi (en kucuk genislik MinWidth)
            var av = Environment.GetCommandLineArgs(); int wi = Array.IndexOf(av, "--settings-w"); double ww;
            if (wi >= 0 && wi + 1 < av.Length && double.TryParse(av[wi + 1], out ww)) Win.Width = Math.Max(Win.MinWidth, ww);
            // --size-roundtrip: pencere boyutu dosyaya yazilip geri okunuyor mu (kovan.log'a yazar)
            if (Array.IndexOf(av, "--size-roundtrip") >= 0)
            {
                SaveSize(new Size(812.4, 515.6)); lastSize = new Size(); LoadSize();
                Log.Write("size-roundtrip: " + lastSize.Width + "x" + lastSize.Height);
            }
            double baseH = Win.Height;
            // --scroll-test: kucuk pencerede her sekme kayiyor mu (kovan.log'a yazar)
            if (Array.IndexOf(av, "--scroll-test") >= 0)
            {
                Win.Width = Win.MinWidth; Win.Height = Win.MinHeight;
                foreach (var k in TabKeys)
                {
                    SelectTab(k); Win.UpdateLayout();
                    sv.ScrollToVerticalOffset(200); Win.UpdateLayout();
                    Log.Write("scroll-test " + k + ": win " + Win.ActualWidth + "x" + Win.ActualHeight + " viewport " + sv.ViewportHeight + " extent " + sv.ExtentHeight + " scrollable " + sv.ScrollableHeight + " offset " + sv.VerticalOffset);
                    // tekerlek: sayfanin ortasindaki bir ogeye tekerlek olayi gonder, yumusak kaydirma bitene kadar bekle
                    sv.ScrollToVerticalOffset(0); Win.UpdateLayout();
                    var target = sv.InputHitTest(new Point(sv.ActualWidth / 2, sv.ActualHeight / 2)) as UIElement ?? sv;
                    var we = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
                    target.RaiseEvent(we);
                    if (!we.Handled) { we = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = UIElement.MouseWheelEvent }; target.RaiseEvent(we); }
                    var fr = new DispatcherFrame(); var tt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) }; tt.Tick += delegate { tt.Stop(); fr.Continue = false; }; tt.Start(); Dispatcher.PushFrame(fr);
                    Log.Write("scroll-test " + k + " wheel: target " + target.GetType().Name + " handled " + we.Handled + " offset " + sv.VerticalOffset);
                }
                SelectTab(TabKeys[0]); Win.UpdateLayout(); sv.ScrollToVerticalOffset(120); Win.UpdateLayout();
                Render((FrameworkElement)Win.Content, prefix + "-small.png");
                Win.Width = 1000; Win.Height = baseH;
            }
            foreach (var k in TabKeys)
            {
                SelectTab(k);
                Win.Height = baseH; Win.UpdateLayout();
                double extra = Math.Max(0, sv.ExtentHeight - sv.ViewportHeight);
                if (extra > 0) { Win.Height = baseH + extra + 4; Win.UpdateLayout(); }
                SyncDockPosBubble(); SyncBubbles(); Win.UpdateLayout();
                Render((FrameworkElement)Win.Content, prefix + "-" + k + ".png");
                // pencere ekrandan uzun olamaz: sayfa sigmadiysa sayfanin tamami ayrica
                if (sv.ExtentHeight > sv.ViewportHeight + 1) Render((FrameworkElement)sv.Content, prefix + "-" + k + "-full.png");
            }
            Win.Height = baseH;
        }

        void Render(FrameworkElement root, string file)
        {
            Lang.ConvertTree(Win);
            int w = (int)Math.Ceiling(root.ActualWidth), h = (int)Math.Ceiling(root.ActualHeight);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Win.Background, null, new Rect(0, 0, w, h));
                dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h));
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(file)) enc.Save(f);
        }
    }
}
