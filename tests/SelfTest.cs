using System;
using System.Collections.Generic;
using System.IO;
using QuickPinShelf;

// Store / AppConfig の自己テスト（UI 非依存部分）。失敗があれば終了コード 1。
static class SelfTest
{
    static int pass, fail;

    static void Check(bool cond, string name)
    {
        if (cond) { pass++; Console.WriteLine("  PASS " + name); }
        else { fail++; Console.WriteLine("  FAIL " + name); }
    }

    static int Main()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "qps-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try { Run(tmp); }
        finally { try { Directory.Delete(tmp, true); } catch { } }
        Console.WriteLine("Result: " + pass + " passed, " + fail + " failed");
        return fail == 0 ? 0 : 1;
    }

    static void Run(string tmp)
    {
        string dirA = Path.Combine(tmp, "フォルダA");
        Directory.CreateDirectory(dirA);
        string fileB = Path.Combine(tmp, "メモ B.txt");
        File.WriteAllText(fileB, "x");

        Console.WriteLine("[Normalize]");
        Check(Store.Normalize("  \"" + dirA + "\\\"  ") == dirA, "引用符と末尾\\を除去");
        Check(Store.Normalize("c:") == "C:\\", "ドライブのみ → C:\\");
        Check(Store.Normalize("c:\\") == "C:\\", "ドライブルート維持");
        Check(Store.Normalize("relative\\path") == null, "相対パスは無効");
        Check(Store.Normalize("C:foo") == null, "ドライブ相対は無効");
        Check(Store.Normalize("") == null && Store.Normalize("   ") == null, "空文字は無効");
        Check(Store.Normalize(new Uri(fileB).AbsoluteUri) == fileB, "file:/// URI を変換");
        Check(Store.Normalize(dirA.Replace('\\', '/')) == dirA, "スラッシュ区切りを変換");
        Check(Store.Normalize("%TEMP%") == Path.GetFullPath(Environment.ExpandEnvironmentVariables("%TEMP%")).TrimEnd('\\'), "環境変数を展開");
        Check(Store.Normalize("C:\\bad|name") == null, "不正文字は無効（例外にしない）");

        Console.WriteLine("[Add / 重複 / 存在しないパス]");
        var s = new Store(Store.DefaultExists);
        var r = s.Add(new[] { dirA, fileB });
        Check(r.Added == 2 && s.Items.Count == 2, "複数同時に登録");
        r = s.Add(new[] { dirA.ToUpperInvariant(), dirA + "\\", "\"" + fileB + "\"" });
        Check(r.Added == 0 && r.Duplicates == 3 && s.Items.Count == 2, "大文字小文字・末尾\\・引用符違いも重複扱い");
        r = s.Add(new[] { Path.Combine(tmp, "存在しない.txt"), "not a path", "" });
        Check(r.Added == 0 && r.Missing == 1 && r.Invalid == 1 && s.Items.Count == 2, "存在しないパス・無効文字列は登録しない");
        r = s.Add(new[] { tmp, tmp });
        Check(r.Added == 1 && r.Duplicates == 1, "同一バッチ内の重複もスキップ");
        Check(s.Items[0].Name == "フォルダA" && s.Items[0].Parent == tmp, "名前と親パス");
        L.SetLanguage("ja");
        Check(Store.DisplayName("C:\\") == "C:\\" && Store.ParentText("C:\\") == "ドライブ", "ドライブルートの表示");
        L.SetLanguage("en");
        Check(Store.ParentText("C:\\") == "Drive", "ドライブルートの表示（英語）");

        Console.WriteLine("[削除 / 全クリア / 元に戻す]");
        var snap = s.Paths();
        s.RemoveAt(1);
        Check(s.Items.Count == 2 && s.IndexOf(fileB) < 0, "1件削除");
        s.Restore(snap);
        Check(s.Items.Count == 3 && s.IndexOf(fileB) == 1, "削除を元に戻す（順序維持）");
        snap = s.Paths();
        s.Clear();
        Check(s.Items.Count == 0, "全クリア");
        s.Restore(snap);
        Check(s.Items.Count == 3, "全クリアを元に戻す");

        Console.WriteLine("[SplitText]");
        var lines = Store.SplitText("\"" + dirA + "\"\r\n\r\n  " + fileB + "  \n");
        Check(lines.Count == 2, "改行区切りのテキストを分割");
        r = new Store(Store.DefaultExists).Add(lines);
        Check(r.Added == 2, "テキストのパスを登録");

        Console.WriteLine("[Config 保存・復元]");
        string cfgPath = Path.Combine(tmp, "config.json");
        var c = new AppConfig { HasBounds = true, X = -1200, Y = 40, Width = 300, Height = 460, TopMost = true };
        c.Items = s.Paths();
        c.Items.Add("C:\\weird \"quote\"\\tab\there");
        c.Save(cfgPath);
        c.Save(cfgPath); // 既存ファイルの置き換え経路
        Check(!File.Exists(cfgPath + ".tmp"), "一時ファイルが残らない");
        string err;
        var c2 = AppConfig.Load(cfgPath, out err);
        Check(err == null, "読み込みエラーなし");
        Check(c2.HasBounds && c2.X == -1200 && c2.Y == 40 && c2.Width == 300 && c2.Height == 460, "ウィンドウ位置とサイズ");
        Check(c2.TopMost, "最前面状態");
        Check(c2.Items.Count == c.Items.Count && c2.Items[0] == dirA && c2.Items[3] == c.Items[3], "登録リスト（日本語・特殊文字）");
        var s2 = new Store(Store.DefaultExists);
        var loadList = new List<string>(c2.Items);
        loadList.Add(Path.Combine(tmp, "消えたフォルダ"));
        s2.Load(loadList);
        Check(s2.Items.Count == 4 && s2.IndexOf(Path.Combine(tmp, "消えたフォルダ")) == 3, "存在しないパスも設定からは保持（欠落表示用）・不正パスは除外");

        var c3 = AppConfig.Load(Path.Combine(tmp, "none.json"), out err);
        Check(err == null && c3.Items.Count == 0 && !c3.HasBounds && !c3.TopMost, "設定が無ければ既定値");

        File.WriteAllText(cfgPath, "{ broken json ");
        var c4 = AppConfig.Load(cfgPath, out err);
        Check(err != null && c4.Items.Count == 0, "壊れた設定は既定値＋エラー");
        Check(Directory.GetFiles(tmp, "config.json.broken-*").Length == 1, "壊れた設定を退避");

        File.WriteAllText(cfgPath, "{\"items\":[\"C:\\\\x\", {\"path\":\"D:\\\\y\"}, 5, null], \"window\": 3}");
        var c5 = AppConfig.Load(cfgPath, out err);
        Check(err == null && c5.Items.Count == 2 && !c5.HasBounds, "想定外の型を無視して読める");
        Check(c5.Opacity == 100 && !c5.Collapsed && c5.Names.Count == 0, "旧形式（opacity/collapsed/name なし）は既定値");

        Console.WriteLine("[並べ替え / 表示名 / 透明度 / 折りたたみ]");
        var s3 = new Store(Store.DefaultExists);
        s3.Add(new[] { dirA, fileB, tmp });
        Check(s3.Move(0, 2) && s3.Items[2].Path == dirA && s3.Items[0].Path == fileB, "先頭を末尾へ移動");
        Check(s3.Move(2, 0) && s3.Items[0].Path == dirA, "末尾を先頭へ移動");
        Check(!s3.Move(1, 1) && !s3.Move(5, 0), "同位置・範囲外は無視");
        Check(s3.Move(0, 99) && s3.Items[2].Path == dirA, "移動先は範囲内に丸める");
        Store.SetAlias(s3.Items[2], "  作業用A  ");
        Check(s3.Items[2].Name == "作業用A" && s3.Items[2].OriginalName == "フォルダA" && s3.Items[2].Path == dirA, "表示名を設定（パスは不変）");
        var snap3 = s3.Snapshot();
        s3.RemoveAt(2);
        s3.RestoreItems(snap3);
        Check(s3.Items.Count == 3 && s3.Items[2].Name == "作業用A", "元に戻すで表示名も復元");
        var c6 = new AppConfig { Opacity = 85, Collapsed = true };
        c6.Items = s3.Paths(); c6.Names = s3.Aliases();
        c6.Save(cfgPath);
        var c7 = AppConfig.Load(cfgPath, out err);
        var s4 = new Store(Store.DefaultExists);
        s4.Load(c7.Items); s4.ApplyAliases(c7.Names);
        Check(err == null && c7.Opacity == 85 && c7.Collapsed, "透明度・折りたたみを保存・復元");
        Check(s4.Items.Count == 3 && s4.Items[2].Path == dirA && s4.Items[2].Name == "作業用A" && s4.Items[0].Alias == null, "並び順と表示名を保存・復元");
        Store.SetAlias(s4.Items[2], "   ");
        Check(s4.Items[2].Alias == null && s4.Items[2].Name == "フォルダA", "空欄で元の名前へ戻る");
        Store.SetAlias(s4.Items[2], "フォルダA");
        Check(s4.Items[2].Alias == null, "元の名前と同じなら表示名を持たない");
        File.WriteAllText(cfgPath, "{\"opacity\": 5, \"items\": []}");
        Check(AppConfig.Load(cfgPath, out err).Opacity == 30, "不正な透明度は 30〜100 に丸める");

        Console.WriteLine("[多言語: 言語判定]");
        Check(L.FromCulture("ja-JP") == "ja", "ja-JP → ja");
        Check(L.FromCulture("zh-CN") == "zh-CN" && L.FromCulture("zh-SG") == "zh-CN", "zh-CN / zh-SG → zh-CN");
        Check(L.FromCulture("zh-TW") == "zh-TW" && L.FromCulture("zh-HK") == "zh-TW" && L.FromCulture("zh-MO") == "zh-TW", "zh-TW / zh-HK / zh-MO → zh-TW");
        Check(L.FromCulture("zh-Hant") == "zh-TW" && L.FromCulture("zh-Hant-HK") == "zh-TW" && L.FromCulture("zh-Hant-TW") == "zh-TW", "zh-Hant* → zh-TW");
        Check(L.FromCulture("zh-Hans") == "zh-CN" && L.FromCulture("zh-Hans-HK") == "zh-CN" && L.FromCulture("zh") == "zh-CN", "zh-Hans* / zh → zh-CN");
        Check(L.FromCulture("ko-KR") == "ko" && L.FromCulture("ko") == "ko", "ko-KR / ko → ko");
        Check(L.FromCulture("ja") == "ja", "ja → ja");
        Check(L.FromCulture("en-US") == "en" && L.FromCulture("de-DE") == "en" && L.FromCulture("fr") == "en", "その他 → en");
        Check(L.FromCulture("") == "en" && L.FromCulture(null) == "en", "不明 → en");
        Check(L.Resolve("auto", "ja-JP") == "ja" && L.Resolve(null, "zh-CN") == "zh-CN", "auto は OS 言語に従う");
        Check(L.Resolve("en", "ja-JP") == "en" && L.Resolve("zh-cn", "en-US") == "zh-CN", "明示指定は OS より優先（大文字小文字無視）");
        Check(L.Resolve("auto", "zh-HK") == "zh-TW" && L.Resolve("auto", "ko-KR") == "ko" && L.Resolve("KO", "ja-JP") == "ko", "auto / 明示指定で zh-TW・ko");
        Check(L.NormalizeSetting("xx") == "auto" && L.NormalizeSetting("JA") == "ja", "未知の設定値は auto");

        Console.WriteLine("[多言語: 翻訳テーブル]");
        var keys = L.AllKeys();
        Check(L.Supported.Length == 5 && L.Tables.Count == 5, "5 言語（en / ja / zh-CN / zh-TW / ko）を定義");
        Check(keys.Count >= 60, "キー定義数 " + keys.Count);
        foreach (var li in L.Supported)
        {
            Dictionary<string, string> t;
            bool has = L.Tables.TryGetValue(li.Code, out t);
            var missing = new List<string>();
            var badFmt = new List<string>();
            var empty = new List<string>();
            foreach (var k in keys)
            {
                string v;
                if (!has || !t.TryGetValue(k, out v)) { missing.Add(k); continue; }
                if (string.IsNullOrEmpty(v)) empty.Add(k);
                if (L.Placeholders(v) != L.Placeholders(L.Tables["en"][k])) badFmt.Add(k);
            }
            Check(has && missing.Count == 0, li.Code + ": 翻訳キーの抜けなし" + (missing.Count > 0 ? " 抜け=" + string.Join(",", missing) : ""));
            Check(empty.Count == 0, li.Code + ": 空の訳なし");
            Check(badFmt.Count == 0, li.Code + ": {0} 等の差し込み位置が英語と一致" + (badFmt.Count > 0 ? " 不一致=" + string.Join(",", badFmt) : ""));
            int extra = 0;
            if (has) foreach (var k in t.Keys) if (!keys.Contains(k)) extra++;
            Check(extra == 0, li.Code + ": 未定義キーなし");
        }
        L.SetLanguage("zh-CN");
        Check(L.T(K.Pin) == "置顶" && L.Count(3) == "3 项", "zh-CN の訳を引ける");
        L.SetLanguage("zh-TW");
        Check(L.T(K.Pin) == "置頂" && L.Count(3) == "3 項", "zh-TW の訳を引ける");
        L.SetLanguage("ko");
        Check(L.T(K.Pin) == "맨 위" && L.Count(3) == "3개", "ko の訳を引ける");
        L.SetLanguage("en");
        Check(L.Count(0) == "No items" && L.Count(1) == "1 item" && L.Count(5) == "5 items", "英語の単数・複数");
        L.SetLanguage("ja");
        L.Tables["ja"].Remove(K.Undo);
        Check(L.T(K.Undo) == "Undo", "訳が無いキーは英語にフォールバック");
        Check(L.T("NoSuchKey") == "NoSuchKey", "未知のキーはキー名を返す");
        L.SetLanguage("xx");
        Check(L.Current == "en", "未対応言語の指定は en");

        Console.WriteLine("[多言語: 設定の保存]");
        var c8 = new AppConfig { Language = "zh-CN" };
        c8.Save(cfgPath);
        Check(AppConfig.Load(cfgPath, out err).Language == "zh-CN", "言語設定を保存・復元");
        File.WriteAllText(cfgPath, "{\"language\": \"klingon\", \"items\": []}");
        Check(AppConfig.Load(cfgPath, out err).Language == "auto", "未知の言語設定は auto");
        File.WriteAllText(cfgPath, "{ broken");
        AppConfig.Load(cfgPath, out err);
        Check(err == K.CfgBrokenBackedUp, "破損時のエラーは翻訳キーで返す");
    }
}
