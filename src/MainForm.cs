using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace QuickPinShelf
{
    sealed class MainForm : Form
    {
        const string AppName = "QuickPinShelf";
        const int ItemH = 52, Gap = 6, Pad = 12, HeaderH = 44, FooterH = 32;
        const int GripW = 18, DelSize = 24;

        readonly string cfgPath;
        readonly AppConfig cfg;
        readonly Store store = new Store(Store.DefaultExists);
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        float S = 1f;
        UiFonts F;

        // レイアウト（DoLayout で更新）
        Rectangle rcCollapse, rcOpacity, rcPin, rcClear, rcView, rcFooter, rcUndo, rcThumb;
        int scrollY, maxScroll;
        bool clearCompact, pinCompact;

        enum Hit { None, Header, Collapse, Opacity, Pin, Clear, Item, Grip, ItemDel, Undo, Thumb }
        Hit hover = Hit.None, press = Hit.None;
        int hoverIdx = -1, pressIdx = -1;
        int sel = -1;
        bool focusVisible, dragActive;
        int thumbStartY, thumbStartScroll;
        Point pressPt;
        bool pressIsDouble;

        // 並べ替え（左端グリップのドラッグ）
        bool reordering;
        int reorderIdx = -1, grabOffset, reorderMouseY;
        List<PinItem> reorderOrig;
        readonly System.Windows.Forms.Timer autoScroll = new System.Windows.Forms.Timer();

        // 外部アプリへのドラッグアウト中（自分自身へのドロップを無視する）
        bool draggingOut;

        // 折りたたみ（シェード）
        bool collapsed;
        int expandedHeight;

        // 表示名のインライン編集
        TextBox editBox;
        int editIdx = -1;

        // フッターのトースト
        string toast; bool toastErr; bool toastUndo;
        readonly System.Windows.Forms.Timer toastTimer = new System.Windows.Forms.Timer();
        List<PinItem> undoSnapshot;

        // ツールチップ（フルパス）
        readonly TipWindow tip = new TipWindow();
        readonly System.Windows.Forms.Timer tipTimer = new System.Windows.Forms.Timer();
        int tipIdx = -1;
        Hit tipHit = Hit.None;

        string pendingError;
        bool saveErrorShown;
        int refreshing;
        DateTime lastRefresh = DateTime.MinValue;

        public MainForm()
        {
            cfgPath = AppConfig.DefaultPath;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AutoScaleMode = AutoScaleMode.None;
            Text = AppName;
            BackColor = Theme.Background;
            ForeColor = Theme.Foreground;
            AllowDrop = true;
            KeyPreview = true;
            MaximizeBox = false;   // 小窓トレイなので最大化させない（誤クリック防止）
            StartPosition = FormStartPosition.Manual;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            cfg = AppConfig.Load(cfgPath, out pendingError);
            L.ApplySetting(cfg.Language);
            store.Load(cfg.Items);
            store.ApplyAliases(cfg.Names);
            TopMost = cfg.TopMost;
            SetOpacity(cfg.Opacity, false);

            S = Native.SystemDpi() / 96f;
            F = new UiFonts(S, L.CurrentInfo);
            MinimumSize = new Size(D(260), D(300));
            Bounds = InitialBounds();
            expandedHeight = Height;
            collapsed = cfg.Collapsed;

            toastTimer.Tick += delegate { toastTimer.Stop(); toast = null; toastUndo = false; Invalidate(); };
            tipTimer.Interval = 650;
            tipTimer.Tick += TipTick;
            autoScroll.Interval = 30;
            autoScroll.Tick += AutoScrollTick;
        }

        int D(float v) { return (int)Math.Round(v * S); }

        /// <summary>保存位置を復元。どのモニターの作業領域にも見えない（画面外で迷子）ならプライマリ中央へ。</summary>
        Rectangle InitialBounds()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            if (!cfg.HasBounds)
            {
                int w0 = D(300), h0 = D(460);
                return new Rectangle(wa.Right - w0 - D(48), wa.Top + (wa.Height - h0) / 2, w0, h0);
            }
            var r = new Rectangle(cfg.X, cfg.Y, Math.Max(cfg.Width, D(260)), Math.Max(cfg.Height, D(300)));
            if (IsOnScreen(r)) return r;
            int w = Math.Min(r.Width, wa.Width), h = Math.Min(r.Height, wa.Height);
            return new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h);
        }

        /// <summary>タイトルバー付近（上端 40px）が、いずれかの作業領域に 80×20px 以上見えているか。</summary>
        static bool IsOnScreen(Rectangle r)
        {
            foreach (var sc in Screen.AllScreens)
            {
                var i = Rectangle.Intersect(sc.WorkingArea, new Rectangle(r.X, r.Y, r.Width, Math.Min(r.Height, 40)));
                if (i.Width >= 80 && i.Height >= 20) return true;
            }
            return false;
        }

        // ================= ライフサイクル =================

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.ApplyDarkFrame(Handle, Theme.Background, Theme.Border, Theme.Foreground);
            int dpi = Native.WindowDpi(Handle);
            if (Math.Abs(dpi / 96f - S) > 0.001f) SetScale(dpi);
            if (collapsed) ApplySizeLimits();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (pendingError != null) { ShowToast(L.T(pendingError), true, false, 6000); pendingError = null; }
            RefreshMissingAsync(true);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            RefreshMissingAsync(false);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            RefreshMissingAsync(false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            EndEdit(true);
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            cfg.HasBounds = true;
            cfg.X = b.X; cfg.Y = b.Y; cfg.Width = b.Width;
            cfg.Height = collapsed ? expandedHeight : b.Height;
            cfg.Maximized = false;
            Save();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                toastTimer.Dispose(); tipTimer.Dispose(); autoScroll.Dispose(); tip.Dispose();
                if (editBox != null) editBox.Dispose();
                ClearIcons();
                if (F != null) F.Dispose();
            }
            base.Dispose(disposing);
        }

        const int WM_NCLBUTTONDBLCLK = 0x00A3, HTCAPTION = 2, WM_SYSCOMMAND = 0x0112, SC_MAXIMIZE = 0xF030;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED)
            {
                int dpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                var r = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                SetScale(dpi);
                Native.SetWindowPos(Handle, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                if (collapsed) ApplySizeLimits();
                m.Result = IntPtr.Zero;
                return;
            }
            // タイトルバーのダブルクリック = 折りたたみ／展開（最大化はしない）
            if (m.Msg == WM_NCLBUTTONDBLCLK && m.WParam.ToInt64() == HTCAPTION)
            {
                ToggleCollapse();
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_SYSCOMMAND && (m.WParam.ToInt64() & 0xFFF0) == SC_MAXIMIZE) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }

        void SetScale(int dpi)
        {
            S = dpi / 96f;
            if (F != null) F.Dispose();
            F = new UiFonts(S, L.CurrentInfo);
            ClearIcons();
            EndEdit(true);
            if (!collapsed) MinimumSize = new Size(D(260), D(300));
            Invalidate();
        }

        void ClearIcons()
        {
            foreach (var b in icons.Values) if (b != null) b.Dispose();
            icons.Clear();
        }

        // ================= 保存 / 存在確認 =================

        void Save()
        {
            cfg.Items = store.Paths();
            cfg.Names = store.Aliases();
            cfg.TopMost = TopMost;
            cfg.Collapsed = collapsed;
            try { cfg.Save(cfgPath); saveErrorShown = false; }
            catch (Exception ex)
            {
                if (!saveErrorShown && IsHandleCreated && !Disposing)
                    ShowToast(L.F(K.SaveFailed, ex.Message), true, false, 6000);
                saveErrorShown = true;
            }
        }

        /// <summary>ネットワークパスで UI が固まらないよう、存在確認は別スレッドで行う（2 秒に 1 回まで）。</summary>
        void RefreshMissingAsync(bool force)
        {
            if (!force && (DateTime.Now - lastRefresh).TotalSeconds < 2) return;
            if (Interlocked.Exchange(ref refreshing, 1) == 1) return;
            lastRefresh = DateTime.Now;
            var paths = store.Paths();
            ThreadPool.QueueUserWorkItem(delegate
            {
                var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in paths) if (!Store.DefaultExists(p)) missing.Add(p);
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        bool changed = false;
                        foreach (var it in store.Items)
                        {
                            if (!paths.Contains(it.Path)) continue;
                            bool m = missing.Contains(it.Path);
                            if (it.Missing != m)
                            {
                                it.Missing = m; changed = true;
                                Bitmap b;
                                if (!m && icons.TryGetValue(it.Path, out b)) { if (b != null) b.Dispose(); icons.Remove(it.Path); }
                            }
                        }
                        Interlocked.Exchange(ref refreshing, 0);
                        if (changed) Invalidate();
                    });
                }
                catch { Interlocked.Exchange(ref refreshing, 0); }
            });
        }

        // ================= 操作 =================

        void ToggleTopMost()
        {
            TopMost = !TopMost;
            Save();
            ShowToast(L.T(TopMost ? K.PinnedOn : K.PinnedOff), false, false, 2000);
        }

        void SetOpacity(int percent, bool notify)
        {
            cfg.Opacity = AppConfig.ClampOpacity(percent);
            Opacity = cfg.Opacity / 100.0;
            if (notify)
            {
                Save();
                ShowToast(L.F(K.Opacity, cfg.Opacity), false, false, 1800);
            }
        }

        void CycleOpacity()
        {
            var steps = AppConfig.OpacitySteps;
            int i = Array.IndexOf(steps, cfg.Opacity);
            SetOpacity(steps[(i + 1) % steps.Length], true);
        }

        /// <summary>折りたたみ中はヘッダーだけ残し、縦方向のサイズ変更を止める。</summary>
        void ApplySizeLimits()
        {
            if (!IsHandleCreated) return;
            if (collapsed)
            {
                int h = (Height - ClientSize.Height) + D(HeaderH);
                int w = Width;
                // 幅 0 は「無制限」にならず最小幅まで 0 に下げられるため、OS の最大トラック幅を使う
                MaximumSize = new Size(Math.Max(w, SystemInformation.MaxWindowTrackSize.Width), h);
                MinimumSize = new Size(D(260), h);
                Height = h;
                Width = w;
            }
            else
            {
                MaximumSize = Size.Empty;
                MinimumSize = new Size(D(260), D(300));
            }
        }

        void ToggleCollapse()
        {
            EndEdit(true);
            CancelReorder();
            if (!collapsed)
            {
                expandedHeight = Height;
                collapsed = true;
                ApplySizeLimits();
            }
            else
            {
                collapsed = false;
                ApplySizeLimits();
                int h = Math.Max(expandedHeight, MinimumSize.Height);
                var wa = Screen.FromControl(this).WorkingArea;
                if (Top + h > wa.Bottom) h = Math.Max(MinimumSize.Height, wa.Bottom - Top);
                Height = h;
            }
            tip.Hide();
            Save();
            Invalidate();
        }

        void AddPaths(List<string> raws)
        {
            if (raws.Count == 0) { ShowToast(L.T(K.NothingToAdd), true, false, 3500); return; }
            var r = store.Add(raws);
            int bad = r.Missing + r.Invalid;
            int kinds = (r.Added > 0 ? 1 : 0) + (r.Duplicates > 0 ? 1 : 0) + (bad > 0 ? 1 : 0);
            var parts = new List<string>();
            if (kinds <= 1)
            {   // 1 種類だけなら文章で
                if (r.Added == 1) parts.Add(L.F(K.AddedOne, r.FirstAddedName));
                else if (r.Added > 1) parts.Add(L.F(K.AddedMany, r.Added));
                else if (r.Duplicates > 0) parts.Add(r.Duplicates == 1 ? L.T(K.AlreadyOne) : L.F(K.AlreadyMany, r.Duplicates));
                else parts.Add(bad == 1 ? L.T(K.NotFoundOne) : L.F(K.NotFoundMany, bad));
            }
            else
            {   // 複数種類は短く並べる（幅 300px でも切れないように）
                if (r.Added > 0) parts.Add(L.F(K.SumAdded, r.Added));
                if (r.Duplicates > 0) parts.Add(L.F(K.SumExisting, r.Duplicates));
                if (bad > 0) parts.Add(L.F(K.SumMissing, bad));
            }
            if (r.Added > 0)
            {
                if (collapsed) ToggleCollapse();
                Save();
                sel = r.LastAddedIndex;
                EnsureVisible(sel);
            }
            ShowToast(string.Join(" · ", parts), r.Added == 0 && r.Duplicates == 0, false, 3500);
            Invalidate();
        }

        void PasteFromClipboard()
        {
            var raws = new List<string>();
            try
            {
                if (Clipboard.ContainsFileDropList())
                    foreach (var s in Clipboard.GetFileDropList()) raws.Add(s);
                else if (Clipboard.ContainsText())
                    raws.AddRange(Store.SplitText(Clipboard.GetText()));
            }
            catch (Exception ex)
            {
                ShowToast(L.F(K.ClipboardReadFailed, ex.Message), true, false, 3500);
                return;
            }
            if (raws.Count == 0) { ShowToast(L.T(K.ClipboardEmpty), true, false, 3500); return; }
            AddPaths(raws);
        }

        void MarkMissing(PinItem it)
        {
            it.Missing = true;
            ShowToast(L.F(K.NotFoundItem, it.Name), true, false, 3500);
            Invalidate();
        }

        /// <summary>フォルダを開く。既に開いているウィンドウ/タブがあれば前面化して切り替える（タブを増やさない）。</summary>
        static void OpenFolder(string path, string selectName)
        {
            ExplorerActivator.Result r;
            try { r = ExplorerActivator.TryActivate(path, selectName); } catch { r = ExplorerActivator.Result.NotFound; }
            if (r != ExplorerActivator.Result.NotFound) return;
            if (selectName != null) Process.Start("explorer.exe", "/select,\"" + Path.Combine(path, selectName) + "\"");
            else Process.Start("explorer.exe", "\"" + path + "\"");
        }

        void OpenItem(int i)
        {
            if (i < 0 || i >= store.Items.Count) return;
            var it = store.Items[i];
            sel = i;
            try
            {
                if (Directory.Exists(it.Path)) OpenFolder(it.Path, null);
                else if (File.Exists(it.Path))
                    Process.Start(new ProcessStartInfo(it.Path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(it.Path) });
                else { MarkMissing(it); return; }
                if (it.Missing) { it.Missing = false; Invalidate(); }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223) // ユーザーによるキャンセル
                    ShowToast(L.F(K.OpenFailed, ex.Message), true, false, 4000);
            }
            catch (Exception ex) { ShowToast(L.F(K.OpenFailed, ex.Message), true, false, 4000); }
        }

        void OpenParent(int i)
        {
            if (i < 0 || i >= store.Items.Count) return;
            var it = store.Items[i];
            try
            {
                string parent = null;
                try { parent = Path.GetDirectoryName(it.Path); } catch { }
                if (Directory.Exists(it.Path) || File.Exists(it.Path))
                {
                    if (parent == null) OpenFolder(it.Path, null);          // ドライブルート
                    else OpenFolder(parent, Path.GetFileName(it.Path));       // 親を開いて項目を選択
                    return;
                }
                if (parent != null && Directory.Exists(parent))
                {
                    OpenFolder(parent, null);
                    ShowToast(L.T(K.ParentOpenedItemMissing), true, false, 3500);
                }
                else ShowToast(L.T(K.ParentMissing), true, false, 3500);
            }
            catch (Exception ex) { ShowToast(L.F(K.OpenFailed, ex.Message), true, false, 4000); }
        }

        void CopyPath(int i)
        {
            if (i < 0 || i >= store.Items.Count) return;
            try { Clipboard.SetText(store.Items[i].Path); ShowToast(L.T(K.PathCopied), false, false, 2000); }
            catch (Exception ex) { ShowToast(L.F(K.CopyFailed, ex.Message), true, false, 3500); }
        }

        void RemoveItem(int i)
        {
            if (i < 0 || i >= store.Items.Count) return;
            EndEdit(false);
            undoSnapshot = store.Snapshot();
            string name = store.Items[i].Name;
            store.RemoveAt(i);
            if (sel >= store.Items.Count) sel = store.Items.Count - 1;
            Save();
            ShowToast(L.F(K.Removed, name), false, true, 6000);
            Invalidate();
        }

        void ClearAll()
        {
            if (store.Items.Count == 0) return;
            EndEdit(false);
            if (collapsed) ToggleCollapse();   // 「元に戻す」が見えるように展開してから消す
            undoSnapshot = store.Snapshot();
            int n = store.Items.Count;
            store.Clear();
            sel = -1;
            scrollY = 0;
            Save();
            ShowToast(L.F(K.ClearedAll, n), false, true, 8000);
            Invalidate();
        }

        void Undo()
        {
            if (undoSnapshot == null) return;
            store.RestoreItems(undoSnapshot);
            undoSnapshot = null;
            Save();
            RefreshMissingAsync(true);
            ShowToast(L.T(K.Undone), false, false, 2000);
            Invalidate();
        }

        void MoveItem(int from, int to)
        {
            if (!store.Move(from, to)) return;
            sel = Math.Max(0, Math.Min(store.Items.Count - 1, to));
            Save();
            EnsureVisible(sel);
            Invalidate();
        }

        void ShowToast(string text, bool err, bool undo, int ms)
        {
            toast = text; toastErr = err; toastUndo = undo;
            if (!undo) undoSnapshot = null;
            toastTimer.Stop();
            toastTimer.Interval = ms;
            toastTimer.Start();
            Invalidate();
        }

        void EnsureVisible(int i)
        {
            if (i < 0) return;
            DoLayout();
            var r = ItemRect(i);
            if (r.Top < rcView.Top + D(Pad)) scrollY -= rcView.Top + D(Pad) - r.Top;
            else if (r.Bottom > rcView.Bottom - D(Pad)) scrollY += r.Bottom - (rcView.Bottom - D(Pad));
            DoLayout();
        }

        void ShowMenu(int i, Point client)
        {
            var m = new DarkMenu(S, F);
            m.Add(Glyph.Open, L.T(K.MenuOpen), "Enter", false, delegate { OpenItem(i); });
            m.Add(Glyph.FolderOpen, L.T(K.MenuOpenParent), null, false, delegate { OpenParent(i); });
            m.Add(Glyph.Copy, L.T(K.MenuCopyPath), "Ctrl+C", false, delegate { CopyPath(i); });
            m.Add(Glyph.Rename, L.T(K.MenuRename), "F2", false, delegate { BeginEdit(i); });
            m.AddSeparator();
            AddLanguageMenu(m);
            m.AddSeparator();
            m.Add(Glyph.Delete, L.T(K.MenuRemove), "Del", true, delegate { RemoveItem(i); });
            PopMenu(m, client);
        }

        void ShowHeaderMenu(Point client)
        {
            var m = new DarkMenu(S, F);
            foreach (int v in AppConfig.OpacitySteps)
            {
                int vv = v;
                m.Add(cfg.Opacity == v ? Glyph.Check : null, L.F(K.Opacity, v), null, false, delegate { SetOpacity(vv, true); });
            }
            m.AddSeparator();
            m.Add(collapsed ? Glyph.ChevronDown : Glyph.ChevronRight, L.T(collapsed ? K.MenuShowList : K.MenuCollapse),
                L.T(K.DoubleClick), false, ToggleCollapse);
            m.AddSeparator();
            AddLanguageMenu(m);
            PopMenu(m, client);
        }

        /// <summary>「Language（言語）」サブメニュー: Auto / English / 日本語 / 简体中文（言語名は各言語のフォントで描く）。</summary>
        void AddLanguageMenu(DarkMenu m)
        {
            var sub = m.AddSubmenu(Glyph.Language, L.T(K.MenuLanguage));
            sub.Add(cfg.Language == L.Auto ? Glyph.Check : null, L.T(K.LangAuto), null, false, delegate { SetLanguage(L.Auto); });
            sub.AddSeparator();
            foreach (var li in L.Supported)
            {
                var code = li.Code;
                sub.Add(cfg.Language == code ? Glyph.Check : null, li.NativeName, null, false,
                    delegate { SetLanguage(code); }, F.NativeNameFont(li));
            }
        }

        void SetLanguage(string setting)
        {
            EndEdit(true);
            cfg.Language = L.NormalizeSetting(setting);
            L.ApplySetting(cfg.Language);
            if (F != null) F.Dispose();
            F = new UiFonts(S, L.CurrentInfo);
            Save();
            string name = L.CurrentInfo.NativeName;
            if (cfg.Language == L.Auto) name = L.T(K.LangAuto) + " · " + name;
            ShowToast(L.F(K.LanguageChanged, name), false, false, 2500);
            Invalidate();
        }

        void PopMenu(DarkMenu m, Point client)
        {
            m.Strip.Closed += delegate { BeginInvoke((Action)delegate { m.Dispose(); Invalidate(); }); };
            tip.Hide();
            m.Strip.Show(this, client);
        }

        // ================= 表示名のインライン編集 =================

        Rectangle NameRect(int i)
        {
            var r = ItemRect(i);
            int tx = r.X + D(GripW + 2) + D(32) + D(10);
            int nh = F.Name.Height, ph = F.Path.Height;
            int top = r.Y + (r.Height - nh - D(1) - ph) / 2;
            return new Rectangle(tx, top, r.Right - D(DelSize) - D(14) - tx, nh);
        }

        void BeginEdit(int i)
        {
            if (i < 0 || i >= store.Items.Count || collapsed) return;
            EndEdit(true);
            sel = i;
            EnsureVisible(i);
            editIdx = i;
            var it = store.Items[i];
            if (editBox == null)
            {
                editBox = new TextBox
                {
                    BorderStyle = BorderStyle.None,
                    BackColor = Theme.Background,
                    ForeColor = Theme.Foreground,
                };
                editBox.LostFocus += delegate { EndEdit(true); };
                Controls.Add(editBox);
            }
            editBox.Font = F.For(F.Name, it.Name);
            editBox.Text = it.Name;
            PositionEditBox();
            editBox.Visible = true;
            editBox.Focus();
            editBox.SelectAll();
            tip.Hide();
            ShowToast(L.T(K.EditHint), false, false, 6000);
            Invalidate();
        }

        void PositionEditBox()
        {
            if (editBox == null || editIdx < 0) return;
            DoLayout();
            var nr = NameRect(editIdx);
            int h = editBox.PreferredHeight;
            editBox.Bounds = new Rectangle(nr.X, nr.Y + (nr.Height - h) / 2, Math.Max(D(40), nr.Width), h);
        }

        void EndEdit(bool commit)
        {
            if (editBox == null || editIdx < 0) return;
            int i = editIdx;
            editIdx = -1;
            string text = editBox.Text;
            editBox.Visible = false;
            if (commit && i < store.Items.Count)
            {
                var it = store.Items[i];
                string before = it.Alias;
                Store.SetAlias(it, text);
                if (before != it.Alias)
                {
                    Save();
                    ShowToast(L.T(it.Alias == null ? K.NameReset : K.NameChanged), false, false, 2000);
                }
                else if (toast == L.T(K.EditHint)) { toast = null; toastTimer.Stop(); }
            }
            else if (toast == L.T(K.EditHint)) { toast = null; toastTimer.Stop(); }
            if (!IsDisposed && ContainsFocus) Focus();
            Invalidate();
        }

        // ================= レイアウト =================

        void DoLayout()
        {
            int W = ClientSize.Width, H = ClientSize.Height, pad = D(Pad);
            int hh = D(HeaderH), bh = D(28), by = (hh - bh) / 2;

            int cw = D(8) + D(12) + D(6) + TextW(CountText(), F.Small) + D(8);
            int cx = pad - D(6);
            int pinW = D(11) + D(14) + D(6) + TextW(L.T(K.Pin), F.UiStrong) + D(12);
            int clearW = D(10) + D(14) + D(6) + TextW(L.T(K.Clear), F.UiStrong) + D(10);
            // 幅が足りなければ「クリア」→「最前面」の順にアイコンだけにして件数表示を残す（言語で文字幅が変わるため）
            clearCompact = cx + cw + D(6) + bh + D(6) + pinW + D(6) + clearW + pad > W;
            if (clearCompact) clearW = bh;
            pinCompact = cx + cw + D(6) + bh + D(6) + pinW + D(6) + clearW + pad > W;
            if (pinCompact) pinW = D(40);
            rcClear = new Rectangle(W - pad - clearW, by, clearW, bh);
            rcPin = new Rectangle(rcClear.X - D(6) - pinW, by, pinW, bh);
            rcOpacity = new Rectangle(rcPin.X - D(6) - bh, by, bh, bh);
            rcCollapse = new Rectangle(cx, by, Math.Max(D(28), Math.Min(cw, rcOpacity.X - D(6) - cx)), bh);

            rcFooter = new Rectangle(0, H - D(FooterH), W, D(FooterH));
            rcView = new Rectangle(0, hh + 1, W, Math.Max(0, rcFooter.Y - hh - 1));
            if (collapsed) { rcView = Rectangle.Empty; rcFooter = Rectangle.Empty; }

            int n = store.Items.Count;
            int contentH = n == 0 ? 0 : pad * 2 + n * D(ItemH) + (n - 1) * D(Gap);
            maxScroll = Math.Max(0, contentH - rcView.Height);
            scrollY = Math.Max(0, Math.Min(scrollY, maxScroll));
            if (maxScroll > 0 && rcView.Height > 0)
            {
                int track = rcView.Height - D(8);
                int th = Math.Max(D(28), track * rcView.Height / contentH);
                int ty = rcView.Y + D(4) + (int)((long)(track - th) * scrollY / maxScroll);
                rcThumb = new Rectangle(W - D(10), ty, D(10), th);
            }
            else rcThumb = Rectangle.Empty;
        }

        string CountText()
        {
            int n = store.Items.Count;
            return L.Count(n);
        }

        Rectangle ItemRect(int i)
        {
            int pad = D(Pad);
            int y = rcView.Y + pad + i * (D(ItemH) + D(Gap)) - scrollY;
            return new Rectangle(pad, y, rcView.Width - pad * 2, D(ItemH));
        }

        Rectangle DelRect(Rectangle card)
        {
            int ds = D(DelSize);
            return new Rectangle(card.Right - D(10) - ds, card.Y + (card.Height - ds) / 2, ds, ds);
        }

        int TextW(string s, Font f)
        {
            return F.Measure(f, s);
        }

        void T(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags fl)
        {
            F.Draw(g, s, f, r, c, fl);
        }

        Hit HitTest(Point p, out int idx)
        {
            idx = -1;
            DoLayout();
            if (p.Y < D(HeaderH))
            {
                if (rcCollapse.Contains(p)) return Hit.Collapse;
                if (rcOpacity.Contains(p)) return Hit.Opacity;
                if (rcPin.Contains(p)) return Hit.Pin;
                if (rcClear.Contains(p)) return store.Items.Count > 0 ? Hit.Clear : Hit.Header;
                return Hit.Header;
            }
            if (collapsed) return Hit.None;
            if (toast != null && toastUndo && rcUndo.Contains(p)) return Hit.Undo;
            if (!rcThumb.IsEmpty && rcThumb.Contains(p)) return Hit.Thumb;
            if (rcView.Contains(p))
                for (int i = 0; i < store.Items.Count; i++)
                {
                    var r = ItemRect(i);
                    if (!r.Contains(p)) continue;
                    idx = i;
                    if (DelRect(r).Contains(p)) return Hit.ItemDel;
                    if (p.X < r.X + D(GripW + 1)) return Hit.Grip;
                    return Hit.Item;
                }
            return Hit.None;
        }

        static bool IsCardHit(Hit h) { return h == Hit.Item || h == Hit.Grip || h == Hit.ItemDel; }

        // ================= 描画 =================

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            DoLayout();
            PaintHeader(g);
            if (collapsed) return;
            PaintList(g);
            PaintFooter(g);
        }

        void PaintHeader(Graphics g)
        {
            // 折りたたみ＋件数（タイトルバーと重複するアプリ名は出さない）
            bool ch = hover == Hit.Collapse;
            if (ch) Theme.Fill(g, rcCollapse, D(6), Theme.Muted);
            Color cc = ch ? Theme.Foreground : Theme.MutedForeground;
            var gr = new Rectangle(rcCollapse.X + D(8), rcCollapse.Y, D(12), rcCollapse.Height);
            T(g, collapsed ? Glyph.ChevronRight : Glyph.ChevronDown, F.IconSmall, gr, cc, Theme.TextCenter);
            var tr = new Rectangle(gr.Right + D(6), rcCollapse.Y, rcCollapse.Right - gr.Right - D(6), rcCollapse.Height);
            if (tr.Width > D(8)) T(g, CountText(), F.Small, tr, cc, Theme.TextLeft);

            // 不透明度（半分塗りの円。100% 以外は塗りを強める）
            bool oh = hover == Hit.Opacity;
            if (oh) Theme.Fill(g, rcOpacity, D(6), Theme.Muted);
            PaintOpacityGlyph(g, rcOpacity, oh ? Theme.Foreground : Theme.MutedForeground, cfg.Opacity);

            // 最前面ピル
            bool on = TopMost, hv = hover == Hit.Pin;
            float rad = rcPin.Height / 2f;
            if (on) Theme.Fill(g, rcPin, rad, hv ? Color.FromArgb(0xE4, 0xE4, 0xE7) : Theme.Foreground);
            else
            {
                if (hv) Theme.Fill(g, rcPin, rad, Theme.Muted);
                Theme.Stroke(g, rcPin, rad, Theme.Border);
            }
            Color pfg = on ? Theme.Background : (hv ? Theme.Foreground : Theme.MutedForeground);
            if (pinCompact) T(g, on ? Glyph.Pinned : Glyph.Pin, F.IconSmall, rcPin, pfg, Theme.TextCenter);
            else DrawIconLabel(g, rcPin, D(11), on ? Glyph.Pinned : Glyph.Pin, L.T(K.Pin), pfg);

            // クリア（危険操作: ホバーで赤）
            bool en = store.Items.Count > 0, clh = en && hover == Hit.Clear;
            if (clh) Theme.Fill(g, rcClear, D(6), Theme.DangerBg);
            Color cfg_ = !en ? Theme.Disabled : (clh ? Theme.Foreground : Theme.MutedForeground);
            if (clearCompact) T(g, Glyph.Delete, F.IconSmall, rcClear, cfg_, Theme.TextCenter);
            else DrawIconLabel(g, rcClear, D(10), Glyph.Delete, L.T(K.Clear), cfg_);

            if (!collapsed)
                using (var b = new SolidBrush(Theme.Border))
                    g.FillRectangle(b, 0, D(HeaderH), ClientSize.Width, 1);
        }

        void PaintOpacityGlyph(Graphics g, Rectangle r, Color c, int percent)
        {
            int d = D(14);
            var cr = new RectangleF(r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
            using (var pen = new Pen(c, Math.Max(1f, S * 1.25f)))
                g.DrawEllipse(pen, cr);
            // 塗りの量で現在値を示す: 100% = 右半分 / 85% = 右 1/3 / 70% = 細い弧
            float sweep = percent >= 100 ? 180f : percent >= 85 ? 120f : 70f;
            using (var b = new SolidBrush(c))
                g.FillPie(b, cr.X, cr.Y, cr.Width, cr.Height, -90f, sweep);
        }

        void DrawIconLabel(Graphics g, Rectangle r, int left, string glyph, string text, Color c)
        {
            var gr = new Rectangle(r.X + left, r.Y, D(14), r.Height);
            T(g, glyph, F.IconSmall, gr, c, Theme.TextCenter);
            var tr = new Rectangle(gr.Right + D(6), r.Y, r.Right - gr.Right - D(6), r.Height);
            T(g, text, F.UiStrong, tr, c, Theme.TextLeft);
        }

        void PaintList(Graphics g)
        {
            int n = store.Items.Count;
            if (n == 0) { PaintEmpty(g); return; }

            g.SetClip(rcView);
            for (int i = 0; i < n; i++)
            {
                var r = ItemRect(i);
                if (r.Bottom < rcView.Top || r.Top > rcView.Bottom) continue;
                if (reordering && i == reorderIdx)
                {   // 並べ替え中: 元の位置は破線のプレースホルダー
                    Theme.Stroke(g, r, D(8), Theme.Input, new[] { 4f, 3f });
                    continue;
                }
                PaintItem(g, store.Items[i], r, i, false);
            }

            if (reordering && reorderIdx >= 0 && reorderIdx < n)
            {   // つかんでいるカードはマウスに追従して浮かせる
                var r0 = ItemRect(reorderIdx);
                int y = Math.Max(rcView.Top + D(2), Math.Min(rcView.Bottom - r0.Height - D(2), reorderMouseY - grabOffset));
                var fr = new Rectangle(r0.X, y, r0.Width, r0.Height);
                using (var sh = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                using (var p = Theme.Round(new RectangleF(fr.X, fr.Y + D(3), fr.Width, fr.Height), D(8)))
                    g.FillPath(sh, p);
                PaintItem(g, store.Items[reorderIdx], fr, reorderIdx, true);
            }

            // スクロールバー（オーバーレイ）
            if (!rcThumb.IsEmpty)
            {
                bool hv = hover == Hit.Thumb || press == Hit.Thumb;
                int w = hv ? D(6) : D(4);
                var tr = new Rectangle(rcThumb.Right - D(3) - w, rcThumb.Y, w, rcThumb.Height);
                Theme.Fill(g, tr, w / 2f, hv ? Theme.ScrollHover : Theme.Scroll);
            }

            // ドラッグ受け入れ中
            if (dragActive)
            {
                var r = Rectangle.Inflate(rcView, -D(4), -D(4));
                Theme.Stroke(g, r, D(8), Theme.Foreground);
            }
            g.ResetClip();
        }

        void PaintItem(Graphics g, PinItem it, Rectangle r, int i, bool lifted)
        {
            bool hv = lifted || (!reordering && IsCardHit(hover) && hoverIdx == i);
            bool pr = !lifted && hv && press == Hit.Item && pressIdx == i;
            bool editing = editIdx == i;
            Color bg = pr ? Theme.Input : hv ? Theme.Muted : Theme.Card;
            Theme.Fill(g, r, D(8), bg);
            Theme.Stroke(g, r, D(8), lifted ? Theme.Ring : pr ? Theme.Input : Theme.Border);
            if (!lifted && focusVisible && sel == i && ActiveForm == this)
                Theme.Stroke(g, Rectangle.Inflate(r, D(2), D(2)), D(10), Theme.Ring);

            // 並べ替えグリップ（ホバー時のみ。2×3 の点）
            if (hv)
            {
                bool gh = lifted || (hover == Hit.Grip && hoverIdx == i);
                Color gc = gh ? Theme.Foreground : Theme.Disabled;
                int dot = Math.Max(2, D(2)), gapX = D(4), gapY = D(4);
                int gx = r.X + D(5) + (D(GripW) - D(5) - (dot * 2 + gapX)) / 2;
                int gy = r.Y + (r.Height - (dot * 3 + gapY * 2)) / 2;
                using (var b = new SolidBrush(gc))
                    for (int cxi = 0; cxi < 2; cxi++)
                        for (int cyi = 0; cyi < 3; cyi++)
                            g.FillEllipse(b, gx + cxi * (dot + gapX), gy + cyi * (dot + gapY), dot, dot);
            }

            // アイコンタイル
            int ts = D(32);
            var tile = new Rectangle(r.X + D(GripW + 2), r.Y + (r.Height - ts) / 2, ts, ts);
            Theme.Fill(g, tile, D(6), hv ? Theme.Input : Theme.Muted);
            if (it.Missing)
                T(g, Glyph.Warning, F.Icon, tile, Theme.Danger, Theme.TextCenter);
            else
            {
                var bmp = GetIcon(it);
                int ip = D(20);
                if (bmp != null)
                    g.DrawImage(bmp, new Rectangle(tile.X + (ts - ip) / 2, tile.Y + (ts - ip) / 2, ip, ip));
                else
                    T(g, Directory.Exists(it.Path) ? Glyph.Folder : Glyph.Page, F.Icon, tile,
                        Theme.MutedForeground, Theme.TextCenter);
            }

            // テキスト（1行目: 表示名 / 2行目: 親パス）。ホバー中は × の分だけ詰める
            int tx = tile.Right + D(10);
            int right = hv && !lifted ? DelRect(r).X - D(4) : r.Right - D(12);
            int tw = right - tx;
            int nh = F.Name.Height, ph = F.Path.Height, gap = D(1);
            int top = r.Y + (r.Height - nh - gap - ph) / 2;
            if (editing)
            {
                var er = Rectangle.Inflate(new Rectangle(tx, top, NameRect(i).Width, nh), D(4), D(2));
                Theme.Fill(g, er, D(4), Theme.Background);
                Theme.Stroke(g, er, D(4), Theme.Ring);
            }
            else
                T(g, it.Name, F.Name, new Rectangle(tx, top, tw, nh),
                    it.Missing ? Theme.MutedForeground : Theme.Foreground, Theme.TextLeft);
            string sub = it.Missing ? L.F(K.MissingSub, it.Parent) : it.Parent;
            T(g, sub, F.Path, new Rectangle(tx, top + nh + gap, tw, ph),
                it.Missing ? Theme.Danger : Theme.MutedForeground, Theme.TextLeft);

            // 存在しない項目はカード全体を薄く
            if (it.Missing && !editing)
                using (var p = Theme.Round(r, D(8)))
                using (var b = new SolidBrush(Color.FromArgb(105, Theme.Background)))
                    g.FillPath(b, p);

            // 個別削除 ×（ホバー時のみ）
            if (hv && !lifted)
            {
                var dr = DelRect(r);
                bool dh = hover == Hit.ItemDel && hoverIdx == i;
                if (dh) Theme.Fill(g, dr, D(6), Theme.DangerBg);
                T(g, Glyph.Cancel, F.IconSmall, dr, dh ? Theme.Danger : Theme.MutedForeground, Theme.TextCenter);
            }
        }

        Bitmap GetIcon(PinItem it)
        {
            Bitmap b;
            if (icons.TryGetValue(it.Path, out b)) return b;
            b = Native.ShellIcon(it.Path, D(20));
            icons[it.Path] = b;
            return b;
        }

        void PaintEmpty(Graphics g)
        {
            var r = Rectangle.Inflate(rcView, -D(Pad), -D(Pad));
            if (r.Width <= 0 || r.Height <= 0) return;
            if (dragActive)
            {
                Theme.Fill(g, r, D(8), Theme.Card);
                Theme.Stroke(g, r, D(8), Theme.Foreground);
            }
            else Theme.Stroke(g, r, D(8), Theme.Input, new[] { 4f, 3f });

            int cs = D(40);
            int nh = F.Name.Height, sh = F.Path.Height;
            int total = cs + D(14) + nh + D(4) + sh;
            int y = r.Y + (r.Height - total) / 2;
            var circle = new Rectangle(r.X + (r.Width - cs) / 2, y, cs, cs);
            Theme.Fill(g, circle, cs / 2f, dragActive ? Theme.Foreground : Theme.Card);
            if (!dragActive) Theme.Stroke(g, circle, cs / 2f, Theme.Border);
            T(g, Glyph.Add, F.Icon, circle, dragActive ? Theme.Background : Theme.MutedForeground, Theme.TextCenter);

            y = circle.Bottom + D(14);
            var tr = new Rectangle(r.X + D(8), y, r.Width - D(16), nh);
            T(g, L.T(dragActive ? K.ReleaseToAdd : K.DropHere), F.Name, tr, Theme.Foreground,
                Theme.TextCenter | TextFormatFlags.EndEllipsis);
            var sr = new Rectangle(r.X + D(8), y + nh + D(4), r.Width - D(16), sh);
            T(g, L.T(K.EmptySub), F.Path, sr, Theme.MutedForeground,
                Theme.TextCenter | TextFormatFlags.EndEllipsis);
        }

        void PaintFooter(Graphics g)
        {
            using (var b = new SolidBrush(Theme.Border))
                g.FillRectangle(b, 0, rcFooter.Y, rcFooter.Width, 1);
            var r = new Rectangle(D(Pad), rcFooter.Y + 1, rcFooter.Width - D(Pad) * 2, rcFooter.Height - 1);
            rcUndo = Rectangle.Empty;

            if (toast != null)
            {
                int right = r.Right;
                if (toastUndo)
                {
                    int uw = TextW(L.T(K.Undo), F.UiStrong) + D(16), uh = D(22);
                    rcUndo = new Rectangle(r.Right - uw + D(6), r.Y + (r.Height - uh) / 2, uw, uh);
                    if (hover == Hit.Undo) Theme.Fill(g, rcUndo, D(6), Theme.Muted);
                    T(g, L.T(K.Undo), F.UiStrong, rcUndo, Theme.Foreground, Theme.TextCenter);
                    right = rcUndo.X - D(8);
                }
                Color c = toastErr ? Theme.Danger : Theme.Foreground;
                var gr = new Rectangle(r.X, r.Y, D(14), r.Height);
                T(g, toastErr ? Glyph.Warning : Glyph.Check, F.IconSmall, gr, c, Theme.TextCenter);
                T(g, toast, F.Small, new Rectangle(gr.Right + D(6), r.Y, right - gr.Right - D(6), r.Height),
                    toastErr ? Theme.Danger : Theme.Foreground, Theme.TextLeft);
                return;
            }

            string hint;
            if (dragActive) hint = L.T(K.ReleaseToAdd);
            else if (reordering) hint = L.T(K.HintReordering);
            else if (hover == Hit.Grip) hint = L.T(K.HintGrip);
            else if (hover == Hit.Item) hint = L.T(K.HintItem);
            else hint = store.Items.Count > 0 ? L.T(K.HintIdle) : "";
            bool strong = dragActive || reordering;
            T(g, hint, F.Small, r, strong ? Theme.Foreground : Theme.Disabled, Theme.TextLeft);
        }

        // ================= マウス =================

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (press == Hit.Thumb)
            {
                int track = rcView.Height - D(8) - rcThumb.Height;
                if (track > 0)
                {
                    scrollY = thumbStartScroll + (int)((long)(e.Y - thumbStartY) * maxScroll / track);
                    Invalidate();
                }
                return;
            }
            if ((press == Hit.Grip || press == Hit.Item) && (e.Button & MouseButtons.Left) != 0 && pressIdx >= 0)
            {
                var ds = SystemInformation.DragSize;
                bool moved = Math.Abs(e.X - pressPt.X) > Math.Max(ds.Width, D(4)) ||
                             Math.Abs(e.Y - pressPt.Y) > Math.Max(ds.Height, D(4));
                if (press == Hit.Grip)
                {
                    if (!reordering && moved) StartReorder();
                    if (reordering) { UpdateReorder(e.Y); return; }
                }
                else if (moved) { StartDragOut(pressIdx); return; }
            }
            UpdateHover(e.Location);
        }

        void UpdateHover(Point p)
        {
            int idx;
            var h = HitTest(p, out idx);
            if (h != hover || idx != hoverIdx)
            {
                bool footerHint = hover == Hit.Item || hover == Hit.Grip || h == Hit.Item || h == Hit.Grip;
                hover = h; hoverIdx = idx;
                Invalidate();
                tip.Hide();
                tipTimer.Stop();
                tipIdx = h == Hit.Item ? idx : -1;
                tipHit = h;
                if (tipIdx >= 0 || HeaderTip(h) != null) tipTimer.Start();
                if (footerHint) Invalidate(rcFooter);
            }
            Cursor = h == Hit.Grip ? Cursors.SizeNS
                   : h == Hit.Item || h == Hit.ItemDel || h == Hit.Pin || h == Hit.Clear || h == Hit.Undo ||
                     h == Hit.Collapse || h == Hit.Opacity ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (press == Hit.Thumb || reordering) return;
            hover = Hit.None; hoverIdx = -1;
            tipTimer.Stop(); tip.Hide();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            tipTimer.Stop(); tip.Hide();
            if (editIdx >= 0) EndEdit(true);
            if (e.Button != MouseButtons.Left) return;
            focusVisible = false;
            int idx;
            press = HitTest(e.Location, out idx);
            pressIdx = idx;
            pressPt = e.Location;
            pressIsDouble = e.Clicks >= 2;
            if (press == Hit.Thumb) { thumbStartY = e.Y; thumbStartScroll = scrollY; }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int idx;
            if (e.Button == MouseButtons.Left && reordering) { FinishReorder(); UpdateHover(e.Location); return; }
            var h = HitTest(e.Location, out idx);
            if (e.Button == MouseButtons.Left)
            {
                var p = press; int pi = pressIdx;
                bool dbl = pressIsDouble;
                press = Hit.None; pressIdx = -1;
                Invalidate();
                if (p != h || (IsCardHit(h) && pi != idx)) { UpdateHover(e.Location); return; }
                switch (h)
                {
                    case Hit.Collapse: ToggleCollapse(); break;
                    case Hit.Opacity: CycleOpacity(); break;
                    case Hit.Pin: ToggleTopMost(); break;
                    case Hit.Clear: ClearAll(); break;
                    case Hit.Undo: Undo(); break;
                    case Hit.ItemDel: RemoveItem(idx); break;
                    // ダブルクリックの 2 回目は無視（ファイルが二重に開かないように）
                    case Hit.Item: if (!dbl) OpenItem(idx); break;
                }
                UpdateHover(e.Location);
            }
            else if (e.Button == MouseButtons.Right)
            {
                if (IsCardHit(h)) { sel = idx; ShowMenu(idx, e.Location); }
                else if (h != Hit.Pin && h != Hit.Clear) ShowHeaderMenu(e.Location);   // ヘッダー・空き領域・フッター
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int idx;
            // ヘッダーの空き部分のダブルクリック = 折りたたみ／展開
            if (e.Button == MouseButtons.Left && HitTest(e.Location, out idx) == Hit.Header) ToggleCollapse();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (maxScroll <= 0 || collapsed) return;
            EndEdit(true);
            scrollY -= e.Delta * (D(ItemH) + D(Gap)) / 120;
            DoLayout();
            if (reordering) UpdateReorder(PointToClient(Cursor.Position).Y);
            else UpdateHover(PointToClient(Cursor.Position));
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
            PositionEditBox();
            Invalidate();
        }

        // ================= 並べ替え =================

        void StartReorder()
        {
            if (pressIdx < 0 || pressIdx >= store.Items.Count) return;
            reordering = true;
            reorderIdx = pressIdx;
            reorderOrig = new List<PinItem>(store.Items);
            grabOffset = pressPt.Y - ItemRect(pressIdx).Y;
            tip.Hide(); tipTimer.Stop();
            Cursor = Cursors.SizeNS;
            autoScroll.Start();
            Invalidate();
        }

        void UpdateReorder(int mouseY)
        {
            reorderMouseY = mouseY;
            int step = D(ItemH) + D(Gap);
            int top = mouseY - grabOffset;
            int target = (int)Math.Round((top + scrollY - rcView.Y - D(Pad)) / (double)step);
            target = Math.Max(0, Math.Min(store.Items.Count - 1, target));
            if (target != reorderIdx && store.Move(reorderIdx, target)) reorderIdx = target;
            Invalidate();
        }

        void AutoScrollTick(object sender, EventArgs e)
        {
            if (!reordering) { autoScroll.Stop(); return; }
            int y = PointToClient(Cursor.Position).Y, edge = D(28), dy = 0;
            if (y < rcView.Top + edge) dy = -Math.Max(D(2), (rcView.Top + edge - y) / 3);
            else if (y > rcView.Bottom - edge) dy = Math.Max(D(2), (y - (rcView.Bottom - edge)) / 3);
            if (dy == 0 || maxScroll <= 0) return;
            int before = scrollY;
            scrollY = Math.Max(0, Math.Min(maxScroll, scrollY + dy));
            if (scrollY != before) UpdateReorder(y);
        }

        void FinishReorder()
        {
            autoScroll.Stop();
            bool changed = false;
            if (reorderOrig != null)
                for (int i = 0; i < reorderOrig.Count && i < store.Items.Count; i++)
                    if (!ReferenceEquals(reorderOrig[i], store.Items[i])) { changed = true; break; }
            sel = reorderIdx;
            reordering = false; reorderIdx = -1; reorderOrig = null;
            press = Hit.None; pressIdx = -1;
            if (changed) Save();
            Invalidate();
        }

        void CancelReorder()
        {
            if (!reordering) return;
            autoScroll.Stop();
            if (reorderOrig != null) { store.Items.Clear(); store.Items.AddRange(reorderOrig); }
            reordering = false; reorderIdx = -1; reorderOrig = null;
            press = Hit.None; pressIdx = -1;
            Capture = false;
            Invalidate();
        }

        // ================= 外部アプリへのドラッグアウト =================

        void StartDragOut(int i)
        {
            press = Hit.None; pressIdx = -1;
            if (i < 0 || i >= store.Items.Count) return;
            var it = store.Items[i];
            if (!Store.DefaultExists(it.Path))
            {
                it.Missing = true;
                ShowToast(L.T(K.CantDragMissing), true, false, 3000);
                Invalidate();
                return;
            }
            if (it.Missing) it.Missing = false;
            tip.Hide(); tipTimer.Stop();
            Invalidate(); Update();
            var data = new DataObject();
            data.SetData(DataFormats.FileDrop, new[] { it.Path });
            draggingOut = true;
            try
            {
                // Move は許可しない（エクスプローラーへ落としても元ファイルが移動されないように）
                DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Link);
            }
            catch (Exception ex) { ShowToast(L.F(K.DragFailed, ex.Message), true, false, 3500); }
            finally { draggingOut = false; }
            UpdateHover(PointToClient(Cursor.Position));
            Invalidate();
        }

        // ================= ツールチップ =================

        /// <summary>ヘッダーのボタンの説明（ラベルが無いアイコンだけのボタン用）。</summary>
        string HeaderTip(Hit h)
        {
            switch (h)
            {
                case Hit.Opacity: return L.F(K.TipOpacity, cfg.Opacity);
                case Hit.Collapse: return L.T(collapsed ? K.TipExpand : K.TipCollapse);
                case Hit.Clear: return clearCompact ? L.T(K.TipClear) : null;
                case Hit.Pin: return pinCompact ? L.T(K.TipPin) : null;
            }
            return null;
        }

        void TipTick(object sender, EventArgs e)
        {
            tipTimer.Stop();
            if (hover == tipHit && hover != Hit.Item)
            {
                string ht = HeaderTip(hover);
                if (ht != null)
                {
                    var c0 = Cursor.Position;
                    tip.ShowAt(ht, F.For(F.Path, ht), S, new Point(c0.X + D(4), c0.Y + D(22)));
                }
                return;
            }
            if (hover != Hit.Item || hoverIdx != tipIdx || tipIdx < 0 || tipIdx >= store.Items.Count || reordering) return;
            var it = store.Items[tipIdx];
            string text = it.Path;
            if (it.Alias != null) text = it.OriginalName + "\n" + text;
            if (it.Missing) text = L.T(K.MissingTip) + "\n" + text;
            var c = Cursor.Position;
            tip.ShowAt(text, F.Path, S, new Point(c.X + D(4), c.Y + D(22)));
        }

        // ================= ドラッグ＆ドロップ（受け入れ） =================

        bool HasPaths(IDataObject d)
        {
            if (draggingOut) return false; // 自分から出したドラッグは受け付けない
            return d != null && (d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent(DataFormats.UnicodeText));
        }

        static DragDropEffects PickEffect(DragEventArgs e)
        {
            if ((e.AllowedEffect & DragDropEffects.Link) != 0) return DragDropEffects.Link;
            if ((e.AllowedEffect & DragDropEffects.Copy) != 0) return DragDropEffects.Copy;
            return DragDropEffects.None;
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (HasPaths(e.Data)) { e.Effect = PickEffect(e); dragActive = true; Invalidate(); }
            else e.Effect = DragDropEffects.None;
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            e.Effect = HasPaths(e.Data) ? PickEffect(e) : DragDropEffects.None;
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            dragActive = false;
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            dragActive = false;
            if (draggingOut) return;
            var raws = new List<string>();
            try
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) raws.AddRange(files);
                else raws.AddRange(Store.SplitText(e.Data.GetData(DataFormats.UnicodeText) as string));
            }
            catch (Exception ex) { ShowToast(L.F(K.DropReadFailed, ex.Message), true, false, 3500); return; }
            Activate();
            AddPaths(raws);
        }

        // ================= キーボード =================

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (editIdx >= 0 && editBox != null && editBox.Focused)
            {
                if (keyData == Keys.Enter) { EndEdit(true); return true; }
                if (keyData == Keys.Escape) { EndEdit(false); return true; }
                return base.ProcessCmdKey(ref msg, keyData);   // 編集中は TextBox に任せる
            }
            if (reordering)
            {
                if (keyData == Keys.Escape) CancelReorder();
                return true;
            }
            int n = store.Items.Count;
            switch (keyData)
            {
                case Keys.Control | Keys.V: PasteFromClipboard(); return true;
                case Keys.Control | Keys.Z: Undo(); return true;
                case Keys.Control | Keys.C: if (sel >= 0) CopyPath(sel); return true;
                case Keys.F2: if (sel >= 0 && sel < n) BeginEdit(sel); return true;
                case Keys.Delete: if (sel >= 0 && sel < n) RemoveItem(sel); return true;
                case Keys.Enter: if (sel >= 0 && sel < n) OpenItem(sel); return true;
                case Keys.Alt | Keys.Up:
                case Keys.Alt | Keys.Down:
                    if (sel >= 0 && sel < n)
                    {
                        focusVisible = true;
                        MoveItem(sel, sel + (keyData == (Keys.Alt | Keys.Up) ? -1 : 1));
                    }
                    return true;
                case Keys.Up:
                case Keys.Down:
                case Keys.Home:
                case Keys.End:
                    if (n == 0 || collapsed) return true;
                    if (keyData == Keys.Home) sel = 0;
                    else if (keyData == Keys.End) sel = n - 1;
                    else if (sel < 0 || !focusVisible) sel = Math.Max(0, sel);
                    else sel = Math.Max(0, Math.Min(n - 1, sel + (keyData == Keys.Up ? -1 : 1)));
                    focusVisible = true;
                    EnsureVisible(sel);
                    Invalidate();
                    return true;
                case Keys.Apps:
                case Keys.Shift | Keys.F10:
                    if (sel >= 0 && sel < n && !collapsed)
                    {
                        EnsureVisible(sel);
                        var r = ItemRect(sel);
                        ShowMenu(sel, new Point(r.X + D(24), r.Bottom - D(8)));
                    }
                    return true;
                case Keys.Escape:
                    focusVisible = false; sel = -1; Invalidate(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            tipTimer.Stop(); tip.Hide();
            Invalidate();
        }
    }
}
