// Ayarlar: PowerShell surumuyle ayni settings.json dosyasi ve ayni anahtarlar.
// Bilinmeyen anahtarlar da korunur (sozluk olarak tutulur), boylece iki surum ayni dosyayi bozmadan kullanabilir.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Kovan
{
    public class Settings
    {
        readonly string path;
        Dictionary<string, object> data = new Dictionary<string, object>();

        public Settings(string path)
        {
            this.path = path;
            Load();
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(path)) return;
                var js = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                var d = js.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                if (d != null) data = d;
            }
            catch (Exception ex) { Log.Write("Ayarlar okunamadi: " + ex.Message); }
        }

        public void Save()
        {
            try
            {
                var js = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                File.WriteAllText(path, Json.Indent(js.Serialize(data)), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("Ayarlar kaydedilemedi: " + ex.Message); }
        }

        public bool Has(string key) { return data.ContainsKey(key) && data[key] != null; }
        public object Raw(string key) { object v; return data.TryGetValue(key, out v) ? v : null; }
        public void Set(string key, object value) { data[key] = value; }
        public void Remove(string key) { data.Remove(key); }

        public bool Bool(string key, bool def)
        {
            object v = Raw(key);
            if (v is bool) return (bool)v;
            return def;
        }

        public double Num(string key, double def, double min, double max)
        {
            object v = Raw(key);
            double d = def;
            try { if (v != null && !(v is string) && !(v is bool)) d = Convert.ToDouble(v); } catch { }
            return Math.Max(min, Math.Min(max, d));
        }

        public string Str(string key, string def)
        {
            object v = Raw(key);
            return v is string ? (string)v : def;
        }

        public List<Dictionary<string, object>> List(string key)
        {
            var res = new List<Dictionary<string, object>>();
            var arr = Raw(key) as IEnumerable;
            if (arr == null || arr is string) return res;
            foreach (var o in arr) { var d = o as Dictionary<string, object>; if (d != null) res.Add(d); }
            return res;
        }
    }

    // JavaScriptSerializer tek satir yazar; ayar dosyasi elle de okunabilsin diye girintile
    static class Json
    {
        public static string Indent(string json)
        {
            var sb = new StringBuilder(); int level = 0; bool inStr = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"' && (i == 0 || json[i - 1] != '\\')) inStr = !inStr;
                if (inStr) { sb.Append(c); continue; }
                switch (c)
                {
                    case '{': case '[': sb.Append(c).Append('\n').Append(new string(' ', ++level * 4)); break;
                    case '}': case ']': sb.Append('\n').Append(new string(' ', --level * 4)).Append(c); break;
                    case ',': sb.Append(c).Append('\n').Append(new string(' ', level * 4)); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }
}
