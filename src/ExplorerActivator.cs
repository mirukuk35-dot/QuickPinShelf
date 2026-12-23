using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace QuickPinShelf
{
    // 既に開いているエクスプローラーのウィンドウ/タブを探して前面化する。
    //  - Shell.Application.Windows() (IShellWindows) で全タブを列挙し、パスを正規化して比較
    //  - 各タブの IShellBrowser.GetWindow で ShellTabWindowClass の HWND を得る
    //  - 対象タブが非アクティブなら UI Automation で TabItem を選択し、実際に切り替わったかを z 順で確認
    static class ExplorerActivator
    {
        public enum Result { NotFound, Activated, ActivatedTabNotSwitched }

        public sealed class TabInfo
        {
            public IntPtr TopHwnd;   // CabinetWClass
            public IntPtr TabHwnd;   // ShellTabWindowClass（取得できなければ Zero）
            public string Path;
            public string Title;
        }

        // ---- パス正規化 ----
        public static string Normalize(string p)
        {
            if (string.IsNullOrEmpty(p)) return null;
            p = p.Trim().Replace('/', '\\');
            if (p.StartsWith("::") || p.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return null;
            try { p = System.IO.Path.GetFullPath(p); } catch { }
            p = p.TrimEnd('\\');
            if (p.Length == 0) return null;
            return p.ToUpperInvariant();
        }

        static string PathFromUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            try
            {
                Uri u;
                if (Uri.TryCreate(url, UriKind.Absolute, out u) && u.IsFile) return u.LocalPath;
            }
            catch { }
            return null;
        }

        // ---- COM 遅延バインドの小道具 ----
        static object Get(object o, string name)
        {
            return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null);
        }
        static object Call(object o, string name, params object[] args)
        {
            return o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, args);
        }
        static void Release(object o)
        {
            if (o != null && Marshal.IsComObject(o)) { try { Marshal.ReleaseComObject(o); } catch { } }
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider
        {
            [PreserveSig] int QueryService(ref Guid service, ref Guid riid, out IntPtr ppv);
        }

        // IShellBrowser は IOleWindow を継承：先頭メソッドが GetWindow
        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowser
        {
            [PreserveSig] int GetWindow(out IntPtr hwnd);
        }

        static readonly Guid SID_STopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        static readonly Guid IID_IShellBrowser = new Guid("000214E2-0000-0000-C000-000000000046");

        static IntPtr GetTabHwnd(object browser)
        {
            var sp = browser as IServiceProvider;
            if (sp == null) return IntPtr.Zero;
            Guid sid = SID_STopLevelBrowser, iid = IID_IShellBrowser;
            IntPtr p;
            if (sp.QueryService(ref sid, ref iid, out p) != 0 || p == IntPtr.Zero) return IntPtr.Zero;
            try
            {
                var sb = (IShellBrowser)Marshal.GetObjectForIUnknown(p);
                IntPtr h;
                int hr = sb.GetWindow(out h);
                Release(sb);
                return hr == 0 ? h : IntPtr.Zero;
            }
            finally { Marshal.Release(p); }
        }

        // ---- 列挙 ----
        public static List<TabInfo> Enumerate()
        {
            var list = new List<TabInfo>();
            Type t = Type.GetTypeFromProgID("Shell.Application");
            if (t == null) return list;
            object shell = null, wins = null;
            try
            {
                shell = Activator.CreateInstance(t);
                wins = Call(shell, "Windows");
                int n = (int)Get(wins, "Count");
                for (int i = 0; i < n; i++)
                {
                    object w = null;
                    try
                    {
                        w = Call(wins, "Item", i);
                        if (w == null) continue;
                        string full = null;
                        try { full = Get(w, "FullName") as string; } catch { }
                        if (full != null && !System.IO.Path.GetFileName(full).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) continue;

                        var ti = new TabInfo();
                        try { ti.TopHwnd = new IntPtr(Convert.ToInt64(Get(w, "HWND"))); } catch { }
                        try { ti.Title = Get(w, "LocationName") as string; } catch { }
                        // Folder.Self.Path が最も正確（URL エンコードや特殊文字の影響を受けない）
                        object doc = null, folder = null, self = null;
                        try
                        {
                            doc = Get(w, "Document");
                            folder = doc != null ? Get(doc, "Folder") : null;
                            self = folder != null ? Get(folder, "Self") : null;
                            if (self != null) ti.Path = Get(self, "Path") as string;
                        }
                        catch { }
                        finally { Release(self); Release(folder); Release(doc); }
                        if (string.IsNullOrEmpty(ti.Path) || ti.Path.StartsWith("::"))
                        {
                            string url = null;
                            try { url = Get(w, "LocationURL") as string; } catch { }
                            string p = PathFromUrl(url);
                            if (p != null) ti.Path = p;
                        }
                        try { ti.TabHwnd = GetTabHwnd(w); } catch { }
                        if (ti.TopHwnd != IntPtr.Zero) list.Add(ti);
                    }
                    catch { }
                    finally { Release(w); }
                }
            }
            catch { }
            finally { Release(wins); Release(shell); }
            return list;
        }

        // ---- Win32 ----
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
        const int SW_RESTORE = 9, SW_SHOW = 5;

        static string WindowText(IntPtr h)
        {
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        // Win11 のタブ化エクスプローラーでは非アクティブなタブも WS_VISIBLE のまま残る。
        // アクティブなタブは ShellTabWindowClass 兄弟の z 順先頭（FindWindowEx で最初に返るもの）。
        public static bool IsTabActive(TabInfo t)
        {
            if (t.TabHwnd == IntPtr.Zero) return true;
            IntPtr first = FindWindowEx(t.TopHwnd, IntPtr.Zero, "ShellTabWindowClass", null);
            return first == IntPtr.Zero || first == t.TabHwnd;
        }

        [System.Diagnostics.Conditional("QPS_TRACE")]
        static void Trace(string s)
        {
            try { File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qps-trace.log"), DateTime.Now.ToString("HH:mm:ss.fff ") + s + Environment.NewLine); } catch { }
        }

        static bool BringToFront(IntPtr top)
        {
            if (IsIconic(top)) ShowWindow(top, SW_RESTORE);
            else if (!IsWindowVisible(top)) ShowWindow(top, SW_SHOW);
            if (SetForegroundWindow(top)) return true;
            // 前面化が拒否された場合のフォールバック
            uint pid;
            uint fg = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            uint me = GetCurrentThreadId();
            if (fg != 0 && fg != me) AttachThreadInput(me, fg, true);
            BringWindowToTop(top);
            bool ok = SetForegroundWindow(top);
            if (fg != 0 && fg != me) AttachThreadInput(me, fg, false);
            Trace("fallback fg ok=" + ok);
            return ok;
        }

        // ---- タブ切替（UI Automation） ----
        static bool SwitchTab(TabInfo target)
        {
            if (target.TabHwnd == IntPtr.Zero) return false;
            if (IsTabActive(target)) return true;
            AutomationElement root;
            try { root = AutomationElement.FromHandle(target.TopHwnd); }
            catch { return false; }
            if (root == null) return false;
            AutomationElementCollection items;
            try { items = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)); }
            catch { return false; }

            // タブ名の候補（タブ HWND のウィンドウテキスト / LocationName / フォルダ名）
            var names = new List<string>();
            string wt = WindowText(target.TabHwnd);
            if (!string.IsNullOrEmpty(wt)) names.Add(wt);
            if (!string.IsNullOrEmpty(target.Title) && !names.Contains(target.Title)) names.Add(target.Title);

            // 名前が一致するタブを順に選択し、対象タブがアクティブになったかで判定（同名タブがあっても誤らない）。一致なしの時のみ全タブを試す
            var ordered = new List<AutomationElement>();
            var rest = new List<AutomationElement>();
            foreach (AutomationElement e in items)
            {
                string nm = null;
                try { nm = e.Current.Name; } catch { }
                bool match = false;
                if (nm != null) foreach (var c in names) if (nm.Equals(c, StringComparison.OrdinalIgnoreCase) || nm.StartsWith(c + " ", StringComparison.OrdinalIgnoreCase)) { match = true; break; }
                (match ? ordered : rest).Add(e);
            }
            if (ordered.Count == 0) ordered.AddRange(rest);

            foreach (var e in ordered)
            {
                try
                {
                    object pat;
                    if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pat)) ((SelectionItemPattern)pat).Select();
                    else if (e.TryGetCurrentPattern(InvokePattern.Pattern, out pat)) ((InvokePattern)pat).Invoke();
                    else continue;
                }
                catch { continue; }
                for (int k = 0; k < 20; k++)
                {
                    if (IsTabActive(target)) return true;
                    Thread.Sleep(15);
                }
            }
            return IsTabActive(target);
        }

        // 対象タブ（ShellTabWindowClass で特定）の表示中フォルダで、項目を選択状態にする
        static bool SelectInTab(TabInfo target, string itemName)
        {
            if (target.TabHwnd == IntPtr.Zero || string.IsNullOrEmpty(itemName)) return false;
            Type t = Type.GetTypeFromProgID("Shell.Application");
            if (t == null) return false;
            object shell = null, wins = null;
            try
            {
                shell = Activator.CreateInstance(t);
                wins = Call(shell, "Windows");
                int n = (int)Get(wins, "Count");
                for (int i = 0; i < n; i++)
                {
                    object w = null, doc = null, folder = null, item = null;
                    try
                    {
                        w = Call(wins, "Item", i);
                        if (w == null || GetTabHwnd(w) != target.TabHwnd) continue;
                        doc = Get(w, "Document");
                        folder = Get(doc, "Folder");
                        item = Call(folder, "ParseName", itemName);
                        if (item == null) return false;
                        // SVSI_SELECT | SVSI_DESELECTOTHERS | SVSI_ENSUREVISIBLE | SVSI_FOCUSED
                        Call(doc, "SelectItem", item, 1 | 4 | 8 | 16);
                        return true;
                    }
                    catch { }
                    finally { Release(item); Release(folder); Release(doc); Release(w); }
                }
            }
            catch { }
            finally { Release(wins); Release(shell); }
            return false;
        }

        // 既存のウィンドウ/タブがあれば前面化して true 相当を返す。見つからなければ NotFound
        public static Result TryActivate(string folder)
        {
            return TryActivate(folder, null);
        }

        // selectName を指定すると、切替後のタブでその項目を選択する（「親フォルダを開く」用）
        public static Result TryActivate(string folder, string selectName)
        {
            var swTrace = System.Diagnostics.Stopwatch.StartNew();
            string key = Normalize(folder);
            if (key == null) return Result.NotFound;
            var tabs = Enumerate();
            TabInfo hit = null;
            foreach (var t in tabs)
            {
                if (Normalize(t.Path) != key || !IsWindow(t.TopHwnd)) continue;
                if (hit == null) hit = t;
                // 既にアクティブなタブがあればそれを優先（タブ切替不要）
                if (IsTabActive(t)) { hit = t; break; }
            }
            if (hit == null) { Trace("notfound " + folder); return Result.NotFound; }
            bool switched = true;
            bool fg1 = BringToFront(hit.TopHwnd);
            bool wasActive = IsTabActive(hit);
            if (!wasActive)
            {
                try { switched = SwitchTab(hit); } catch (Exception ex) { Trace("switch ex " + ex.Message); switched = false; }
                BringToFront(hit.TopHwnd);
            }
            if (switched && selectName != null)
            {
                bool selOk = false;
                try { selOk = SelectInTab(hit, selectName); } catch { }
                Trace("select " + selectName + " ok=" + selOk);
            }
            Trace(string.Format("hit {0} fg1={1} wasActive={2} switched={3} fgNow={4} ms={5}", folder, fg1, wasActive, switched, GetForegroundWindow() == hit.TopHwnd, swTrace.ElapsedMilliseconds));
            return switched ? Result.Activated : Result.ActivatedTabNotSwitched;
        }
    }
}
