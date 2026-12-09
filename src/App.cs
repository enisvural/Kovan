// Kovan (C# surumu) giris noktasi.
// Su an iskelet: tek kopya kontrolu, gunluk, cokme kaydi, ayarlar ve sistem tepsisi simgesi.
// Ozellikler (dock, menu cubugu, notch, paneller) PowerShell surumunden parca parca buraya tasinacak.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Kovan
{
    public static class App
    {
        public static string Root;
        public static Settings Settings;
        public static Application Wpf;
        static Forms.NotifyIcon tray;
        static Mutex mutex;

        [STAThread]
        public static int Main(string[] args)
        {
            var sw = Stopwatch.StartNew();
            Root = AppDomain.CurrentDomain.BaseDirectory;
            // bin\ altindan calisiyorsa ayarlar ve lang-en.json bir ust klasorde (depo duzeni; ilk calismada settings.json henuz yok)
            if (!File.Exists(Path.Combine(Root, "settings.json")) && (File.Exists(Path.Combine(Root, "..", "settings.json")) || File.Exists(Path.Combine(Root, "..", "lang-en.json"))))
                Root = Path.GetFullPath(Path.Combine(Root, ".."));
            Log.Init(Root);

            // tek kopya: ikinci kez acilirsa sessizce cik (cikis kodu 0: izleyici yeniden baslatmaz)
            // "--wait": ayarlardan yeniden baslatma; onceki kopya kapanana kadar bekle
            // (test resimleri "--shot" ekrana bir sey koymaz: calisan Kovan'a engel olmasin diye ayri kilit)
            bool created;
            mutex = new Mutex(true, args.Length >= 2 && args[0] == "--shot" ? @"Local\Kovan.CSharp.Shot." + Process.GetCurrentProcess().Id : @"Local\Kovan.CSharp", out created);
            if (!created && Array.IndexOf(args, "--wait") >= 0)
            {
                try { created = mutex.WaitOne(20000); } catch (AbandonedMutexException) { created = true; }
            }
            if (!created) return 0;

            try { KNative.InstallCrashLog(Log.PathName); } catch (Exception ex) { Log.Write("Cokme kaydi kurulamadi: " + ex.Message); }

            bool firstRun = !File.Exists(Path.Combine(Root, "settings.json"));
            Settings = new Settings(Path.Combine(Root, "settings.json"));
            // ilk acilis: standart ayarlar (ekran koseleri yuvarlak, kapsul notch, Windows temasi, menu cubugu ogelerinin sirasi...)
            if (firstRun) { SettingsWindow.SeedDefaults(Settings); if (!(args.Length >= 2 && args[0] == "--shot")) Settings.Save(); }

            Ui.Init(Settings);
            Lang.Init(Settings);
            // test: "--shot <dosya.png>" dock'u ekrana koymadan kurar, resmini kaydeder ve cikar
            string shot = args.Length >= 2 && args[0] == "--shot" ? args[1] : null;

            Wpf = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try { Wpf.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(ScrollStyle)); }
            catch (Exception ex) { Log.Write("Kaydirma cubugu stili: " + ex.Message); }
            if (shot == null)
            {
                CreateTray(); Lang.StartTimer();
                Focus.RepairCenter();   // onceki oturum yarida kaldiysa bildirim merkezi saydam kalmasin
                try { KNative.WatchPower(); } catch (Exception ex) { Log.Write("Uyku izlenemiyor: " + ex.Message); }
            }
            // Windows gorev cubugu: Kovan (dock) acikken hep gizlidir, fareyle kenara gidilince de gorunmez; Kovan kapaninca geri gelir
            if (shot == null) SetTaskbarHidden(true);
            int si = Array.IndexOf(args, "--settings");
            string reopenTab = si >= 0 && si + 1 < args.Length ? args[si + 1] : null;

            // menu cubugu dock'tan once: ekranin ustunde yer ayirir, dock kalan alana gore yerlesir
            // menu cubugu kapaliyken de kurulur (gosterilmez): ogeleri ve panelleri dock'taki karolardan acilir
            Menu = new MenuBar(Settings);
            Menu.ShotMode = shot != null;
            if (Settings.Bool("menuBar", false)) Menu.Show(); else Menu.StartHidden();

            // calan medya arka planda sorgulanir; notch (ya da notch kapaliysa menu cubugundaki paneller)
            if (shot != null) Media.InitSync(6000); else Media.Start(System.Windows.Threading.Dispatcher.CurrentDispatcher);
            try
            {
                NotchUi = new Notch(Settings, Settings.Num("menuScale", 1.0, 0.8, 1.5)) { ShotMode = shot != null };
                if (NotchUi.On) NotchUi.Show(); else NotchUi.StartTimers();
            }
            catch (Exception ex) { Log.Write("Notch kurulamadi: " + ex); NotchUi = null; }

            long tDock0 = sw.ElapsedMilliseconds;
            Dock = new Dock(Settings);
            Dock.ShotMode = shot != null;
            Dock.BenchReal = shot != null && Array.IndexOf(args, "--mag-bench-real") >= 0;
            // Windows gorev cubugunda sabitlenmis olup dock'ta olmayan uygulamalar eklenir
            // (test: "--taskbar-pins" yalnizca listeyi kovan.log'a yazar; "--import-taskbar" resim modunda da ekler, ayar dosyasina yazar)
            if (shot == null || Array.IndexOf(args, "--import-taskbar") >= 0)
                try { Dock.ImportTaskbarPins(); } catch (Exception ex) { Log.Write("Gorev cubugu sabitleri: " + ex); }
            if (shot != null && Array.IndexOf(args, "--taskbar-pins") >= 0)
                try { foreach (var e in TaskbarPins.Read()) Log.Write("Gorev cubugu sabiti: " + e.Name + " | " + e.Path + " | " + e.Key); }
                catch (Exception ex) { Log.Write("Gorev cubugu sabitleri: " + ex); }
            long tDock1 = sw.ElapsedMilliseconds;
            Dock.Win.ContentRendered += delegate
            {
                Log.Write("Kovan basladi (C#): dock " + (tDock1 - tDock0) + " ms, ilk goruntu " + sw.ElapsedMilliseconds + " ms");
                // ayarlardan yeniden baslatildiysa pencere ayni sekmede geri acilir
                if (shot == null && reopenTab != null) SettingsWindow.Open(reopenTab, true);
                if (shot != null)
                {
                    // "--resume": uykudan uyanilmis gibi her sey yenilenir, resimler ondan sonra alinir
                    if (Array.IndexOf(args, "--resume") >= 0) OnResume();                    // "--dock-edit": dock duzenleme modundayken (ayar dosyasina yazmaz)
                    // "--rebuild": ayar degisikligindeki gibi dock, menu cubugu ve notch yeniden kurulur; resimler yeni parcalardan alinir
                    // ("--set anahtar=deger": yeniden kurmadan once bellekteki ayari degistirir, dosyaya yazmaz)
                    if (Array.IndexOf(args, "--rebuild") >= 0)
                    {
                        for (int i = 0; i + 1 < args.Length; i++)
                        {
                            if (args[i] != "--set") continue;
                            int eq = args[i + 1].IndexOf('='); if (eq <= 0) continue;
                            string k = args[i + 1].Substring(0, eq), v = args[i + 1].Substring(eq + 1); double d;
                            if (v == "true" || v == "false") Settings.Set(k, v == "true");
                            else if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) Settings.Set(k, d);
                            else Settings.Set(k, v);
                        }
                        Rebuild();
                    }
                    if (Array.IndexOf(args, "--dock-edit") >= 0) Dock.SetEditMode(true);
                    // "--mag <sira>": o simgenin uzerine gelinmis gibi (komsularla buyume) resim alinir
                    if (Array.IndexOf(args, "--menu-spot") >= 0) try { Dock.TestMenuSpot(); } catch (Exception ex) { Log.Write("Menu yeri testi: " + ex); }
                    int bi = Array.IndexOf(args, "--mag-bench"); if (bi < 0) bi = Array.IndexOf(args, "--mag-bench-real"); int bMs;
                    if (bi >= 0 && bi + 1 < args.Length && int.TryParse(args[bi + 1], out bMs)) Dock.MagBench(bMs);
                    int mi = Array.IndexOf(args, "--mag"); int mIdx;
                    if (mi >= 0 && mi + 1 < args.Length && int.TryParse(args[mi + 1], out mIdx)) Dock.TestMagnify(mIdx);
                    // "--theme-flip": paneller eski temayla kurulup (dosya-pre-<panel>.png) canli olarak ters temaya cevrilir, resimler ondan sonra alinir
                    if (Array.IndexOf(args, "--theme-flip") >= 0)
                    {
                        if (Menu != null)
                            foreach (var tag in new[] { "sound", "clock", "quick", "wifi" })
                                try { Menu.PanelFor(tag).SaveShot(Path.ChangeExtension(shot, null) + "-pre-" + tag + ".png"); } catch (Exception ex) { Log.Write("Panel resmi (" + tag + "): " + ex.Message); }
                        Theme.Apply(!Ui.Light);
                    }
                    // "--lang-flip": paneller eski dille kurulup canli olarak oteki dile cevrilir, resimler ondan sonra alinir
                    if (Array.IndexOf(args, "--lang-flip") >= 0)
                    {
                        if (Menu != null)
                            foreach (var tag in new[] { "sound", "clock", "quick", "wifi" })
                                try { Menu.PanelFor(tag).SaveShot(Path.ChangeExtension(shot, null) + "-pre-" + tag + ".png"); } catch (Exception ex) { Log.Write("Panel resmi (" + tag + "): " + ex.Message); }
                        Lang.Set(Lang.En ? "tr" : "en");
                    }
                    // "--tick-bench <tekrar>": zamanlayici parcalarinin cagri basina suresi kovan.log'a (bkz. Bench.cs)
                    int tbi = Array.IndexOf(args, "--tick-bench"); int tbN;
                    if (tbi >= 0 && tbi + 1 < args.Length && int.TryParse(args[tbi + 1], out tbN)) try { Bench.Run(tbN); } catch (Exception ex) { Log.Write("Tik olcumu: " + ex); }
                    try { Dock.SaveShot(shot); } catch (Exception ex) { Log.Write("Resim: " + ex.Message); }
                    try { if (Menu != null && Menu.On) Menu.SaveShot(Path.ChangeExtension(shot, null) + "-menu.png"); } catch (Exception ex) { Log.Write("Menu resmi: " + ex.Message); }
                    // gizli ogeler oku acikken (gozu kapali ogeler varsa): dosya-menu-open.png
                    try { if (Menu != null && Menu.On && Menu.TestOpenMore()) Menu.SaveShot(Path.ChangeExtension(shot, null) + "-menu-open.png"); } catch (Exception ex) { Log.Write("Menu resmi: " + ex.Message); }
                    // menu cubugu kapaliyken dock'taki gizli ogeler paneli: dosya-dock-hidden.png
                    try { Dock.TestDsPopShot(Path.ChangeExtension(shot, null) + "-dock-hidden.png"); } catch (Exception ex) { Log.Write("Dock resmi: " + ex.Message); }
                    // "--shot dosya.png --stack downloads|group dosya2.png": yigin penceresinin resmi
                    if (args.Length >= 5 && args[2] == "--stack")
                        try { Dock.SaveStackShot(args[3], args[4]); } catch (Exception ex) { Log.Write("Yigin resmi: " + ex); }
                    // notch: kompakt hali ve dort sayfasi, dosya-notch-*.png
                    if (NotchUi != null) try { NotchUi.SaveShots(Path.ChangeExtension(shot, null) + "-notch"); } catch (Exception ex) { Log.Write("Notch resmi: " + ex); }
                    // "--shot dosya.png --panels": menu cubugu panellerinin (tepsi haric) resimleri, dosya-<panel>.png
                    if (args.Length >= 3 && args[2] == "--panels" && Menu != null)
                        foreach (var tag in System.Linq.Enumerable.Concat(new[] { "sound", "clock", "quick", "wifi" }, Quick.Keys))
                            try { Quick.SyncMode = true; Menu.PanelFor(tag).SaveShot(Path.ChangeExtension(shot, null) + "-" + tag + ".png"); }
                            catch (Exception ex) { Log.Write("Panel resmi (" + tag + "): " + ex); }
                    // "--shot dosya.png --reset-tab <sekme>": sekmeyi onaysiz sifirlar (ayar dosyasina yazar; yalnizca yalitilmis kopyada kullan)
                    int ri = Array.IndexOf(args, "--reset-tab");
                    if (ri >= 0 && ri + 1 < args.Length)
                        try { SettingsWindow.TestReset(args[ri + 1]); } catch (Exception ex) { Log.Write("Sekme sifirlama testi: " + ex); }
                    // "--shot dosya.png --group": dock'un grup yapma cubugu, dosya-group.png
                    if (Array.IndexOf(args, "--group") >= 0 && Dock != null)
                        try { Dock.ShotGroupBar(Path.ChangeExtension(shot, null) + "-group.png"); } catch (Exception ex) { Log.Write("Grup cubugu resmi: " + ex); }
                    // "--shot dosya.png --settings-shot": Ayarlar penceresinin her sekmesi, dosya-settings-<sekme>.png
                    if (Array.IndexOf(args, "--settings-shot") >= 0)
                        try
                        {
                            var sw2 = new SettingsWindow("menu", false, true);
                            sw2.Win.Show();
                            sw2.SaveShots(Path.ChangeExtension(shot, null) + "-settings");
                            sw2.Win.Close();
                        }
                        catch (Exception ex) { Log.Write("Ayarlar resmi: " + ex); }
                    // "--center-test dnd|focus": rahatsiz etmeyini / odaklanmayi bildirim merkezi uzerinden bir kez degistirir
                    int ci = Array.IndexOf(args, "--center-test");
                    if (ci >= 0 && ci + 1 < args.Length)
                    {
                        var fr = new System.Windows.Threading.DispatcherFrame(); var t0 = DateTime.Now;
                        Action<bool> cb = ok => { Log.Write("center-test " + args[ci + 1] + ": " + ok + " " + (int)(DateTime.Now - t0).TotalMilliseconds + " ms, dnd " + Focus.Dnd() + " focus " + Focus.Active()); fr.Continue = false; };
                        if (args[ci + 1] == "focus") Focus.ToggleSession(cb); else Focus.ToggleDnd(cb);
                        System.Windows.Threading.Dispatcher.PushFrame(fr);
                    }
                    Quit();
                }
            };
            Dock.Show();
            if (shot == null) try { ScreenCorners.Apply(); } catch (Exception ex) { Log.Write("Ekran koseleri: " + ex.Message); }
            if (shot == null && Array.IndexOf(args, "--menu-real") >= 0) Dock.RealMenuTest();   // TEST-MENU-REAL
            Wpf.Run();

            Dock.Close();
            if (Menu != null) Menu.Close();
            if (NotchUi != null) NotchUi.Close();
            if (tbHidden) SetTaskbarHidden(false);   // Kovan kapanirken gorev cubugu geri gelir
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            try { mutex.ReleaseMutex(); } catch { }
            return 0;
        }

        // uykudan uyaninca (menu cubugunun yavas tikinden): ekran, calisma alani ve duvar kagidi degismis olabilir.
        // Windows ekrani uyanistan birkac saniye sonra yeniden duzenleyebildigi icin 3 sn sonra bir kez daha yapilir.
        static System.Windows.Threading.DispatcherTimer resumeAgain;
        public static void OnResume() { DoResume(); if (Dock == null || !Dock.ShotMode) ResumeAgain(); }
        static void ResumeAgain()
        {
            if (resumeAgain != null) resumeAgain.Stop();
            resumeAgain = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            resumeAgain.Tick += delegate { resumeAgain.Stop(); resumeAgain = null; DoResume(); };
            resumeAgain.Start();
        }
        static void DoResume()
        {
            Log.Write("Uykudan uyanildi");
            try { if (Menu != null) Menu.Resume(); } catch (Exception ex) { Log.Write("Uyanma (menu cubugu): " + ex.Message); }
            try { if (NotchUi != null) NotchUi.Resume(); } catch (Exception ex) { Log.Write("Uyanma (notch): " + ex.Message); }
            try { if (Dock != null) Dock.Resume(); } catch (Exception ex) { Log.Write("Uyanma (dock): " + ex.Message); }
            try { if (Dock == null || !Dock.ShotMode) ScreenCorners.Apply(); } catch (Exception ex) { Log.Write("Uyanma (ekran koseleri): " + ex.Message); }        }

        public static Dock Dock;
        public static MenuBar Menu;
        public static IntPtr Notch;   // notch penceresi; menu cubugu bulanikligi onu goruntuden gizler
        public static Notch NotchUi;

        // panellerde ses vb. degisince menu cubugundaki simge hemen guncellensin
        public static void RefreshMenuStatus() { if (Menu != null) Menu.RefreshStatus(); }

        public static void Quit()
        {
            Wpf.Shutdown();
        }

        public static void OpenSettings() { SettingsWindow.Open("menu", false); }
        public static void OpenSettings(string tab) { SettingsWindow.Open(tab, false); }

        // yeniden baslat: yeni kopya bu kopya kapanana kadar bekler (--wait); tab verilirse Ayarlar o sekmede geri acilir
        public static void Restart(string tab)
        {
            try
            {
                string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                Process.Start(new ProcessStartInfo(exe, "--wait" + (tab != null ? " --settings " + tab : "")) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
            }
            catch (Exception ex) { Log.Write("Yeniden baslatilamadi: " + ex.Message); return; }
            Quit();
        }

        // ayar degisikligi: Kovan kapanip acilmadan dock, menu cubugu ve notch ayni surecte yeni ayarlarla yeniden kurulur
        // (menu cubugu / notch acma-kapama, notch stili, menu cubugu boyutu, vurgu rengi, sekme sifirlama, Vazgec).
        // Ayarlar penceresi acik kalir; tepsi simgesi, tema ve gorev cubugu da ayar dosyasina gore guncellenir.
        static bool rebuilding;
        public static void Rebuild()
        {
            if (rebuilding || Dock == null) return;
            rebuilding = true;
            bool shot = Dock.ShotMode;   // (test: --rebuild; yeni parcalar da ekran disinda kurulur)
            try
            {
                string a = Settings.Str("accent", "");
                if (System.Text.RegularExpressions.Regex.IsMatch(a, "^#[0-9A-Fa-f]{6}$")) Ui.Accent = a;
                Ui.Light = Ui.ThemeLight(Settings);
                if (tray != null) try { var old = tray.Icon; tray.Icon = MakeHoneyIcon(Ui.Accent); if (old != null) old.Dispose(); } catch { }

                // dock kapatilmaz (notch / menu cubugu degisince dock'un kapanip acilmasi istenmiyordu): yalnizca menu cubugu ve
                // notch yeniden kurulur, dock yeni ayarlarla yerinde guncellenir
                try { if (NotchUi != null) NotchUi.Close(); } catch (Exception ex) { Log.Write("Yeniden kurma (notch kapatma): " + ex.Message); }
                try { if (Menu != null) Menu.Close(); } catch (Exception ex) { Log.Write("Yeniden kurma (menu kapatma): " + ex.Message); }
                Notch = IntPtr.Zero;

                // Main'deki sirayla: menu cubugu (ust kenarda yer ayirir), notch, dock
                Menu = new MenuBar(Settings) { ShotMode = shot };
                if (Settings.Bool("menuBar", false)) Menu.Show(); else Menu.StartHidden();
                try
                {
                    NotchUi = new Notch(Settings, Settings.Num("menuScale", 1.0, 0.8, 1.5)) { ShotMode = shot };
                    if (NotchUi.On) NotchUi.Show(false); else NotchUi.StartTimers();
                }
                catch (Exception ex) { Log.Write("Notch kurulamadi: " + ex); NotchUi = null; }
                if (!shot) try { ScreenCorners.Apply(); } catch (Exception ex) { Log.Write("Ekran koseleri: " + ex.Message); }
                try { Dock.ApplyTheme(); Dock.Reload(); }
                catch (Exception ex)
                {
                    // yerinde guncellenemezse eskisi gibi yeniden kur
                    Log.Write("Yeniden kurma (dock guncelleme): " + ex.Message);
                    try { Dock.Close(); } catch { }
                    Dock = new Dock(Settings) { ShotMode = shot };
                    Dock.Show();
                }
                Log.Write("Ayarlar uygulandi: menu cubugu ve notch yeniden kuruldu, dock guncellendi");
            }
            catch (Exception ex) { Log.Write("Yeniden kurma: " + ex); }
            finally { rebuilding = false; }
        }

        // ---- Windows gorev cubugunu gizle / geri getir
        // Gizlerken: otomatik gizlemeyi acar (calisma alani tum ekrana yayilsin diye) ve cubugu saklar; Windows geri getirirse yeniden saklanir.
        // Geri getirirken: cubugu gosterir ve otomatik gizlemeyi eski haline dondurur.
        // ---- Kovan'daki butun kaydirma cubuklari: ince, yuvarlak uclu, oksuz; uzerine gelince biraz kalinlasir ve belirginlesir.
        // Renk yari saydam gri: hem koyu hem acik temada okunur. Uygulama duzeyinde oldugu icin her pencereye (Ayarlar, yiginlar,
        // paneller, acilir listeler) kendiliginden uygulanir.
        const string ScrollStyle = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='KovanThumb' TargetType='Thumb'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Thumb'>
        <Border x:Name='T' Background='#5A8A8A8A' CornerRadius='3.5'/>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='T' Property='Background' Value='#8C8A8A8A'/></Trigger>
          <Trigger Property='IsDragging' Value='True'><Setter TargetName='T' Property='Background' Value='#B08A8A8A'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key='KovanPage' TargetType='RepeatButton'>
    <Setter Property='OverridesDefaultStyle' Value='True'/><Setter Property='Focusable' Value='False'/><Setter Property='IsTabStop' Value='False'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ScrollBar'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='0'/><Setter Property='Height' Value='Auto'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Grid Background='Transparent' SnapsToDevicePixels='True'>
          <Track x:Name='PART_Track' IsDirectionReversed='True' Margin='0,3,0,3'>
            <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource KovanPage}' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource KovanPage}' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
            <Track.Thumb><Thumb x:Name='Th' Style='{StaticResource KovanThumb}' Width='5' MinHeight='24' HorizontalAlignment='Center'/></Track.Thumb>
          </Track>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Th' Property='Width' Value='7'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
    <Style.Triggers>
      <Trigger Property='Orientation' Value='Horizontal'>
        <Setter Property='Width' Value='Auto'/><Setter Property='MinHeight' Value='0'/><Setter Property='Height' Value='10'/>
        <Setter Property='Template'><Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Grid Background='Transparent' SnapsToDevicePixels='True'>
              <Track x:Name='PART_Track' IsDirectionReversed='False' Margin='3,0,3,0'>
                <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource KovanPage}' Command='ScrollBar.PageLeftCommand'/></Track.DecreaseRepeatButton>
                <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource KovanPage}' Command='ScrollBar.PageRightCommand'/></Track.IncreaseRepeatButton>
                <Track.Thumb><Thumb x:Name='Th' Style='{StaticResource KovanThumb}' Height='5' MinWidth='24' VerticalAlignment='Center'/></Track.Thumb>
              </Track>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Th' Property='Height' Value='7'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value></Setter>
      </Trigger>
    </Style.Triggers>
  </Style>
