// Gunluk: PowerShell surumuyle ayni bicim ("[yyyy-MM-dd HH:mm:ss] mesaj"), ayni dosya adi (kovan.log).
// Satir sonlari temizlenir (sahte satir eklenemesin); 512 KB'yi gecince eskisi kovan.old.log olur.
using System;
using System.IO;

namespace Kovan
{
    public static class Log
    {
        static readonly object Gate = new object();
        public static string PathName;

        public static void Init(string root)
        {
            PathName = System.IO.Path.Combine(root, "kovan.log");
        }

        public static void Write(string msg)
        {
            if (PathName == null) return;
            try
            {
                lock (Gate)
                {
                    var fi = new FileInfo(PathName);
                    if (fi.Exists && fi.Length > 512 * 1024)
                    {
                        string old = System.IO.Path.Combine(fi.DirectoryName, "kovan.old.log");
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(PathName, old);
                    }
                    string clean = (msg ?? "").Replace("\r", " ").Replace("\n", " ");
                    File.AppendAllText(PathName, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + clean + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}
