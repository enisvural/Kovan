// Ortak arayuz yardimcilari: firca, simge yazitipi, yumusatma egrileri, animasyon, tema.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace Kovan
{
    public static class Ui
    {
        public static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static bool Light;
        public static string Accent = "#F5B83D";

        // hizli baslayip yavasca oturan (softout) ve yavas baslayip yavas biten (soft) egriler: PowerShell surumuyle ayni
        public static readonly IEasingFunction SoftOut = Frozen(new QuarticEase { EasingMode = EasingMode.EaseOut });
        public static readonly IEasingFunction Soft = Frozen(new SineEase { EasingMode = EasingMode.EaseInOut });
        static IEasingFunction Frozen(EasingFunctionBase e) { e.Freeze(); return e; }

        // anahtar topuzu: hizalamasi aninda degisir, topuz eski yerinden yeni yerine kayarak gider.
        // from: eski konumun yeni konuma gore uzakligi (sola: eksi). Yarim kalmis kayma kaldigi yerden surer.
        public static void SlideKnob(FrameworkElement k, double from)
        {
            var tt = k.RenderTransform as TranslateTransform;
            if (tt == null || tt.IsFrozen) { tt = new TranslateTransform(); k.RenderTransform = tt; }
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from + tt.X, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        // panel anahtari: topuzu acikken saga, kapaliyken sola kaydirir (gorunurken animasyonla)
        public static void SetKnob(FrameworkElement track, FrameworkElement k, bool right)
        {
            var want = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            if (k.HorizontalAlignment == want) return;
            k.HorizontalAlignment = want;
            if (!track.IsVisible) return;
            double travel = track.Width - k.Width - k.Margin.Left - k.Margin.Right;
            if (double.IsNaN(travel) || travel <= 0) return;
            SlideKnob(k, right ? -travel : travel);
        }

        public static void Init(Settings s)
        {
            string a = s.Str("accent", "");
            if (System.Text.RegularExpressions.Regex.IsMatch(a, "^#[0-9A-Fa-f]{6}$")) Accent = a;
            Light = ThemeLight(s);
        }

        // tema: "dark" (siyah), "light" (beyaz), "system" (Windows'un acik / koyu moduna uyar, saydamlik vb. varsayilan) ya da
        // "auto" (Windows koyu moddaysa siyah, acik moddaysa beyaz; Siyah/Beyaz gibi saydamlik ve bulaniklik ayarlari gecerli)
        public static bool ThemeLight(Settings s)
        {
            string t = s.Str("theme", "");
            return t == "light" || (t == "system" || t == "auto") && WindowsLight();
        }
        public static bool FollowsWindows(Settings s) { string t = s.Str("theme", ""); return t == "system" || t == "auto"; }

        public static bool WindowsLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        // ---- acik tema: koyu temadaki renklerin acik karsiliklari (PowerShell surumuyle ayni tablo)
        internal static readonly System.Collections.Generic.Dictionary<string, string> LightMap = new System.Collections.Generic.Dictionary<string, string> {
            { "#F51C1C20", "#F5F7F7F9" }, { "#E0101012", "#EBF3F3F5" }, { "#E6141416", "#E6F3F3F5" }, { "#FF050506", "#FFF3F3F5" },
            { "#FF2E2E34", "#FFE4E4E9" }, { "#FF3A3A42", "#FFD6D6DC" }, { "#FF2A2A30", "#FFFFFFFF" }, { "#FF161618", "#FFF3F3F5" },
            { "#FF26262B", "#FFFFFFFF" }, { "#FF1E1E22", "#FFFFFFFF" }, { "#FFFFFFFF", "#FF1C1C1E" } };

        public static string ThemeColor(string c)
        {
            if (!Light || string.IsNullOrEmpty(c)) return c;
            string u = c.ToUpperInvariant(), v;
            if (LightMap.TryGetValue(u, out v)) return v;
            var m = System.Text.RegularExpressions.Regex.Match(u, "^#([0-9A-F]{2})FFFFFF$");
            if (m.Success) return "#" + m.Groups[1].Value + "000000";   // yari saydam beyaz -> yari saydam siyah
            return c;
        }

        // temaya gore cevrilen firca (paneller icin)
        public static SolidColorBrush TBrush(string hex) { return Brush(ThemeColor(hex)); }

        // XAML'i acik temaya cevirip oku
        public static object ReadXaml(string x)
        {
            x = x.Replace("#F5B83D", Accent);
            if (Light)
            {
                x = System.Text.RegularExpressions.Regex.Replace(x, @"#[0-9A-Fa-f]{8}\b", m => ThemeColor(m.Value));
                x = System.Text.RegularExpressions.Regex.Replace(x, "(Foreground|CaretBrush|Value)=(['\"])White\\2", "$1=$2#FF1C1C1E$2");
            }
            var o = System.Windows.Markup.XamlReader.Parse(x);
            if (Lang.En) Lang.ConvertTree(o);   // Ingilizce arayuz: metinler hemen cevrilir
            return o;
        }

        // yazi olarak kullanilan vurgu rengi: acik temada okunsun diye koyulastirilir
        public static string AccentText()
        {
            if (!Light) return Accent;
            var c = (Color)ColorConverter.ConvertFromString(Accent);
            return string.Format("#{0:X2}{1:X2}{2:X2}", (int)(c.R * 0.62), (int)(c.G * 0.62), (int)(c.B * 0.62));
        }

        public static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static TextBlock Glyph(int code, double size, string color)
        {
            var t = new TextBlock();
            t.FontFamily = IconFont; t.Text = char.ConvertFromUtf32(code); t.FontSize = size;
            t.Foreground = Brush(color);
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        // animasyonlar Ayarlar -> Sistem -> "Dock animasyonlarini kullan" kapaliysa aninda biter (bitis olaylari yine calisir)
        public static bool AnimOn = true;

        public static void Anim(IAnimatable target, DependencyProperty p, double to, int ms, IEasingFunction ease)
        {
            Anim(target, p, null, to, ms, ease, false, null);
        }

        public static void Anim(IAnimatable target, DependencyProperty p, double? from, double to, int ms, IEasingFunction ease, bool reverse, EventHandler done)
        {
            if (!AnimOn) ms = 1;
            var a = new DoubleAnimation();
            if (from.HasValue) a.From = from.Value;
            a.To = to;
            a.Duration = new Duration(TimeSpan.FromMilliseconds(ms));
            a.EasingFunction = ease;
            a.AutoReverse = reverse;
            if (done != null) a.Completed += done;
            target.BeginAnimation(p, a);
        }

        // Baslat menusu gibi acilis: icerik 'from' tarafindan (top/bottom/left/right) kayarak ve solarak gelir.
        // Pencere gosterilmeden ya da yerine konmadan once cagrilir; animasyon yerlesim bittikten sonra baslar.
        // FillBehavior.Stop: bitince deger tutulmaz (sonraki Opacity/donusum ayarlari bozulmaz)
        public static void OpenAnim(UIElement el, string from)
        {
            if (el == null) return;
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.Opacity = 0;
            el.Dispatcher.BeginInvoke(new Action(() =>
            {
                el.Opacity = 1;
                if (!AnimOn) { el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(80)) { FillBehavior = FillBehavior.Stop }); return; }
                const double dist = 26;
                var tt = Slide(el);
                var move = new DoubleAnimation(from == "top" || from == "left" ? -dist : dist, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = OpenEase, FillBehavior = FillBehavior.Stop };
                tt.BeginAnimation(from == "left" || from == "right" ? TranslateTransform.XProperty : TranslateTransform.YProperty, move);
                el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = FadeEase, FillBehavior = FillBehavior.Stop });
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        static readonly IEasingFunction OpenEase = Frozen(new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 6 });
        static readonly IEasingFunction FadeEase = Frozen(new QuadraticEase { EasingMode = EasingMode.EaseOut });

        // ogenin kayma donusumu: varsa olani kullanir, baska bir donusum varsa ona eklenir
        static TranslateTransform Slide(UIElement el)
        {
            var rt = el.RenderTransform;
            var t = rt as TranslateTransform;
            if (t != null && !t.IsFrozen) return t;
            var g = rt as TransformGroup;
            if (g != null && !g.IsFrozen) { foreach (var c in g.Children) { var ct = c as TranslateTransform; if (ct != null && !ct.IsFrozen && ct.Value.IsIdentity) return ct; } }
            var nt = new TranslateTransform();
            if (rt == null || rt.Value.IsIdentity && !(rt is TransformGroup)) el.RenderTransform = nt;
            else { var ng = new TransformGroup(); ng.Children.Add(rt); ng.Children.Add(nt); el.RenderTransform = ng; }
            return nt;
        }
    }
}
