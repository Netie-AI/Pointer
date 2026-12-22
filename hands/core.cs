// Netie hands, the part that decides. No Windows calls here, so it runs under any .NET with a fake desk.
//
// Original code. Ideas read first and credited: Microsoft Hybrid Computer Use (compact control tree, short
// refs bound to one window, batches, a diff after acting) and vercel-labs/agent-desktop, Apache-2.0 (stale
// refs are refused, act without moving the mouse where the app allows it). No code was copied from either.
//
// C# 5 only: Windows PowerShell 5.1 compiles this with the compiler that ships in Windows.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Netie.Hands
{
    /// <summary>A refusal or a miss, in words the helper and the person can both read.</summary>
    public sealed class HandsError : Exception
    {
        public HandsError(string why) : base(why) { }
    }

    public sealed class Win
    {
        public long Hwnd;
        public int Pid;
        public string Title = "";
        public string Proc = "";
        public bool Front;
        public bool Elevated;
    }

    public sealed class Node
    {
        public string Id = "";      // UI Automation runtime id
        public string Role = "";    // short word: button, edit, check ...
        public string Name = "";
        public string Auto = "";    // automation id
        public string Value;        // null when the control has none
        public bool Password;
        public bool Disabled;
        public bool Offscreen;
        public bool Focus;
        public bool ReadOnly;
        public int Toggle = -1;     // 0 off, 1 on, 2 mixed
        public int Expand = -1;     // 0 closed, 1 open
        public int Selected = -1;   // 0 no, 1 yes
        public double Scroll = -1;  // percent down
        public int Depth;
        public object Raw;
    }

    /// <summary>What the rules need from a computer. uia.cs is the real one, the tests bring a fake.</summary>
    public interface IDesk
    {
        string Blocked();                                   // why nothing may be touched now, or null
        List<Win> Windows();
        List<Node> Look(Win w, bool offscreen, int max);    // window's controls in reading order
        Node Read(Node n);                                  // the same control now, or null when it is gone
        string Act(Win w, Node n, string act, string text); // returns how it was done
        void Front(Win w);                                  // bring it to the front; core checks that it worked
        void Start(string app);                             // one of Rules.Apps, a fresh copy with nothing passed to it
        string Picture(Win w);                              // base64 png of this window only
    }

    // ------------------------------------------------------------------ JSON, strict and small

    public static class Json
    {
        public static object Parse(string s)
        {
            int i = 0;
            object v = Value(s, ref i, 0);
            Space(s, ref i);
            if (i != s.Length) throw new HandsError("the request has text after the JSON");
            return v;
        }

        static void Space(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        static HandsError Bad() { return new HandsError("the request is not valid JSON"); }

        static object Value(string s, ref int i, int depth)
        {
            if (depth > 6) throw new HandsError("the request is nested too deep");
            Space(s, ref i);
            if (i >= s.Length) throw Bad();
            char c = s[i];
            if (c == '"') return Text(s, ref i);
            if (c == '{')
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                i++; Space(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (true)
                {
                    Space(s, ref i);
                    if (i >= s.Length || s[i] != '"') throw Bad();
                    string k = Text(s, ref i);
                    if (d.ContainsKey(k)) throw new HandsError("the request names '" + Rules.Clean(k, 40) + "' twice");
                    Space(s, ref i);
                    if (i >= s.Length || s[i++] != ':') throw Bad();
                    d[k] = Value(s, ref i, depth + 1);
                    Space(s, ref i);
                    if (i >= s.Length) throw Bad();
                    char e = s[i++];
                    if (e == '}') return d;
                    if (e != ',') throw Bad();
                }
            }
            if (c == '[')
            {
                List<object> a = new List<object>();
                i++; Space(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Add(Value(s, ref i, depth + 1));
                    Space(s, ref i);
                    if (i >= s.Length) throw Bad();
                    char e = s[i++];
                    if (e == ']') return a;
                    if (e != ',') throw Bad();
                }
            }
            if (Word(s, ref i, "true")) return true;
            if (Word(s, ref i, "false")) return false;
            if (Word(s, ref i, "null")) return null;
            Match m = Regex.Match(s.Substring(i, Math.Min(32, s.Length - i)), @"^-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?");
            if (!m.Success) throw Bad();
            i += m.Length;
            return double.Parse(m.Value, CultureInfo.InvariantCulture);
        }

        static bool Word(string s, ref int i, string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
            i += w.Length;
            return true;
        }

        static string Text(string s, ref int i)
        {
            StringBuilder b = new StringBuilder();
            i++;
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return b.ToString();
                if (c < ' ') throw Bad();
                if (c != '\\') { b.Append(c); continue; }
                if (i >= s.Length) throw Bad();
                c = s[i++];
                if (c == 'u')
                {
                    int code;
                    if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code)) throw Bad();
                    b.Append((char)code);
                    i += 4;
                    continue;
                }
                int at = "\"\\/bfnrt".IndexOf(c);
                if (at < 0) throw Bad();
                b.Append("\"\\/\b\f\n\r\t"[at]);
            }
            throw Bad();
        }

        public static string Write(object v)
        {
            StringBuilder b = new StringBuilder();
            Put(b, v);
            return b.ToString();
        }

        static void Put(StringBuilder b, object v)
        {
            if (v == null) { b.Append("null"); return; }
            string s = v as string;
            if (s != null) { Quote(b, s, false); return; }
            if (v is bool) { b.Append((bool)v ? "true" : "false"); return; }
            IDictionary<string, object> d = v as IDictionary<string, object>;
            if (d != null)
            {
                b.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> kv in d)
                {
                    if (!first) b.Append(',');
                    first = false;
                    Quote(b, kv.Key, false); b.Append(':'); Put(b, kv.Value);
                }
                b.Append('}');
                return;
            }
            System.Collections.IEnumerable a = v as System.Collections.IEnumerable;
            if (a != null)
            {
                b.Append('[');
                bool first = true;
                foreach (object x in a) { if (!first) b.Append(','); first = false; Put(b, x); }
                b.Append(']');
                return;
            }
            b.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
        }

        /// <summary>plain keeps readable letters of any language as they are, for lines a model reads.</summary>
        public static void Quote(StringBuilder b, string s, bool plain)
        {
            b.Append('"');
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c == '\n') b.Append("\\n");
                else if (c < ' ' || (c > '~' && !plain)) b.Append("\\u").Append(((int)c).ToString("x4"));
                else b.Append(c);
            }
            b.Append('"');
        }
    }

    // ------------------------------------------------------------------ what is off limits

    public static class Rules
    {
        public const int NameMax = 80;
        public const int TextMax = 4000;
        public const int StepsMax = 12;

        static HashSet<string> Set(string words)
        {
            return new HashSet<string>(words.Split(' '), StringComparer.OrdinalIgnoreCase);
        }

        static readonly HashSet<string> Browsers = Set("chrome msedge firefox brave opera vivaldi arc iexplore msedgewebview2 chromium");
        static readonly HashSet<string> Windows = Set("consent credentialuibroker logonui lockapp sechealthui securityhealthui securityhealthsystray securityhealthhost regedit secpol gpedit certmgr");
        static readonly HashSet<string> Vaults = Set("1password keepass keepassxc bitwarden dashlane lastpass nordpass roboform protonpass enpass keeperpasswordmanager authy winauth");
        static readonly HashSet<string> Agents = Set("claude pointer netie-pointer netiepointer electron");
        static readonly HashSet<string> Terminals = Set("windowsterminal wt cmd powershell powershell_ise pwsh conhost openconsole wezterm-gui alacritty mintty putty bash wsl ubuntu");

        const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        // Chinese: mi ma (password), yan zheng ma (code). Kata laluan is Malay.
        static readonly Regex Secret = new Regex(@"\b(pass ?word|passcode|passwd|pass ?phrase|pin|cvv|cvc|otp|tac|2fa|one[- ]time (code|password)|(security|verification|authentication) code|card number|credit card|debit card|(recovery|seed|secret) (phrase|words|key)|private key|api[ -]?key|access token|kata laluan)\b|\u5bc6\u7801|\u5bc6\u78bc|\u9a8c\u8bc1\u7801|\u9a57\u8b49\u78bc", Loose);
        static readonly Regex Asking = new Regex(@"\b(netie|cortex) crew\b|\bnetie (pointer|click|stage|frame|review canvas|teach overlay)\b|\bpointer privacy veil\b", Loose);
        static readonly Regex SecurityTitle = new Regex(@"^(windows security|user account control|credential manager|windows hello)\b", Loose);
        static readonly Regex VaultTitle = new Regex(@"\b(1password|keepass(xc)?|bitwarden|dashlane|lastpass|nordpass|roboform|proton pass|enpass|password manager|passwords? - (settings|google)|authenticator)\b", Loose);
        static readonly Regex BankTitle = new Regex(@"\b(internet|online|mobile|personal|corporate|business|net) ?banking\b|\b(maybank2?u?|maybank2e|cimb ?clicks|cimb|rhb now|hong leong connect|bank islam|bank rakyat|bsn|ambank|amonline|dbs|posb|ocbc|uob|hsbc|citibank|standard chartered|dbs ideal|paypal|revolut|gxs|stripe dashboard)\b", Loose);
        static readonly Regex BankHost = new Regex(@"bank|(^|\.)(maybank2u|maybank2e|cimbclicks|cimb|rhbgroup|hlb|pbebank|pbe|ambankgroup|ambank|amonline|bsn|dbs|posb|ocbc|uob|uobgroup|hsbc|citi|sc|paypal|wise|revolut|stripe|gxs|tngdigital|icbc|ccb|boc|moomoo|futunn|interactivebrokers|binance|coinbase)\.", Loose);
        static readonly Regex VaultHost = new Regex(@"(^|\.)(1password|bitwarden|lastpass|dashlane|nordpass|proton)\.|^passwords\.google\.com$|^my\.keepersecurity\.com$", Loose);
        static readonly Regex AgentHost = new Regex(@"(^|\.)(claude\.ai|claude\.com|anthropic\.com)$", Loose);
        static readonly Regex Address = new Regex(@"^(?:(?<s>[a-z][a-z0-9+.-]*):(?://)?)?(?:[^/@\s]*@)?(?<h>\[[0-9a-f:]+\]|[a-z0-9_.-]+)(?<p>:[0-9]+)?(?:[/?#]\S*)?$", Loose);

        /// <summary>Apps a step may start: the word in the step, then the process its window belongs to.</summary>
        public static readonly Dictionary<string, string> Apps = new Dictionary<string, string> {
            { "notepad", "notepad" }, { "calculator", "calculatorapp calculator win32calc" }, { "paint", "mspaint" }, { "excel", "excel" },
            { "word", "winword" }, { "powerpoint", "powerpnt" }, { "explorer", "explorer" } };

        /// <summary>Extra words a company never wants touched. They can only add refusals.</summary>
        public static readonly List<string> Extra = new List<string>();

        public static string Clean(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder b = new StringBuilder();
            bool gap = false;
            for (int i = 0; i < s.Length && b.Length <= max; i++)
            {
                char c = s[i];
                UnicodeCategory k = CharUnicodeInfo.GetUnicodeCategory(c);
                if (char.IsWhiteSpace(c) || k == UnicodeCategory.Control) { gap = b.Length > 0; continue; }
                if (gap) { b.Append(' '); gap = false; }
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { b.Append(c).Append(s[++i]); continue; }
                bool hidden = k == UnicodeCategory.Format || k == UnicodeCategory.PrivateUse || k == UnicodeCategory.Surrogate || k == UnicodeCategory.OtherNotAssigned;
                b.Append(hidden ? '?' : c);
            }
            if (b.Length <= max) return b.ToString();
            int cut = max - 3;
            if (char.IsHighSurrogate(b[cut - 1])) cut--;
            return b.ToString(0, cut) + "...";
        }

        public static bool IsBrowser(string proc) { return Browsers.Contains(proc ?? ""); }
        public static bool IsSecret(string name) { return Secret.IsMatch(name ?? ""); }

        /// <summary>Why this window is closed to helpers, or null. Unknown means closed.</summary>
        public static string Window(Win w)
        {
            string p = w.Proc ?? "", t = Clean(w.Title, 400);
            if (p.Length == 0) return "a window that does not say which app it is";
            if (Windows.Contains(p) || SecurityTitle.IsMatch(t)) return "a Windows security window";
            if (Agents.Contains(p) || Asking.IsMatch(t)) return "an approval window (Claude, Pointer or Crew)";
            if (Vaults.Contains(p) || VaultTitle.IsMatch(t)) return "a password manager";
            if (BankTitle.IsMatch(t)) return "a bank or payment window";
            if (Terminals.Contains(p)) return "a command window";
            foreach (string x in Extra)
                if (t.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0) return "a window your company closed to helpers";
            if (w.Elevated) return "a window that runs as administrator";
            return null;
        }

        /// <summary>The host in an address bar or a page's address, or null when the text is not an address.</summary>
        public static string HostOf(string value)
        {
            string v = (value ?? "").Trim();
            if (v.Length == 0 || v.Length > 4000) return null;
            Match m = Address.Match(v);
            if (!m.Success) return null;
            string h = m.Groups["h"].Value.TrimEnd('.').ToLowerInvariant();
            if (m.Groups["s"].Success || h == "localhost" || h.IndexOf('.') > 0 || h[0] == '[') return h + m.Groups["p"].Value;
            return null;
        }

        public static string Host(string host)
        {
            string h = Regex.Replace(host ?? "", ":[0-9]+$", "");
            if (AgentHost.IsMatch(h)) return "an approval window (Claude, Pointer or Crew)";
            if (VaultHost.IsMatch(h)) return "a password manager";
            if (BankHost.IsMatch(h)) return "a bank or payment page";
            foreach (string x in Extra)
                if (h.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0) return "a page your company closed to helpers";
            return null;
        }

        static readonly HashSet<string> PlainKeys = Set("enter tab space backspace delete home end pageup pagedown up down left right f2 f5");
        static readonly HashSet<string> CtrlKeys = Set("a s n z y f home end enter pageup pagedown");

        /// <summary>A short list. Esc is the person's stop button. Paste, copy, close, print, the Windows key and Alt are left to the person.</summary>
        public static bool KeyAllowed(string key)
        {
            string k = (key ?? "").ToLowerInvariant();
            if (PlainKeys.Contains(k) || k == "shift+tab") return true;
            return k.StartsWith("ctrl+", StringComparison.Ordinal) && CtrlKeys.Contains(k.Substring(5));
        }
    }

    // ------------------------------------------------------------------ looking and acting

    public sealed class Hands
    {
        sealed class Item
        {
            public int Ref;
            public string Name, Line;
            public Node Node;
            public bool Private;
        }

        sealed class Past
        {
            public string Id, Host;
            public Dictionary<int, string> Lines = new Dictionary<int, string>();
            public HashSet<int> Shown = new HashSet<int>();
        }

        sealed class Room
        {
            public int Ref;
            public Win Win;
            public bool Wide;              // the last look had to include parts scrolled out of view
            public List<KeyValuePair<Node, string>> Pages = new List<KeyValuePair<Node, string>>(); // browsers: where it is
            public string Start;           // the page this list of steps was approved for
            /// <summary>The page's own address when the browser gives it, else the address bar.</summary>
            public string Host
            {
                get
                {
                    foreach (KeyValuePair<Node, string> p in Pages) if (p.Key.Role == "document") return p.Value;
                    return Pages.Count > 0 ? Pages[0].Value : null;
                }
            }
            public Dictionary<string, Item> Items = new Dictionary<string, Item>();
            public List<Item> Order = new List<Item>();
            public List<Past> Before = new List<Past>();
            public int Hidden;             // password boxes left out
        }

        sealed class Step
        {
            public string Act, Text, App;
            public Room Room;
            public Item Item;
        }

        const int NodesMax = 4000;
        const string Inputs = " edit document combo spinner ";
        const string Useful = " button edit link check radio combo menu item tree cell tab document slider spinner text dialog ";

        readonly IDesk _desk;
        readonly string _tag;
        readonly List<Room> _rooms = new List<Room>();
        readonly Dictionary<int, KeyValuePair<Room, Item>> _refs = new Dictionary<int, KeyValuePair<Room, Item>>();
        int _nextRef, _nextRoom, _nextLook;
        volatile int _epoch;
        volatile List<object> _log = new List<object>();

        /// <summary>How long a control gets to show what a step did.</summary>
        public int SettleMs = 500, ReadBackMs = 1200, StartMs = 15000;

        public Hands(IDesk desk, string tag) { _desk = desk; _tag = tag; }

        public int Epoch { get { return _epoch; } }
        public void Stop() { _epoch++; }
        public List<object> Log { get { return _log; } }

        static string Str(IDictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return null;
            string s = v as string;
            if (s == null) throw new HandsError("'" + key + "' must be text");
            return s;
        }

        void Ready()
        {
            string why = _desk.Blocked();
            if (why != null) throw new HandsError(why);
        }

        // ---- windows

        List<Win> Refresh()
        {
            Ready();
            List<Win> now = _desk.Windows();
            _rooms.RemoveAll(delegate(Room r)
            {
                Win w = now.Find(delegate(Win x) { return x.Hwnd == r.Win.Hwnd && x.Pid == r.Win.Pid; });
                if (w != null) { r.Win = w; return false; }
                foreach (Item i in r.Order) _refs.Remove(i.Ref);
                return true;
            });
            foreach (Win w in now)
            {
                Win mine = w;
                if (!_rooms.Exists(delegate(Room r) { return r.Win.Hwnd == mine.Hwnd; }))
                    _rooms.Add(new Room { Ref = ++_nextRoom, Win = w });
            }
            return now;
        }

        static string Header(Room r)
        {
            StringBuilder b = new StringBuilder("w" + r.Ref + " ");
            Json.Quote(b, Rules.Clean(r.Win.Title, Rules.NameMax), true);
            return b.Append(' ').Append(Rules.Clean(r.Win.Proc, 40)).ToString();
        }

        public Dictionary<string, object> Windows()
        {
            Refresh();
            StringBuilder b = new StringBuilder();
            int closed = 0, shown = 0;
            foreach (Room r in _rooms)
            {
                if (Rules.Window(r.Win) != null) { closed++; continue; }
                if (++shown > 40) continue;
                b.Append(Header(r)).Append(r.Win.Front ? " [front]\n" : "\n");
            }
            if (shown > 40) b.Append("(+" + (shown - 40) + " more)\n");
            if (closed > 0) b.Append("(" + closed + " more closed to helpers: security, bank, password, command or approval windows)\n");
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["text"] = b.ToString().TrimEnd('\n');
            return d;
        }

        Room Find(string want)
        {
            Refresh();
            if (string.IsNullOrEmpty(want))
            {
                Room front = _rooms.Find(delegate(Room r) { return r.Win.Front; });
                if (front == null) throw new HandsError("no window is in front; name one");
                return front;
            }
            Match m = Regex.Match(want, "^w([0-9]{1,9})$");
            if (m.Success)
            {
                int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                Room hit = _rooms.Find(delegate(Room r) { return r.Ref == n; });
                if (hit == null) throw new HandsError(want + " has closed; list the windows again");
                return hit;
            }
            List<Room> hits = _rooms.FindAll(delegate(Room r)
            {
                return Rules.Window(r.Win) == null &&
                    (r.Win.Title.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 || string.Equals(r.Win.Proc, want, StringComparison.OrdinalIgnoreCase));
            });
            if (hits.Count == 1) return hits[0];
            if (hits.Count == 0) throw new HandsError("no open window matches that; list the windows");
            StringBuilder b = new StringBuilder("more than one window matches:");
            foreach (Room r in hits.GetRange(0, Math.Min(6, hits.Count))) b.Append(' ').Append(Header(r)).Append(';');
            throw new HandsError(b.ToString().TrimEnd(';'));
        }

        static void Allowed(Room r)
        {
            string why = Rules.Window(r.Win);
            if (why != null) throw new HandsError("w" + r.Ref + " is closed to helpers: it is " + why);
        }

        // ---- one look

        void Take(Room r, bool wide)
        {
            Allowed(r);
            List<Node> nodes = _desk.Look(r.Win, wide, NodesMax);
            r.Wide = wide;
            r.Hidden = 0;
            r.Pages.Clear();
            if (Rules.IsBrowser(r.Win.Proc)) Page(r, nodes);

            Dictionary<string, Item> now = new Dictionary<string, Item>();
            List<Item> order = new List<Item>();
            List<Node> above = new List<Node>();
            foreach (Node n in nodes)
            {
                while (above.Count > 0 && above[above.Count - 1].Depth >= n.Depth) above.RemoveAt(above.Count - 1);
                if (n.Password) { r.Hidden++; continue; }
                string name = NameOf(n);
                if (!Keep(n, name, above)) continue;
                above.Add(n);
                string key = n.Id + "|" + n.Role + "|" + name;
                int copy = 0;
                while (now.ContainsKey(key)) key = n.Id + "|" + n.Role + "|" + name + "|" + (++copy);
                Item it;
                if (!r.Items.TryGetValue(key, out it)) it = new Item { Ref = ++_nextRef, Name = name };
                it.Node = n;
                it.Private = Inputs.Contains(" " + n.Role + " ") && Rules.IsSecret(name);
                it.Line = Line(it);
                now[key] = it;
                order.Add(it);
            }
            foreach (Item old in r.Order) _refs.Remove(old.Ref);
            foreach (Item it in order) _refs[it.Ref] = new KeyValuePair<Room, Item>(r, it);
            r.Items = now;
            r.Order = order;
        }

        /// <summary>A browser is only open to helpers while its address can be read and is not a closed one.</summary>
        void Page(Room r, List<Node> nodes)
        {
            int page = int.MaxValue; // depth of the web page we are inside; what a page's own boxes hold is not an address
            foreach (Node n in nodes)
            {
                if (n.Depth <= page) page = int.MaxValue;
                bool inside = page != int.MaxValue;
                if (n.Role == "document" && !inside) page = n.Depth;
                if (n.Password || !Inputs.Contains(" " + n.Role + " ") || (inside && n.Role != "document")) continue;
                string host = Rules.HostOf(n.Value);
                if (host == null) continue;
                string why = Rules.Host(host);
                if (why != null) { Forget(r); throw new HandsError("w" + r.Ref + " is closed to helpers: it is " + why); }
                if (r.Pages.Count < 4) r.Pages.Add(new KeyValuePair<Node, string>(n, host));
            }
            if (r.Pages.Count == 0) { Forget(r); throw new HandsError("w" + r.Ref + " is a browser whose address cannot be read, so it stays closed"); }
        }

        void Forget(Room r)
        {
            foreach (Item old in r.Order) _refs.Remove(old.Ref);
            r.Items = new Dictionary<string, Item>();
            r.Order = new List<Item>();
        }

        static string NameOf(Node n)
        {
            string name = Rules.Clean(n.Name, Rules.NameMax);
            return name.Length == 0 && n.Role != "text" && !string.IsNullOrEmpty(n.Auto) ? "#" + Rules.Clean(n.Auto, 40) : name;
        }

        static bool Keep(Node n, string name, List<Node> above)
        {
            if (!Useful.Contains(" " + n.Role + " ")) return false;
            bool input = Inputs.Contains(" " + n.Role + " ");
            if (name.Length == 0 && !input) return false;
            if (n.Role == "text")
                foreach (Node p in above)
                    if ((p.Name ?? "").IndexOf(n.Name, StringComparison.Ordinal) >= 0) return false; // a button's own label
            return true;
        }

        static string Line(Item it)
        {
            Node n = it.Node;
            StringBuilder b = new StringBuilder("r" + it.Ref + " " + n.Role + " ");
            Json.Quote(b, it.Name, true);
            if (it.Private) return b.Append(" [private: only the person types here]").ToString();
            string v = Rules.Clean(n.Value, 120);
            if (v.Length > 0 && v != it.Name) { b.Append(" ="); Json.Quote(b, v, true); }
            List<string> s = new List<string>();
            if (n.Toggle >= 0) s.Add(n.Toggle == 1 ? "on" : n.Toggle == 0 ? "off" : "mixed");
            if (n.Selected == 1) s.Add("selected");
            if (n.Expand >= 0) s.Add(n.Expand == 1 ? "open" : "closed");
            if (n.Disabled) s.Add("disabled");
            if (n.ReadOnly && n.Role == "edit") s.Add("read only");
            if (n.Focus) s.Add("focus");
            if (n.Offscreen) s.Add("out of view");
            if (s.Count > 0) b.Append(" [").Append(string.Join(", ", s.ToArray())).Append(']');
            return b.ToString();
        }

        static bool Blank(Item it) { return it.Node.Role == "cell" && string.IsNullOrEmpty(it.Node.Value); }

        static bool Match(Item it, string find)
        {
            string f = find.Trim();
            return it.Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(it.Node.Auto, f, StringComparison.OrdinalIgnoreCase)
                || string.Equals(it.Node.Role, f, StringComparison.OrdinalIgnoreCase)
                || (!it.Private && (it.Node.Value ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>Lines that fit the budget: controls first, then plain text, printed in reading order.</summary>
        static HashSet<int> Fit(List<KeyValuePair<Item, string>> lines, int budget)
        {
            HashSet<int> keep = new HashSet<int>();
            for (int pass = 0; pass < 2; pass++)
                foreach (KeyValuePair<Item, string> l in lines)
                {
                    if ((l.Key.Node.Role == "text") != (pass == 1)) continue;
                    if (l.Value.Length + 1 > budget) continue;
                    budget -= l.Value.Length + 1;
                    keep.Add(l.Key.Ref);
                }
            return keep;
        }

        Dictionary<string, object> Tell(Room r, string find, string since, int budget)
        {
            Past was = since == null || find != null ? null : r.Before.Find(delegate(Past p) { return p.Id == since; });
            Past now = new Past { Id = _tag + "." + (++_nextLook), Host = r.Host };
            List<KeyValuePair<Item, string>> lines = new List<KeyValuePair<Item, string>>();
            int blanks = 0;
            foreach (Item it in r.Order)
            {
                now.Lines[it.Ref] = it.Line;
                string old = null;
                if (was != null) was.Lines.TryGetValue(it.Ref, out old);
                if (was != null && old == it.Line) { if (was.Shown.Contains(it.Ref)) now.Shown.Add(it.Ref); continue; }
                if (find != null ? !Match(it, find) : Blank(it) && old == null) { if (Blank(it)) blanks++; continue; }
                lines.Add(new KeyValuePair<Item, string>(it, was == null ? it.Line : (old == null ? "+ " : "~ ") + it.Line));
            }
            HashSet<int> keep = Fit(lines, budget);
            StringBuilder b = new StringBuilder("look " + now.Id + " " + Header(r) + (was != null ? " (changes only)" : "") + "\n");
            foreach (KeyValuePair<Item, string> l in lines)
            {
                if (keep.Contains(l.Key.Ref)) { b.Append(l.Value).Append('\n'); now.Shown.Add(l.Key.Ref); continue; }
                string old;
                if (was != null) now.Lines[l.Key.Ref] = was.Lines.TryGetValue(l.Key.Ref, out old) ? old : ""; // told next time
            }
            if (was != null)
            {
                List<string> gone = new List<string>();
                foreach (int x in was.Shown) if (!now.Lines.ContainsKey(x)) gone.Add("r" + x);
                if (gone.Count > 0) b.Append("- ").Append(string.Join(" ", gone.ToArray())).Append('\n');
                if (gone.Count == 0 && lines.Count == 0) b.Append("(nothing changed)\n");
            }
            else if (lines.Count == 0) b.Append(find == null ? "(no controls this app describes)\n" : "(nothing matches)\n");
            int more = lines.Count - keep.Count;
            if (more > 0) b.Append("(+" + more + " more: use find)\n");
            if (blanks > 0 && find == null) b.Append("(+" + blanks + " empty cells: use find, such as A1)\n");
            if (r.Hidden > 0) b.Append("(password box here: only the person types in it)\n");
            r.Before.Add(now);
            if (r.Before.Count > 8) r.Before.RemoveAt(0);
            string text = b.ToString().TrimEnd('\n');
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["look"] = now.Id;
            d["window"] = "w" + r.Ref;
            d["text"] = text;
            d["more"] = more;
            return d;
        }

        public Dictionary<string, object> See(IDictionary<string, object> q)
        {
            string find = Str(q, "find");
            if (find != null && (find.Trim().Length == 0 || find.Length > 80)) throw new HandsError("'find' must be 1 to 80 characters");
            int budget = 4000;
            object v;
            if (q.TryGetValue("budget", out v) && v != null)
            {
                if (!(v is double)) throw new HandsError("'budget' must be a number");
                budget = (int)Math.Max(300, Math.Min(12000, (double)v));
            }
            bool picture = q.TryGetValue("picture", out v) && v is bool && (bool)v;
            Room r = Find(Str(q, "window"));
            Take(r, false);
            if (find != null && !r.Order.Exists(delegate(Item it) { return Match(it, find); })) Take(r, true);
            Dictionary<string, object> d = Tell(r, find, Str(q, "since"), budget);
            if (picture)
            {
                if (r.Hidden > 0) throw new HandsError("no picture: this window has a password box");
                if (r.Order.FindAll(delegate(Item it) { return it.Node.Role != "text"; }).Count > 2)
                    throw new HandsError("no picture: this app describes its controls, so read the look instead");
                d["picture"] = _desk.Picture(r.Win);
            }
            return d;
        }

        // ---- steps

        static readonly string[] StepKeys = { "ref", "window", "app", "act", "text", "name", "role" };
        const string RefActs = " press type add check uncheck select open close scroll key ";
        const string RoomActs = " front key ";

        static void Plain(string text, string at)
        {
            if (text == null) return;
            if (text.Length > Rules.TextMax) throw new HandsError(at + "text is longer than " + Rules.TextMax + " characters");
            foreach (char c in text)
                if (c != '\n' && c != '\t' && (char.IsControl(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format))
                    throw new HandsError(at + "the text holds hidden characters");
        }

        Step Check(object raw, int n)
        {
            IDictionary<string, object> d = raw as IDictionary<string, object>;
            string at = "step " + n + ": ";
            if (d == null) throw new HandsError(at + "must be an object");
            foreach (string k in d.Keys)
                if (Array.IndexOf(StepKeys, k) < 0) throw new HandsError(at + "unknown field '" + Rules.Clean(k, 40) + "'");
            Step s = new Step { Act = Str(d, "act") ?? "", Text = Str(d, "text") };
            string rf = Str(d, "ref"), wn = Str(d, "window");
            s.App = Str(d, "app");
            if (s.App != null)
            {
                if (rf != null || wn != null || s.Act != "start") throw new HandsError(at + "an app can only be started");
                if (!Rules.Apps.ContainsKey(s.App)) throw new HandsError(at + "only these apps can be started: " + string.Join(", ", new List<string>(Rules.Apps.Keys).ToArray()));
                Plain(s.Text, at);
                return s;
            }
            if ((rf == null) == (wn == null)) throw new HandsError(at + "needs a ref or a window, not both");
            if (s.Act.IndexOf(' ') >= 0 || !(rf != null ? RefActs : RoomActs).Contains(" " + s.Act + " ") || s.Act.Length == 0)
                throw new HandsError(at + "'" + Rules.Clean(s.Act, 40) + "' is not something this can do to a " + (rf != null ? "control" : "window"));
            bool wants = s.Act == "type" || s.Act == "add" || s.Act == "key" || s.Act == "scroll";
            if (wants != (s.Text != null)) throw new HandsError(at + s.Act + (wants ? " needs text" : " takes no text"));
            Plain(s.Text, at);
            if (s.Act == "key" && !Rules.KeyAllowed(s.Text)) throw new HandsError(at + "the key '" + Rules.Clean(s.Text, 20) + "' is left to the person");
            if (s.Act == "scroll" && s.Text != "up" && s.Text != "down" && s.Text != "show") throw new HandsError(at + "scroll needs up, down or show");
            if (rf == null)
            {
                if (!Regex.IsMatch(wn, "^w[0-9]{1,9}$")) throw new HandsError(at + "window must be a w number from a look");
                s.Room = Find(wn);
                return s;
            }
            Match m = Regex.Match(rf, "^r([0-9]{1,9})$");
            KeyValuePair<Room, Item> hit;
            if (!m.Success || !_refs.TryGetValue(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), out hit))
                throw new HandsError(at + Rules.Clean(rf, 20) + " is not there any more; look again");
            s.Room = hit.Key;
            s.Item = hit.Value;
            string name = Str(d, "name"), role = Str(d, "role");
            if ((name != null && name != s.Item.Name) || (role != null && role != s.Item.Node.Role))
                throw new HandsError(at + rf + " is not the control that was approved; look again");
            if (s.Item.Private && (s.Act == "type" || s.Act == "add" || s.Act == "key"))
                throw new HandsError(at + "only the person types in a password, code or card box");
            return s;
        }

        /// <summary>
        /// Approval can take minutes. Look again at every window the steps name, so a ref whose control has
        /// gone or been renamed is dead before the first step runs, not halfway through.
        /// </summary>
        void Fresh(List<object> raw, string look)
        {
            Refresh();
            List<Room> named = new List<Room>();
            foreach (object x in raw)
            {
                IDictionary<string, object> d = x as IDictionary<string, object>;
                if (d == null) continue;
                Match r = Regex.Match(Str(d, "ref") ?? "", "^r([0-9]{1,9})$"), w = Regex.Match(Str(d, "window") ?? "", "^w([0-9]{1,9})$");
                KeyValuePair<Room, Item> hit;
                Room room = null;
                if (r.Success && _refs.TryGetValue(int.Parse(r.Groups[1].Value, CultureInfo.InvariantCulture), out hit)) room = hit.Key;
                else if (w.Success) room = _rooms.Find(delegate(Room k) { return "w" + k.Ref == w.Value; });
                if (room != null && !named.Contains(room)) named.Add(room);
            }
            foreach (Room room in named)
            {
                Take(room, room.Wide);
                room.Start = room.Host;
                Past was = room.Before.Find(delegate(Past p) { return p.Id == look; });
                if (was != null && was.Host != room.Host) throw new HandsError("the page changed since the look; look again");
            }
        }

        /// <summary>The window as it is this moment: still open, still allowed, still on the same page.</summary>
        void Still(Room r)
        {
            Refresh();
            if (!_rooms.Contains(r)) throw new HandsError("the window closed");
            Allowed(r);
            if (!Rules.IsBrowser(r.Win.Proc)) return;
            if (r.Pages.Count == 0 || r.Host != r.Start) throw new HandsError("the page changed or closed to helpers; look again");
            foreach (KeyValuePair<Node, string> old in r.Pages)
            {
                Node n = _desk.Read(old.Key);
                string host = n == null ? null : Rules.HostOf(n.Value);
                if (host == null) throw new HandsError("the page changed; look again");
                string why = Rules.Host(host);
                if (why != null) throw new HandsError("the page is closed to helpers: it is " + why);
                if (n.Role == "document" && host != old.Value) throw new HandsError("the page changed; look again");
            }
        }

        Node Live(Item it)
        {
            string rf = "r" + it.Ref;
            Node n = _desk.Read(it.Node);
            if (n == null) throw new HandsError(rf + " is not there any more; look again");
            if (n.Password) throw new HandsError(rf + " is a password box; only the person types there");
            if (NameOf(n) != it.Name || n.Role != it.Node.Role) throw new HandsError(rf + " changed since the look; look again");
            return n;
        }

        static string Flat(string s)
        {
            return (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
        }

        static bool Same(string shown, string asked)
        {
            if (Flat(shown) == Flat(asked)) return true;
            double a, b;
            NumberStyles any = NumberStyles.Number;
            return double.TryParse(shown, any, CultureInfo.InvariantCulture, out a)
                && double.TryParse(asked, any, CultureInfo.InvariantCulture, out b) && a == b; // 1200 shown as 1,200.00
        }

        /// <summary>Null when the control shows what the step asked for, else what it shows instead.</summary>
        static string Miss(Step s, Node before, Node n)
        {
            switch (s.Act)
            {
                case "type":
                    if (before.Role == "cell" && s.Text.StartsWith("=", StringComparison.Ordinal))
                        return string.IsNullOrEmpty(n.Value) || n.Value.StartsWith("#", StringComparison.Ordinal) ? "the cell shows no result" : null;
                    if (n.Value == null) return "the box cannot be read back";
                    return Same(n.Value, s.Text) ? null : "the box does not hold the text that was typed";
                case "add":
                    if (n.Value == null) return "the box cannot be read back";
                    return Flat(n.Value) == Flat(Flat(before.Value) + s.Text) ? null : "the box does not end with the text that was added";
                case "check": return n.Toggle == 1 ? null : "it is still off";
                case "uncheck": return n.Toggle == 0 ? null : "it is still on";
                case "select": return n.Selected == 1 ? null : "it is still not selected";
                case "open": return n.Expand == 1 ? null : "it is still closed";
                case "close": return n.Expand == 0 ? null : "it is still open";
            }
            return null;
        }

        static string Mark(Room r)
        {
            StringBuilder b = new StringBuilder(r.Win.Title);
            foreach (Item it in r.Order) b.Append('\n').Append(it.Line);
            return b.ToString();
        }

        /// <summary>Wait a moment for the app to answer a press. Says what is different, "" when nothing is.</summary>
        string Settle(Room r, string mark, HashSet<long> open)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(SettleMs);
            for (int nap = 20; ; nap = Math.Min(150, nap * 2))
            {
                Refresh();
                Room added = _rooms.Find(delegate(Room x) { return !open.Contains(x.Win.Hwnd); });
                if (added != null)
                    return Rules.Window(added.Win) == null ? "opened " + Header(added) : "opened a window that is closed to helpers";
                if (!_rooms.Contains(r)) return "the window closed";
                try { Take(r, r.Wide); }
                catch (HandsError e) { return e.Message; } // the press worked; the next step will be refused
                if (Mark(r) != mark) return "the window changed";
                if (DateTime.UtcNow >= end) return "";
                Thread.Sleep(nap);
            }
        }

        /// <summary>
        /// Start an app and, when the step carries text, write it in the new window's one empty text box. Only a window
        /// that was not there before counts: what the person already had open is never typed into.
        /// </summary>
        string Launch(Step s, out string how)
        {
            Refresh();
            HashSet<long> open = new HashSet<long>();
            foreach (Room x in _rooms) open.Add(x.Win.Hwnd);
            string procs = " " + Rules.Apps[s.App] + " ";
            _desk.Start(s.App);
            how = "start";
            DateTime end = DateTime.UtcNow.AddMilliseconds(StartMs);
            Room r;
            while (true)
            {
                Refresh();
                r = _rooms.Find(delegate(Room x) { return !open.Contains(x.Win.Hwnd) && procs.Contains(" " + x.Win.Proc.ToLowerInvariant() + " "); });
                if (r != null) break;
                if (DateTime.UtcNow >= end) throw new HandsError(s.App + " did not open a new window");
                Thread.Sleep(100);
            }
            s.Room = r;
            if (s.Text == null) return "opened " + Header(r);
            Item box = null;
            for (end = DateTime.UtcNow.AddMilliseconds(3000); box == null; Thread.Sleep(100))
            {
                Take(r, false);
                List<Item> boxes = r.Order.FindAll(delegate(Item i) { return i.Node.Role == "document" && !i.Node.ReadOnly; });
                if (boxes.Count == 0) boxes = r.Order.FindAll(delegate(Item i) { return i.Node.Role == "edit" && !i.Private && !i.Node.ReadOnly; });
                if (boxes.Count == 1) box = boxes[0];
                else if (DateTime.UtcNow >= end) throw new HandsError("opened " + Header(r) + ", but it has no single text box; look at it");
            }
            r.Start = r.Host;
            if (Flat(Live(box).Value).Length > 0) throw new HandsError("opened " + Header(r) + ", but its text box is not empty, so nothing was typed");
            Run(new Step { Act = "type", Text = s.Text, Room = r, Item = box }, out how);
            return "opened " + Header(r) + " and typed";
        }

        string Run(Step s, out string how)
        {
            how = "";
            if (s.App != null) return Launch(s, out how);
            Still(s.Room);
            InFront(s.Room);
            HashSet<long> open = new HashSet<long>();
            foreach (Room x in _rooms) open.Add(x.Win.Hwnd);
            if (s.Item == null)
            {
                if (s.Act == "front") { how = "front"; return ""; }
                how = _desk.Act(s.Room.Win, null, s.Act, s.Text);
                string after = Settle(s.Room, Mark(s.Room), open);
                return after.Length > 0 ? after : "key sent; nothing visible changed";
            }
            Node n = Live(s.Item);
            if (n.Disabled) throw new HandsError("the control is disabled");
            if (n.Offscreen && !s.Item.Node.Offscreen) throw new HandsError("the control is no longer in view; look again");
            if ((s.Act == "type" || s.Act == "add") && n.ReadOnly) throw new HandsError("the box is read only");
            if (Miss(s, n, n) == null && (s.Act == "check" || s.Act == "uncheck" || s.Act == "select" || s.Act == "open" || s.Act == "close"))
            {
                how = "none";
                return "it already was";
            }
            string mark = Mark(s.Room);
            how = _desk.Act(s.Room.Win, n, s.Act, s.Text);
            if (s.Act == "press" || s.Act == "key")
            {
                string after = Settle(s.Room, mark, open);
                if (after.Length == 0 && how == "mouse") throw new HandsError("clicked, but nothing visible changed");
                return after.Length > 0 ? after : "sent; nothing visible changed";
            }
            if (s.Act == "scroll") return "";
            DateTime end = DateTime.UtcNow.AddMilliseconds(ReadBackMs);
            for (int nap = 15; ; nap = Math.Min(150, nap * 2))
            {
                Node back = _desk.Read(n);
                string miss = back == null ? "the control went away, so the result could not be read" : Miss(s, n, back);
                if (miss == null) return "";
                if (DateTime.UtcNow >= end) throw new HandsError(miss);
                Thread.Sleep(nap);
            }
        }

        /// <summary>The titles match, but for the star an editor puts in front of an unsaved document.</summary>
        static bool SameTitle(string a, string b) { return Rules.Clean(a, Rules.NameMax).TrimStart('*') == Rules.Clean(b, Rules.NameMax).TrimStart('*'); }

        /// <summary>The one window this list was approved for: ref, title and app must all still be what the person read.</summary>
        Room Only(IDictionary<string, object> q, string look)
        {
            if (OnlyStarts(q)) return null;
            object v;
            IDictionary<string, object> d = q.TryGetValue("in", out v) ? v as IDictionary<string, object> : null;
            if (d == null) throw new HandsError("name the window these steps are for: 'in' needs window, title and proc from the look");
            foreach (string k in d.Keys)
                if (k != "window" && k != "title" && k != "proc") throw new HandsError("unknown field '" + Rules.Clean(k, 40) + "' in 'in'");
            string wn = Str(d, "window") ?? "", title = Str(d, "title"), proc = Str(d, "proc");
            if (!Regex.IsMatch(wn, "^w[0-9]{1,9}$") || title == null || string.IsNullOrEmpty(proc))
                throw new HandsError("name the window these steps are for: 'in' needs window, title and proc from the look");
            Room r = Find(wn);
            Allowed(r);
            if (r.Win.Proc != proc || !SameTitle(r.Win.Title, title))
                throw new HandsError(wn + " is not the window that was approved: it now says " + Header(r) + "; look again");
            return r;
        }

        /// <summary>
        /// Before every step the approved window must be the one that has the keyboard. If something else took the
        /// front it is asked back once; if it does not come, nothing more is done.
        /// </summary>
        void InFront(Room r)
        {
            if (!r.Win.Front) _desk.Front(r.Win);
            Refresh();
            if (!_rooms.Contains(r)) throw new HandsError("the window closed");
            if (r.Win.Front) return;
            Room front = _rooms.Find(delegate(Room x) { return x.Win.Front; });
            string who = front == null ? "nothing" : Rules.Window(front.Win) == null ? Header(front) : "a window closed to helpers";
            throw new HandsError("w" + r.Ref + " is not in front, " + who + " is, so nothing was sent");
        }

        static bool OnlyStarts(IDictionary<string, object> q)
        {
            object v;
            List<object> steps = q.TryGetValue("steps", out v) ? v as List<object> : null;
            return steps != null && steps.TrueForAll(delegate(object x)
            {
                IDictionary<string, object> d = x as IDictionary<string, object>;
                return d != null && d.ContainsKey("app");
            });
        }

        public Dictionary<string, object> Do(IDictionary<string, object> q, int epoch)
        {
            _log = new List<object>();
            string look = Str(q, "look") ?? "";
            if (look.Length == 0 && OnlyStarts(q)) look = _tag + ".0"; // starting an app needs no look first
            if (!Regex.IsMatch(look, "^[a-z0-9]{1,12}\\.[0-9]{1,9}$")) throw new HandsError("'look' must be the id of the look these refs came from");
            if (!look.StartsWith(_tag + ".", StringComparison.Ordinal)) throw new HandsError("that look is from before a restart; look again");
            object v;
            List<object> raw = q.TryGetValue("steps", out v) ? v as List<object> : null;
            if (raw == null || raw.Count == 0 || raw.Count > Rules.StepsMax) throw new HandsError("'steps' must be a list of 1 to " + Rules.StepsMax);
            Ready();
            Room only = Only(q, look);
            Fresh(raw, look);
            List<Step> steps = new List<Step>();
            foreach (object x in raw) steps.Add(Check(x, steps.Count + 1)); // all are checked before the first one runs
            for (int i = 0; i < steps.Count; i++)
            {
                if ((steps[i].App != null) != (only == null)) throw new HandsError("step " + (i + 1) + ": starting an app goes in a list of its own");
                if (only != null && steps[i].Room != only) throw new HandsError("step " + (i + 1) + ": is for another window than the one approved, w" + only.Ref);
            }
            if (only != null) Allowed(only);

            List<object> log = _log;
            string stopped = null;
            int done = 0;
            foreach (Step s in steps)
            {
                Dictionary<string, object> row = new Dictionary<string, object>();
                System.Diagnostics.Stopwatch t = System.Diagnostics.Stopwatch.StartNew();
                string how = "", note;
                bool ok = false;
                try
                {
                    if (epoch != _epoch) throw new HandsError("the person pressed stop");
                    note = Run(s, out how);
                    ok = true;
                }
                catch (HandsError e) { note = e.Message; }
                catch (Exception e) { note = "the app did not answer (" + e.GetType().Name + ")"; }
                row["ok"] = ok;
                row["how"] = how;
                row["note"] = note;
                row["ms"] = t.ElapsedMilliseconds;
                log.Add(row);
                if (!ok) { stopped = "step " + (done + 1) + ": " + note; break; }
                done++;
            }
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["ok"] = stopped == null;
            d["done"] = done;
            d["of"] = steps.Count;
            d["steps"] = log;
            if (stopped != null) d["stopped"] = stopped;
            Room last = null;
            for (int i = Math.Min(done, steps.Count - 1); i >= 0 && last == null; i--) last = steps[i].Room;
            if (last == null) return d;
            try
            {
                Refresh();
                if (!_rooms.Contains(last)) { d["text"] = "(the window closed)"; return d; }
                Take(last, last.Wide);
                Dictionary<string, object> after = Tell(last, null, look, 3000);
                d["look"] = after["look"];
                d["text"] = after["text"];
            }
            catch (HandsError e) { d["text"] = "(" + e.Message + ")"; }
            return d;
        }
    }

    // ------------------------------------------------------------------ JSON lines in, JSON lines out

    /// <summary>One reply for each id. A command that runs out of time ends the process, so nothing can act late.</summary>
    public sealed class Host
    {
        const int LineMax = 200000;
        static readonly string[] Commands = { "hello", "windows", "see", "do", "stop" };
        static readonly string[][] Fields = {
            new string[] { "refuse" }, new string[0],
            new string[] { "window", "find", "since", "budget", "picture" }, new string[] { "look", "in", "steps" }, new string[0] };
        static readonly int[] Limits = { 10000, 5000, 10000, 45000, 5000 };

        sealed class Job
        {
            public object Id;
            public string Cmd;
            public IDictionary<string, object> Args;
            public int Epoch, Limit;
            public DateTime Start;
            public bool Answered;
        }

        readonly Hands _hands;
        readonly string _tag;
        readonly TextWriter _out;
        readonly Action<int> _exit;
        readonly int _limit;
        readonly Queue<Job> _queue = new Queue<Job>();
        readonly object _lock = new object();
        Job _now;
        bool _closing;

        Host(IDesk desk, TextWriter o, int limit, Action<int> exit)
        {
            _tag = Guid.NewGuid().ToString("N").Substring(0, 5);
            _hands = new Hands(desk, _tag);
            _out = o;
            _limit = limit;
            _exit = exit;
        }

        public static void Run(IDesk desk) { Run(desk, 0); }

        public static void Run(IDesk desk, int limit)
        {
            UTF8Encoding utf8 = new UTF8Encoding(false);
            StreamWriter o = new StreamWriter(Console.OpenStandardOutput(), utf8);
            o.NewLine = "\n";
            StreamReader i = new StreamReader(Console.OpenStandardInput(), utf8);
            new Host(desk, o, limit, delegate(int code) { Environment.Exit(code); }).Loop(i);
        }

        void Loop(TextReader input)
        {
            Thread worker = new Thread(Work);
            worker.IsBackground = true;
            worker.TrySetApartmentState(ApartmentState.MTA); // UI Automation wants a thread that owns no window
            worker.Start();
            Thread watch = new Thread(Watch);
            watch.IsBackground = true;
            watch.Start();
            string line;
            while ((line = ReadLine(input)) != null)
            {
                if (line.Trim().Length == 0) continue;
                Accept(line);
            }
            _hands.Stop(); // whoever was talking to us is gone: finish nothing more
            lock (_lock) { _closing = true; _queue.Clear(); Monitor.PulseAll(_lock); }
            worker.Join(1000);
            _exit(0);
        }

        static string ReadLine(TextReader r)
        {
            StringBuilder b = new StringBuilder();
            int c;
            while ((c = r.Read()) >= 0)
            {
                if (c == '\n') return b.ToString();
                if (b.Length <= LineMax) b.Append((char)c);
            }
            return b.Length > 0 ? b.ToString() : null;
        }

        void Accept(string line)
        {
            Job j = new Job();
            try
            {
                if (line.Length > LineMax) throw new HandsError("the request is too long");
                IDictionary<string, object> d = Json.Parse(line) as IDictionary<string, object>;
                if (d == null) throw new HandsError("the request must be an object");
                object id;
                if (!d.TryGetValue("id", out id) || !(id is double || id is string)) throw new HandsError("the request needs an id");
                j.Id = id;
                object cmd;
                d.TryGetValue("cmd", out cmd);
                int at = Array.IndexOf(Commands, cmd as string);
                if (at < 0) throw new HandsError("unknown command");
                foreach (string k in d.Keys)
                    if (k != "id" && k != "cmd" && Array.IndexOf(Fields[at], k) < 0) throw new HandsError("unknown field '" + Rules.Clean(k, 40) + "'");
                j.Cmd = Commands[at];
                j.Args = d;
                j.Limit = _limit > 0 ? _limit : Limits[at];
            }
            catch (HandsError e) { Fail(j, e.Message); return; }
            if (j.Cmd == "stop")
            {
                Dictionary<string, object> r = new Dictionary<string, object>();
                lock (_lock) r["was_busy"] = _now != null;
                _hands.Stop();
                Reply(j, r);
                return;
            }
            j.Epoch = _hands.Epoch;
            lock (_lock) { _queue.Enqueue(j); Monitor.PulseAll(_lock); }
        }

        void Work()
        {
            while (true)
            {
                Job j;
                lock (_lock)
                {
                    while (_queue.Count == 0) { if (_closing) return; Monitor.Wait(_lock); }
                    j = _queue.Dequeue();
                    j.Start = DateTime.UtcNow;
                    _now = j;
                }
                try { Reply(j, Handle(j)); }
                catch (HandsError e) { Fail(j, e.Message); }
                catch (Exception e) { Fail(j, "the app did not answer (" + e.GetType().Name + ")"); }
                lock (_lock) _now = null;
            }
        }

        Dictionary<string, object> Handle(Job j)
        {
            if (j.Cmd == "windows") return _hands.Windows();
            if (j.Cmd == "see") return _hands.See(j.Args);
            if (j.Cmd == "do") return _hands.Do(j.Args, j.Epoch);
            object v;
            if (j.Args.TryGetValue("refuse", out v) && v != null)
            {
                List<object> words = v as List<object>;
                if (words == null) throw new HandsError("'refuse' must be a list");
                foreach (object w in words)
                {
                    string s = (w as string ?? "").Trim();
                    if (s.Length < 3 || s.Length > 80) throw new HandsError("each word in 'refuse' must be 3 to 80 characters");
                    if (Rules.Extra.Count < 100) Rules.Extra.Add(s);
                }
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["host"] = "netie-hands";
            r["version"] = 1;
            r["session"] = _tag;
            return r;
        }

        void Watch()
        {
            while (true)
            {
                Thread.Sleep(50);
                Job j;
                lock (_lock) j = _now;
                if (j == null || (DateTime.UtcNow - j.Start).TotalMilliseconds < j.Limit) continue;
                Dictionary<string, object> r = new Dictionary<string, object>();
                r["ok"] = false;
                r["timeout"] = true;
                r["error"] = j.Cmd == "do"
                    ? "ran out of time; the step it was on may or may not have happened, so look before trying again"
                    : "the app did not answer in time";
                if (j.Cmd == "do") r["done"] = _hands.Log.Count;
                if (Reply(j, r)) _exit(3);
            }
        }

        void Fail(Job j, string why)
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["ok"] = false;
            r["error"] = why;
            Reply(j, r);
        }

        bool Reply(Job j, Dictionary<string, object> body)
        {
            lock (_out)
            {
                if (j.Answered) return false;
                j.Answered = true;
                Dictionary<string, object> r = new Dictionary<string, object>();
                r["id"] = j.Id;
                if (!body.ContainsKey("ok")) r["ok"] = true;
                foreach (KeyValuePair<string, object> kv in body) r[kv.Key] = kv.Value;
                if (j.Start != default(DateTime)) r["ms"] = (long)(DateTime.UtcNow - j.Start).TotalMilliseconds;
                _out.WriteLine(Json.Write(r));
                _out.Flush();
                return true;
            }
        }
    }
}
