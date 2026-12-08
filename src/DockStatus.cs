// Menu cubugu kapaliyken dock'taki menu cubugu ogeleri: sistem tepsisi, Wi-Fi, ses, pil, saat ve (notch kapaliyken)
// medya, durum, zamanlayici, raf. Hepsi tek bir kapsulun icinde, menu cubugundaki simgelerle (canli: Wi-Fi sinyali, ses, pil, saat).
// Sira, gorunurluk, gizli ogeler (goz), ayirici ve bosluklar menu cubuguyla ortak (dockStatusOrder, mbX anahtarlari,
// mbCollapsed, mbMoreBefore); paneller karonun ustunde (yan dock'ta yaninda) acilir.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Kovan
{
    public partial class Dock
    {
        public static readonly string[] DsKeys = new[] { "tray", "wifi", "sound", "battery", "clock", "media", "status", "timer", "shelf" }.Concat(Quick.Keys).ToArray();
        static readonly string[] DsNames = new[] { "Sistem tepsisi", "Wi-Fi", "Ses", "Pil", "Saat ve takvim", "Medya", "Durum", "Zamanlayıcı", "Raf" }.Concat(Quick.Names).ToArray();
        static readonly int[] DsGlyphCodes = new[] { 0xE70E, 0xE701, 0xE767, 0xEBA9, 0xE787, 0xEC4F, 0xE9D9, 0xE916, 0xE7B8 }.Concat(Quick.Glyphs).ToArray();
        // menu cubugundaki karsiligi (panel); ek ogelerin (hava durumu, Bluetooth...) etiketi anahtarin kendisi
        static readonly string[] DsTags = new[] { "tray", "wifi", "sound", "quick", "clock", "xmedia", "xstatus", "xtimer", "xshelf" }.Concat(Quick.Keys).ToArray();
        static CultureInfo TRc { get { return Lang.Culture; } }

        readonly Dictionary<string, Border> dsTiles = new Dictionary<string, Border>();
        readonly Dictionary<string, TextBlock> dsGlyphs = new Dictionary<string, TextBlock>();
        readonly Dictionary<string, bool> dsActive = new Dictionary<string, bool>();
        TextBlock[] dsClock; WeatherIcon dsWeather;

        public static string DsName(string k) { int i = Array.IndexOf(DsKeys, k); return i < 0 ? k : DsNames[i]; }
        static bool DsNotchFeature(string k) { return NotchKeys.Contains(k); }

        public static List<string> DsOrder(Settings s)
        {
            var o = new List<string>();
            var raw = s.Raw("dockStatusOrder") as IEnumerable;
            if (raw != null && !(raw is string)) foreach (var x in raw) { string k = Convert.ToString(x); if ((DsKeys.Contains(k) || IsSlot(k)) && !o.Contains(k)) o.Add(k); }
            // eksik ogeler varsayilan siradaki komsularinin yanina girer (menu cubugunun varsayilani: tepsi, notch
            // ozellikleri, Wi-Fi, ses, pil, saat)
            foreach (var k in DefaultDsOrder)
            {
                if (o.Contains(k)) continue;
                int at = 0;
                for (int j = Array.IndexOf(DefaultDsOrder, k) - 1; j >= 0; j--) { int p = o.IndexOf(DefaultDsOrder[j]); if (p >= 0) { at = p + 1; break; } }
                o.Insert(at, k);
            }
            // notch ozelliklerinin kendi aralarindaki sirasi menu cubuguyla ortaktir (mbOrder): dockStatusOrder yalnizca
            // bunlarin sistem ogelerine gore yuvalarini belirler
            var no = NotchOrder(s); int ni = 0;
            for (int i = 0; i < o.Count; i++) if (DsNotchFeature(o[i])) o[i] = no[ni++];
            return o;
        }

        // ---- notch ozelliklerinin (medya, durum, zamanlayici, raf) ortak sirasi: menu cubugu ve dock ayni sirayi kullanir
        public static readonly string[] NotchKeys = { "media", "status", "timer", "shelf" };
        // sistem ogeleri (tepsi, Wi-Fi, ses, pil, saat): varsayilan gorunur; mbTray, mbWifi, mbSound, mbBattery, mbClock ile gizlenir
        public static readonly string[] SysKeys = { "tray", "wifi", "sound", "battery", "clock" };
        public static bool SysVisible(Settings s, string k) { return s.Bool(Quick.SettingKey(k), true); }
        // menu cubugundaki ayirici ("msep:1") ve bosluklar ("mspace:1"): ortak sirada (dockStatusOrder) duran sahte ogeler;
        // menu cubugu kapaliyken dock'taki kapsulde de ayni yerde durur. Ayarlardan eklenir, surukleyerek tasinir, X ile silinir.
        public static bool IsSlot(string k) { return k != null && (k.StartsWith("msep:") || k.StartsWith("mspace:")); }
        public static void RemoveSlot(string k)
        {
            var s = App.Settings; if (s == null) return;
            var o = DsOrder(s); int i = o.IndexOf(k); if (i < 0) return;
            if (s.Str("mbMoreBefore", null) == k) s.Set("mbMoreBefore", i + 1 < o.Count ? o[i + 1] : "");   // gizli ogeler simgesi yerinde kalsin
            o.RemoveAt(i);
            s.Set("dockStatusOrder", new ArrayList(o)); s.Save();
            if (App.Menu != null) App.Menu.UpdateExtras();
            SettingsWindow.NotchOrderChanged();
        }
        // "gizli ogeler" okunun icine alinanlar (Ayarlar'da goz simgesi kapali); menu cubugunda ve dock'ta ayni
        public static List<string> Collapsed(Settings s)
        {
            var o = new List<string>();
            var raw = s.Raw("mbCollapsed") as IEnumerable;
            if (raw != null && !(raw is string)) foreach (var x in raw) { string k = Convert.ToString(x); if (DsKeys.Contains(k) && CanCollapse(k) && !o.Contains(k)) o.Add(k); }
            return o;
        }
        // sistem tepsisi gizli ogelere alinamaz (kendisi zaten bir acilir panel): menu cubugunda ve dock'ta hep gorunur
        public static bool CanCollapse(string k) { return k != "tray"; }
        public static List<string> NotchOrder(Settings s)
        {
            var o = new List<string>();
            var raw = s.Raw("mbOrder") as IEnumerable;
            if (raw != null && !(raw is string)) foreach (var x in raw) { string k = Convert.ToString(x); if (NotchKeys.Contains(k) && !o.Contains(k)) o.Add(k); }
            foreach (var k in NotchKeys) if (!o.Contains(k)) o.Add(k);
            return o;
        }
        // ilk kurulum sirasi: tepsi, notch ozellikleri, ek ogeler (hava durumu, Bluetooth...), Wi-Fi, ses, pil, saat
        public static readonly string[] DefaultDsOrder = new[] { "tray", "media", "status", "timer", "shelf" }.Concat(Quick.Keys).Concat(new[] { "wifi", "sound", "battery", "clock" }).ToArray();
        // menu cubugunda ya da dock'ta fareyle siralaninca: kaydet, iki yeri ve acik ayarlar penceresini esitle.
        // order: o yerde gorunen ogelerin yeni sirasi; gorunmeyenler (gizli notch ozellikleri, pil) ortak sirada yerinde kalir.
        public static void SaveStatusOrder(List<string> order)
        {
            var s = App.Settings; if (s == null) return;
            var full = DsOrder(s); int oi = 0;
            for (int i = 0; i < full.Count && oi < order.Count; i++) if (order.Contains(full[i])) full[i] = order[oi++];
            s.Set("dockStatusOrder", new ArrayList(full));
            s.Set("mbOrder", new ArrayList(full.Where(DsNotchFeature).ToList()));
            s.Save();
            if (App.Menu != null) App.Menu.UpdateExtras();
            if (App.Dock != null) App.Dock.ReorderStatusTiles();
            SettingsWindow.NotchOrderChanged();
        }

        public static List<string> DsHidden(Settings s)
        {
            var o = new List<string>();
            var raw = s.Raw("dockStatusHidden") as IEnumerable;
            if (raw != null && !(raw is string)) foreach (var x in raw) { string k = Convert.ToString(x); if (!string.IsNullOrEmpty(k) && !o.Contains(k)) o.Add(k); }
            return o;
        }

        // oge kapsulde yer alir mi: menu cubugundakiyle ayni anahtarlar (mbTray..., mbMedia..., mbWeather...)
        bool DsBase(string k, MenuBar mb, bool notchOn)
        {
            if (SysKeys.Contains(k)) return SysVisible(S, k) && (k != "battery" || mb.HasBattery);   // pili olmayan bilgisayar
            if (DsNotchFeature(k)) return !notchOn && S.Bool("mb" + char.ToUpper(k[0]) + k.Substring(1), true);   // notch aciksa notch'tan acilir
            return Quick.Visible(S, k);
        }
        // gizli ogeler simgesinin yeri: mbMoreBefore = sagindaki (altindaki) ilk ogenin anahtari ("" en sonda, yoksa en basta)
        public static int MorePos(Settings s, List<string> vis)
        {
            string mb = s.Str("mbMoreBefore", null);
            if (mb == null) return 0;
            if (mb == "") return vis.Count;
            var ord = DsOrder(s); int at = ord.IndexOf(mb); if (at < 0) return 0;
            return vis.Count(k => ord.IndexOf(k) < at);
        }

        // kapsuldeki karolar, menu cubugundakiyle ayni sira ve duzende; ayirici ve bosluklar da yer alir. Gozu kapali
        // ogeler kapsulde yok: "more" okunun uzerine gelince sistem tepsisi gibi acilan panelde durur
        List<string> DsVisible()
        {
            var res = new List<string>();
            var mb = App.Menu;
            if (mb == null || mb.On || S.Bool("menuBar", false)) return res;   // menu cubugu aciksa ogeler orada
            bool notchOn = Notch.WantOn(S) || App.NotchUi == null;
            var col = Collapsed(S);
            var normal = DsOrder(S).Where(k => IsSlot(k) || DsBase(k, mb, notchOn)).ToList();
            if (!normal.Any(k => !IsSlot(k))) return res;   // yalnizca ayirici / bosluk kaldiysa kapsul yok
            var vis = normal.Where(k => !col.Contains(k)).ToList();
            var hid = normal.Where(k => col.Contains(k)).ToList();
            if (hid.Count == 0) return vis;
            int pos = MorePos(S, vis);
            res.AddRange(vis.Take(pos)); res.Add("more"); res.AddRange(vis.Skip(pos));
            return res;
        }

        const double DsGap = 2.5;   // karolarin arasinda 5 px bosluk
        FrameworkElement StatusCapsule(List<string> keys)
        {
            var c = new Grid { Background = Brushes.Transparent, Tag = "dscap" };
            var cap = new Border { CornerRadius = new CornerRadius(21), Background = Brushes.Transparent, Padding = new Thickness(4) };
            var sp = new StackPanel { Orientation = vert ? Orientation.Vertical : Orientation.Horizontal };
            dsSlots.Clear(); dsSlotEdit.Clear();
            if (!keys.Contains("more") || DsEdit) HideDsPop();   // yeniden kurulumda acik gizli ogeler paneli acik kalir
            dsMore = null;
            foreach (var k in keys)
            {
                var t = k == "more" ? DsMoreTile() : IsSlot(k) ? DsSlotTile(k) : DsTile(k);
                t.Margin = vert ? new Thickness(0, DsGap, 0, DsGap) : new Thickness(DsGap, 0, DsGap, 0);
                sp.Children.Add(t);
            }
            cap.Child = sp;
            HookDsDrag(sp);
            dsCap = c; dsCapSp = sp;
            double len = DsCapLen(sp);
            // kapsul dock simgeleriyle ayni hizada: kenar tarafinda acik uygulama noktasi payi birakilir
            switch (edge)
            {
                case "left": c.Width = 56; c.Height = len; cap.HorizontalAlignment = HorizontalAlignment.Right; cap.VerticalAlignment = VerticalAlignment.Center; cap.Margin = new Thickness(0, 0, 7, 0); break;
                case "right": c.Width = 56; c.Height = len; cap.HorizontalAlignment = HorizontalAlignment.Left; cap.VerticalAlignment = VerticalAlignment.Center; cap.Margin = new Thickness(7, 0, 0, 0); break;
                case "top": c.Height = 56; c.Width = len; cap.VerticalAlignment = VerticalAlignment.Bottom; cap.HorizontalAlignment = HorizontalAlignment.Center; cap.Margin = new Thickness(0, 0, 0, 7); break;
                default: c.Height = 56; c.Width = len; cap.VerticalAlignment = VerticalAlignment.Top; cap.HorizontalAlignment = HorizontalAlignment.Center; cap.Margin = new Thickness(0, 7, 0, 0); break;
            }
            c.Children.Add(cap);
            c.RenderTransform = NewTransforms();
            return c;
        }

        // ---- gizli ogeler: Ayarlar'da gozu kapali ogeler kapsulde yer kaplamaz; yerlerinde dock'un acildigi yone bakan
        // bir ok durur (alt dock'ta yukari). Okun uzerine gelince ogeler sistem tepsisi gibi okun ustunde acilan panelde
        // gorunur; fare oktan ve panelden ayrilinca kisa sure sonra kapanir.
        readonly Dictionary<string, Border> dsSlots = new Dictionary<string, Border>();
        readonly Dictionary<string, FrameworkElement[]> dsSlotEdit = new Dictionary<string, FrameworkElement[]>();
        Border dsMore; bool dsMoreOpen, dsMoreLit; DateTime dsMoreOverAt;
        FrameworkElement dsCap; StackPanel dsCapSp;

        static string DsKeyOf(FrameworkElement b)
        {
            var tag = b != null ? b.Tag as string : null;
            return tag != null && tag.StartsWith("ds:") ? tag.Substring(3) : null;
        }
        Border DsEl(string k)
        {
            if (k == "more") return dsMore;
            Border b; if (dsTiles.TryGetValue(k, out b) || dsSlots.TryGetValue(k, out b)) return b;
            return null;
        }
        double DsCapLen(StackPanel sp)
        {
            double len = 8;
            foreach (var t in sp.Children.OfType<Border>()) if (DsKeyOf(t) != null) len += (vert ? t.Height : t.Width) + 2 * DsGap;
            return len + 10;
        }

        Border DsMoreTile()
        {
            var it = new Border { CornerRadius = new CornerRadius(9), Background = Ui.TBrush(DsEdit || dsMoreOpen ? "#26FFFFFF" : "#00FFFFFF"), Cursor = System.Windows.Input.Cursors.Hand,
                Tag = "ds:more", Height = 34, Width = 34, ToolTip = dsMoreOpen ? null : "Gizli öğeler" };
            // menu cubugundaki gibi dolgulu daire icinde oyuk ok; ok panelin acildigi yone bakar (alt dock'ta yukari)
            it.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, Ui.Brush(Ui.ThemeColor("#FFFFFFFF")));
            var ic = MenuBar.MoreIcon(); ic.HorizontalAlignment = HorizontalAlignment.Center;
            ic.Width = 17; ic.Height = 17; ic.Stretch = Stretch.Uniform;
            var rt = ic.RenderTransform as RotateTransform;
            if (rt != null) rt.Angle = edge == "top" ? 270 : edge == "left" ? 180 : edge == "right" ? 0 : 90;
            it.Child = ic;
            dsMore = it; dsMoreLit = DsEdit || dsMoreOpen;
            // gizli bir ogenin paneli aciksa (okun yerinde) uzerine gelmek gizli ogeler panelini acmaz; oka tiklamak o paneli
            // kapatir (gorunen karolardaki gibi ac / kapa)
            it.MouseEnter += delegate { it.Background = Ui.TBrush("#26FFFFFF"); if (!DsEdit && groupSel == null && !editMode && !DsHiddenPanelOpen()) SetDsMore(true); };
            it.PreviewMouseLeftButtonDown += (s, e) => { dsMoreDownHadPanel = DsHiddenPanelOpen(); };
            it.MouseLeave += delegate { if (!dsMoreOpen && !DsEdit) it.Background = Ui.TBrush("#00FFFFFF"); };
            it.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!DsEdit || dsReorder == null || dsReorder.Active || groupSel != null || editMode || it.Parent != dsReorderPanel) return;
                ResetMag(); dragging = true;
                dsReorder.Start(it, e); e.Handled = true;
            };
            it.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            it.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true; if (groupSel != null || editMode || DsEdit) return;
                if (dsMoreDownHadPanel || DsHiddenPanelOpen()) { dsMoreDownHadPanel = false; CloseDsHiddenPanel(); HideDsPop(); return; }
                SetDsMore(!dsMoreOpen);
            };
            it.MouseRightButtonUp += (s, e) => { e.Handled = true; };
            return it;
        }

        // ayirici ("msep:N") ve bosluk ("mspace:N"): menu cubugundakilerle ayni; ayarlarin Notch ve Araclar sekmesi
        // acikken kesikli cerceveyle gorunur, surukleyerek tasinir, uzerine gelince cikan X ile silinir
        Border DsSlotTile(string k)
        {
            bool sep = k.StartsWith("msep:");
            double along = sep ? 13 : 26;
            var b = new Border { Tag = "ds:" + k, CornerRadius = new CornerRadius(7), Background = Brushes.Transparent };
            if (vert) { b.Width = 34; b.Height = along; } else { b.Height = 34; b.Width = along; }
            var g = new Grid(); b.Child = g;
            var fg = Ui.Brush(Ui.ThemeColor("#FFFFFFFF"));
            if (sep) g.Children.Add(new System.Windows.Shapes.Rectangle { Width = vert ? 18 : 1.4, Height = vert ? 1.4 : 18, Fill = fg, Opacity = 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var outline = new System.Windows.Shapes.Rectangle { RadiusX = 5, RadiusY = 5, StrokeThickness = 1, StrokeDashArray = DoubleCollection.Parse("3 2"), Stroke = fg, Opacity = 0.6, Visibility = DsEdit ? Visibility.Visible : Visibility.Collapsed };
            g.Children.Add(outline);
            var x = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(6.5), Background = Ui.Brush("#FFE5484D"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -5, -5, 0), Cursor = System.Windows.Input.Cursors.Hand, Visibility = Visibility.Collapsed, ToolTip = sep ? "Bu ayırıcıyı sil" : "Bu boşluğu sil" };
            x.Child = new TextBlock { FontFamily = Ui.IconFont, Text = char.ConvertFromUtf32(0xE711), FontSize = 7, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            x.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (DsEdit) RemoveSlot(k); };
            g.Children.Add(x);
            b.ToolTip = DsEdit ? (sep ? "Ayırıcı · Sürükle: taşı · X: sil" : "Boşluk · Sürükle: taşı · X: sil") : null;
            b.MouseEnter += delegate { if (DsEdit) x.Visibility = Visibility.Visible; };
            b.MouseLeave += delegate { x.Visibility = Visibility.Collapsed; };
            b.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!DsEdit || dsReorder == null || dsReorder.Active || groupSel != null || editMode || b.Parent != dsReorderPanel) return;
                var src = e.OriginalSource as DependencyObject;
                if (src != null && (src == x || x.IsAncestorOf(src))) return;   // X: silme
                ResetMag(); dragging = true;
                dsReorder.Start(b, e); e.Handled = true;
            };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; };
            dsSlots[k] = b; dsSlotEdit[k] = new FrameworkElement[] { outline, x };
            return b;
        }
        void RefreshDsSlotEdit()
        {
            foreach (var kv in dsSlots)
            {
                var ed = dsSlotEdit[kv.Key];
                ed[0].Visibility = DsEdit ? Visibility.Visible : Visibility.Collapsed;
                if (!DsEdit) ed[1].Visibility = Visibility.Collapsed;
                bool sep = kv.Key.StartsWith("msep:");
                kv.Value.ToolTip = DsEdit ? (sep ? "Ayırıcı · Sürükle: taşı · X: sil" : "Boşluk · Sürükle: taşı · X: sil") : null;
            }
        }

        // gizli ogeler paneli (sistem tepsisi gibi): okun ustunde (ust dock'ta altinda, yan dock'ta yaninda) kucuk bir
        // pencerede gozu kapali ogelerin karolari. Ogeye tiklayinca paneli okun yerinde acilir, bu pencere kapanir.
        Window dsPop; Border dsPopBox; StackPanel dsPopSp; bool dsBuildingPop, dsMoreDownHadPanel, dsPlacingPop;
        string dsPopOpenKey;   // gizli ogeler panelinden acilan son oge (paneli okun yerinde)
        DateTime dsPopOpenAt;   // (tepsi paneli gibi gec acilan paneller: acilana kadar da acik sayilir)
        bool DsHiddenPanelOpen() { return dsPopOpenKey != null && (DsOpen(dsPopOpenKey) || (DateTime.Now - dsPopOpenAt).TotalMilliseconds < 1200); }
        void CloseDsHiddenPanel()
        {
            var k = dsPopOpenKey; dsPopOpenKey = null;
            if (k == null) return;
            try
            {
                if (DsNotchFeature(k)) { if (App.NotchUi != null) App.NotchUi.ClosePanel(); }
                else if (App.Menu != null) App.Menu.HidePanels();
            }
            catch (Exception ex) { Log.Write("Gizli oge paneli: " + ex.Message); }
        }
        readonly List<string> dsPopKeys = new List<string>();
        List<string> DsHiddenKeys()
        {
            var mb = App.Menu; var res = new List<string>(); if (mb == null) return res;
            bool notchOn = Notch.WantOn(S) || App.NotchUi == null;
            var col = Collapsed(S);
            foreach (var k in DsOrder(S)) if (!IsSlot(k) && col.Contains(k) && DsBase(k, mb, notchOn)) res.Add(k);
            return res;
        }
        void SetDsMore(bool open)
        {
            if (open) ShowDsPop(); else HideDsPop();
        }
        void BuildDsPop(List<string> keys)
        {
            if (dsPop == null)
            {
                dsPop = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false,
                    ShowActivated = false, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, UseLayoutRounding = true, Title = "Kovan Gizli" };
                dsPop.SourceInitialized += delegate { KNative.MakeTool(new System.Windows.Interop.WindowInteropHelper(dsPop).Handle, true); };
            }
            DropDsPopTiles();
            var bd = new Border { Margin = new Thickness(10), CornerRadius = new CornerRadius(14), Background = PanelBrush(), BorderBrush = PanelBorder(), BorderThickness = new Thickness(1), Padding = new Thickness(5),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Direction = 270, Opacity = 0.22, Color = Colors.Black } };
            var sp = new StackPanel { Orientation = vert ? Orientation.Vertical : Orientation.Horizontal };
            dsBuildingPop = true;
            try
            {
                foreach (var k in keys)
                {
                    var t = DsTile(k);
                    t.Margin = vert ? new Thickness(0, DsGap, 0, DsGap) : new Thickness(DsGap, 0, DsGap, 0);
                    sp.Children.Add(t); dsPopKeys.Add(k);
                }
            }
            finally { dsBuildingPop = false; }
            bd.Child = sp; dsPop.Content = bd; dsPopBox = bd; dsPopSp = sp;
            UpdateStatusTiles();
        }
        void ShowDsPop()
        {
            if (dsMore == null || DsEdit) return;
            var keys = DsHiddenKeys(); if (keys.Count == 0) return;
            try
            {
                BuildDsPop(keys);
                dsPop.Left = -10000; dsPop.Top = -10000;
                dsPop.Show(); dsPop.UpdateLayout();
                double x, y;
                dsPlacingPop = true; bool placed;
                try { placed = PlaceBox(dsMore, dsPopBox.ActualWidth, dsPopBox.ActualHeight, out x, out y); } finally { dsPlacingPop = false; }
                if (!placed) { HideDsPop(); return; }
                dsPop.Left = x - 10; dsPop.Top = y - 10;
                PanelGlass(dsPopBox);
                Ui.OpenAnim(dsPopBox, edge);
                dsMoreOpen = true; dsMoreOverAt = DateTime.Now;
                dsMore.ToolTip = null;
                dsMoreLit = true; dsMore.Background = Ui.TBrush("#26FFFFFF");
            }
            catch (Exception ex) { Log.Write("Gizli ogeler: " + ex.Message); }
        }
        void HideDsPop()
        {
            dsMoreOpen = false;
            try { if (dsPop != null && dsPop.IsVisible) dsPop.Hide(); } catch { }
            DropDsPopTiles();
            if (dsMore != null) dsMore.ToolTip = "Gizli öğeler";
        }
        // paneldeki karolar kapaninca canli guncellemeden cikar (kapsuldeki ayni anahtarli karoya dokunmadan)
        void DropDsPopTiles()
        {
            foreach (var k in dsPopKeys)
            {
                Border t;
                if (!dsTiles.TryGetValue(k, out t) || t.Parent != dsPopSp) continue;
                dsTiles.Remove(k); dsGlyphs.Remove(k); dsActive.Remove(k);
                if (k == "clock") dsClock = null;
                if (k == "weather") dsWeather = null;
            }
            dsPopKeys.Clear();
            if (dsPopSp != null) dsPopSp.Children.Clear();
        }
        // fare oktan ve panelden ayrilinca kisa sure sonra kapanir
        void CheckDsMore(DateTime now)
        {
            if (!dsMoreOpen) return;
            if (DsEdit || dsMore == null || dsPop == null || !dsPop.IsVisible) { HideDsPop(); return; }
            bool over = dsMore.IsMouseOver || dsPop.IsMouseOver || DsHiddenPanelOpen();   // panel kapanana kadar acik
            if (over) dsMoreOverAt = now;
            else if ((now - dsMoreOverAt).TotalMilliseconds > 900) HideDsPop();
        }
        // test (--shot): gizli ogeler panelinin resmi; gizli oge yoksa false
        public bool TestDsPopShot(string file)
        {
            if (dsMore == null) return false;
            var keys = DsHiddenKeys(); if (keys.Count == 0) return false;
            BuildDsPop(keys);
            dsPop.Left = -30000; dsPop.Top = -30000; dsPop.Show(); dsPop.UpdateLayout();
            var c = (FrameworkElement)dsPop.Content;
            int w = (int)Math.Ceiling(c.ActualWidth + 20), h = (int)Math.Ceiling(c.ActualHeight + 20);
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(Ui.Brush("#FF5A6B7A"), null, new Rect(0, 0, w, h));
            rtb.Render(dv); rtb.Render(c);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            using (var fs = System.IO.File.Create(file)) enc.Save(fs);
            HideDsPop();
            return true;
        }

        Border DsTile(string k)
        {
            // vurgu, dock simgelerinin karolari gibi yuvarlak koseli kare
            var it = new Border { CornerRadius = new CornerRadius(9), Background = Ui.TBrush("#00FFFFFF"), Cursor = System.Windows.Input.Cursors.Hand, Tag = "ds:" + k, Height = 34, Width = 34, ToolTip = DsName(k) };
            string fg = Ui.ThemeColor("#FFFFFFFF");
            if (k == "clock")
            {
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var tm = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush(fg), HorizontalAlignment = HorizontalAlignment.Center };
                tm.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
                TextBlock dt;
                if (vert)
                {
                    // yan dock'ta dar: saat ustte, tarih altta
                    it.Height = 40; tm.FontSize = 10.5;
                    dt = new TextBlock { FontSize = 8, Foreground = Ui.TBrush("#AAFFFFFF"), HorizontalAlignment = HorizontalAlignment.Center };
                    sp.Children.Add(tm); sp.Children.Add(dt);
                }
                else
                {
                    // alt / ust dock'ta menu cubugundaki gibi yan yana: "Cmt 5 Ara   13:34"
                    sp.Orientation = Orientation.Horizontal; sp.HorizontalAlignment = HorizontalAlignment.Center;
                    dt = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush(fg) };
                    tm.FontSize = 14; tm.Margin = new Thickness(9, 0, 0, 0);
                    sp.Children.Add(dt); sp.Children.Add(tm);
                }
                it.Child = sp;
                dsClock = new[] { tm, dt };
                SetDsClock();
                if (!vert)
                {
                    // genislik yazinin uzunluguna gore (gun / ay adina gore degisir) + vurgu icin yan bosluk
                    sp.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    it.Width = Math.Ceiling(sp.DesiredSize.Width) + 22;
                }
            }
            else
            {
                int gl = DsGlyphCodes[Array.IndexOf(DsKeys, k)];
                // tepsi oku panelin acildigi yone bakar
                if (k == "tray") gl = edge == "top" ? 0xE70D : edge == "left" ? 0xE76C : edge == "right" ? 0xE76B : 0xE70E;
                if (k == "weather")
                {
                    // hava durumu: ince cizgi stilinde vektor simge (DockStatus guncellemesinde koda gore degisir)
                    dsWeather = new WeatherIcon(16) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    dsWeather.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, Ui.Brush(fg));
                    var w0 = Weather.Cur; dsWeather.Set(w0 != null ? w0.Code : -1, w0 == null || w0.IsDay);
                    it.Child = dsWeather;
                }
                else { var g = Ui.Glyph(gl, 16, fg); Quick.ApplyFont(g, k); it.Child = g; dsGlyphs[k] = g; }
            }
            if (k == "shelf")
            {
                // raf karosu: dosya / metin surukleyince raf paneli karonun yaninda acilir; dogrudan karoya da birakilabilir
                it.AllowDrop = true;
                it.DragEnter += (s, e) => { if (App.NotchUi != null) App.NotchUi.ShelfDragEnter(it); e.Effects = DragDropEffects.Copy; e.Handled = true; };
                it.DragOver += (s, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
                it.Drop += (s, e) => { e.Handled = true; if (App.NotchUi != null) App.NotchUi.DropToShelf(e.Data); };   // dock'a uygulama olarak sabitlenmesin
            }
            if (DsEdit) it.Background = Ui.TBrush("#26FFFFFF");
            it.MouseEnter += delegate { it.Background = Ui.TBrush("#26FFFFFF"); };
            it.MouseLeave += delegate { if (!DsOpen(k) && !DsEdit) it.Background = Ui.TBrush("#00FFFFFF"); };
            it.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!DsEdit || dsReorder == null || dsReorder.Active || groupSel != null || editMode || it.Parent != dsReorderPanel) return;
                // surukleme bitene kadar dock yeniden kurulmaz ve buyumez: dock'a tiklayinca ayarlar penceresi odagi
                // kaybeder, dock bunu (ayarlar simgesinin noktasi) gorup kendini yeniden kuruyor, surukleme kopuyordu
                ResetMag(); dragging = true;
                dsReorder.Start(it, e); e.Handled = true;
            };
            it.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            // gizli ogeler panelindeki karo: paneli okun yerinde acilir (bu pencere kapanir)
            bool inPop = dsBuildingPop, popDownHad = false;
            if (inPop) it.PreviewMouseLeftButtonDown += (s, e) => { popDownHad = dsPopOpenKey == k && DsOpen(k); };
            it.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true; if (groupSel != null || editMode || DsEdit) return;
                if (inPop)
                {
                    // gizli ogeler paneli, acilan panel kapanana kadar acik kalir; panel onun ustunde (karonun hizasinda) acilir.
                    // Ayni karoya tekrar tiklamak paneli kapatir (disari tiklamayla zaten kapanmis olsa da yeniden acmaz)
                    bool had = popDownHad || DsOpen(k); popDownHad = false;
                    if (had) { if (DsOpen(k)) CloseDsHiddenPanel(); else dsPopOpenKey = null; dsMoreOverAt = DateTime.Now; return; }
                    if (dsMore != null) { dsPopOpenKey = k; dsPopOpenAt = DateTime.Now; InvokeDs(k, dsMore); }
                    return;
                }
                InvokeDs(k, it);
            };
            it.MouseRightButtonUp += (s, e) => { e.Handled = true; if (groupSel == null && !editMode && !inPop) ShowMenu(it); };
            dsTiles[k] = it;
            return it;
        }

        void InvokeDs(string k, FrameworkElement el)
        {
            if (App.Menu == null) return;
            App.Menu.InvokeFrom(DsTags[Array.IndexOf(DsKeys, k)], el);
        }

        bool DsOpen(string k) { return App.Menu != null && App.Menu.PanelOpenFor(DsTags[Array.IndexOf(DsKeys, k)]); }
        // (gizli ogelerden acilan paneller de sayilir: dock o panel acikken gizlenmesin)
        bool DsPanelOpen()
        {
            if (dsPop != null && dsPop.IsVisible) return true;
            foreach (var k in DsKeys) if (DsOpen(k)) return true;
            return false;
        }

        // acik panellerin karolari vurgulu kalir, digerleri (fare uzerinde degilse) saydam
        void UpdateDsActive()
        {
            foreach (var kv in dsTiles)
            {
                bool on = DsOpen(kv.Key) || kv.Value.IsMouseOver || DsEdit;
                bool was;
                if (dsActive.TryGetValue(kv.Key, out was) && was == on) continue;
                dsActive[kv.Key] = on;
                kv.Value.Background = Ui.TBrush(on ? "#26FFFFFF" : "#00FFFFFF");
            }
            if (dsMore != null)
            {
                bool on = dsMoreOpen || dsMore.IsMouseOver || DsEdit || DsHiddenPanelOpen();
                if (on != dsMoreLit) { dsMoreLit = on; dsMore.Background = Ui.TBrush(on ? "#26FFFFFF" : "#00FFFFFF"); }
            }
        }

        // ayarlarda sira degisince: dock bastan kurulmaz (butun simgeler yeniden yuklenince takiliyordu), kapsuldeki
        // karolarin yalnizca yeri degistirilir (menu cubugundaki gibi). Gorunen karolar degistiyse tam guncelleme yapilir.
        public void ReorderStatusTiles()
        {
            try
            {
                var want = DsVisible();
                var sp = dsCapSp;
                bool ok = sp != null && want.Count > 0 && PresentationSource.FromVisual(sp) != null && sp.Children.Count == want.Count;
                if (ok) foreach (var k in want) { var t = DsEl(k); if (t == null || t.Parent != sp) { ok = false; break; } }
                if (!ok) { if (want.Count > 0 || sp != null) Update(true); return; }
                for (int i = 0; i < want.Count; i++)
                {
                    var el = DsEl(want[i]);
                    if (sp.Children.IndexOf(el) != i) { sp.Children.Remove(el); sp.Children.Insert(i, el); }
                }
                // gizli ogeler degistiyse panel kapanir (bir sonraki acilista yeniden kurulur); degismediyse acik kalir
                // (menu cubugu durum degisince sik sik buraya gelir: acik bir gizli oge paneli kapanmasin)
                if (dsMoreOpen && !DsHiddenKeys().SequenceEqual(dsPopKeys)) HideDsPop();
            }
            catch (Exception ex) { Log.Write("Dock karo sirasi: " + ex.Message); Update(true); }
        }

        // ---- ayarlarin Notch -> Dock'taki simgeler bolumu acikken: kapsuldeki butun karolar (tepsi, Wi-Fi, ses, pil, saat,
        // notch ozellikleri) vurgulu durur ve fareyle surukleyerek siralanir. Animasyon dock'taki simgelerin suruklenmesiyle
        // ayni (SlideReorder). Sira menu cubuguyla ortaktir (SaveStatusOrder).
        public static bool DsEdit;
        SlideReorder dsReorder; StackPanel dsReorderPanel;
        public void SetDsEdit(bool on)
        {
            if (DsEdit == on) return;
            DsEdit = on;
            if (!on && dsReorder != null && dsReorder.Active) dsReorder.End(false);
            if (on && dsMoreOpen) HideDsPop();   // siralama sirasinda gizli ogeler paneli kapali (menu cubugundaki gibi)
            RefreshDsSlotEdit();
            dsActive.Clear(); UpdateDsActive();
        }
        void HookDsDrag(StackPanel sp)
        {
            dsReorderPanel = sp;
            dsReorder = new SlideReorder(sp, () => vert, 34, el => { var b = el as Border; var tag = b != null ? b.Tag as string : null; return tag != null && tag.StartsWith("ds:"); });
            dsReorder.Ended = (el, moved, click) =>
            {
                // duzenleme sirasinda tiklama panel acmaz; yalnizca siralama
                if (moved)
                {
                    var kids = sp.Children.OfType<Border>().Where(b => b.Visibility == Visibility.Visible && DsKeyOf(b) != null).ToList();
                    // gizli ogeler simgesinin yeni yeri: arkasindaki ilk ogenin anahtari (menu cubuguyla ortak)
                    int mi = kids.IndexOf(dsMore);
                    if (mi >= 0)
                    {
                        string nb = "";
                        for (int i = mi + 1; i < kids.Count; i++) { var k = DsKeyOf(kids[i]); if (k != "more") { nb = k; break; } }
                        S.Set("mbMoreBefore", nb);
                    }
                    SaveStatusOrder(kids.Select(DsKeyOf).Where(k => k != "more").ToList());
                }
                // birakilan karo yerine otururken (260 ms) dock yeniden kurulmasin
                var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
                tm.Tick += delegate { tm.Stop(); if (dsReorder == null || !dsReorder.Active) dragging = false; };   // sira zaten yerinde: dock bastan kurulmaz
                tm.Start();
            };
        }
        public FrameworkElement StatusTile(string k) { Border b; return dsTiles.TryGetValue(k, out b) ? b : null; }

        // dock her degisiklikte yeniden kuruldugu icin panelin tuttugu karo eskimis (agactan cikmis) olabilir; o zaman panel
        // yanlis yerde (ekranin kosesinde) aciliyordu. Ayni anahtarli guncel karo bulunur. Menu cubugundaki ogeye bagli
        // kalmis panel de (menu cubugu kapatildiysa) dock'taki karsiligina tasinir.
        public FrameworkElement FreshTile(FrameworkElement anchor)
        {
            if (anchor == null) return null;
            string k = null;
            var tag = anchor.Tag as string;
            if (tag != null && tag.StartsWith("ds:")) k = tag.Substring(3);
            else if (tag != null) { int i = Array.IndexOf(DsTags, tag); if (i >= 0) k = DsKeys[i]; }
            bool live = PresentationSource.FromVisual(anchor) != null && Window.GetWindow(anchor) == Win;
            if (live || k == null) return anchor;
            if (k == "more") return dsMore ?? anchor;   // gizli ogeden acilan panel: guncel ok
            Border b; return dsTiles.TryGetValue(k, out b) ? b : anchor;
        }
        public FrameworkElement FreshTileFor(string tag)
        {
            int i = Array.IndexOf(DsTags, tag); if (i < 0) return null;
            Border b; return dsTiles.TryGetValue(DsKeys[i], out b) ? b : null;
        }

        void SetDsClock()
        {
            if (dsClock == null) return;
            var n = DateTime.Now;
            dsClock[0].Text = n.ToString("HH:mm", TRc);
            dsClock[1].Text = n.ToString(vert ? "d MMM" : "ddd d MMM", TRc);
        }

        // karolardaki simgeleri menu cubugundaki guncel duruma esitle (Wi-Fi sinyali, ses, pil, saat, calan muzik, zamanlayici)
        public void UpdateStatusTiles()
        {
            var mb = App.Menu; if (mb == null || dsTiles.Count == 0) return;
            try
            {
                foreach (var kv in dsGlyphs)
                {
                    string g = null, tip = null; double op = 1;
                    switch (kv.Key)
                    {
                        case "wifi": case "sound": case "battery": mb.TileState(kv.Key, out g, out op, out tip); break;
                        case "media":
                            {
                                var mi = Media.Cur; bool pl = mi.Has && mi.Playing;
                                kv.Value.Foreground = Ui.Brush(pl ? Ui.Accent : Ui.ThemeColor("#FFFFFFFF"));
                                tip = pl ? mi.Title + " — " + mi.Artist : "Medya";
                                break;
                            }
                        case "timer":
                            {
                                string t = App.NotchUi != null ? App.NotchUi.TimerLiveText() : "";
                                kv.Value.Foreground = Ui.Brush(t != "" ? Ui.Accent : Ui.ThemeColor("#FFFFFFFF"));
                                tip = t != "" ? "Zamanlayıcı · " + t : "Zamanlayıcı";
                                break;
                            }
                    }
                    if (Quick.Is(kv.Key) && kv.Key != "weather")
                    {
                        int st = Quick.State(kv.Key);
                        if (kv.Key == "notifications") Quick.SyncNotifGlyph(kv.Value);
                        kv.Value.Foreground = Ui.Brush(st > 0 ? Ui.Accent : Ui.ThemeColor("#FFFFFFFF")); op = st < 0 ? 0.45 : 1;
                    }
                    if (g != null && kv.Value.Text != g) kv.Value.Text = g;
                    if (kv.Value.Opacity != op) kv.Value.Opacity = op;
                    var tile = dsTiles[kv.Key];
                    if (tip != null && !Equals(tile.ToolTip, tip)) tile.ToolTip = tip;
                }
                Border wt;
                if (dsWeather != null && dsTiles.TryGetValue("weather", out wt))
                {
                    var w = Weather.Cur;
                    dsWeather.Set(w != null ? w.Code : -1, w == null || w.IsDay);
                    string tip = w != null ? Lang.L("Hava durumu") + " · " + Weather.City(S) + " " + Weather.Deg(w.Temp) + " · " + Lang.L(Weather.Text(w.Code)) : Lang.L("Hava durumu");
                    if (!Equals(wt.ToolTip, tip)) wt.ToolTip = tip;
                }
                if (dsClock != null)
                {
                    SetDsClock();
                    string ct = DateTime.Now.ToString("dddd d MMMM · HH:mm", TRc);
                    if (!Equals(dsTiles["clock"].ToolTip, ct)) dsTiles["clock"].ToolTip = ct;
                }
            }
            catch (Exception ex) { Log.Write("Dock karolari: " + ex.Message); }
        }

        // menu cubugu kapaliyken paneller: karonun ustunde (ust dock'ta altinda, yan dock'ta yaninda), dock'tan 12 px uzakta.
        // bw/bh: panelin gorunen kutusu (golge payi haric); x/y: o kutunun sol ust kosesi
        public bool PlaceBox(FrameworkElement anchor, double bw, double bh, out double x, out double y)
        {
            x = 0; y = 0;
            anchor = FreshTile(anchor);
            if (anchor == null || PresentationSource.FromVisual(anchor) == null || Window.GetWindow(anchor) != Win) return false;
            try { if (!Win.IsVisible) return false; Win.UpdateLayout(); } catch { }
            Rect t = anchor.TransformToAncestor(Win).TransformBounds(new Rect(0, 0, anchor.ActualWidth, anchor.ActualHeight));
            Rect r = bar.TransformToAncestor(Win).TransformBounds(new Rect(0, 0, bar.ActualWidth, bar.ActualHeight));
            double ox = Win.Left, oy = Win.Top, gap = 12;
            // gizli ogeler panelinden acilan panel: gizli ogeler panelinin disinda, tiklanan karonun hizasinda
            if (!dsPlacingPop && anchor == dsMore && dsMoreOpen && dsPopOpenKey != null && dsPop != null && dsPop.IsVisible && dsPopBox != null)
            {
                try
                {
                    Border pt;
                    if (dsTiles.TryGetValue(dsPopOpenKey, out pt) && pt.Parent == dsPopSp)
                    {
                        Rect b = dsPopBox.TransformToAncestor(dsPop).TransformBounds(new Rect(0, 0, dsPopBox.ActualWidth, dsPopBox.ActualHeight));
                        Rect pr = pt.TransformToAncestor(dsPop).TransformBounds(new Rect(0, 0, pt.ActualWidth, pt.ActualHeight));
                        double px = dsPop.Left, py = dsPop.Top, g2 = 8;
                        double pcx = px + pr.X + pr.Width / 2, pcy = py + pr.Y + pr.Height / 2;
                        switch (edge)
                        {
                            case "left": x = px + b.Right + g2; y = pcy - bh / 2; break;
                            case "right": x = px + b.Left - g2 - bw; y = pcy - bh / 2; break;
                            case "top": x = pcx - bw / 2; y = py + b.Bottom + g2; break;
                            default: x = pcx - bw / 2; y = py + b.Top - g2 - bh; break;
                        }
                        double sw0 = SystemParameters.PrimaryScreenWidth, sh0 = SystemParameters.PrimaryScreenHeight;
                        x = Math.Max(4, Math.Min(x, sw0 - bw - 4)); y = Math.Max(4, Math.Min(y, sh0 - bh - 4));
                        return true;
                    }
                }
                catch { }
            }
            double cx = ox + t.X + t.Width / 2, cy = oy + t.Y + t.Height / 2;
            switch (edge)
            {
                case "left": x = ox + r.Right + gap; y = cy - bh / 2; break;
                case "right": x = ox + r.Left - gap - bw; y = cy - bh / 2; break;
                case "top": x = cx - bw / 2; y = oy + r.Bottom + gap; break;
                default: x = cx - bw / 2; y = oy + r.Top - gap - bh; break;
            }
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            x = Math.Max(4, Math.Min(x, sw - bw - 4)); y = Math.Max(4, Math.Min(y, sh - bh - 4));
            return true;
        }
    }
}
