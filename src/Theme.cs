// Canli tema degisimi: Kovan'i yeniden baslatmadan acik/koyu temaya gecis (PowerShell surumundeki Set-KovanTheme).
// Acik pencerelerdeki tum duz renkler agacta gezilerek yeni temaya cevrilir. Koyudan aciga gecerken her ogenin ozgun
// koyu rengi saklanir; geri donerken o renk geri konur (saklanmamissa ters esleme kullanilir).
// Notch (her zaman siyah) ve menu cubugu (rengi duvar kagidina gore) bu islemin disindadir.
// Ayarlar penceresi acikse ayni sekmede yeniden acilir (stil ve sablonlari da yeni temayla kurulsun).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Kovan
{
    public static class Theme
    {
        static Dictionary<string, string> inv;
        static readonly Dictionary<DependencyObject, Dictionary<DependencyProperty, string>> Orig = new Dictionary<DependencyObject, Dictionary<DependencyProperty, string>>();
        static readonly DependencyProperty[] Props = {
            Panel.BackgroundProperty, Control.BackgroundProperty, Control.ForegroundProperty, Control.BorderBrushProperty,
            Border.BackgroundProperty, Border.BorderBrushProperty, TextBlock.ForegroundProperty, TextBlock.BackgroundProperty,
            Shape.FillProperty, Shape.StrokeProperty, TextElement.ForegroundProperty };

        static string ConvertHex(string c, bool toLight)
        {
            string u = c.ToUpperInvariant(), v;
            if (toLight)
            {
                if (Ui.LightMap.TryGetValue(u, out v)) return v;
                var m = System.Text.RegularExpressions.Regex.Match(u, "^#([0-9A-F]{2})FFFFFF$");
                if (m.Success) return "#" + m.Groups[1].Value + "000000";
            }
            else
            {
                if (inv == null)
                {
                    inv = new Dictionary<string, string>();
                    foreach (var kv in Ui.LightMap) if (!inv.ContainsKey(kv.Value)) inv[kv.Value] = kv.Key;
                    inv["#FFFFFFFF"] = "#FF26262B"; inv["#FF1C1C1E"] = "#FFFFFFFF";
                }
                if (inv.TryGetValue(u, out v)) return v;
                var m = System.Text.RegularExpressions.Regex.Match(u, "^#([0-9A-F]{2})000000$");
                if (m.Success) return "#" + m.Groups[1].Value + "FFFFFF";
            }
            return null;
        }

        // her iki temada da beyaz kalan ogeler (kaydirici tutamaclari, Wi-Fi anahtarinin topu)
        static readonly HashSet<string> Keep = new HashSet<string> { "SdThumb", "BtThumb", "WfKnob" };

        static void ConvertElement(DependencyObject el, bool toLight)
        {
            var fe = el as FrameworkElement; if (fe != null && Keep.Contains(fe.Name)) return;
            // yerel olarak atanmis ve sablondan / stilden gelen duz renk fircalari
            var props = new HashSet<DependencyProperty>();
            var en = el.GetLocalValueEnumerator();
            while (en.MoveNext()) if (en.Current.Value is SolidColorBrush) props.Add(en.Current.Property);
            foreach (var p in Props)
            {
                if (props.Contains(p)) continue;
                try
                {
                    var src = DependencyPropertyHelper.GetValueSource(el, p).BaseValueSource;
                    if ((src == BaseValueSource.ParentTemplate || src == BaseValueSource.ParentTemplateTrigger || src == BaseValueSource.Style || src == BaseValueSource.TemplateTrigger)
                        && el.GetValue(p) is SolidColorBrush) props.Add(p);
                }
                catch { }
            }
            foreach (var p in props)
            {
                var b = el.GetValue(p) as SolidColorBrush; if (b == null) continue;
                string hex = b.Color.ToString(), nw = null;
                Dictionary<DependencyProperty, string> o;
                if (toLight)
                {
                    nw = ConvertHex(hex, true);
                    if (nw != null) { if (!Orig.TryGetValue(el, out o)) Orig[el] = o = new Dictionary<DependencyProperty, string>(); o[p] = hex; }
                }
                else if (Orig.TryGetValue(el, out o) && o.TryGetValue(p, out nw)) { }
                else nw = ConvertHex(hex, false);
                if (nw != null && !string.Equals(nw, hex, StringComparison.OrdinalIgnoreCase)) try { el.SetValue(p, Ui.Brush(nw)); } catch { }
            }
        }

        public static void ConvertTree(DependencyObject root, bool toLight)
        {
            if (root == null) return;
            var stack = new Stack<DependencyObject>(); stack.Push(root);
            var seen = new HashSet<DependencyObject>();
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (!seen.Add(n)) continue;
                try { ConvertElement(n, toLight); } catch { }
                if (n is Visual || n is System.Windows.Media.Media3D.Visual3D)
                {
                    int c = VisualTreeHelper.GetChildrenCount(n);
                    for (int i = 0; i < c; i++) stack.Push(VisualTreeHelper.GetChild(n, i));
                }
                foreach (var ch in LogicalTreeHelper.GetChildren(n)) { var d = ch as DependencyObject; if (d != null) stack.Push(d); }
            }
        }

        public static void Apply(bool light)
        {
            if (light == Ui.Light) return;
            Ui.Light = light;
            if (App.Dock != null) try { App.Dock.ApplyTheme(); } catch (Exception ex) { Log.Write("Tema (dock): " + ex.Message); }
            if (App.Menu != null) try { App.Menu.ApplyTheme(); } catch (Exception ex) { Log.Write("Tema (paneller): " + ex.Message); }
            if (App.NotchUi != null) try { App.NotchUi.ApplyTheme(); } catch (Exception ex) { Log.Write("Tema (notch): " + ex.Message); }
            if (!light) Orig.Clear();
            SettingsWindow.Rethemed();
            Log.Write("Tema degisti: " + (light ? "acik" : "koyu"));
        }

        // "Windows temasina uy" seciliyse Windows'un acik/koyu modu degisince yeniden baslamadan uyum saglanir
        public static void CheckSystem(Settings s)
        {
            if (!Ui.FollowsWindows(s)) return;   // "Windows temasina uy" ya da otomatik Siyah / Beyaz
            bool w = Ui.WindowsLight();
            if (w != Ui.Light) Apply(w);
        }
    }
}