</ResourceDictionary>";

        static bool tbHidden;
        static System.Windows.Threading.DispatcherTimer tbTimer;
        static int tbTick;
        public static void SetTaskbarHidden(bool hide)
        {
            try
            {
                if (hide)
                {
                    if (!Settings.Has("taskbarPrevAutoHide")) { Settings.Set("taskbarPrevAutoHide", KNative.TaskbarAutoHide()); Settings.Save(); }
                    if (!KNative.TaskbarAutoHide()) KNative.SetTaskbarAutoHide(true);
                    KNative.SetTaskbarVisible(false);
                    KNative.TaskbarGuard(true);
                    tbHidden = true;
                    if (tbTimer == null)
                    {
                        tbTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                        tbTimer.Tick += delegate
                        {
                            if (!tbHidden) return;
                            KNative.SetTaskbarVisible(false);
                            if (tbTick % 7 == 0) KNative.TaskbarGuard(true);   // Gezgin yeniden basladiysa kanca yenilenir
                            if (++tbTick % 17 == 0 && !KNative.TaskbarAutoHide()) KNative.SetTaskbarAutoHide(true);
                        };
                    }
                    tbTimer.Start();
                }
                else
                {
                    if (tbTimer != null) tbTimer.Stop();
                    KNative.TaskbarGuard(false);
                    KNative.SetTaskbarVisible(true);
                    if (Settings.Has("taskbarPrevAutoHide"))
                    {
                        object prev = Settings.Raw("taskbarPrevAutoHide");
                        if (!(prev is bool && (bool)prev)) KNative.SetTaskbarAutoHide(false);
                        Settings.Remove("taskbarPrevAutoHide"); Settings.Save();
                    }
                    tbHidden = false;
                }
            }
            catch (Exception ex) { Log.Write("Gorev cubugu: " + ex.Message); }
        }

        // Ayarlar penceresinin simgesi: tepsideki bal petegi
        public static System.Windows.Media.ImageSource TrayIconSource()
        {
            if (tray == null || tray.Icon == null) return null;
            return System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(tray.Icon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        }

        static void CreateTray()
        {
            tray = new Forms.NotifyIcon();
            tray.Icon = MakeHoneyIcon(Settings.Str("accent", "#F5B83D"));
            tray.Text = "Kovan (C#)";
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Ayarlar…", null, (s, e) => OpenSettings());
            menu.Items.Add("Yeniden başlat", null, (s, e) => Restart(null));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Kovan'dan çık", null, (s, e) => Quit());
            tray.DoubleClick += (s, e) => OpenSettings();
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            UpdateTrayLang();
        }

        // sistem tepsisindeki (Windows Forms) Kovan menusu: ozgun Turkce metinler Tag'de saklanir
        public static void UpdateTrayLang()
        {
            if (tray == null || tray.ContextMenuStrip == null) return;
            foreach (Forms.ToolStripItem it in tray.ContextMenuStrip.Items)
            {
                if (it is Forms.ToolStripSeparator) continue;
                if (it.Tag == null) it.Tag = it.Text;
                it.Text = Lang.L((string)it.Tag);
            }
        }

        // tepsi simgesi: vurgu renginde bal petegi (altigen)
        static Icon MakeHoneyIcon(string hex)
        {
            Color c;
            try { c = ColorTranslator.FromHtml(hex); } catch { c = Color.FromArgb(0xF5, 0xB8, 0x3D); }
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    var pts = new PointF[6];
                    for (int i = 0; i < 6; i++)
                    {
                        double a = Math.PI / 180 * (60 * i - 90);
                        pts[i] = new PointF(16 + 14 * (float)Math.Cos(a), 16 + 14 * (float)Math.Sin(a));
                    }
                    using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }
}
