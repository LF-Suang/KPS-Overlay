// KPS Overlay 独立设置编辑器核心模块（WinForms / .NET Framework 4.x）
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("KPS Overlay Settings")]
[assembly: System.Reflection.AssemblyProduct("KPS Overlay")]
[assembly: System.Reflection.AssemblyDescription(KPSOverlaySettings.UiText.Description)]

namespace KPSOverlaySettings
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool smoke = false, self = false, verify = false, edit = false, shot = false, layout = false, renderPv = false;
            string path = null, pvOut = null;
            for (int ai = 0; ai < args.Length; ai++)
            {
                string a = args[ai];
                if (a == "--selftest") self = true;
                else if (a == "--smoke") smoke = true;
                else if (a == "--verify") verify = true;
                else if (a == "--edittest") edit = true;
                else if (a == "--shot") shot = true;
                else if (a == "--layout") layout = true;
                else if (a == "--renderpreview") renderPv = true;
                else if (!a.StartsWith("-"))
                {
                    if (path == null) path = a;
                    else if (pvOut == null) pvOut = a;
                }
            }
            // A failed UI test must return a nonzero exit code instead of waiting for a dialog.
            if(self || verify || edit || layout || shot || renderPv)
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            if (self) return SelfTest.Run();
            if (path == null)
                path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
            if (verify) return SelfTest.Verify(path);
            if (edit) return SelfTest.EditTest(path);
            if (shot) { try { Native.SetProcessDPIAware(); } catch { } return SelfTest.Shot(path); }
            if (layout) return SelfTest.LayoutCheck(path);
            if (renderPv) return SelfTest.RenderPreview(path,
                pvOut ?? Path.Combine(Path.GetDirectoryName(path), "_preview.png"));
            if (args.Length > 0 && args[0] == "--findbackend")
            {
                IntPtr h = Native.FindWindow("KPSOverlayTray", null);
                Console.WriteLine("backend_hwnd=" + h.ToInt64());
                if (h != IntPtr.Zero)
                {
                    bool ok = Native.PostMessage(h, 0x8000 + 20, IntPtr.Zero, IntPtr.Zero);
                    Console.WriteLine("posted WM_APP+20 ok=" + ok);
                }
                return h != IntPtr.Zero ? 0 : 1;
            }
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (Array.IndexOf(args, "--overlay") >= 0)
                {
                    if (Native.FindWindow(null, "KPSOverlayDesktop") == IntPtr.Zero)
                        using (var overlay = new OverlayForm(path, Array.IndexOf(args, "--snapshot-on-close") >= 0)) Application.Run(overlay);
                }
                else if (smoke)
                {
                    using (MainForm f = new MainForm(path)) { f.SmokeClose(); Application.Run(f); }
                }
                else
                {
                    return SettingsApplication.Run(path);
                }
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(UiText.StartupError, Environment.NewLine, ex.Message),
                    UiText.DialogTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }

    static class SettingsApplication
    {
        internal const string Title = UiText.AppTitle;

        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")]
        static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr window);

        // Both executable names share the same editor in this Windows session.
        // The owner can be starting up and may not have created its handle yet.
        internal static int Run(string path)
        {
            using (var gate = new System.Threading.Mutex(false, @"Local\KPSOverlay-Settings")) {
                for (int attempt=0; attempt<100; attempt++) {
                    bool acquired;
                    try { acquired=gate.WaitOne(0); }
                    catch (System.Threading.AbandonedMutexException) { acquired=true; }
                    if (acquired) {
                        try {
                            using (var form=new MainForm(path,true)) Application.Run(form);
                            return 0;
                        } finally { gate.ReleaseMutex(); }
                    }
                    IntPtr window=Native.FindWindow(null,Title);
                    if (window!=IntPtr.Zero) {
                        if (IsIconic(window)) ShowWindowAsync(window,9); // SW_RESTORE
                        SetForegroundWindow(window);
                        return 0;
                    }
                    System.Threading.Thread.Sleep(40);
                }
            }
            return 1;
        }
    }

    static class Native
    {
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct CopyDataStruct
        {
            public IntPtr dwData;
            public int cbData;
            public IntPtr lpData;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref CopyDataStruct lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);

        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr hwnd,int msg,IntPtr wp,ref CopyDataStruct data,uint flags,uint timeout,out IntPtr result);

        const int WM_COPYDATA = 0x004A;
        const int KpModeData = 0x4B504D44; // "KPMD"

        [DllImport("user32.dll")]
        public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("imm32.dll")]
        public static extern IntPtr ImmAssociateContext(IntPtr hWnd, IntPtr hIMC);

        public static void DisableIme(IntPtr hwnd)
        {
            try { if (hwnd != IntPtr.Zero) ImmAssociateContext(hwnd, IntPtr.Zero); }
            catch { }
        }

        public static void NotifyBackend(string activateMode=null)
        {
            try
            {
                IntPtr h = FindWindow("KPSOverlayTray", null);
                if (h == IntPtr.Zero) return;
                if (String.IsNullOrEmpty(activateMode)) PostMessage(h, 0x8000 + 20, IntPtr.Zero, IntPtr.Zero);
                else {
                    // A new template must exist in the backend before its selection arrives.
                    IntPtr result;
                    if (SendMessageTimeout(h,0x8000+20,IntPtr.Zero,IntPtr.Zero,2,1000,out result)!=IntPtr.Zero)
                        NotifyBackendMode(activateMode);
                }
            }
            catch { }
        }

        public static void RequestReconnect()
        {
            try
            {
                IntPtr h = FindWindow("KPSOverlayTray", null);
                if (h != IntPtr.Zero) PostMessage(h, 0x8000 + 21, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        // Tell the backend which mode the user just selected so an OBS browser
        // source opened with ?mode=auto switches immediately (no config write).
        public static void NotifyBackendMode(string modeName)
        {
            if (string.IsNullOrEmpty(modeName)) return;
            IntPtr h = IntPtr.Zero;
            IntPtr mem = IntPtr.Zero;
            try
            {
                h = FindWindow("KPSOverlayTray", null);
                if (h == IntPtr.Zero) return;
                byte[] raw = Encoding.UTF8.GetBytes(modeName);
                mem = Marshal.AllocHGlobal(raw.Length + 1);
                Marshal.Copy(raw, 0, mem, raw.Length);
                Marshal.WriteByte(mem, raw.Length, 0);
                CopyDataStruct cds = new CopyDataStruct();
                cds.dwData = (IntPtr)KpModeData;
                cds.cbData = raw.Length + 1;
                cds.lpData = mem;
                IntPtr result;
                SendMessageTimeout(h,WM_COPYDATA,IntPtr.Zero,ref cds,2,1000,out result);
            }
            catch { }
            finally
            {
                if (mem != IntPtr.Zero) Marshal.FreeHGlobal(mem);
            }
        }
    }

    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(249, 249, 255);
        public static readonly Color Rail = Color.FromArgb(250, 251, 255);
        public static readonly Color Card = Color.White;
        public static readonly Color Line = Color.FromArgb(224, 230, 244);
        public static readonly Color Text = Color.FromArgb(26, 31, 46);
        public static readonly Color Muted = Color.FromArgb(108, 118, 138);
        public static readonly Color DefaultAccent = Color.FromArgb(86,76,242);
        public static Color Accent=DefaultAccent;
        public static Color OnAccent { get { return ColorUtil.TextOn(Accent); } }
        internal static Color Blend(Color a, Color b, int amount)
        {
            return Color.FromArgb((a.R*(100-amount)+b.R*amount)/100,(a.G*(100-amount)+b.G*amount)/100,(a.B*(100-amount)+b.B*amount)/100);
        }
        internal static void SetAccent(Color accent)
        {
            Accent=accent;
            AccentSoft=Blend(Color.White,Accent,10);
            AccentDark=Blend(Accent,Color.Black,12);
            while(AccentDark.R*299+AccentDark.G*587+AccentDark.B*114>112000)
                AccentDark=Blend(AccentDark,Color.Black,12);
        }
        public static Color AccentDark = Color.FromArgb(68, 64, 214);
        public static Color AccentSoft = Color.FromArgb(238, 237, 255);
        public static readonly Color Field = Color.FromArgb(244, 246, 252);
        public static readonly Color Ok = Color.FromArgb(36, 152, 102);
        public static readonly Color OkSoft = Color.FromArgb(232, 248, 240);
        public static readonly Color Warn = Color.FromArgb(196, 118, 24);
        public static readonly Color WarnSoft = Color.FromArgb(255, 245, 230);
        public static readonly Color Err = Color.FromArgb(199, 74, 74);

        public static readonly Font Ui, UiSmall, UiSmallBold, UiBold, UiTitle, UiSection, UiMono;
        public static readonly float DpiScale;

        static Theme()
        {
            float dpi = 96f;
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX; } catch { }
            DpiScale = Math.Max(1f, dpi / 96f);
            Ui = new Font("Microsoft YaHei UI", 9.25f, FontStyle.Regular, GraphicsUnit.Point);
            UiSmall = new Font("Microsoft YaHei UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
            UiSmallBold = new Font("Microsoft YaHei UI", 8.25f, FontStyle.Bold, GraphicsUnit.Point);
            UiBold = new Font("Microsoft YaHei UI", 9.25f, FontStyle.Bold, GraphicsUnit.Point);
            UiTitle = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold, GraphicsUnit.Point);
            UiSection = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold, GraphicsUnit.Point);
            UiMono = new Font("Consolas", 9.25f, FontStyle.Regular, GraphicsUnit.Point);
        }

        public static int Dpi(int px) { return (int)Math.Round(px * DpiScale); }
    }

    static class ColorUtil
    {
        public static Color Parse(object v, Color fallback)
        {
            string s = v as string;
            if (string.IsNullOrEmpty(s)) return fallback;
            s = s.Trim();
            if ((s.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase) || s.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase)) && s.EndsWith(")"))
            {
                int start = s.IndexOf('(') + 1;
                string[] parts = s.Substring(start, s.Length - start - 1).Split(',');
                int rr, gg, bb;
                double a = 1;
                if ((parts.Length == 3 || (parts.Length == 4 && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out a)))
                    && int.TryParse(parts[0], out rr) && int.TryParse(parts[1], out gg) && int.TryParse(parts[2], out bb)
                    && rr >= 0 && rr <= 255 && gg >= 0 && gg <= 255 && bb >= 0 && bb <= 255 && a >= 0 && a <= 1)
                    return Color.FromArgb((int)Math.Round(255 * a), rr, gg, bb);
                return fallback;
            }
            Color named = Color.FromName(s);
            if (named.IsKnownColor) return named;
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 3)
                s = new string(new char[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            int n;
            if (s.Length == 8 && int.TryParse(s.Substring(0, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n))
            {
                int a;
                if (int.TryParse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a))
                    return Color.FromArgb(a, (n >> 16) & 255, (n >> 8) & 255, n & 255);
            }
            if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n))
                return Color.FromArgb((n >> 16) & 255, (n >> 8) & 255, n & 255);
            return fallback;
        }

        public static string Hex(Color c)
        {
            if (c.A < 255)
            {
                string a = (c.A / 255.0).ToString("0.###", CultureInfo.InvariantCulture);
                return "rgba(" + c.R + "," + c.G + "," + c.B + "," + a + ")";
            }
            return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        public static Color Alpha(Color c, int a)
        {
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        public static Color TextOn(Color c)
        {
            double y = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
            return y > 150 ? Color.FromArgb(40, 44, 60) : Color.White;
        }
    }

    static class JsonOut
    {
        static readonly JavaScriptSerializer Ser = new JavaScriptSerializer();

        public static void Write(StringBuilder sb, object v, int indent)
        {
            JMap jm = v as JMap;
            if (jm != null)
            {
                if (jm.Count == 0) { sb.Append("{}"); return; }
                sb.Append('{');
                bool f0 = true;
                foreach (string key in jm.Order)
                {
                    if (!f0) sb.Append(',');
                    f0 = false;
                    sb.Append(Environment.NewLine);
                    sb.Append(' ', (indent + 1) * 2);
                    sb.Append(Ser.Serialize(key));
                    sb.Append(": ");
                    Write(sb, jm.V[key], indent + 1);
                }
                sb.Append(Environment.NewLine);
                sb.Append(' ', indent * 2);
                sb.Append('}');
                return;
            }
            if (v == null) { sb.Append("null"); return; }
            string s = v as string;
            if (s != null) { sb.Append(Ser.Serialize(s)); return; }
            if (v is bool) { sb.Append(((bool)v) ? "true" : "false"); return; }
            if (v is int || v is long) { sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); return; }
            if (v is decimal) { sb.Append(((decimal)v).ToString("0.################", CultureInfo.InvariantCulture)); return; }
            if (v is double)
            {
                double d = (double)v;
                if (Math.Abs(d - Math.Round(d)) < 1e-9)
                    sb.Append(((long)Math.Round(d)).ToString(CultureInfo.InvariantCulture));
                else
                    sb.Append(d.ToString("0.################", CultureInfo.InvariantCulture));
                return;
            }
            if (v is float) { Write(sb, (double)(float)v, indent); return; }
            Dictionary<string, object> map = v as Dictionary<string, object>;
            if (map != null)
            {
                if (map.Count == 0) { sb.Append("{}"); return; }
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> kv in map)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(Environment.NewLine);
                    sb.Append(' ', (indent + 1) * 2);
                    sb.Append(Ser.Serialize(kv.Key));
                    sb.Append(": ");
                    Write(sb, kv.Value, indent + 1);
                }
                sb.Append(Environment.NewLine);
                sb.Append(' ', indent * 2);
                sb.Append('}');
                return;
            }
            object[] arr = v as object[];
            if (arr != null)
            {
                if (arr.Length == 0) { sb.Append("[]"); return; }
                bool inline = true;
                foreach (object o in arr)
                    if (o is Dictionary<string, object> || o is JMap || o is object[]) { inline = false; break; }
                sb.Append('[');
                for (int i = 0; i < arr.Length; i++)
                {
                    if (i > 0) sb.Append(inline ? ", " : ",");
                    if (!inline)
                    {
                        sb.Append(Environment.NewLine);
                        sb.Append(' ', (indent + 1) * 2);
                    }
                    Write(sb, arr[i], indent + 1);
                }
                if (!inline)
                {
                    sb.Append(Environment.NewLine);
                    sb.Append(' ', indent * 2);
                }
                sb.Append(']');
                return;
            }
            ArrayList al = v as ArrayList;
            if (al != null) { Write(sb, al.ToArray(), indent); return; }
            if (v is IConvertible)
            {
                TypeCode t = ((IConvertible)v).GetTypeCode();
                if (t == TypeCode.Byte || t == TypeCode.SByte || t == TypeCode.Int16 ||
                    t == TypeCode.UInt16 || t == TypeCode.UInt32 || t == TypeCode.UInt64)
                {
                    sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
                    return;
                }
            }
            sb.Append(Ser.Serialize(v));
        }

        public static string ToText(object root)
        {
            StringBuilder sb = new StringBuilder();
            Write(sb, root, 0);
            sb.Append(Environment.NewLine);
            return sb.ToString();
        }
    }

    // 与 main.cpp 的 vkFor 保持一致
    static class KeyNames
    {
        static readonly Dictionary<string, int> Names = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { "SPACE", 0x20 }, { ",", 0xBC }, { "COMMA", 0xBC }, { ".", 0xBE },
            { "PERIOD", 0xBE }, { ";", 0xBA }, { "/", 0xBF }, { "'", 0xDE },
            { "[", 0xDB }, { "]", 0xDD }, { "\\", 0xDC }, { "-", 0xBD },
            { "=", 0xBB }, { "`", 0xC0 }, { "TAB", 0x09 }, { "BACKSPACE", 0x08 },
            { "LEFT", 0x25 }, { "RIGHT", 0x27 }, { "UP", 0x26 }, { "DOWN", 0x28 },
            { "LSHIFT", 0xA0 }, { "RSHIFT", 0xA1 }, { "ENTER", 0x0D },
            { "LCTRL", 0xA2 }, { "RCTRL", 0xA3 }, { "LALT", 0xA4 }, { "RALT", 0xA5 }
        };

        public static readonly string[] PreferredNames = new string[]
        {
            "Space", ",", ".", ";", "/", "'", "[", "]", "\\", "-", "=", "`",
            "Tab", "Backspace", "Left", "Right", "Up", "Down",
            "LShift", "RShift", "LCtrl", "RCtrl", "LAlt", "RAlt", "Enter"
        };

        public static int VkFor(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return -1;
            string s = raw.Trim().ToUpperInvariant();
            if (s.Length == 1)
            {
                char c = s[0];
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return c;
            }
            int v;
            if (Names.TryGetValue(s, out v)) return v;
            if (s.Length > 2 && s.StartsWith("0X"))
            {
                int hex;
                if (int.TryParse(s.Substring(2), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out hex) && hex > 0 && hex < 255)
                    return hex;
            }
            return -1;
        }
    }

    sealed class JMap
    {
        public readonly List<string> Order = new List<string>();
        public readonly Dictionary<string, object> V = new Dictionary<string, object>(StringComparer.Ordinal);

        public int Count { get { return Order.Count; } }
        public bool Has(string k) { return V.ContainsKey(k); }

        public object Get(string k)
        {
            object o;
            return V.TryGetValue(k, out o) ? o : null;
        }

        public string Str(string k, string d)
        {
            object o = Get(k);
            return o is string ? (string)o : d;
        }

        public double Num(string k, double d)
        {
            object o = Get(k);
            if (o is double || o is float) return Convert.ToDouble(o, CultureInfo.InvariantCulture);
            if (o is decimal) return (double)(decimal)o;
            if (o is int || o is long) return Convert.ToDouble(o, CultureInfo.InvariantCulture);
            double r;
            string s = o as string;
            if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out r)) return r;
            return d;
        }

        public bool Bool(string k, bool d)
        {
            object o = Get(k);
            return o is bool ? (bool)o : d;
        }

        public void Set(string k, object value)
        {
            if (!V.ContainsKey(k)) Order.Add(k);
            V[k] = value;
        }

        public void Remove(string k)
        {
            if (V.Remove(k)) Order.Remove(k);
        }

        public JMap Clone()
        {
            JMap c = new JMap();
            foreach (string k in Order) c.Set(k, ConfigStore.DeepClone(V[k]));
            return c;
        }

        public static JMap FromDict(Dictionary<string, object> d)
        {
            JMap m = new JMap();
            foreach (KeyValuePair<string, object> kv in d)
                m.Set(kv.Key, ConfigStore.ConvertValue(kv.Value));
            return m;
        }
    }

    sealed class ConfigStore
    {
        public JMap Root;
        public string Path;
        public bool Existed;

        public static JMap Stats(JMap root)
        {
            JMap s = root.Get("stats") as JMap;
            if (s == null) { s = new JMap(); root.Set("stats", s); }
            return s;
        }

        public static JMap Modes(JMap root)
        {
            JMap s = root.Get("modes") as JMap;
            if (s == null) { s = new JMap(); root.Set("modes", s); }
            return s;
        }

        public static object DeepClone(object v)
        {
            JMap m = v as JMap;
            if (m != null) return m.Clone();
            object[] a = v as object[];
            if (a != null)
            {
                object[] r = new object[a.Length];
                for (int i = 0; i < a.Length; i++) r[i] = DeepClone(a[i]);
                return r;
            }
            return v;
        }

        public static object ConvertValue(object raw)
        {
            if (raw == null) return null;
            Dictionary<string, object> map = raw as Dictionary<string, object>;
            if (map != null) return JMap.FromDict(map);
            ArrayList al = raw as ArrayList;
            if (al != null) raw = al.ToArray();
            object[] arr = raw as object[];
            if (arr != null)
            {
                object[] r = new object[arr.Length];
                for (int i = 0; i < arr.Length; i++) r[i] = ConvertValue(arr[i]);
                return r;
            }
            if (raw is int) return (double)(int)raw;
            if (raw is long) return (double)(long)raw;
            return raw;
        }

        public static ConfigStore Load(string path)
        {
            ConfigStore cs = new ConfigStore();
            cs.Path = path;
            cs.Existed = File.Exists(path);
            JMap root = null;
            if (cs.Existed)
            {
                string text = File.ReadAllText(path, new UTF8Encoding(false));
                root = ParseRoot(text);
            }
            if (root == null) root = new JMap();
            Stats(root);
            JMap modes=Modes(root);
            foreach(string name in modes.Order) {
                var mode=modes.Get(name) as JMap;
                var keys=mode==null ? null : mode.Get("keys") as object[];
                if(keys==null) continue;
                for(int i=0;i<keys.Length;i++) if(keys[i] is string) keys[i]=((string)keys[i]).Trim();
            }
            GameRoutes.Migrate(root);
            cs.Root = root;
            return cs;
        }

        internal static JMap ParseRoot(string text)
        {
            var parser = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            var root = ConvertValue(parser.DeserializeObject(text)) as JMap;
            if (root == null) throw new FormatException(UiText.InvalidRoot);
            return root;
        }

        public string Serialize()
        {
            return JsonOut.ToText(Root);
        }

        public string Save()
        {
            string text = Serialize();
            string full = System.IO.Path.GetFullPath(Path);
            string dir = System.IO.Path.GetDirectoryName(full);
            string name = System.IO.Path.GetFileName(full);
            string tmp = System.IO.Path.Combine(dir, "." + name + "." + Guid.NewGuid().ToString("N") + ".tmp");
            string bak = full + ".bak";
            try
            {
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                bool exists = File.Exists(full);
                if (exists) File.Replace(tmp, full, bak);
                else File.Move(tmp, full);
                Existed = true;
                return exists ? bak : null;
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

    }

    sealed class ValidateResult
    {
        public readonly List<string> Errors = new List<string>();
        public bool Ok { get { return Errors.Count == 0; } }
    }

    static class Validator
    {
        public static ValidateResult Check(JMap root)
        {
            ValidateResult r = new ValidateResult();
            JMap modes = ConfigStore.Modes(root);
            if (modes.Count == 0) r.Errors.Add(UiText.CreateTemplateFirst);

            foreach (string name in modes.Order)
            {
                JMap m = modes.Get(name) as JMap;
                if (m == null) { r.Errors.Add(string.Format(UiText.InvalidTemplate, name)); continue; }
                object[] keys = m.Get("keys") as object[];
                if (keys == null || keys.Length == 0)
                {
                    r.Errors.Add(string.Format(UiText.EmptyTemplate, name));
                    continue;
                }
                HashSet<int> seen = new HashSet<int>();
                foreach (object o in keys)
                {
                    string ks = o as string;
                    if (ks == null) { r.Errors.Add(string.Format(UiText.InvalidKeyType, name)); continue; }
                    int vk = KeyNames.VkFor(ks);
                    if (vk < 0) r.Errors.Add(string.Format(UiText.UnknownKey, name, ks));
                    else if (!seen.Add(vk))
                        r.Errors.Add(string.Format(UiText.DuplicateKey, name, ks));
                }
                string align = m.Str("align", "center").ToLowerInvariant();
                if (align != "left" && align != "center" && align != "right")
                    r.Errors.Add(string.Format(UiText.InvalidAlignment, name));
            }

            GameRoutes.Validate(root,r);
            string def = root.Str("defaultMode", null);
            if (def == null || !modes.Has(def))
                r.Errors.Add(UiText.MissingDefault);
            return r;
        }
    }
}
