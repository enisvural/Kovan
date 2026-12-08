// Windows gorev cubugunda sabitlenmis uygulamalar (Kovan acilinca dock'a eklenmek icin).
// Iki kaynak:
//  - %APPDATA%\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\*.lnk  (masaustu uygulamalari)
//  - HKCU\...\Explorer\Taskband "Favorites": gorev cubugunun kendi listesi (ikili). Icinde Store uygulamalarinin kimligi
//    (AUMID, or. SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify) ve Baslat menusundeki kisayollarin adlari UTF-16 metin olarak
//    gecer; sira, gorev cubugundaki siradir. Bicim belgelenmemis oldugu icin yalnizca bu metinler aranir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Win32;

namespace Kovan
{
    public static class TaskbarPins
    {
        public class Entry { public string Key, Name, Path, Args; public long Order; }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int SHLoadIndirectString(string src, StringBuilder outBuf, int cch, IntPtr reserved);

        class Hit { public int S, A, B; }   // S: hizalama (0/1), [A,B) metindeki yer

        public static List<Entry> Read()
        {
            var res = new List<Entry>();
            byte[] blob = null;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband"))
                    if (k != null) blob = k.GetValue("Favorites") as byte[];
            }
            catch (Exception ex) { Log.Write("Gorev cubugu sabitleri: " + ex.Message); }
            // ikili veride metinler tek ya da cift bayttan baslayabilir: iki hizalamayla da okunur
            var txt = new[] { blob != null ? Encoding.Unicode.GetString(blob) : "", blob != null && blob.Length > 1 ? Encoding.Unicode.GetString(blob, 1, blob.Length - 1) : "" };

