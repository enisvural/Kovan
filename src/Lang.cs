// Arayuz dili (Ayarlar -> Sistem -> Dil): Turkce ya da Ingilizce. PowerShell surumuyle ayni lang-en.json kullanilir
// (Turkce metin -> Ingilizce, sayili metinler icin "_patterns" kaliplari).
// Pencereler XAML'den okunurken, sag tik menuleri kurulurken ve gorunen pencerelerdeki metinler duzenli olarak cevrilir.
// Dil yeniden baslatmadan degisir: ogeler Ingilizceye cevrilirken ozgun Turkce metinler saklanir, Turkceye donerken geri konur.
// language: auto (varsayilan: Windows'un arayuz diliyle ayni; Turkce disindaki her dilde Ingilizce) | tr | en
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Kovan
{
    public static class Lang
    {
        public static bool En;
        static readonly CultureInfo TrC = new CultureInfo("tr-TR"), EnC = new CultureInfo("en-US");
        public static CultureInfo Culture { get { return En ? EnC : TrC; } }

        static readonly Dictionary<string, string> Map = new Dictionary<string, string>();
        static readonly List<KeyValuePair<Regex, string>> Pats = new List<KeyValuePair<Regex, string>>();
        static bool loaded;
        static readonly ConditionalWeakTable<object, Dictionary<string, string[]>> Orig = new ConditionalWeakTable<object, Dictionary<string, string[]>>();
        static DispatcherTimer timer;

        public static string Resolve(string v)
        {
            if (v == "en" || v == "tr") return v;
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en";
        }

        public static void Init(Settings s)
        {
            En = Resolve(s.Str("language", "auto")) == "en" && Load();
        }

        static bool Load()
        {
            if (loaded) return true;
            try
            {
                var js = new JavaScriptSerializer { MaxJsonLength = 10 * 1024 * 1024 };
                var d = js.DeserializeObject(File.ReadAllText(Path.Combine(App.Root, "lang-en.json"), Encoding.UTF8)) as Dictionary<string, object>;
                foreach (var kv in d)
                {
                    if (kv.Key == "_patterns")
                    {
                        foreach (var p in (object[])kv.Value) { var a = (object[])p; Pats.Add(new KeyValuePair<Regex, string>(new Regex(Convert.ToString(a[0]), RegexOptions.Singleline), Convert.ToString(a[1]))); }
                    }
                    else if (!kv.Key.StartsWith("_")) Map[kv.Key] = Convert.ToString(kv.Value);
                }
                loaded = true;
            }
            catch (Exception ex) { Log.Write("Dil dosyasi okunamadi: " + ex.Message); }
            return loaded;
        }

        // metni o anki dile cevir (Turkcede oldugu gibi)
        public static string L(string s)
        {
            if (!En || string.IsNullOrEmpty(s)) return s;
            string v; if (Map.TryGetValue(s, out v)) return v;
            foreach (var p in Pats) if (p.Key.IsMatch(s)) return p.Key.Replace(s, p.Value);
            return s;
        }

        // yuzde: Turkcede %62, Ingilizcede 62%
        public static string Pct(int n) { return En ? n + "%" : "%" + n; }
        // takvim basligi: Pazartesi'den baslayan kisa gun adlari
        public static string[] DayAbbrs { get { return En ? new[] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" } : new[] { "Pt", "Sa", "Ça", "Pe", "Cu", "Ct", "Pz" }; } }

        // bir ogenin bir metin ozelligini o anki dile cevir; degisecek deger yoksa null
        static string ConvertValue(object o, string prop, string cur)
        {
            if (string.IsNullOrEmpty(cur)) return null;
            Dictionary<string, string[]> h; Orig.TryGetValue(o, out h);
            if (En)
            {
                string n = L(cur);
                if (n != cur) { if (h == null) { h = new Dictionary<string, string[]>(); Orig.Add(o, h); } h[prop] = new[] { cur, n }; return n; }
            }
            else if (h != null)
            {
                string[] pair;
                if (h.TryGetValue(prop, out pair)) { h.Remove(prop); if (pair[1] == cur) return pair[0]; }   // metin bu arada kodla degistiyse dokunma
            }
            return null;
        }

        // penceredeki / menudeki metinleri (yazi, dugme/secenek icerigi, menu basligi, ipucu, pencere basligi) o anki dile cevir
        public static void ConvertTree(object o)
        {
            if (o == null || (!En && !loaded)) return;
            var stack = new Stack<object>(); stack.Push(o);
            while (stack.Count > 0)
            {
                var n = stack.Pop(); string v;
                var tb = n as TextBlock;
                if (tb != null) { if (tb.Inlines.Count <= 1 && (v = ConvertValue(tb, "Text", tb.Text)) != null) tb.Text = v; }
                else if (n is HeaderedItemsControl && ((HeaderedItemsControl)n).Header is string) { var hc = (HeaderedItemsControl)n; if ((v = ConvertValue(hc, "Header", (string)hc.Header)) != null) hc.Header = v; }
                else if (n is ContentControl && ((ContentControl)n).Content is string) { var cc = (ContentControl)n; if ((v = ConvertValue(cc, "Content", (string)cc.Content)) != null) cc.Content = v; }
                var fe = n as FrameworkElement;
                if (fe != null && fe.ToolTip is string && (v = ConvertValue(fe, "ToolTip", (string)fe.ToolTip)) != null) fe.ToolTip = v;
                if (fe != null && fe.ContextMenu != null) stack.Push(fe.ContextMenu);
                var w = n as Window;
                if (w != null && !string.IsNullOrEmpty(w.Title) && (v = ConvertValue(w, "Title", w.Title)) != null) w.Title = v;
                var d = n as DependencyObject;
                if (d != null) foreach (var c in LogicalTreeHelper.GetChildren(d)) if (c is DependencyObject) stack.Push(c);
            }
        }

        // gorunen pencereler duzenli olarak cevrilir (kodla sonradan yazilan metinler icin); all: gizli pencereler de
        public static void UpdateAll(bool all)
        {
            try { foreach (Window w in Application.Current.Windows) if (all || w.IsVisible) ConvertTree(w); } catch { }
        }

        public static void StartTimer()
        {
            if (timer == null)
            {
                timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
                timer.Tick += delegate { if (En) UpdateAll(false); };
            }
            if (En) timer.Start(); else timer.Stop();
        }

        // Ayarlar -> Sistem -> Dil: Kovan yeniden baslamadan tum pencereler, menuler, dock ve tarih bicimi yeni dile gecer
        public static void Set(string lg)
        {
            bool en = lg == "en";
            if (en && !Load()) return;
            if (en == En) return;
            En = en;
            UpdateAll(true);
            App.UpdateTrayLang();
            if (App.Dock != null) try { App.Dock.Update(true); } catch (Exception ex) { Log.Write("Dil (dock): " + ex.Message); }
            if (App.Menu != null) try { App.Menu.ApplyLang(); } catch (Exception ex) { Log.Write("Dil (menu): " + ex.Message); }
            if (App.NotchUi != null) try { App.NotchUi.ApplyLang(); } catch (Exception ex) { Log.Write("Dil (notch): " + ex.Message); }
            SettingsWindow.Rethemed();
            StartTimer();
            Log.Write("Dil degisti: " + lg);
        }
    }
}
