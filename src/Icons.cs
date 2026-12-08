// Simgeler: exe/dosya simgeleri, Windows kabugunun kendi simgeleri (Store uygulamalari, Geri Donusum Kutusu) ve
// disk onbellegi. Onbellek PowerShell surumuyle AYNI klasoru ve ayni anahtarlari kullanir
// (%LOCALAPPDATA%\Kovan\icons\<sha1>.png), boylece iki surum birbirinin onbellegini kullanabilir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kovan
{
    public static class Icons
    {
        public const int IconBox = 38;
        static readonly string DiskDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Kovan\icons");
        static readonly Dictionary<string, BitmapSource> fileCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, BitmapSource> shellCache = new Dictionary<string, BitmapSource>();
        static readonly Dictionary<BitmapSource, BitmapSource> trimCache = new Dictionary<BitmapSource, BitmapSource>();

        // ---- ag yollari: sunucuya baglanmamak icin dokunulmaz
        public static bool IsRemote(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            if (Regex.IsMatch(p, @"^\\\\\?\\[A-Za-z]:")) return false;
            if (Regex.IsMatch(p, @"^(\\\\|//)")) return true;
            var m = Regex.Match(p, "^([A-Za-z]):");
            if (m.Success) { try { return new DriveInfo(m.Groups[1].Value).DriveType == DriveType.Network; } catch { return false; } }
            return false;
        }

        // .lnk kisayolunun hedefi
        static object wsh;
        public static string ResolveTarget(string p)
        {
            if (p == null || !p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || IsRemote(p)) return p;
            try
            {
                if (wsh == null) wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic sc = ((dynamic)wsh).CreateShortcut(p);
                string t = sc.TargetPath;
                if (!string.IsNullOrEmpty(t)) return t;
            }
            catch { }
            return p;
        }

        // ---- disk onbellegi
        static string DiskPath(string key)
        {
            using (var sha = SHA1.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(key.ToLowerInvariant()));
                var sb = new StringBuilder(); foreach (var b in h) sb.Append(b.ToString("x2"));
                return Path.Combine(DiskDir, sb + ".png");
            }
        }
        static BitmapSource ReadDisk(string key, int maxDays)
        {
            try
            {
                string p = DiskPath(key);
                if (!File.Exists(p)) return null;
                if (maxDays > 0 && (DateTime.Now - File.GetLastWriteTime(p)).TotalDays > maxDays) return null;
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(p); bi.EndInit(); bi.Freeze();
                return bi;
            }
            catch { return null; }
        }
        static void WriteDisk(string key, BitmapSource src)
        {
            if (src == null) return;
            try
            {
                Directory.CreateDirectory(DiskDir);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(src));
                using (var fs = File.Create(DiskPath(key))) enc.Save(fs);
            }
            catch { }
        }

        // ---- dosya / exe simgesi (anahtar: yol + degisme zamani; uygulama guncellenince yenilenir)
        public static BitmapSource FileIcon(string path)
        {
            if (string.IsNullOrEmpty(path) || IsRemote(path)) return null;
            BitmapSource src;
            if (fileCache.TryGetValue(path, out src)) return src;
            string dk = null;
            bool exists = false;
            try { exists = File.Exists(path) || Directory.Exists(path); if (exists) dk = "file|" + path + "|" + File.GetLastWriteTimeUtc(path).Ticks; } catch { }
            if (dk != null) { src = ReadDisk(dk, 0); if (src != null) { fileCache[path] = src; return src; } }
            try
            {
                IntPtr h = IntPtr.Zero;
                if (exists && Regex.IsMatch(path, @"\.(exe|dll|ico)$", RegexOptions.IgnoreCase)) h = KNative.ExeIcon(path, 64);
                if (h == IntPtr.Zero && exists) h = KNative.ShellIcon(path);
                if (h != IntPtr.Zero)
                {
                    src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    KNative.DestroyIcon(h);
                    src.Freeze();
                }
            }
            catch { src = null; }
            if (dk != null && src != null) WriteDisk(dk, src);
            fileCache[path] = src;
            return src;
        }

        // ---- Windows kabugunun kendi simgesi (64 px, saydam); diskteki kopya 7 gunden eskiyse yeniden alinir
        public static BitmapSource ShellIcon(string name, int size, string cacheKey)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string ck = cacheKey ?? (name + "|" + size);
            BitmapSource src;
            if (shellCache.TryGetValue(ck, out src)) return src;
            string dk = "shell|" + ck + "|" + size + "|" + Ui.Light;   // bazi Store simgeleri temaya gore degisir
            src = ReadDisk(dk, 7);
            if (src != null) { shellCache[ck] = src; return src; }
            try
            {
                int w, h;
                byte[] px = KShellIcon.Get(name, size, out w, out h);
                if (px != null)
                {
                    src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
                    src.Freeze();
                    WriteDisk(dk, src);
                }
            }
            catch { }
            shellCache[ck] = src;
            return src;
        }

        // ---- simgenin etrafindaki saydam boslugu kirp: tum simgeler ayni kutuda ayni boyda gorunsun
        public static BitmapSource Trim(BitmapSource src)
        {
            BitmapSource outp;
            if (trimCache.TryGetValue(src, out outp)) return outp;
            outp = src;
            try
            {
                BitmapSource bs = src.Format != PixelFormats.Pbgra32 ? new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0) : src;
                int w = bs.PixelWidth, h = bs.PixelHeight, stride = w * 4;
                var px = new byte[stride * h]; bs.CopyPixels(px, stride, 0);
                int[] r = KShellIcon.Bounds(px, w, h, stride);
                double side = Math.Max(r[2], r[3]); double cx = r[0] + r[2] / 2.0, cy = r[1] + r[3] / 2.0;
                int x = (int)Math.Max(0, Math.Min(w - side, Math.Round(cx - side / 2)));
                int y = (int)Math.Max(0, Math.Min(h - side, Math.Round(cy - side / 2)));
                int s = (int)Math.Min(side, Math.Min(w, h));
                if (s > 0 && s < Math.Min(w, h))
                {
                    var c = new CroppedBitmap(bs, new Int32Rect(x, y, s, s));
                    c.Freeze(); outp = c;
                }
            }
            catch { }
            trimCache[src] = outp;
            return outp;
        }

        // ---- surecin uygulama kimligi (paketli uygulamalarda "Paket!Uygulama"); paketli degilse null
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int GetApplicationUserModelId(IntPtr hProcess, ref int len, StringBuilder id);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        public static string ProcessAumid(int pid)
        {
            IntPtr hp = OpenProcess(0x1000, false, pid);
            if (hp == IntPtr.Zero) return null;
            try { int n = 512; var sb = new StringBuilder(n); return GetApplicationUserModelId(hp, ref n, sb) == 0 ? sb.ToString() : null; }
            catch { return null; }
            finally { CloseHandle(hp); }
        }

        // 42x42'lik ortak kutu icinde 38x38 simge
        public static FrameworkElement Image(BitmapSource src)
        {
            var img = new Image();
            img.Source = Trim(src); img.Stretch = Stretch.Uniform;
            img.Width = IconBox; img.Height = IconBox;
            img.HorizontalAlignment = HorizontalAlignment.Center; img.VerticalAlignment = VerticalAlignment.Center;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var box = new Grid(); box.Width = 42; box.Height = 42; box.Children.Add(img);
            return box;
        }
    }
}