            // ---- kisayollar
            string pinDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // dosya adi -> tam yol (gorev cubugu klasoru once)
            var inPinDir = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { if (Directory.Exists(pinDir)) foreach (var f in Directory.GetFiles(pinDir, "*.lnk")) { files[Path.GetFileName(f)] = f; inPinDir.Add(Path.GetFileName(f)); } } catch { }
            if (blob != null)
                foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu) })
                    foreach (var f in SafeFiles(root)) { string n = Path.GetFileName(f); if (!files.ContainsKey(n)) files[n] = f; }
            // her adin listedeki yerleri; daha uzun bir adin icinde kalan eslesme sayilmaz ("Chat.lnk" / "Google Chat.lnk")
            var hits = new Dictionary<string, List<Hit>>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in files.Keys)
                for (int s = 0; s < 2; s++)
                {
                    int i = 0;
                    while ((i = txt[s].IndexOf(n, i, StringComparison.OrdinalIgnoreCase)) >= 0)
                    {
                        List<Hit> l; if (!hits.TryGetValue(n, out l)) hits[n] = l = new List<Hit>();
                        l.Add(new Hit { S = s, A = i, B = i + n.Length }); i += n.Length;
                    }
                }
            var all = hits.SelectMany(kv => kv.Value.Select(h => new { N = kv.Key, H = h })).ToList();
            foreach (var n in files.Keys)
            {
                long order = long.MaxValue;
                List<Hit> l;
                if (hits.TryGetValue(n, out l))
                    foreach (var h in l)
                    {
                        bool inner = all.Any(o => o.N.Length > n.Length && o.H.S == h.S && o.H.A <= h.A && o.H.B >= h.B);
                        if (!inner) order = Math.Min(order, h.A * 2L + h.S);
                    }
                if (order == long.MaxValue && !inPinDir.Contains(n)) continue;   // Baslat menusunde ama gorev cubugunda degil
                var e = FromLnk(files[n]);
                if (e == null) continue;
                e.Order = order == long.MaxValue ? long.MaxValue - 1000 + res.Count : order;
                res.Add(e);
            }

            // ---- Store uygulamalari (AUMID)
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int s = 0; s < 2; s++)
                foreach (Match m in Regex.Matches(txt[s], @"[A-Za-z0-9][\w\.\-]*_[a-z0-9]{13}![A-Za-z][\w\.\-]*"))
                {
                    if (!seen.Add(m.Value)) continue;
                    var e = FromAumid(m.Value);
                    if (e == null) continue;
                    e.Order = m.Index * 2L + s;
                    res.Add(e);
                }
            return res.OrderBy(e => e.Order).ToList();
        }

        static IEnumerable<string> SafeFiles(string root)
        {
            var l = new List<string>();
            try { if (Directory.Exists(root)) l.AddRange(Directory.GetFiles(root, "*.lnk", SearchOption.AllDirectories)); } catch { }
            return l;
        }

        static Entry FromLnk(string lnk)
        {
            string name = Path.GetFileNameWithoutExtension(lnk), target = "", args = "";
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic sc = sh.CreateShortcut(lnk);
                target = sc.TargetPath ?? ""; args = sc.Arguments ?? "";
            }
            catch { }
            var e = new Entry { Key = "lnk:" + Path.GetFileName(lnk).ToLowerInvariant(), Name = name };
            if (string.IsNullOrEmpty(target))
            {
                // Dosya Gezgini kisayolunun hedefi bos (kabuk nesnesi)
                if (name.IndexOf("Explorer", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Gezgin", StringComparison.OrdinalIgnoreCase) >= 0)
                { e.Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); return e; }
                e.Path = lnk; return e;
            }
            // bagimsiz degiskenli kisayollar (or. tarayici uygulamalari, "taskmgr /7") kisayolun kendisiyle acilir
            e.Path = string.IsNullOrEmpty(args) && File.Exists(target) ? target : lnk;
            return e;
        }

        // Store uygulamasi: paket klasoru kayit defterinden, calistirilabilir dosya AppxManifest.xml'den bulunur
        // (dock, WindowsApps altindaki exe yolunu acarken AUMID'e cevirir ve acik pencereleri bu yolla eslestirir)
        static Entry FromAumid(string aumid)
        {
            int bang = aumid.IndexOf('!'); if (bang <= 0) return null;
            string family = aumid.Substring(0, bang), appId = aumid.Substring(bang + 1);
            int us = family.LastIndexOf('_'); if (us <= 0) return null;
            string pkgName = family.Substring(0, us), pub = family.Substring(us + 1);
            var e = new Entry { Key = "app:" + aumid.ToLowerInvariant(), Path = @"shell:AppsFolder\" + aumid, Name = appId };
            try
            {
                using (var pk = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                {
                    if (pk == null) return e;
                    string full = pk.GetSubKeyNames().Where(n => n.StartsWith(pkgName + "_", StringComparison.OrdinalIgnoreCase) && n.EndsWith("_" + pub, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                    if (full == null) return e;
                    using (var k = pk.OpenSubKey(full))
                    {
                        string root = k.GetValue("PackageRootFolder") as string;
                        string dn = Indirect(k.GetValue("DisplayName") as string);
                        if (!string.IsNullOrEmpty(dn)) e.Name = dn;
                        string man = root == null ? null : Path.Combine(root, "AppxManifest.xml");
                        if (man != null && File.Exists(man))
                        {
                            var doc = new XmlDocument(); doc.Load(man);
                            foreach (XmlElement a in doc.GetElementsByTagName("*").OfType<XmlElement>().Where(x => x.LocalName == "Application"))
                            {
                                if (!string.Equals(a.GetAttribute("Id"), appId, StringComparison.OrdinalIgnoreCase)) continue;
                                string exe = a.GetAttribute("Executable");
                                if (!string.IsNullOrEmpty(exe) && !exe.Equals("win32\\alacarte.exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    string p = Path.Combine(root, exe);
                                    if (File.Exists(p)) e.Path = p;
                                }
                                // uygulamanin kendi adi (paketin adindan daha dogru olabilir)
                                foreach (XmlElement v in a.GetElementsByTagName("*").OfType<XmlElement>().Where(x => x.LocalName == "VisualElements"))
                                {
                                    string vn = v.GetAttribute("DisplayName");
                                    if (vn.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) vn = Indirect("@{" + full + "?" + (vn.Contains("/") ? vn : "ms-resource://" + pkgName + "/Resources/" + vn.Substring(12)) + "}");
                                    if (!string.IsNullOrEmpty(vn) && !vn.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase)) e.Name = vn;
                                    break;
                                }
                                break;
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Gorev cubugu uygulamasi (" + aumid + "): " + ex.Message); }
            return e;
        }

        static string Indirect(string s)
        {
            if (string.IsNullOrEmpty(s) || !s.StartsWith("@")) return s;
            var sb = new StringBuilder(512);
            try { if (SHLoadIndirectString(s, sb, sb.Capacity, IntPtr.Zero) == 0) return sb.ToString(); } catch { }
            return null;
        }
    }
}
