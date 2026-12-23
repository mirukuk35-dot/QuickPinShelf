using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace QuickPinShelf
{
    /// <summary>config.json（exe と同じフォルダ）の読み書き。</summary>
    public sealed class AppConfig
    {
        public const int Version = 1;
        public bool HasBounds;
        public int X, Y, Width, Height;
        public bool Maximized;
        public bool TopMost;
        public List<string> Items = new List<string>();
        /// <summary>パス → 表示名（大文字小文字を区別しない）。表示名を付けた項目のみ。</summary>
        public Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>不透明度（%）。100 / 85 / 70 を想定、読み込み時は 30〜100 に丸める。</summary>
        public int Opacity = 100;
        /// <summary>リストを折りたたんでヘッダーだけ表示しているか。</summary>
        public bool Collapsed;
        /// <summary>UI 言語。"auto"（OS の表示言語に従う）または言語コード（en / ja / zh-CN）。</summary>
        public string Language = L.Auto;

        public static readonly int[] OpacitySteps = { 100, 85, 70 };

        public static int ClampOpacity(int v)
        {
            if (v <= 0) return 100;
            return Math.Max(30, Math.Min(100, v));
        }

        public static string DefaultPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json"); }
        }

        /// <summary>読み込み。無ければ既定値。壊れていれば退避して既定値＋エラーの翻訳キー（K.*）を返す。</summary>
        public static AppConfig Load(string path, out string error)
        {
            error = null;
            if (!File.Exists(path)) return new AppConfig();
            try
            {
                return FromJson(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                string bak = path + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                try { File.Copy(path, bak, true); } catch { bak = null; }
                // フッター 1 行に収まる長さにする（詳細はファイル名で辿れる）
                // 言語は設定から決まるため、ここでは翻訳キーを返して表示側で訳す
                error = bak != null ? K.CfgBrokenBackedUp : K.CfgBrokenReset;
                System.Diagnostics.Debug.WriteLine(ex);
                return new AppConfig();
            }
        }

        /// <summary>一時ファイルに書いてから置き換える（書き込み途中で壊れないように）。</summary>
        public void Save(string path)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, ToJson(), new UTF8Encoding(false));
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, null); return; }
                catch (IOException) { }
                catch (PlatformNotSupportedException) { }
                File.Copy(tmp, path, true);
                File.Delete(tmp);
            }
            else File.Move(tmp, path);
        }

        public string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"version\": ").Append(Version).Append(",\n");
            sb.Append("  \"topMost\": ").Append(TopMost ? "true" : "false").Append(",\n");
            sb.Append("  \"opacity\": ").Append(ClampOpacity(Opacity).ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"collapsed\": ").Append(Collapsed ? "true" : "false").Append(",\n");
            sb.Append("  \"language\": ").Append(Quote(L.NormalizeSetting(Language))).Append(",\n");
            if (HasBounds)
            {
                sb.Append("  \"window\": { ");
                sb.AppendFormat(CultureInfo.InvariantCulture, "\"x\": {0}, \"y\": {1}, \"width\": {2}, \"height\": {3}, \"maximized\": {4}",
                    X, Y, Width, Height, Maximized ? "true" : "false");
                sb.Append(" },\n");
            }
            sb.Append("  \"items\": [");
            for (int i = 0; i < Items.Count; i++)
            {
                sb.Append(i == 0 ? "\n" : ",\n");
                sb.Append("    { \"path\": ").Append(Quote(Items[i]));
                string nm;
                if (Names != null && Names.TryGetValue(Items[i], out nm) && !string.IsNullOrEmpty(nm))
                    sb.Append(", \"name\": ").Append(Quote(nm));
                sb.Append(" }");
            }
            sb.Append(Items.Count > 0 ? "\n  ]\n" : "]\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        static string Quote(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static AppConfig FromJson(string json)
        {
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new FormatException("JSON root is not an object");
            var c = new AppConfig();
            c.TopMost = GetBool(root, "topMost");
            c.Collapsed = GetBool(root, "collapsed");
            object lang;
            c.Language = L.NormalizeSetting(root.TryGetValue("language", out lang) ? lang as string : null);
            c.Opacity = root.ContainsKey("opacity") ? ClampOpacity(GetInt(root, "opacity")) : 100;
            object w;
            if (root.TryGetValue("window", out w) && w is Dictionary<string, object>)
            {
                var d = (Dictionary<string, object>)w;
                c.X = GetInt(d, "x"); c.Y = GetInt(d, "y");
                c.Width = GetInt(d, "width"); c.Height = GetInt(d, "height");
                c.Maximized = GetBool(d, "maximized");
                c.HasBounds = c.Width > 0 && c.Height > 0;
            }
            object items;
            if (root.TryGetValue("items", out items) && items is IEnumerable && !(items is string))
            {
                foreach (var o in (IEnumerable)items)
                {
                    string p = null, nm = null;
                    if (o is string) p = (string)o;                  // 文字列の配列も許容
                    else if (o is Dictionary<string, object>)
                    {
                        var od = (Dictionary<string, object>)o;
                        object v;
                        if (od.TryGetValue("path", out v)) p = v as string;
                        if (od.TryGetValue("name", out v)) nm = v as string;
                    }
                    if (string.IsNullOrEmpty(p)) continue;
                    c.Items.Add(p);
                    if (!string.IsNullOrEmpty(nm) && nm.Trim().Length > 0) c.Names[p] = nm.Trim();
                }
            }
            return c;
        }

        static int GetInt(Dictionary<string, object> d, string k)
        {
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return 0;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch { return 0; }
        }

        static bool GetBool(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v is bool && (bool)v;
        }
    }
}
