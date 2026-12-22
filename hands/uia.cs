// Netie hands, the part that touches Windows. It decides nothing about who may do what: core.cs does.
// Original code on System.Windows.Automation, which ships in Windows. C# 5 only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace Netie.Hands
{
    static class Native
    {
        public delegate bool EnumProc(IntPtr h, IntPtr p);
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct Mouse { public int Dx, Dy, Data, Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] public struct Key { public short Vk, Scan; public int Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)] public struct Both { [FieldOffset(0)] public Mouse M; [FieldOffset(0)] public Key K; }
        [StructLayout(LayoutKind.Sequential)] public struct Input { public int Type; public Both U; }

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr p);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr p);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int how);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeoutW(IntPtr h, int m, IntPtr w, IntPtr l, int how, int ms, out IntPtr r);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeoutText(IntPtr h, int m, IntPtr w, string l, int how, int ms, out IntPtr r);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(int a, int b, bool on);
        [DllImport("kernel32.dll")] public static extern int GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, int how);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll", SetLastError = true)] public static extern int SendInput(int n, Input[] i, int size);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, int flags);
        [DllImport("user32.dll")] public static extern IntPtr OpenInputDesktop(int flags, bool inherit, int access);
        [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr d);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetUserObjectInformationW(IntPtr o, int what, StringBuilder s, int bytes, out int need);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int what, out int v, int size);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder s, ref int n);
        [DllImport("advapi32.dll")] public static extern bool OpenProcessToken(IntPtr p, int access, out IntPtr t);
        [DllImport("advapi32.dll")] public static extern bool GetTokenInformation(IntPtr t, int what, IntPtr buf, int size, out int need);
        [DllImport("advapi32.dll")] public static extern IntPtr GetSidSubAuthority(IntPtr sid, int n);
        [DllImport("advapi32.dll")] public static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
    }

    public sealed class UiaDesk : IDesk
    {
        readonly CacheRequest _inView, _all, _one;
        readonly int _mine;

        public UiaDesk()
        {
            // Real pixels for clicks and pictures, whatever the display scale is.
            try { if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) Native.SetProcessDPIAware(); }
            catch (EntryPointNotFoundException) { Native.SetProcessDPIAware(); }
            Condition controls = Automation.ControlViewCondition;
            // Password boxes are filtered out inside the app being read, so what they hold never reaches us.
            Condition open = new NotCondition(new PropertyCondition(AutomationElement.IsPasswordProperty, true));
            Condition inView = new PropertyCondition(AutomationElement.IsOffscreenProperty, false);
            _inView = Request(new AndCondition(controls, open, inView), TreeScope.Subtree);
            _all = Request(new AndCondition(controls, open), TreeScope.Subtree);
            _one = Request(null, TreeScope.Element);
            using (Process p = Process.GetCurrentProcess()) _mine = Level(p.Id);
        }

        static CacheRequest Request(Condition filter, TreeScope scope)
        {
            CacheRequest r = new CacheRequest();
            r.AutomationElementMode = AutomationElementMode.Full;
            r.TreeScope = scope;
            if (filter != null) r.TreeFilter = filter;
            foreach (AutomationProperty p in new AutomationProperty[] {
                AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.RuntimeIdProperty,
                AutomationElement.AutomationIdProperty, AutomationElement.IsEnabledProperty, AutomationElement.IsOffscreenProperty,
                AutomationElement.IsPasswordProperty, AutomationElement.HasKeyboardFocusProperty,
                ValuePattern.ValueProperty, ValuePattern.IsReadOnlyProperty, TogglePattern.ToggleStateProperty,
                ExpandCollapsePattern.ExpandCollapseStateProperty, SelectionItemPattern.IsSelectedProperty,
                ScrollPattern.VerticalScrollPercentProperty, AutomationElement.IsTextPatternAvailableProperty })
                r.Add(p);
            return r;
        }

        // ---- windows

        public string Blocked()
        {
            const string why = "the screen is locked or Windows is asking for permission; only the person can answer that";
            IntPtr d = Native.OpenInputDesktop(0, false, 1);
            if (d == IntPtr.Zero) return why;
            try
            {
                StringBuilder s = new StringBuilder(256);
                int need;
                bool ok = Native.GetUserObjectInformationW(d, 2, s, 512, out need);
                return ok && string.Equals(s.ToString(), "Default", StringComparison.OrdinalIgnoreCase) ? null : why;
            }
            finally { Native.CloseDesktop(d); }
        }

        static string ProcName(int pid)
        {
            IntPtr h = Native.OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                StringBuilder s = new StringBuilder(1024);
                int n = s.Capacity;
                return Native.QueryFullProcessImageNameW(h, 0, s, ref n) ? Path.GetFileNameWithoutExtension(s.ToString()) : "";
            }
            finally { Native.CloseHandle(h); }
        }

        /// <summary>Integrity level, or int.MaxValue when Windows will not say, which counts as above us.</summary>
        static int Level(int pid)
        {
            IntPtr h = Native.OpenProcess(0x1000, false, pid), t = IntPtr.Zero, buf = IntPtr.Zero;
            if (h == IntPtr.Zero) return int.MaxValue;
            try
            {
                if (!Native.OpenProcessToken(h, 8, out t)) return int.MaxValue;
                int need;
                Native.GetTokenInformation(t, 25, IntPtr.Zero, 0, out need);
                if (need <= 0) return int.MaxValue;
                buf = Marshal.AllocHGlobal(need);
                if (!Native.GetTokenInformation(t, 25, buf, need, out need)) return int.MaxValue;
                IntPtr sid = Marshal.ReadIntPtr(buf);
                int count = Marshal.ReadByte(Native.GetSidSubAuthorityCount(sid));
                return Marshal.ReadInt32(Native.GetSidSubAuthority(sid, count - 1));
            }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                if (t != IntPtr.Zero) Native.CloseHandle(t);
                Native.CloseHandle(h);
            }
        }

        public List<Win> Windows()
        {
            List<Win> all = new List<Win>();
            IntPtr front = Native.GetForegroundWindow();
            Dictionary<int, KeyValuePair<string, bool>> known = new Dictionary<int, KeyValuePair<string, bool>>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                int cloaked;
                if (!Native.IsWindowVisible(h)) return true;
                if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                StringBuilder title = new StringBuilder(512), cls = new StringBuilder(128);
                Native.GetWindowTextW(h, title, title.Capacity);
                if (title.Length == 0) return true;
                Native.GetClassNameW(h, cls, cls.Capacity);
                if (cls.ToString() == "Progman") return true; // the desktop itself
                int pid;
                Native.GetWindowThreadProcessId(h, out pid);
                int real = cls.ToString() == "ApplicationFrameWindow" ? Inner(h, pid) : pid;
                KeyValuePair<string, bool> about;
                if (!known.TryGetValue(real, out about))
                    known[real] = about = new KeyValuePair<string, bool>(ProcName(real), Level(real) > _mine);
                all.Add(new Win { Hwnd = h.ToInt64(), Pid = real, Title = title.ToString(), Proc = about.Key, Elevated = about.Value, Front = h == front });
                return true;
            }, IntPtr.Zero);
            return all;
        }

        /// <summary>Store apps sit in a frame that belongs to someone else. This finds the app inside.</summary>
        static int Inner(IntPtr frame, int pid)
        {
            int real = pid;
            Native.EnumChildWindows(frame, delegate(IntPtr c, IntPtr p)
            {
                StringBuilder cls = new StringBuilder(128);
                Native.GetClassNameW(c, cls, cls.Capacity);
                if (cls.ToString() != "Windows.UI.Core.CoreWindow") return true;
                int found;
                Native.GetWindowThreadProcessId(c, out found);
                real = found;
                return false;
            }, IntPtr.Zero);
            return real;
        }

        static readonly Dictionary<string, string> Files = new Dictionary<string, string> {
            { "notepad", "notepad.exe" }, { "calculator", "calc.exe" }, { "paint", "mspaint.exe" }, { "excel", "excel.exe" },
            { "word", "winword.exe" }, { "powerpoint", "powerpnt.exe" }, { "explorer", "explorer.exe" } };

        public void Start(string app)
        {
            ProcessStartInfo i = new ProcessStartInfo(Files[app]);
            i.UseShellExecute = true; // finds Office and the store apps by name, and passes nothing to them
            i.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            try { using (Process.Start(i)) { } }
            catch (System.ComponentModel.Win32Exception) { throw new HandsError(app + " is not installed"); }
        }

        // ---- controls

        static readonly Dictionary<string, string> Words = new Dictionary<string, string> {
            { "Button", "button" }, { "SplitButton", "button" }, { "Edit", "edit" }, { "Hyperlink", "link" }, { "CheckBox", "check" },
            { "RadioButton", "radio" }, { "ComboBox", "combo" }, { "MenuItem", "menu" }, { "ListItem", "item" }, { "TreeItem", "tree" },
            { "DataItem", "cell" }, { "TabItem", "tab" }, { "Document", "document" }, { "Slider", "slider" }, { "Spinner", "spinner" },
            { "Text", "text" }, { "Window", "dialog" }, { "TitleBar", "titlebar" } };

        static T Cached<T>(AutomationElement e, AutomationProperty p, T none)
        {
            object v = e.GetCachedPropertyValue(p, true);
            return v is T ? (T)v : none;
        }

        static Node Make(AutomationElement e, int depth)
        {
            Node n = new Node { Raw = e, Depth = depth };
            ControlType t = Cached<ControlType>(e, AutomationElement.ControlTypeProperty, null);
            string word = t == null ? "" : t.ProgrammaticName.Replace("ControlType.", ""), role;
            n.Role = Words.TryGetValue(word, out role) ? role : word.ToLowerInvariant();
            int[] id = Cached<int[]>(e, AutomationElement.RuntimeIdProperty, null);
            n.Id = id == null ? "" : string.Join(".", Array.ConvertAll<int, string>(id, Convert.ToString));
            n.Name = Cached(e, AutomationElement.NameProperty, "");
            n.Auto = Cached(e, AutomationElement.AutomationIdProperty, "");
            n.Password = Cached(e, AutomationElement.IsPasswordProperty, false);
            n.Disabled = !Cached(e, AutomationElement.IsEnabledProperty, true);
            n.Offscreen = Cached(e, AutomationElement.IsOffscreenProperty, false);
            n.Focus = Cached(e, AutomationElement.HasKeyboardFocusProperty, false);
            if (n.Password) return n;
            n.Value = Cached<string>(e, ValuePattern.ValueProperty, null);
            n.ReadOnly = Cached(e, ValuePattern.IsReadOnlyProperty, false);
            object v = e.GetCachedPropertyValue(TogglePattern.ToggleStateProperty, true);
            if (v is ToggleState) n.Toggle = (ToggleState)v == ToggleState.On ? 1 : (ToggleState)v == ToggleState.Off ? 0 : 2;
            v = e.GetCachedPropertyValue(ExpandCollapsePattern.ExpandCollapseStateProperty, true);
            if (v is ExpandCollapseState && (ExpandCollapseState)v != ExpandCollapseState.LeafNode)
                n.Expand = (ExpandCollapseState)v == ExpandCollapseState.Collapsed ? 0 : 1;
            v = e.GetCachedPropertyValue(SelectionItemPattern.IsSelectedProperty, true);
            if (v is bool) n.Selected = (bool)v ? 1 : 0;
            n.Scroll = Cached(e, ScrollPattern.VerticalScrollPercentProperty, -1.0);
            return n;
        }

        static string TextOf(AutomationElement e, int max)
        {
            object p;
            return e.TryGetCurrentPattern(TextPattern.Pattern, out p) ? ((TextPattern)p).DocumentRange.GetText(max) : null;
        }

        public List<Node> Look(Win w, bool offscreen, int max)
        {
            List<Node> all = new List<Node>();
            AutomationElement root;
            try { root = AutomationElement.FromHandle(new IntPtr(w.Hwnd)).GetUpdatedCache(offscreen ? _all : _inView); }
            catch (ElementNotAvailableException) { throw new HandsError("the window closed"); }
            int texts = 0;
            Walk(root, 1, max, all, ref texts);
            return all;
        }

        static void Walk(AutomationElement parent, int depth, int max, List<Node> all, ref int texts)
        {
            foreach (AutomationElement e in parent.CachedChildren)
            {
                if (all.Count >= max) return;
                Node n = Make(e, depth);
                if (n.Role == "titlebar") continue; // minimise, maximise and close are the person's
                if (n.Value == null && !n.Password && (n.Role == "document" || n.Role == "edit") && texts < 3)
                {
                    texts++; // an editor that only speaks TextPattern: worth one more call, for a few
                    try { n.Value = TextOf(e, 200); } catch (ElementNotAvailableException) { continue; }
                }
                all.Add(n);
                Walk(e, depth + 1, max, all, ref texts);
            }
        }

        public Node Read(Node n)
        {
            try
            {
                AutomationElement e = ((AutomationElement)n.Raw).GetUpdatedCache(_one);
                Node now = Make(e, n.Depth);
                if (now.Value == null && !now.Password && (now.Role == "document" || now.Role == "edit")) now.Value = TextOf(e, 100000);
                return now;
            }
            catch (ElementNotAvailableException) { return null; }
        }

        // ---- acting: the app's own patterns first, mouse and keys only when it offers none

        static T Pattern<T>(AutomationElement e, AutomationPattern p) where T : class
        {
            object o;
            return e.TryGetCurrentPattern(p, out o) ? o as T : null;
        }

        public string Act(Win w, Node n, string act, string text)
        {
            try { return n == null ? ActWindow(w, act, text) : ActOn(w, n, (AutomationElement)n.Raw, act, text); }
            catch (ElementNotAvailableException) { throw new HandsError("the control went away; look again"); }
            catch (ElementNotEnabledException) { throw new HandsError("the control is disabled"); }
        }

        string ActWindow(Win w, string act, string text)
        {
            if (act != "key") throw new HandsError("unknown act");
            SendKey(w, text);
            return "keys";
        }

        string ActOn(Win w, Node n, AutomationElement e, string act, string text)
        {
            switch (act)
            {
                case "press":
                    InvokePattern ip = Pattern<InvokePattern>(e, InvokePattern.Pattern);
                    if (ip != null) { Briefly(delegate { ip.Invoke(); }); return "invoke"; }
                    TogglePattern tp = Pattern<TogglePattern>(e, TogglePattern.Pattern);
                    if (tp != null) { Briefly(delegate { tp.Toggle(); }); return "toggle"; }
                    SelectionItemPattern sp = Pattern<SelectionItemPattern>(e, SelectionItemPattern.Pattern);
                    if (sp != null) { Briefly(delegate { sp.Select(); }); return "select"; }
                    ExpandCollapsePattern xp = Pattern<ExpandCollapsePattern>(e, ExpandCollapsePattern.Pattern);
                    if (xp != null) { Briefly(delegate { if (n.Expand == 1) xp.Collapse(); else xp.Expand(); }); return "expand"; }
                    Click(w, e);
                    return "mouse";
                case "type":
                case "add":
                    ValuePattern vp = Pattern<ValuePattern>(e, ValuePattern.Pattern);
                    // Adding by setting the whole value would flatten a formatted document, so only plain boxes do it.
                    if (vp != null && !vp.Current.IsReadOnly && (act == "type" || n.Role == "edit"))
                    {
                        vp.SetValue(act == "add" ? (n.Value ?? "") + text : text);
                        return "value";
                    }
                    if (PutText(e, act == "type", text)) return "edit";
                    Keyboard(w, n, e, act == "type", text);
                    return "keys";
                case "check":
                case "uncheck":
                    TogglePattern t2 = Pattern<TogglePattern>(e, TogglePattern.Pattern);
                    if (t2 == null) throw new HandsError("this control has no on and off");
                    ToggleState want = act == "check" ? ToggleState.On : ToggleState.Off;
                    for (int i = 0; i < 2 && t2.Current.ToggleState != want; i++) t2.Toggle(); // twice at most: some have a middle state
                    return "toggle";
                case "select":
                    SelectionItemPattern s2 = Pattern<SelectionItemPattern>(e, SelectionItemPattern.Pattern);
                    if (s2 == null) throw new HandsError("this control cannot be selected");
                    s2.Select();
                    return "select";
                case "open":
                case "close":
                    ExpandCollapsePattern x2 = Pattern<ExpandCollapsePattern>(e, ExpandCollapsePattern.Pattern);
                    if (x2 == null) throw new HandsError("this control does not open or close");
                    Briefly(delegate { if (act == "open") x2.Expand(); else x2.Collapse(); });
                    return "expand";
                case "scroll":
                    return Scroll(e, text);
                case "key":
                    Focus(w, e);
                    SendKey(w, text);
                    return "keys";
            }
            throw new HandsError("unknown act");
        }

        /// <summary>Some apps do not return from a press until the dialog it opened is closed. Do not wait for that.</summary>
        static void Briefly(ThreadStart f)
        {
            Exception bad = null;
            Thread t = new Thread(delegate() { try { f(); } catch (Exception e) { bad = e; } });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            if (t.Join(1500) && bad != null)
            {
                if (bad is ElementNotAvailableException) throw new HandsError("the control went away; look again");
                if (bad is ElementNotEnabledException) throw new HandsError("the control is disabled");
                throw new HandsError("the app refused (" + bad.GetType().Name + ")");
            }
        }

        static string Scroll(AutomationElement e, string text)
        {
            if (text == "show")
            {
                ScrollItemPattern i = Pattern<ScrollItemPattern>(e, ScrollItemPattern.Pattern);
                if (i == null) throw new HandsError("this control cannot be brought into view");
                i.ScrollIntoView();
                return "scroll";
            }
            for (int up = 0; up < 12 && e != null; up++, e = TreeWalker.ControlViewWalker.GetParent(e))
            {
                ScrollPattern s = Pattern<ScrollPattern>(e, ScrollPattern.Pattern);
                if (s == null || !s.Current.VerticallyScrollable) continue;
                s.ScrollVertical(text == "down" ? ScrollAmount.LargeIncrement : ScrollAmount.LargeDecrement);
                return "scroll";
            }
            throw new HandsError("nothing here scrolls");
        }

        public void Front(Win w) { BringFront(w); }

        static void BringFront(Win w)
        {
            IntPtr h = new IntPtr(w.Hwnd);
            if (Native.IsIconic(h)) Native.ShowWindow(h, 9);
            if (Native.GetForegroundWindow() == h) return;
            Native.SetForegroundWindow(h);
            if (Native.GetForegroundWindow() != h)
            {
                // Windows lets the app that has the keyboard hand it over, so join it for a moment.
                int pid, theirs = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid), ours = Native.GetCurrentThreadId();
                if (theirs != 0 && Native.AttachThreadInput(ours, theirs, true))
                {
                    try { Native.BringWindowToTop(h); Native.SetForegroundWindow(h); }
                    finally { Native.AttachThreadInput(ours, theirs, false); }
                }
            }
            if (!Wait(delegate { return Native.GetForegroundWindow() == h; }, 300))
            {
                try { AutomationElement.FromHandle(h).SetFocus(); } catch (InvalidOperationException) { }
                if (!Wait(delegate { return Native.GetForegroundWindow() == h; }, 400))
                    throw new HandsError("Windows did not let this window come to the front; the person should click it once");
            }
        }

        static bool Wait(Func<bool> ok, int ms)
        {
            Stopwatch t = Stopwatch.StartNew();
            while (!ok()) { if (t.ElapsedMilliseconds > ms) return false; Thread.Sleep(15); }
            return true;
        }

        static bool Inside(AutomationElement child, AutomationElement e)
        {
            for (int i = 0; i < 12 && child != null; i++, child = TreeWalker.ControlViewWalker.GetParent(child))
                if (Automation.Compare(child, e)) return true;
            return false;
        }

        /// <summary>The keyboard must be in this window and not in a password box.</summary>
        static AutomationElement SafeFocus(Win w)
        {
            if (Native.GetForegroundWindow() != new IntPtr(w.Hwnd)) throw new HandsError("another window came to the front");
            AutomationElement f = AutomationElement.FocusedElement;
            if (f == null) throw new HandsError("nothing has the keyboard");
            if (f.Current.IsPassword || Rules.IsSecret(f.Current.Name)) throw new HandsError("the keyboard is in a password or code box; only the person types there");
            return f;
        }

        static void Focus(Win w, AutomationElement e)
        {
            BringFront(w);
            e.SetFocus();
            if (!Wait(delegate { return Inside(SafeFocus(w), e); }, 500)) throw new HandsError("the control did not take the keyboard");
        }

        /// <summary>
        /// A standard Windows box takes text by message, to that box and no other, wherever the keyboard is (EM_SETSEL,
        /// EM_REPLACESEL; the person can undo it). Found better than keys on a real laptop, 2026-12-22.
        /// </summary>
        static bool PutText(AutomationElement e, bool replace, string text)
        {
            IntPtr h = new IntPtr(e.Current.NativeWindowHandle), r;
            if (h == IntPtr.Zero) return false;
            StringBuilder cls = new StringBuilder(64);
            Native.GetClassNameW(h, cls, cls.Capacity);
            string c = cls.ToString().ToLowerInvariant();
            if (c != "edit" && !c.StartsWith("richedit", StringComparison.Ordinal)) return false;
            IntPtr from = IntPtr.Zero;
            if (!replace && Native.SendMessageTimeoutW(h, 0x000E, IntPtr.Zero, IntPtr.Zero, 2, 2000, out from) == IntPtr.Zero) return false;
            if (Native.SendMessageTimeoutW(h, 0x00B1, from, replace ? new IntPtr(-1) : from, 2, 2000, out r) == IntPtr.Zero) return false;
            string lines = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            if (Native.SendMessageTimeoutText(h, 0x00C2, new IntPtr(1), lines, 2, 3000, out r) == IntPtr.Zero)
                throw new HandsError("the box did not answer; look before trying again"); // it may still arrive, so no second try by keys
            return true;
        }

        static void Keyboard(Win w, Node n, AutomationElement e, bool replace, string text)
        {
            TextPattern tp = Pattern<TextPattern>(e, TextPattern.Pattern);
            if (tp == null && n.Role != "edit" && n.Role != "document") throw new HandsError("this control does not take text");
            text = text.Replace("\r\n", "\n");
            // Enter sends the message in a chat box, so new lines are only typed into a document on this computer.
            if (text.IndexOf('\n') >= 0 && (n.Role != "document" || Rules.IsBrowser(w.Proc)))
                throw new HandsError("this box takes one line at a time");
            if (text.Length > 1500) throw new HandsError("this box only takes keys, and that is too much to type; send up to 1500 characters");
            Focus(w, e);
            if (tp != null)
            {
                if (replace) tp.DocumentRange.Select();
                else
                {
                    System.Windows.Automation.Text.TextPatternRange end = tp.DocumentRange.Clone();
                    end.MoveEndpointByRange(System.Windows.Automation.Text.TextPatternRangeEndpoint.Start, tp.DocumentRange, System.Windows.Automation.Text.TextPatternRangeEndpoint.End);
                    end.Select();
                }
            }
            else SendKey(w, replace ? "ctrl+a" : "ctrl+end");
            if (text.Length == 0) { SendKey(w, "delete"); return; }
            for (int i = 0; i < text.Length; i++)
            {
                if (i % 20 == 0) SafeFocus(w); // where in the window, every few words; which window, for every letter
                if (Native.GetForegroundWindow() != new IntPtr(w.Hwnd)) throw new HandsError("another window came to the front after " + i + " letters, so typing stopped");
                char c = text[i];
                int vk = c == '\n' ? 0x0D : c == '\t' ? 0x09 : 0;
                Send(new List<Native.Input> { vk != 0 ? Press(vk, 0) : Letter(c, 4), vk != 0 ? Press(vk, 2) : Letter(c, 6) });
                // One letter at a time: sent back to back, Windows 11 Notepad turned the later ones into copies of the last
                // (seen on a real laptop, 2026-12-22). core.cs reads the box back whatever happens here.
                Thread.Sleep(10);
            }
        }

        static Native.Input Press(int vk, int flags)
        {
            Native.Input i = new Native.Input();
            i.Type = 1;
            i.U.K.Vk = (short)vk;
            i.U.K.Flags = flags | (vk >= 0x21 && vk <= 0x2E ? 1 : 0); // arrows, home, end, delete are extended keys
            return i;
        }

        static Native.Input Letter(char c, int flags)
        {
            Native.Input i = new Native.Input();
            i.Type = 1;
            i.U.K.Scan = unchecked((short)c);
            i.U.K.Flags = flags;
            return i;
        }

        static void Send(List<Native.Input> keys)
        {
            if (Native.SendInput(keys.Count, keys.ToArray(), Marshal.SizeOf(typeof(Native.Input))) != keys.Count)
                throw new HandsError("Windows did not accept the keys");
        }

        static readonly Dictionary<string, int> Vk = new Dictionary<string, int> {
            { "enter", 0x0D }, { "tab", 0x09 }, { "space", 0x20 }, { "backspace", 0x08 }, { "delete", 0x2E },
            { "home", 0x24 }, { "end", 0x23 }, { "pageup", 0x21 }, { "pagedown", 0x22 }, { "up", 0x26 }, { "down", 0x28 },
            { "left", 0x25 }, { "right", 0x27 }, { "f2", 0x71 }, { "f5", 0x74 } };

        static void SendKey(Win w, string text)
        {
            string k = text.ToLowerInvariant();
            if (!Rules.KeyAllowed(k)) throw new HandsError("that key is left to the person");
            SafeFocus(w);
            int hold = 0;
            if (k.StartsWith("ctrl+", StringComparison.Ordinal)) { hold = 0x11; k = k.Substring(5); }
            else if (k.StartsWith("shift+", StringComparison.Ordinal)) { hold = 0x10; k = k.Substring(6); }
            int vk;
            if (!Vk.TryGetValue(k, out vk)) vk = char.ToUpperInvariant(k[0]);
            List<Native.Input> keys = new List<Native.Input>();
            if (hold != 0) keys.Add(Press(hold, 0));
            keys.Add(Press(vk, 0));
            keys.Add(Press(vk, 2));
            if (hold != 0) keys.Add(Press(hold, 2));
            Send(keys);
        }

        static IntPtr Owner(AutomationElement e)
        {
            for (int i = 0; i < 40 && e != null; i++, e = TreeWalker.ControlViewWalker.GetParent(e))
                if (e.Current.NativeWindowHandle != 0) return Native.GetAncestor(new IntPtr(e.Current.NativeWindowHandle), 2);
            return IntPtr.Zero;
        }

        static void Click(Win w, AutomationElement e)
        {
            BringFront(w);
            System.Windows.Point p;
            if (!e.TryGetClickablePoint(out p))
            {
                System.Windows.Rect r = e.Current.BoundingRectangle;
                if (r.IsEmpty || r.Width < 1 || r.Height < 1) throw new HandsError("the control has no place on the screen");
                p = new System.Windows.Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            }
            Native.Point at = new Native.Point { X = (int)p.X, Y = (int)p.Y };
            // The window that would get the click must be this one, and in it the control under the point must be this one.
            // A see-through overlay (a screen dimmer) lets clicks pass and may answer the second question, so it is ignored.
            const string covered = "something else is on top of the control";
            if (Native.GetAncestor(Native.WindowFromPoint(at), 2) != new IntPtr(w.Hwnd)) throw new HandsError(covered);
            AutomationElement under = AutomationElement.FromPoint(p);
            if (!Inside(under, e) && Owner(under) == new IntPtr(w.Hwnd)) throw new HandsError(covered);
            Native.Point was;
            bool back = Native.GetCursorPos(out was);
            Native.SetCursorPos(at.X, at.Y);
            Native.Input down = new Native.Input(), up = new Native.Input();
            down.U.M.Flags = 2;
            up.U.M.Flags = 4;
            Send(new List<Native.Input> { down, up });
            Thread.Sleep(30);
            if (back) Native.SetCursorPos(was.X, was.Y);
        }

        public string Picture(Win w)
        {
            Native.Rect r;
            IntPtr h = new IntPtr(w.Hwnd);
            if (Native.IsIconic(h) || !Native.GetWindowRect(h, out r) || r.R - r.L < 2 || r.B - r.T < 2) throw new HandsError("the window is minimised");
            using (Bitmap full = new Bitmap(r.R - r.L, r.B - r.T))
            {
                using (Graphics g = Graphics.FromImage(full))
                {
                    IntPtr dc = g.GetHdc();
                    bool ok;
                    try { ok = Native.PrintWindow(h, dc, 2); } finally { g.ReleaseHdc(dc); }
                    if (!ok) throw new HandsError("this window cannot be drawn");
                }
                double k = Math.Min(1.0, 1000.0 / Math.Max(full.Width, full.Height));
                using (Bitmap small = new Bitmap(full, Math.Max(1, (int)(full.Width * k)), Math.Max(1, (int)(full.Height * k))))
                using (MemoryStream m = new MemoryStream())
                {
                    small.Save(m, ImageFormat.Png);
                    return Convert.ToBase64String(m.ToArray());
                }
            }
        }
    }
}
