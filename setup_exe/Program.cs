using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Flan's BN tam türkçe kurulum")]
[assembly: AssemblyDescription("Flan's BN tam türkçe kurulum")]
[assembly: AssemblyCompany("Astrolyne Fansub")]
[assembly: AssemblyProduct("TR Yama")]
[assembly: AssemblyCopyright("Copyright © 2026 Astrolyne Fansub")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0")]
[assembly: ComVisible(false)]

namespace FlansBN.TurkishSetup
{
    /// <summary>
    /// Authentic Flan's BN pure OLED (#000000) palette + Flandre's 7-crystal accents.
    /// Exact colors pulled from Flan_BN.UI.Px & RogueEventSkin.
    /// </summary>
    internal static class Palette
    {
        public static readonly Color ChromaKey   = Color.FromArgb(255, 0, 255);
        public static readonly Color OledBlack   = Color.FromArgb(0, 0, 0);
        public static readonly Color InkDark     = Color.FromArgb(14, 12, 16);   // Px.INK
        public static readonly Color BorderDim   = Color.FromArgb(72, 68, 70);   // Px.FAINT
        public static readonly Color BorderMid   = Color.FromArgb(136, 130, 124);
        public static readonly Color InkPri      = Color.FromArgb(240, 230, 214);// Px.PRI
        public static readonly Color InkChoice   = Color.FromArgb(208, 198, 184);
        public static readonly Color InkHead     = Color.FromArgb(156, 148, 140);// Px.HEAD
        public static readonly Color InkNote     = Color.FromArgb(114, 108, 102);// Px.NOTE
        public static readonly Color Red         = Color.FromArgb(234, 54, 66);  // Px.RED
        public static readonly Color RedHi       = Color.FromArgb(255, 92, 106);
        public static readonly Color RedDark     = Color.FromArgb(132, 18, 34);
        public static readonly Color Gold        = Color.FromArgb(255, 214, 96);
        public static readonly Color Cyan        = Color.FromArgb(100, 224, 238);
        public static readonly Color Green       = Color.FromArgb(112, 232, 144);
        public static readonly Color Violet      = Color.FromArgb(204, 138, 255);

        public static readonly Color[] Crystals = new[]
        {
            Color.FromArgb(255, 76, 94),   // Ruby
            Color.FromArgb(255, 162, 74),  // Amber
            Color.FromArgb(255, 222, 96),  // Gold
            Color.FromArgb(112, 234, 146), // Mint
            Color.FromArgb(96, 228, 240),  // Cyan
            Color.FromArgb(116, 164, 255), // Sapphire
            Color.FromArgb(206, 138, 255)  // Violet
        };
    }

    /// <summary>
    /// Authentic Flan's BN UI & book-flip sound effects played asynchronously from memory
    /// via winmm.dll PlaySound (zero external DLLs, instant playback, muteable anytime).
    /// </summary>
    internal static class SoundBank
    {
        [DllImport("winmm.dll", SetLastError = false)]
        private static extern bool PlaySound(byte[] pszSound, IntPtr hmod, uint fdwSound);

        private const uint SND_MEMORY   = 0x0004;
        private const uint SND_ASYNC    = 0x0001;
        private const uint SND_NODEFAULT = 0x0002;
        private const uint SND_NOWAIT   = 0x2000;

        private static bool _loaded;
        private static bool _muted;
        private static byte[] _sfxBook;
        private static byte[] _sfxFlip;
        private static byte[] _sfxHover;
        private static byte[] _sfxDone;
        private static DateTime _lastHover = DateTime.MinValue;

        public static bool Muted
        {
            get { return _muted; }
            set { _muted = value; }
        }

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            var asm = Assembly.GetExecutingAssembly();
            _sfxBook  = LoadDeflate(asm, "sfx_book.deflate");
            _sfxFlip  = LoadDeflate(asm, "sfx_flip.deflate");
            _sfxHover = LoadDeflate(asm, "sfx_hover.deflate");
            _sfxDone  = LoadDeflate(asm, "sfx_done.deflate");
        }

        private static byte[] LoadDeflate(Assembly asm, string res)
        {
            try
            {
                using (var s = asm.GetManifestResourceStream(res))
                {
                    if (s == null) return null;
                    using (var ds = new DeflateStream(s, CompressionMode.Decompress))
                    using (var ms = new MemoryStream())
                    {
                        ds.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            catch { return null; }
        }

        private static void PlayBytes(byte[] wav)
        {
            if (_muted || wav == null || wav.Length < 44) return;
            try { PlaySound(wav, IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT | SND_NOWAIT); }
            catch { }
        }

        public static void PlayBookOpen() { EnsureLoaded(); PlayBytes(_sfxBook); }
        public static void PlayPageFlip() { EnsureLoaded(); PlayBytes(_sfxFlip); }
        public static void PlayDone()     { EnsureLoaded(); PlayBytes(_sfxDone); }
        public static void PlayHover()
        {
            if (_muted) return;
            var now = DateTime.UtcNow;
            if ((now - _lastHover).TotalMilliseconds < 65) return;
            _lastHover = now;
            EnsureLoaded();
            PlayBytes(_sfxHover);
        }
    }

    /// <summary>
    /// Loads embedded Flan's BN LanaPixel.ttf into BOTH GDI and GDI+, and implements
    /// Flan's BN's exact pixel-art primitives (Px.Hsh, PxLayer.Bar2, PxLayer.Bar, DotsH).
    /// </summary>
    internal static class GameFont
    {
        [DllImport("gdi32.dll")]
        private static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, [In] ref uint pcFonts);

        private static PrivateFontCollection _pfc;
        private static FontFamily _family;
        private static IntPtr _gdiHandle = IntPtr.Zero;
        private static IntPtr _memPtr = IntPtr.Zero;

        public static FontFamily Family
        {
            get { EnsureLoaded(); return _family; }
        }

        public static void EnsureLoaded()
        {
            if (_family != null) return;
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var rawStream = asm.GetManifestResourceStream("lanapixel.deflate"))
                {
                    if (rawStream != null)
                    {
                        byte[] ttfBytes;
                        using (var ds = new DeflateStream(rawStream, CompressionMode.Decompress))
                        using (var ms = new MemoryStream())
                        {
                            ds.CopyTo(ms);
                            ttfBytes = ms.ToArray();
                        }
                        _memPtr = Marshal.AllocCoTaskMem(ttfBytes.Length);
                        Marshal.Copy(ttfBytes, 0, _memPtr, ttfBytes.Length);

                        uint fontCount = 0;
                        _gdiHandle = AddFontMemResourceEx(_memPtr, (uint)ttfBytes.Length, IntPtr.Zero, ref fontCount);

                        _pfc = new PrivateFontCollection();
                        _pfc.AddMemoryFont(_memPtr, ttfBytes.Length);
                        if (_pfc.Families.Length > 0)
                            _family = _pfc.Families[0];
                    }
                }
            }
            catch { }
            if (_family == null) _family = FontFamily.GenericMonospace;
        }

        public static Font Create(float pixelSize)
        {
            return new Font(Family, pixelSize, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static StringFormat TypographicMeasure()
        {
            var sf = new StringFormat(StringFormat.GenericTypographic);
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            return sf;
        }

        /// <summary>Exact port of Flan_BN.UI.Px.Hsh(y, seed) for authentic scanline brush edges!</summary>
        public static double PxHsh(int y, int seed)
        {
            double n = Math.Sin(y * 12.9898 + seed * 78.233) * 43758.5453;
            return n - Math.Floor(n);
        }

        /// <summary>
        /// Exact port of Flan_BN.UI.PxLayer.Bar2 (Main Menu hover effect!):
        /// Jagged 2px scanline pixel brush expanding outward from center with 8Hz living shimmer.
        /// </summary>
        public static void DrawPxBar2(Graphics g, int x0, int x1, int y0, int y1, Color c, int seed)
        {
            if (x1 <= x0 + 8) return;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            const int px = 2; // 2x crisp pixel scale matching 640x360 -> desktop
            int rowIdx = 0;
            using (var br = new SolidBrush(c))
            {
                for (int y = y0; y <= y1 - px; y += px)
                {
                    bool even = (rowIdx & 1) == 0;
                    int s = 9 + (seed & 1);
                    int leftJag  = (int)((even ? 5.5 : 2.5) * PxHsh(rowIdx, s) + (even ? 1.0 : 0.0)) * px;
                    int rightJag = (int)((even ? 5.5 : 2.5) * PxHsh(rowIdx + 1, s) + (even ? 1.0 : 0.0)) * px;
                    int lx = x0 + 6 * px - leftJag;
                    int rx = x1 - 6 * px + rightJag;
                    if (rx > lx)
                        g.FillRectangle(br, lx, y, rx - lx, px);
                    rowIdx++;
                }
            }
            g.SmoothingMode = old;
        }

        /// <summary>
        /// Exact port of Flan_BN.UI.PxLayer.Bar (Settings / Story choice hover effect!):
        /// Solid crisp bar sweeping left-to-right with jagged scanline brush right tip.
        /// </summary>
        public static void DrawPxBar(Graphics g, int x0, int x1, int y0, int y1, Color c, int seed)
        {
            if (x1 <= x0 + 4) return;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            const int px = 2;
            int tailW = 8 * px;
            int solidEnd = Math.Max(x0, x1 - tailW);
            using (var br = new SolidBrush(c))
            {
                if (solidEnd > x0)
                    g.FillRectangle(br, x0, y0, solidEnd - x0, Math.Max(1, y1 - y0));

                int rowIdx = 0;
                int s = 9 + (seed & 1);
                for (int y = y0; y <= y1 - px; y += px)
                {
                    bool even = (rowIdx & 1) == 0;
                    int jag = (int)((even ? 7.0 : 3.5) * PxHsh(rowIdx, s) + (even ? 2.0 : 0.0)) * px;
                    int rx = Math.Min(x1, solidEnd + jag);
                    if (rx > solidEnd)
                        g.FillRectangle(br, solidEnd, y, rx - solidEnd, px);
                    rowIdx++;
                }
            }
            g.SmoothingMode = old;
        }

        public static void DrawPixelDiamond(Graphics g, int cx, int cy, int r, Color color, bool filled)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var br = new SolidBrush(color))
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    int span = r - Math.Abs(dy);
                    if (filled)
                    {
                        g.FillRectangle(br, cx - span, cy + dy, span * 2 + 1, 1);
                    }
                    else
                    {
                        g.FillRectangle(br, cx - span, cy + dy, 2, 1);
                        if (span > 0)
                            g.FillRectangle(br, cx + span - 1, cy + dy, 2, 1);
                    }
                }
            }
            g.SmoothingMode = old;
        }

        public static void DrawDottedLine(Graphics g, int x0, int x1, int y, Color color, int step, int dot)
        {
            if (x1 <= x0) return;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var br = new SolidBrush(color))
            {
                for (int x = x0; x <= x1 - dot; x += step)
                    g.FillRectangle(br, x, y, dot, 2);
            }
            g.SmoothingMode = old;
        }

        public static void DrawCrystalTitle(Graphics g, string text, Font font, float centerX, float y, float reveal01)
        {
            if (reveal01 <= 0.01f) return;
            using (var sf = TypographicMeasure())
            {
                float totalW = 0f;
                var widths = new float[text.Length];
                for (int i = 0; i < text.Length; i++)
                {
                    string ch = text.Substring(i, 1);
                    float w = (ch == " ") ? font.Size * 0.34f : g.MeasureString(ch, font, 1000, sf).Width + 1.5f;
                    widths[i] = w;
                    totalW += w;
                }

                float x = (float)Math.Round(centerX - totalW / 2f);
                int colorIdx = 0;
                for (int i = 0; i < text.Length; i++)
                {
                    string ch = text.Substring(i, 1);
                    float charStart = (i / (float)Math.Max(1, text.Length)) * 0.55f;
                    float q = Math.Max(0f, Math.Min(1f, (reveal01 - charStart) / 0.45f));
                    if (ch != " " && q > 0.01f)
                    {
                        Color c = Palette.Crystals[colorIdx % Palette.Crystals.Length];
                        colorIdx++;
                        float dy = (1f - q) * 8f;
                        int aMain = (int)(q * 255);
                        int aGlow = (int)(q * 110);
                        using (var brGlow = new SolidBrush(Color.FromArgb(aGlow, Palette.RedDark)))
                            g.DrawString(ch, font, brGlow, x + 2f, y + dy + 2f, sf);
                        using (var br = new SolidBrush(Color.FromArgb(aMain, c)))
                            g.DrawString(ch, font, br, x, y + dy, sf);
                    }
                    else if (ch != " ")
                    {
                        colorIdx++;
                    }
                    x += widths[i];
                }
            }
        }

        public static void DrawMenuGlowText(Graphics g, string text, Font font, Color mainColor, Color glowColor, float x, float y, bool centered, float alpha01)
        {
            if (alpha01 <= 0.01f) return;
            using (var sf = TypographicMeasure())
            {
                float drawX = x;
                if (centered)
                {
                    float w = g.MeasureString(text, font, 1000, sf).Width;
                    drawX = (float)Math.Round(x - w / 2f);
                }
                int aM = (int)(alpha01 * mainColor.A);
                int aG = (int)(alpha01 * 140);
                using (var brG = new SolidBrush(Color.FromArgb(aG, glowColor)))
                    g.DrawString(text, font, brG, drawX + 2f, y + 2f, sf);
                using (var br = new SolidBrush(Color.FromArgb(aM, mainColor)))
                    g.DrawString(text, font, br, drawX, y, sf);
            }
        }
    }

    internal static class InstallerCore
    {
        public const string MainVersion = "1.0";
        public const string SecretVersion = "1.0";
        public const string CurlyGameName = "Flan\u2018s BN";
        public const string AsciiGameName = "Flan's BN";

        private static readonly string[] AllowRemoveFiles = {
            ".doorstop_version",
            "doorstop_config.ini",
            "winhttp.dll",
            @"BepInEx\LogOutput.log",
            @"BepInEx\LogOutput.log.1",
            @"BepInEx\ErrorLog.log",
            @"BepInEx\config\BepInEx.cfg"
        };

        public static string AutoDetectGameDir()
        {
            var candidates = new List<string>();
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    string steamPath = key != null ? key.GetValue("SteamPath") as string : null;
                    if (!string.IsNullOrWhiteSpace(steamPath))
                    {
                        string norm = steamPath.Replace("/", "\\");
                        candidates.Add(Path.Combine(norm, @"steamapps\common", CurlyGameName));
                        candidates.Add(Path.Combine(norm, @"steamapps\common", AsciiGameName));

                        string vdf = Path.Combine(norm, @"steamapps\libraryfolders.vdf");
                        if (File.Exists(vdf))
                        {
                            string content = File.ReadAllText(vdf);
                            foreach (Match m in Regex.Matches(content, "\"path\"\\s*\"([^\"]+)\""))
                            {
                                string lib = m.Groups[1].Value.Replace("\\\\", "\\");
                                candidates.Add(Path.Combine(lib, @"steamapps\common", CurlyGameName));
                                candidates.Add(Path.Combine(lib, @"steamapps\common", AsciiGameName));
                            }
                        }
                    }
                }
            }
            catch { }

            foreach (string drv in new[] { "C:", "D:", "E:", "F:", "G:" })
            {
                candidates.Add(drv + @"\SteamLibrary\steamapps\common\" + CurlyGameName);
                candidates.Add(drv + @"\SteamLibrary\steamapps\common\" + AsciiGameName);
                candidates.Add(drv + @"\Program Files (x86)\Steam\steamapps\common\" + CurlyGameName);
            }

            foreach (string c in candidates)
            {
                try
                {
                    if (File.Exists(Path.Combine(c, "Flan's BN.exe")))
                        return Path.GetFullPath(c);
                }
                catch { }
            }
            return string.Empty;
        }

        public static bool IsValidGameDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try { return File.Exists(Path.Combine(dir, "Flan's BN.exe")); }
            catch { return false; }
        }

        public static bool HasSecretRoom(string dir)
        {
            if (!IsValidGameDir(dir)) return false;
            try { return File.Exists(Path.Combine(dir, "Secret", "TheSecretRoom.exe")); }
            catch { return false; }
        }

        public static bool IsPatchInstalled(string dir)
        {
            if (!IsValidGameDir(dir)) return false;
            try { return File.Exists(Path.Combine(dir, @"BepInEx\plugins\FlansBN_Turkish\FlansBN.Turkish.dll")); }
            catch { return false; }
        }

        public static bool IsSecretPatchInstalled(string dir)
        {
            if (!HasSecretRoom(dir)) return false;
            try { return File.Exists(Path.Combine(dir, @"Secret\BepInEx\plugins\FlansBN_SecretTurkish\FlansBN.SecretTurkish.dll")); }
            catch { return false; }
        }

        public static string GetRunningGameProcess()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("Flan's BN"))
                    return "Flan's BN.exe";
                foreach (var p in Process.GetProcessesByName("TheSecretRoom"))
                    return "TheSecretRoom.exe";
            }
            catch { }
            return null;
        }

        public static void InstallOrRepair(string gameDir, bool installSecret, Action<int, string> report)
        {
            if (!IsValidGameDir(gameDir))
                throw new InvalidOperationException("Seçilen klasörde 'Flan's BN.exe' bulunamadı.");

            string running = GetRunningGameProcess();
            if (running != null)
                throw new InvalidOperationException(running + " şu anda çalışıyor! Lütfen önce oyunu kapatın.");

            var asm = Assembly.GetExecutingAssembly();
            using (var resStream = asm.GetManifestResourceStream("payload.zip"))
            {
                if (resStream == null)
                    throw new InvalidOperationException("Gömülü yama arşivi (payload.zip) bulunamadı.");

                using (var archive = new ZipArchive(resStream, ZipArchiveMode.Read))
                {
                    var mainCopies = new List<Tuple<ZipArchiveEntry, string>>();
                    var secCopies = new List<Tuple<ZipArchiveEntry, string>>();
                    string expectedMainDllHash = null;
                    string expectedSecDllHash = null;

                    string secretDir = Path.Combine(gameDir, "Secret");
                    bool doSecret = installSecret && File.Exists(Path.Combine(secretDir, "TheSecretRoom.exe"));

                    foreach (var entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string full = entry.FullName.Replace('\\', '/');

                        if (full == "payload/.doorstop_version" || full == "payload/doorstop_config.ini" || full == "payload/winhttp.dll")
                        {
                            string fn = full.Substring("payload/".Length);
                            mainCopies.Add(Tuple.Create(entry, Path.Combine(gameDir, fn)));
                            if (doSecret) secCopies.Add(Tuple.Create(entry, Path.Combine(secretDir, fn)));
                        }
                        else if (full.StartsWith("payload/BepInEx/core/", StringComparison.OrdinalIgnoreCase))
                        {
                            string rel = full.Substring("payload/".Length).Replace('/', '\\');
                            mainCopies.Add(Tuple.Create(entry, Path.Combine(gameDir, rel)));
                            if (doSecret) secCopies.Add(Tuple.Create(entry, Path.Combine(secretDir, rel)));
                        }
                        else if (full.StartsWith("payload/BepInEx/plugins/FlansBN_Turkish/", StringComparison.OrdinalIgnoreCase))
                        {
                            string rel = full.Substring("payload/".Length).Replace('/', '\\');
                            mainCopies.Add(Tuple.Create(entry, Path.Combine(gameDir, rel)));
                        }
                        else if (doSecret && full.StartsWith("payload_secret/BepInEx/plugins/FlansBN_SecretTurkish/", StringComparison.OrdinalIgnoreCase))
                        {
                            string rel = full.Substring("payload_secret/".Length).Replace('/', '\\');
                            secCopies.Add(Tuple.Create(entry, Path.Combine(secretDir, rel)));
                        }
                    }

                    int total = mainCopies.Count + secCopies.Count;
                    if (total == 0)
                        throw new InvalidOperationException("Arşiv içinde geçerli kurulum dosyası bulunamadı.");

                    report(5, "Eski eklenti klasörü temizleniyor...");
                    string oldMainPlug = Path.Combine(gameDir, @"BepInEx\plugins\FlansBN_Turkish");
                    if (Directory.Exists(oldMainPlug))
                        Directory.Delete(oldMainPlug, true);

                    if (doSecret)
                    {
                        string oldSecPlug = Path.Combine(secretDir, @"BepInEx\plugins\FlansBN_SecretTurkish");
                        if (Directory.Exists(oldSecPlug))
                            Directory.Delete(oldSecPlug, true);
                    }

                    int done = 0;
                    foreach (var pair in mainCopies)
                    {
                        string dst = pair.Item2;
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        using (var es = pair.Item1.Open())
                        using (var fs = File.Create(dst))
                        {
                            es.CopyTo(fs);
                        }
                        if (dst.EndsWith("FlansBN.Turkish.dll", StringComparison.OrdinalIgnoreCase))
                            expectedMainDllHash = Sha256File(dst);
                        done++;
                        if (done % 6 == 0 || done == mainCopies.Count)
                        {
                            int pct = 10 + (int)(done * 75.0 / total);
                            report(pct, "Ana oyun kuruluyor (" + done + "/" + mainCopies.Count + ")...");
                        }
                    }

                    if (doSecret)
                    {
                        int sDone = 0;
                        foreach (var pair in secCopies)
                        {
                            string dst = pair.Item2;
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            using (var es = pair.Item1.Open())
                            using (var fs = File.Create(dst))
                            {
                                es.CopyTo(fs);
                            }
                            if (dst.EndsWith("FlansBN.SecretTurkish.dll", StringComparison.OrdinalIgnoreCase))
                                expectedSecDllHash = Sha256File(dst);
                            sDone++;
                            done++;
                            if (sDone % 6 == 0 || sDone == secCopies.Count)
                            {
                                int pct = 10 + (int)(done * 80.0 / total);
                                report(pct, "Secret Room kuruluyor (" + sDone + "/" + secCopies.Count + ")...");
                            }
                        }
                    }

                    report(95, "Dosya bütünlüğü doğrulanıyor...");
                    string installedMain = Path.Combine(gameDir, @"BepInEx\plugins\FlansBN_Turkish\FlansBN.Turkish.dll");
                    if (!File.Exists(installedMain) || string.IsNullOrEmpty(expectedMainDllHash))
                        throw new IOException("FlansBN.Turkish.dll doğrulanamadı.");

                    if (doSecret && string.IsNullOrEmpty(expectedSecDllHash))
                        throw new IOException("FlansBN.SecretTurkish.dll doğrulanamadı.");

                    report(100, doSecret
                        ? "Kurulum tamamlandı! (Ana oyun + Secret Room)"
                        : "Kurulum tamamlandı! (Ana oyun)");
                }
            }
        }

        public static void Uninstall(string gameDir, Action<int, string> report)
        {
            if (!IsValidGameDir(gameDir))
                throw new InvalidOperationException("Seçilen klasörde 'Flan's BN.exe' bulunamadı.");

            string running = GetRunningGameProcess();
            if (running != null)
                throw new InvalidOperationException(running + " şu anda çalışıyor! Lütfen önce oyunu kapatın.");

            report(20, "Ana oyundan yama dosyaları kaldırılıyor...");
            int removed = RemoveFromBase(gameDir, "FlansBN_Turkish");

            string secretDir = Path.Combine(gameDir, "Secret");
            if (Directory.Exists(secretDir))
            {
                report(65, "Secret Room'dan yama dosyaları kaldırılıyor...");
                removed += RemoveFromBase(secretDir, "FlansBN_SecretTurkish");
            }

            report(100, removed > 0
                ? "Kaldırma tamamlandı (" + removed + " öğe silindi). Kayıtlar ve orijinal dosyalar korundu."
                : "Kaldırılacak yama dosyası bulunamadı.");
        }

        private static int RemoveFromBase(string baseDir, string pluginFolder)
        {
            int count = 0;
            foreach (string rel in AllowRemoveFiles)
            {
                string fp = Path.Combine(baseDir, rel);
                if (File.Exists(fp))
                {
                    File.Delete(fp);
                    count++;
                }
            }

            string bepDir = Path.Combine(baseDir, "BepInEx");
            if (Directory.Exists(bepDir))
            {
                foreach (string pl in Directory.GetFiles(bepDir, "preloader_*.log"))
                {
                    File.Delete(pl);
                    count++;
                }
            }

            string[] allowDirs = {
                @"BepInEx\plugins\" + pluginFolder,
                @"BepInEx\core",
                @"BepInEx\cache",
                @"BepInEx\patchers"
            };
            foreach (string rel in allowDirs)
            {
                string dp = Path.Combine(baseDir, rel);
                if (Directory.Exists(dp))
                {
                    Directory.Delete(dp, true);
                    count++;
                }
            }

            foreach (string rel in new[] { @"BepInEx\plugins", @"BepInEx\config", "BepInEx" })
            {
                string dp = Path.Combine(baseDir, rel);
                if (Directory.Exists(dp) && Directory.GetFileSystemEntries(dp).Length == 0)
                {
                    Directory.Delete(dp, false);
                    count++;
                }
            }
            return count;
        }

        public static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                byte[] h = sha.ComputeHash(fs);
                return BitConverter.ToString(h).Replace("-", string.Empty);
            }
        }
    }

    /// <summary>
    /// Monochrome Black & White OLED rotating Yin-Yang Energy Orb button framed by
    /// Flan's BN's authentic notched pixel energy_disc rim and LanaPixel typography.
    /// </summary>
    internal sealed class OledYinYangOrbButton : Control
    {
        private string _labelText = "KUR";
        private string _subText = "";
        private readonly Bitmap _notchedRim;
        private float _hoverAnim;
        private float _spinSpeed = 0.55f;

        public string LabelText { get { return _labelText; } set { _labelText = value; } }
        public string SubText { get { return _subText; } set { _subText = value; } }
        public float Phase { get; set; }
        public bool IsHover { get; private set; }
        public bool IsPressed { get; private set; }

        public OledYinYangOrbButton(Bitmap notchedRim)
        {
            _notchedRim = notchedRim;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Palette.OledBlack;
            Cursor = Cursors.Hand;
            Size = new Size(160, 160);
        }

        public void TickAnimation(bool busy)
        {
            float targetHover = (Enabled && IsHover) ? 1f : 0f;
            _hoverAnim += (targetHover - _hoverAnim) * 0.18f;
            float targetSpeed = busy ? 4.6f : ((Enabled && IsHover) ? 2.2f : 0.55f);
            _spinSpeed += (targetSpeed - _spinSpeed) * 0.12f;
            Phase = (Phase + _spinSpeed) % 360f;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            IsHover = true;
            if (Enabled) SoundBank.PlayHover();
            base.OnMouseEnter(e);
        }
        protected override void OnMouseLeave(EventArgs e) { IsHover = false; IsPressed = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { IsPressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { IsPressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Palette.OledBlack);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float cx = Width / 2f;
            float cy = Height / 2f + (IsPressed ? 2f : 0f);
            float rimSz = Math.Min(Width, Height) - 8f;
            float rRing = rimSz * 0.422f;
            float dRing = rRing * 2f;

            if (Enabled)
            {
                int glowAlpha = (int)(26 + _hoverAnim * 90);
                float gSz = rimSz + 8f;
                using (var gp = new GraphicsPath())
                {
                    gp.AddEllipse(cx - gSz / 2f, cy - gSz / 2f, gSz, gSz);
                    using (var pgb = new PathGradientBrush(gp))
                    {
                        pgb.CenterColor = Color.FromArgb(glowAlpha, 240, 234, 224);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, 240, 234, 224) };
                        g.FillPath(pgb, gp);
                    }
                }
            }

            // Rotating Classic Black & White Yin-Yang energy ring
            var state = g.Save();
            using (var clip = new GraphicsPath())
            {
                clip.AddEllipse(cx - rRing, cy - rRing, dRing, dRing);
                g.SetClip(clip);
            }
            g.TranslateTransform(cx, cy);
            g.RotateTransform(Phase);

            Color cWhite = Enabled ? Color.FromArgb(242, 236, 226) : Color.FromArgb(94, 90, 86);
            if (Enabled && _hoverAnim > 0.05f)
            {
                int boost = (int)(_hoverAnim * 13);
                cWhite = Color.FromArgb(Math.Min(255, 242 + boost), Math.Min(255, 236 + boost), Math.Min(255, 226 + boost));
            }
            Color cBlack = Enabled ? Color.FromArgb(10, 10, 14) : Color.FromArgb(22, 20, 24);

            using (var br = new SolidBrush(cWhite))
                g.FillEllipse(br, -rRing, -rRing, dRing, dRing);
            using (var br = new SolidBrush(cBlack))
            {
                g.FillPie(br, -rRing, -rRing, dRing, dRing, 90, 180);
                g.FillEllipse(br, -rRing / 2f, -rRing, rRing, rRing);
            }
            using (var br = new SolidBrush(cWhite))
                g.FillEllipse(br, -rRing / 2f, 0, rRing, rRing);

            float dotR = rRing * 0.125f;
            using (var br = new SolidBrush(cWhite))
                g.FillEllipse(br, -dotR, -rRing * 0.74f - dotR, dotR * 2, dotR * 2);
            using (var br = new SolidBrush(cBlack))
                g.FillEllipse(br, -dotR, rRing * 0.74f - dotR, dotR * 2, dotR * 2);

            g.Restore(state);

            using (var sepOut = new Pen(Enabled ? Color.FromArgb(84, 80, 78) : Color.FromArgb(44, 42, 44), 1.5f))
                g.DrawEllipse(sepOut, cx - rRing, cy - rRing, dRing, dRing);

            if (_notchedRim != null)
            {
                var oldInterp = g.InterpolationMode;
                var oldOffset = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                int rx = (int)Math.Round(cx - rimSz / 2f);
                int ry = (int)Math.Round(cy - rimSz / 2f);
                int rInt = (int)Math.Round(rimSz);
                if (Enabled)
                {
                    g.DrawImage(_notchedRim, rx, ry, rInt, rInt);
                }
                else
                {
                    var cm = new ColorMatrix();
                    cm.Matrix33 = 0.36f;
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(cm);
                        g.DrawImage(_notchedRim, new Rectangle(rx, ry, rInt, rInt), 0, 0, _notchedRim.Width, _notchedRim.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                g.InterpolationMode = oldInterp;
                g.PixelOffsetMode = oldOffset;
            }

            float rCore = rRing * 0.63f;
            using (var coreBg = new SolidBrush(Palette.OledBlack))
                g.FillEllipse(coreBg, cx - rCore, cy - rCore, rCore * 2, rCore * 2);
            using (var corePen = new Pen(Enabled ? (IsHover ? Color.White : Palette.InkPri) : Palette.BorderDim, 1.8f))
                g.DrawEllipse(corePen, cx - rCore, cy - rCore, rCore * 2, rCore * 2);

            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            float mainPx = LabelText.Length > 4 ? 22f : 26f;
            using (var fMain = GameFont.Create(mainPx))
            {
                float yOff = string.IsNullOrEmpty(SubText) ? 0f : -9f;
                var rectM = new RectangleF(cx - rCore, cy - rCore + yOff, rCore * 2, rCore * 2);
                using (var brT = new SolidBrush(Enabled ? Color.White : Palette.InkNote))
                    g.DrawString(LabelText, fMain, brT, rectM, sf);
            }
            if (!string.IsNullOrEmpty(SubText))
            {
                using (var fSub = GameFont.Create(13f))
                using (var brSub = new SolidBrush(Enabled ? Palette.Gold : Palette.BorderDim))
                    g.DrawString(SubText, fSub, brSub, new RectangleF(cx - rCore, cy + 12f, rCore * 2, 16f), sf);
            }
        }
    }

    internal enum FlanButtonStyle
    {
        MainTitleRedBar2,  // Exact TitleMenuSkin.bars.Bar2: centered jagged red brush shimmer (Okumaya Başla!)
        SettingChoiceBar,  // Exact TitleMenuSkin.panel.Bar: left-to-right jagged ivory brush + dark ink text
        DangerChoiceBar    // Left-to-right jagged crimson brush + pure white text
    }

    /// <summary>
    /// Authentic Flan's BN interactive button implementing exact PxLayer.Bar2 (Main Menu)
    /// and PxLayer.Bar (Settings / Story Choices) jagged scanline brush effects on pure OLED #000000!
    /// </summary>
    internal sealed class FlanMenuButton : Control
    {
        private string _caption = "";
        private string _prefix = "";
        private FlanButtonStyle _style = FlanButtonStyle.SettingChoiceBar;
        private float _fontPixels = 20f;
        private bool _centered;
        private bool _showDiamond = true;
        private bool _showBottomDots = true;
        private float _hoverAnim;
        private int _shimmerSeed;

        public string Caption { get { return _caption; } set { _caption = value; Invalidate(); } }
        public string Prefix { get { return _prefix; } set { _prefix = value; Invalidate(); } }
        public FlanButtonStyle Style { get { return _style; } set { _style = value; Invalidate(); } }
        public float FontPixels { get { return _fontPixels; } set { _fontPixels = value; Invalidate(); } }
        public bool Centered { get { return _centered; } set { _centered = value; Invalidate(); } }
        public bool ShowDiamond { get { return _showDiamond; } set { _showDiamond = value; Invalidate(); } }
        public bool ShowBottomDots { get { return _showBottomDots; } set { _showBottomDots = value; Invalidate(); } }
        public bool IsHover { get; private set; }
        public bool IsPressed { get; private set; }

        public FlanMenuButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Palette.OledBlack;
            Cursor = Cursors.Hand;
            Size = new Size(280, 46);
        }

        public void ForceHoverPreview()
        {
            IsHover = true;
            _hoverAnim = 1f;
            _shimmerSeed = 1;
            Invalidate();
        }

        public void TickHover(float clock)
        {
            float target = (Enabled && IsHover) ? 1f : 0f;
            bool dirty = false;
            if (Math.Abs(_hoverAnim - target) > 0.005f)
            {
                _hoverAnim += (target - _hoverAnim) * 0.28f;
                if (Math.Abs(_hoverAnim - target) <= 0.015f) _hoverAnim = target;
                dirty = true;
            }
            // Authentic 8Hz jagged scanline edge shimmer while hovering (exact TitleMenuSkin rate!)
            int newSeed = (int)(clock * 8f);
            if (_hoverAnim > 0.05f && newSeed != _shimmerSeed)
            {
                _shimmerSeed = newSeed;
                dirty = true;
            }
            if (dirty) Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            IsHover = true;
            if (Enabled) SoundBank.PlayHover();
            base.OnMouseEnter(e);
        }
        protected override void OnMouseLeave(EventArgs e) { IsHover = false; IsPressed = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { IsPressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { IsPressed = false; Invalidate(); base.OnMouseUp(e); }

        private static float EaseOut(float t) { float u = 1f - t; return 1f - u * u; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Palette.OledBlack);
            g.SmoothingMode = SmoothingMode.None;

            float h = Enabled ? EaseOut(_hoverAnim) : 0f;
            int pressY = (Enabled && IsPressed) ? 1 : 0;
            int cy = Height / 2 + pressY;

            g.TextRenderingHint = (_fontPixels == 11f || _fontPixels == 22f || _fontPixels == 33f)
                ? TextRenderingHint.SingleBitPerPixelGridFit
                : TextRenderingHint.AntiAliasGridFit;

            using (var font = GameFont.Create(_fontPixels))
            using (var sf = GameFont.TypographicMeasure())
            {
                string fullText = string.IsNullOrEmpty(Prefix) ? Caption : (Prefix + " " + Caption);
                SizeF sz = g.MeasureString(fullText, font, 1000, sf);
                int diaR = _fontPixels >= 22f ? 5 : 4;
                int diaGap = _fontPixels >= 22f ? 14 : 11;

                if (_style == FlanButtonStyle.MainTitleRedBar2)
                {
                    // =========================================================================
                    // EXACT FLAN'S BN MAIN MENU HOVER (TitleMenuSkin.bars.Bar2)!
                    // Zero box/border when idle; centered jagged crimson scanline brush on hover!
                    // =========================================================================
                    int cx = Width / 2;
                    int barHalf = (int)Math.Round((sz.Width / 2f + 44f) * h);
                    int barH = (int)Math.Round(sz.Height + 14f);
                    if (barHalf > 6)
                        GameFont.DrawPxBar2(g, cx - barHalf, cx + barHalf, cy - barH / 2, cy + barH / 2, Palette.Red, _shimmerSeed);

                    // Clean flanking subtle diamonds (idle: faint red/ivory, hover: crisp white inside red bar!)
                    Color sideDia = !Enabled ? Palette.BorderDim : (h > 0.35f ? Color.White : Palette.Red);
                    int sideOff = (int)Math.Round(sz.Width / 2f + 20f + h * 4f);
                    GameFont.DrawPixelDiamond(g, cx - sideOff, cy, 4, sideDia, h > 0.35f);
                    GameFont.DrawPixelDiamond(g, cx + sideOff, cy, 4, sideDia, h > 0.35f);

                    float tx = (float)Math.Round(cx - sz.Width / 2f);
                    float ty = (float)Math.Round(cy - sz.Height / 2f) - 1f;
                    Color tc = !Enabled ? Palette.BorderDim : (h > 0.35f ? Color.White : Palette.InkPri);
                    using (var brT = new SolidBrush(tc))
                        g.DrawString(Caption, font, brT, tx, ty, sf);
                    return;
                }

                // =========================================================================
                // EXACT FLAN'S BN SETTINGS / STORY CHOICE HOVER (TitleMenuSkin.panel.Bar)!
                // Pure OLED black + hairline bottom dots; jagged ivory/red brush + inverted ink on hover!
                // =========================================================================
                bool isDanger = (_style == FlanButtonStyle.DangerChoiceBar);

                if (_showBottomDots && h < 0.85f)
                    GameFont.DrawDottedLine(g, 2, Width - 2, Height - 3, Enabled ? Palette.BorderDim : Color.FromArgb(36, 34, 36), 6, 2);

                int padLeft = 12;
                int contentW = (_showDiamond ? (diaR * 2 + diaGap) : 0) + (int)Math.Ceiling(sz.Width);
                int barTargetW = Centered ? (Width - 8) : Math.Min(Width - 4, padLeft + contentW + 34);
                int barW = (int)Math.Round(barTargetW * h);
                int barTop = 4;
                int barBot = Height - 6;

                if (barW > 6)
                {
                    Color barCol = isDanger ? Palette.Red : Palette.InkPri;
                    GameFont.DrawPxBar(g, 2, 2 + barW, barTop, barBot, barCol, _shimmerSeed);
                }

                bool inverted = (h > 0.42f);
                int nudge = (int)Math.Round(h * 6f);
                int startX = Centered
                    ? (int)Math.Round((Width - contentW) / 2f) + nudge
                    : padLeft + nudge;

                if (_showDiamond)
                {
                    Color diaCol = !Enabled ? Palette.BorderDim
                                 : (inverted ? (isDanger ? Color.White : Palette.InkDark)
                                             : (isDanger ? Palette.Red : Palette.InkPri));
                    GameFont.DrawPixelDiamond(g, startX + diaR, cy, diaR, diaCol, inverted);
                }

                float tx2 = startX + (_showDiamond ? (diaR * 2 + diaGap) : 0);
                float ty2 = (float)Math.Round(cy - sz.Height / 2f) - 1f;

                Color txtCol = !Enabled ? Palette.BorderDim
                             : (inverted ? (isDanger ? Color.White : Palette.InkDark)
                                         : (isDanger ? Color.FromArgb(228, 178, 182) : Palette.InkChoice));

                if (!string.IsNullOrEmpty(Prefix))
                {
                    float pw = g.MeasureString(Prefix, font, 1000, sf).Width + 9f;
                    Color prefCol = !Enabled ? Palette.BorderDim
                                  : (inverted ? (isDanger ? Color.White : Palette.Red)
                                              : (isDanger ? Palette.RedHi : Palette.Gold));
                    using (var brP = new SolidBrush(prefCol))
                        g.DrawString(Prefix, font, brP, tx2, ty2, sf);
                    using (var brT = new SolidBrush(txtCol))
                        g.DrawString(Caption, font, brT, tx2 + pw, ty2, sf);
                }
                else
                {
                    using (var brT = new SolidBrush(txtCol))
                        g.DrawString(Caption, font, brT, tx2, ty2, sf);
                }
            }
        }
    }

    internal sealed class OledCheckBox : Control
    {
        private bool _checked = true;
        private string _caption = "";
        private string _badge = "";

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked != value) { _checked = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        }
        public event EventHandler CheckedChanged;
        public string Caption { get { return _caption; } set { _caption = value; Invalidate(); } }
        public string Badge { get { return _badge; } set { _badge = value; Invalidate(); } }

        public OledCheckBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Palette.OledBlack;
            Cursor = Cursors.Hand;
            Size = new Size(460, 26);
        }

        protected override void OnClick(EventArgs e)
        {
            if (Enabled)
            {
                Checked = !Checked;
                SoundBank.PlayHover();
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Palette.OledBlack);
            g.SmoothingMode = SmoothingMode.None;

            var box = new Rectangle(1, 4, 17, 17);
            using (var pen = new Pen(Enabled ? (Checked ? Palette.InkPri : Palette.BorderMid) : Palette.BorderDim, 1f))
                g.DrawRectangle(pen, box);

            if (Checked && Enabled)
            {
                using (var br = new SolidBrush(Palette.Red))
                    g.FillRectangle(br, box.X + 3, box.Y + 3, 12, 12);
                using (var br = new SolidBrush(Color.White))
                {
                    g.FillRectangle(br, box.X + 5, box.Y + 9, 2, 2);
                    g.FillRectangle(br, box.X + 7, box.Y + 11, 2, 2);
                    g.FillRectangle(br, box.X + 9, box.Y + 9, 2, 2);
                    g.FillRectangle(br, box.X + 11, box.Y + 7, 2, 2);
                    g.FillRectangle(br, box.X + 13, box.Y + 5, 2, 2);
                }
            }

            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var f = GameFont.Create(16f))
            using (var sf = GameFont.TypographicMeasure())
            {
                float cw = g.MeasureString(Caption, f, 1000, sf).Width;
                using (var br = new SolidBrush(Enabled ? Palette.InkPri : Palette.BorderDim))
                    g.DrawString(Caption, f, br, 26, 2, sf);

                if (!string.IsNullOrEmpty(Badge))
                {
                    using (var fs = GameFont.Create(14f))
                    using (var brB = new SolidBrush(Enabled ? Palette.Cyan : Palette.BorderDim))
                        g.DrawString(Badge, fs, brB, 26 + cw + 8f, 4, sf);
                }
            }
        }
    }

    internal sealed class OledProgressBar : Control
    {
        private int _value;
        public int Value
        {
            get { return _value; }
            set { int v = Math.Max(0, Math.Min(100, value)); if (_value != v) { _value = v; Invalidate(); } }
        }

        public OledProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Palette.OledBlack;
            Size = new Size(460, 12);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Palette.OledBlack);
            g.SmoothingMode = SmoothingMode.None;
            // Clean dotted track inspired by TitleMenuSkin volume slider!
            GameFont.DrawDottedLine(g, 0, Width, Height / 2 - 1, Palette.BorderDim, 6, 2);

            int fillW = (int)(Width * (Value / 100.0));
            if (fillW > 0)
            {
                for (int x = 0; x < fillW; x += 8)
                {
                    int segW = Math.Min(6, fillW - x);
                    float t = x / (float)Math.Max(1, Width);
                    int r = (int)(Palette.Red.R * (1 - t) + Palette.Gold.R * t);
                    int gg = (int)(Palette.Red.G * (1 - t) + Palette.Gold.G * t);
                    int b = (int)(Palette.Red.B * (1 - t) + Palette.Gold.B * t);
                    using (var br = new SolidBrush(Color.FromArgb(r, gg, b)))
                        g.FillRectangle(br, x, 2, segW, Height - 4);
                }
                using (var brTip = new SolidBrush(Palette.InkPri))
                    g.FillRectangle(brTip, Math.Max(0, fillW - 2), 0, 2, Height);
            }
        }
    }

    internal sealed class OledConfirmDialog : Form
    {
        public OledConfirmDialog(string title, string message, string yesLabel, string noLabel)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(490, 224);
            BackColor = Palette.OledBlack;
            ShowInTaskbar = false;

            Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.None;
                using (var p = new Pen(Palette.InkPri, 1f))
                    g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                GameFont.DrawDottedLine(g, 10, Width - 10, 10, Palette.BorderDim, 6, 2);
                GameFont.DrawDottedLine(g, 10, Width - 10, Height - 11, Palette.BorderDim, 6, 2);
                GameFont.DrawDottedLine(g, 24, Width - 24, 52, Palette.Red, 6, 2);

                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var ft = GameFont.Create(22f))
                    GameFont.DrawMenuGlowText(g, title, ft, Palette.RedHi, Palette.RedDark, 24, 18, false, 1f);

                using (var fm = GameFont.Create(16f))
                using (var br = new SolidBrush(Palette.InkPri))
                    g.DrawString(message, fm, br, new RectangleF(24, 64, Width - 48, 84));
            };

            var btnYes = new FlanMenuButton
            {
                Prefix = "1.",
                Caption = yesLabel,
                Style = FlanButtonStyle.DangerChoiceBar,
                FontPixels = 17f,
                Location = new Point(24, 156),
                Size = new Size(212, 42)
            };
            btnYes.Click += (s, e) => { DialogResult = DialogResult.Yes; Close(); };

            var btnNo = new FlanMenuButton
            {
                Prefix = "2.",
                Caption = noLabel,
                Style = FlanButtonStyle.SettingChoiceBar,
                FontPixels = 17f,
                Location = new Point(254, 156),
                Size = new Size(212, 42)
            };
            btnNo.Click += (s, e) => { DialogResult = DialogResult.No; Close(); };

            float dlgClock = 0f;
            var tmr = new Timer { Interval = 16 };
            tmr.Tick += (s, e) => { dlgClock += 0.016f; btnYes.TickHover(dlgClock); btnNo.TickHover(dlgClock); };
            tmr.Start();
            FormClosed += (s, e) => { tmr.Stop(); tmr.Dispose(); };

            Controls.AddRange(new Control[] { btnYes, btnNo });
        }
    }

    internal enum BookStage
    {
        Intro,
        Closed,
        Opening,
        OpenReveal,
        Open,
        PageFlip,
        Closing
    }

    /// <summary>
    /// Frameless transparent-canvas OLED Collector's Booklet Installer for Flan's BN!
    /// - Portrait closed book (540x690) -> unfolds into wide 2-spread horizontal booklet (1080x690 + bookmark tabs)
    /// - Authentic Flan's BN PxLayer.Bar2 & PxLayer.Bar jagged scanline hover effects
    /// - Authentic Flan's BN book-open, page-flip, hover-click & completion sound effects
    /// - Spread I: Clean, clutter-free installer w/ Black & White rotating Yin-Yang orb
    /// - Spread II: Collector's Booklet ("Gece Yarısı Nüshası" translator note, guide & live status)
    /// </summary>
    internal sealed class SetupForm : Form
    {
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern int SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private struct StarPoint
        {
            public int X, Y, Size;
            public float Phase, Speed;
            public Color Color;
        }

        // Exact 1:1 physical book geometry inside transparent canvas + 34px right margin for bookmark tabs!
        private const int FormW      = 1146;
        private const int FormH      = 726;
        private const int BaseY      = 18;
        private const int ClosedW    = 540;
        private const int ClosedH    = 690;
        private const int ClosedX    = 288; // Centered horizontally relative to OpenX=18..1098!
        private const int OpenW      = 1080;
        private const int OpenH      = 690;
        private const int OpenX      = 18;
        private const int SpineOpenX = 558; // OpenX + 540

        // Right-edge physical bookmark tab hitboxes (only visible when Open!)
        private readonly Rectangle _tabInstallRect = new Rectangle(OpenX + OpenW - 2, BaseY + 86, 36, 98);
        private readonly Rectangle _tabNotesRect   = new Rectangle(OpenX + OpenW - 2, BaseY + 198, 36, 98);
        private int _hoverTab = -1;

        private readonly Bitmap _bookClosed;
        private readonly Bitmap _bookOpen;
        private readonly Bitmap _bookOpenLeft;
        private readonly Bitmap _bookOpenRight;
        private readonly Bitmap _flanArt;
        private readonly Bitmap _flanEyes;
        private readonly Bitmap _energyRim;
        private Bitmap _coverFlipSnapshot;
        private readonly StarPoint[] _stars;

        // Embedded top-right book controls: Mute, Minimize, Close
        private readonly Button _btnMute;
        private readonly Button _btnMin;
        private readonly Button _btnClose;

        // Stage 1: Closed portrait cover button
        private readonly FlanMenuButton _btnStartRead;

        // Spread I (Install) controls
        private readonly List<Control> _spread1Controls = new List<Control>();
        private readonly TextBox _txtPath;
        private readonly FlanMenuButton _btnBrowse;
        private readonly OledCheckBox _chkSecret;
        private readonly OledYinYangOrbButton _orbMain;
        private readonly FlanMenuButton _btnLaunch;
        private readonly FlanMenuButton _btnUninstall;
        private readonly FlanMenuButton _btnBackCover;
        private readonly OledProgressBar _progress;

        // Spread II (Collector's Booklet / Notes) controls
        private readonly List<Control> _spread2Controls = new List<Control>();
        private readonly FlanMenuButton _btnOpenFolder;
        private readonly FlanMenuButton _btnToInstall;

        private readonly List<FlanMenuButton> _allButtons = new List<FlanMenuButton>();

        private readonly Timer _animTimer;
        private readonly bool _instantMode;
        private BookStage _stage = BookStage.Intro;
        private int _spreadIndex; // 0 = Spread I (Kurulum), 1 = Spread II (Nüsha)
        private int _targetSpread;
        private bool _flipForward = true;
        private float _animT;
        private float _clock;
        private bool _busy;
        private int _bgTickMod;

        // Clean borderless status & recent log lines painted directly onto the OLED page!
        private Color _statusColor = Palette.Gold;
        private string _statusText = "Oyun aranıyor...";
        private readonly List<string> _logLines = new List<string>();

        public SetupForm(BookStage initialStage, int initialSpread, float initialAnimT, bool instantMode, bool previewHover)
        {
            _instantMode = instantMode;
            _spreadIndex = initialSpread;
            GameFont.EnsureLoaded();
            if (!instantMode) SoundBank.EnsureLoaded();

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(FormW, FormH);
            Text = "Flan's BN — Türkçe Yama Nüshası";
            BackColor = Palette.ChromaKey;
            TransparencyKey = Palette.ChromaKey;
            DoubleBuffered = true;
            KeyPreview = true;

            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            int lx = wa.Left + Math.Max(0, (wa.Width - FormW) / 2);
            int ly = wa.Top + Math.Max(0, (wa.Height - FormH) / 2);
            Location = new Point(lx, ly);

            var asm = Assembly.GetExecutingAssembly();
            _bookClosed = LoadResBitmap(asm, "book_closed_oled.png");
            _bookOpen = LoadResBitmap(asm, "book_open_oled.png");
            _flanArt = LoadResBitmap(asm, "flan_menu_art.png");
            _flanEyes = LoadResBitmap(asm, "flan_menu_eyes.png");
            _energyRim = LoadResBitmap(asm, "energy_rim_oled.png");
            using (var s = asm.GetManifestResourceStream("app.ico"))
                if (s != null) Icon = new Icon(s);

            if (_bookOpen != null)
            {
                int half = _bookOpen.Width / 2;
                int bodyH = _bookOpen.Height - 24;
                _bookOpenLeft = _bookOpen.Clone(new Rectangle(0, 0, half, bodyH), _bookOpen.PixelFormat);
                _bookOpenRight = _bookOpen.Clone(new Rectangle(half, 0, _bookOpen.Width - half, bodyH), _bookOpen.PixelFormat);
            }

            _stars = BuildStars();

            // Subtle corner controls: SFX toggle, Minimize, Close
            _btnMute = MakeChromeBtn("SES", 0, 0, false, 40);
            _btnMute.Font = GameFont.Create(12f);
            _btnMute.Click += (s, e) =>
            {
                SoundBank.Muted = !SoundBank.Muted;
                _btnMute.ForeColor = SoundBank.Muted ? Palette.BorderDim : Palette.InkHead;
                _btnMute.Text = SoundBank.Muted ? "SUS" : "SES";
                if (!SoundBank.Muted) SoundBank.PlayHover();
            };
            _btnMin = MakeChromeBtn("-", 0, 0, false, 28);
            _btnMin.Click += (s, e) => WindowState = FormWindowState.Minimized;
            _btnClose = MakeChromeBtn("\u00D7", 0, 0, true, 28);
            _btnClose.Click += (s, e) => { if (!_busy) Close(); };
            Controls.Add(_btnMute);
            Controls.Add(_btnMin);
            Controls.Add(_btnClose);

            // =====================================================================
            // STAGE 1: Closed Portrait Cover — Exact Flan's BN Main Menu Button!
            // =====================================================================
            _btnStartRead = new FlanMenuButton
            {
                Caption = "Okumaya Başla",
                Style = FlanButtonStyle.MainTitleRedBar2,
                Centered = true,
                FontPixels = 26f,
                Location = new Point(375, 558),
                Size = new Size(380, 56)
            };
            _btnStartRead.Click += (s, e) => BeginOpenBook();
            _allButtons.Add(_btnStartRead);
            Controls.Add(_btnStartRead);

            // =====================================================================
            // SPREAD I: Clean, Clutter-Free OLED Installation Page
            // =====================================================================
            _btnBackCover = new FlanMenuButton
            {
                Caption = "Kapağa Dön",
                Style = FlanButtonStyle.SettingChoiceBar,
                Centered = true,
                ShowBottomDots = false,
                FontPixels = 15f,
                Location = new Point(195, 616),
                Size = new Size(190, 34)
            };
            _btnBackCover.Click += (s, e) => { if (!_busy) BeginCloseBook(); };
            AddSpread1(_btnBackCover);

            // Borderless OLED path input (underlined with subtle pixel dots — zero clunky Win32 box!)
            _txtPath = new TextBox
            {
                Location = new Point(594, 140),
                Size = new Size(350, 24),
                BackColor = Palette.OledBlack,
                ForeColor = Palette.InkPri,
                BorderStyle = BorderStyle.None,
                Font = GameFont.Create(16f)
            };
            _txtPath.TextChanged += (s, e) => RefreshState();
            AddSpread1(_txtPath);

            _btnBrowse = new FlanMenuButton
            {
                Caption = "Gözat",
                Style = FlanButtonStyle.SettingChoiceBar,
                ShowBottomDots = true,
                FontPixels = 16f,
                Location = new Point(954, 132),
                Size = new Size(100, 36)
            };
            _btnBrowse.Click += (s, e) => BrowseFolder();
            AddSpread1(_btnBrowse);

            _chkSecret = new OledCheckBox
            {
                Caption = "Secret Room yamasını da kur",
                Badge = "(algılandı)",
                Location = new Point(594, 214),
                Size = new Size(460, 26),
                Checked = true
            };
            AddSpread1(_chkSecret);

            // Black & White Rotating OLED Yin-Yang Orb!
            _orbMain = new OledYinYangOrbButton(_energyRim)
            {
                LabelText = "KUR",
                SubText = "v" + InstallerCore.MainVersion,
                Location = new Point(596, 268),
                Size = new Size(160, 160)
            };
            _orbMain.Click += async (s, e) => await DoInstallOrRepairAsync();
            AddSpread1(_orbMain);

            // Authentic Flan's BN PxLayer.Bar interaction buttons!
            _btnLaunch = new FlanMenuButton
            {
                Prefix = "1.",
                Caption = "Oyunu Başlat",
                Style = FlanButtonStyle.SettingChoiceBar,
                FontPixels = 20f,
                Location = new Point(776, 294),
                Size = new Size(278, 46)
            };
            _btnLaunch.Click += (s, e) => LaunchGame();
            AddSpread1(_btnLaunch);

            _btnUninstall = new FlanMenuButton
            {
                Prefix = "2.",
                Caption = "Yamayı Kaldır",
                Style = FlanButtonStyle.DangerChoiceBar,
                FontPixels = 20f,
                Location = new Point(776, 356),
                Size = new Size(278, 46)
            };
            _btnUninstall.Click += async (s, e) => await DoUninstallAsync();
            AddSpread1(_btnUninstall);

            _progress = new OledProgressBar
            {
                Location = new Point(594, 462),
                Size = new Size(460, 12)
            };
            AddSpread1(_progress);

            // =====================================================================
            // SPREAD II: Collector's Booklet ("Gece Yarısı Nüshası" Note & Guide)
            // =====================================================================
            _btnOpenFolder = new FlanMenuButton
            {
                Prefix = "1.",
                Caption = "Oyun Klasörünü Aç",
                Style = FlanButtonStyle.SettingChoiceBar,
                FontPixels = 18f,
                Location = new Point(594, 494),
                Size = new Size(340, 44)
            };
            _btnOpenFolder.Click += (s, e) => OpenGameFolder();
            AddSpread2(_btnOpenFolder);

            _btnToInstall = new FlanMenuButton
            {
                Prefix = "2.",
                Caption = "Kurulum Sayfasına Dön",
                Style = FlanButtonStyle.SettingChoiceBar,
                FontPixels = 18f,
                Location = new Point(594, 548),
                Size = new Size(340, 44)
            };
            _btnToInstall.Click += (s, e) => FlipToSpread(0);
            AddSpread2(_btnToInstall);

            BuildCoverFlipSnapshot();

            MouseDown += OnFormMouseDown;
            MouseMove += OnFormMouseMove;
            KeyDown += (s, e) =>
            {
                if (_stage == BookStage.Closed && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
                {
                    e.Handled = true;
                    BeginOpenBook();
                }
                else if (_stage == BookStage.Open && !_busy)
                {
                    if (e.KeyCode == Keys.Right && _spreadIndex == 0) { e.Handled = true; FlipToSpread(1); }
                    else if (e.KeyCode == Keys.Left && _spreadIndex == 1) { e.Handled = true; FlipToSpread(0); }
                    else if (e.KeyCode == Keys.Escape) { e.Handled = true; BeginCloseBook(); }
                }
                else if (e.KeyCode == Keys.Escape && _stage == BookStage.Closed)
                {
                    Close();
                }
            };

            string detected = InstallerCore.AutoDetectGameDir();
            if (!string.IsNullOrEmpty(detected))
            {
                _txtPath.Text = detected;
                AppendLog("Steam kütüphanesinden oyun otomatik bulundu.");
            }
            else
            {
                AppendLog("Oyun klasörü otomatik bulunamadı. 'Gözat' ile seçin.");
            }

            _animT = initialAnimT;
            SetStage(initialStage);
            Opacity = (!_instantMode && initialStage == BookStage.Intro) ? 0.0 : 1.0;

            if (previewHover)
            {
                if (initialStage == BookStage.Closed)
                    _btnStartRead.ForceHoverPreview();
                else if (initialStage == BookStage.Open && initialSpread == 0)
                    _btnLaunch.ForceHoverPreview();
            }

            _animTimer = new Timer { Interval = 16 };
            _animTimer.Tick += OnAnimTick;
            if (!_instantMode)
                _animTimer.Start();

            Shown += (s, e) =>
            {
                _txtPath.SelectionStart = _txtPath.Text.Length;
                _txtPath.SelectionLength = 0;
                ActiveControl = null;
            };
            RefreshState();
        }

        private static Bitmap LoadResBitmap(Assembly asm, string name)
        {
            using (var s = asm.GetManifestResourceStream(name))
                return s != null ? new Bitmap(s) : null;
        }

        private static StarPoint[] BuildStars()
        {
            // Curated sparse stars — cleaner, quieter, deeper OLED atmosphere!
            var rng = new Random(3363040);
            var list = new List<StarPoint>();
            Color[] palette = new[]
            {
                Palette.InkPri, Palette.InkHead, Palette.InkHead,
                Palette.RedHi, Palette.Gold, Palette.Cyan
            };
            for (int i = 0; i < 34; i++)
            {
                list.Add(new StarPoint
                {
                    X = rng.Next(48, OpenW - 48),
                    Y = rng.Next(44, OpenH - 56),
                    Size = (i % 9 == 0) ? 2 : 1,
                    Phase = (float)(rng.NextDouble() * Math.PI * 2.0),
                    Speed = 1.0f + (float)(rng.NextDouble() * 1.9),
                    Color = palette[i % palette.Length]
                });
            }
            return list.ToArray();
        }

        private void BuildCoverFlipSnapshot()
        {
            int bodyH = ClosedH - 24;
            _coverFlipSnapshot = new Bitmap(ClosedW, bodyH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(_coverFlipSnapshot))
            {
                g.Clear(Color.Transparent);
                g.SetClip(new Rectangle(0, 0, ClosedW, bodyH));
                DrawClosedCoverAt(g, 0, 0, 1f, false);
            }
        }

        private void AddSpread1(Control c)
        {
            _spread1Controls.Add(c);
            var fb = c as FlanMenuButton;
            if (fb != null) _allButtons.Add(fb);
            Controls.Add(c);
        }

        private void AddSpread2(Control c)
        {
            _spread2Controls.Add(c);
            var fb = c as FlanMenuButton;
            if (fb != null) _allButtons.Add(fb);
            Controls.Add(c);
        }

        private void PositionChromeButtons(bool openMode)
        {
            if (openMode)
            {
                _btnMute.Location  = new Point(OpenX + 942, BaseY + 24);
                _btnMin.Location   = new Point(OpenX + 986, BaseY + 24);
                _btnClose.Location = new Point(OpenX + 1018, BaseY + 24);
            }
            else
            {
                _btnMute.Location  = new Point(ClosedX + 392, BaseY + 24);
                _btnMin.Location   = new Point(ClosedX + 436, BaseY + 24);
                _btnClose.Location = new Point(ClosedX + 468, BaseY + 24);
            }
        }

        private void SetStage(BookStage stage)
        {
            _stage = stage;
            bool showClosedBtn = (stage == BookStage.Closed);
            bool showS1 = (stage == BookStage.Open && _spreadIndex == 0);
            bool showS2 = (stage == BookStage.Open && _spreadIndex == 1);
            bool showChrome = (stage == BookStage.Closed || stage == BookStage.Open);

            _btnStartRead.Visible = showClosedBtn;
            foreach (var c in _spread1Controls) c.Visible = showS1;
            foreach (var c in _spread2Controls) c.Visible = showS2;

            PositionChromeButtons(stage == BookStage.Open || stage == BookStage.OpenReveal || stage == BookStage.PageFlip);
            _btnMute.Visible = showChrome;
            _btnMin.Visible = showChrome;
            _btnClose.Visible = showChrome;

            if (showS1)
            {
                _txtPath.SelectionStart = _txtPath.Text.Length;
                _txtPath.SelectionLength = 0;
                ActiveControl = null;
            }
            Invalidate();
        }

        private void BeginOpenBook()
        {
            if (_stage != BookStage.Closed) return;
            SoundBank.PlayBookOpen();
            _animT = 0f;
            SetStage(BookStage.Opening);
        }

        private void BeginCloseBook()
        {
            if (_stage != BookStage.Open) return;
            SoundBank.PlayBookOpen();
            _animT = 0f;
            SetStage(BookStage.Closing);
        }

        private void FlipToSpread(int target)
        {
            if (_stage != BookStage.Open || _busy || target == _spreadIndex) return;
            SoundBank.PlayPageFlip();
            _targetSpread = target;
            _flipForward = (target > _spreadIndex);
            _animT = 0f;
            SetStage(BookStage.PageFlip);
        }

        private static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }
        private static float Seg(float t, float a, float b) { return Clamp01((t - a) / Math.Max(0.0001f, b - a)); }
        private static float EaseOutCubic(float t) { float u = 1f - Clamp01(t); return 1f - u * u * u; }
        private static float EaseInOut(float t) { float c = Clamp01(t); return c * c * (3f - 2f * c); }

        private void OnAnimTick(object sender, EventArgs e)
        {
            _clock += 0.016f;

            for (int i = 0; i < _allButtons.Count; i++)
            {
                if (_allButtons[i].Visible)
                    _allButtons[i].TickHover(_clock);
            }

            if (_stage == BookStage.Intro)
            {
                _animT += 0.018f;
                float op = EaseOutCubic(Seg(_animT, 0f, 0.42f));
                if (Math.Abs(Opacity - op) > 0.01) Opacity = op;
                if (_animT >= 1f)
                {
                    _animT = 1f;
                    Opacity = 1.0;
                    SetStage(BookStage.Closed);
                }
                else Invalidate();
                return;
            }

            if (_stage == BookStage.Opening)
            {
                _animT += 0.023f;
                if (_animT >= 1f)
                {
                    _animT = 0f;
                    SetStage(BookStage.OpenReveal);
                }
                else Invalidate();
                return;
            }

            if (_stage == BookStage.PageFlip)
            {
                _animT += 0.036f; // ~440ms crisp single-leaf turn
                if (_animT >= 1f)
                {
                    _spreadIndex = _targetSpread;
                    _animT = 0f;
                    SetStage(BookStage.OpenReveal);
                }
                else Invalidate();
                return;
            }

            if (_stage == BookStage.OpenReveal)
            {
                _animT += 0.032f;
                if (_spreadIndex == 0)
                {
                    if (_animT >= 0.28f && !_txtPath.Visible) { _txtPath.Visible = true; _btnBrowse.Visible = true; _txtPath.SelectionLength = 0; ActiveControl = null; }
                    if (_animT >= 0.42f && !_chkSecret.Visible) _chkSecret.Visible = true;
                    if (_animT >= 0.54f && !_orbMain.Visible) _orbMain.Visible = true;
                    if (_animT >= 0.66f && !_btnLaunch.Visible) _btnLaunch.Visible = true;
                    if (_animT >= 0.76f && !_btnUninstall.Visible) _btnUninstall.Visible = true;
                    if (_animT >= 0.86f && !_progress.Visible) { _progress.Visible = true; _btnBackCover.Visible = true; }
                    if (_orbMain.Visible) _orbMain.TickAnimation(_busy);
                }
                else
                {
                    if (_animT >= 0.55f && !_btnOpenFolder.Visible) _btnOpenFolder.Visible = true;
                    if (_animT >= 0.72f && !_btnToInstall.Visible) _btnToInstall.Visible = true;
                }

                if (_animT >= 1f)
                {
                    _animT = 1f;
                    SetStage(BookStage.Open);
                }
                else Invalidate();
                return;
            }

            if (_stage == BookStage.Closing)
            {
                _animT += 0.028f;
                if (_animT >= 1f)
                {
                    _animT = 1f;
                    SetStage(BookStage.Closed);
                }
                else Invalidate();
                return;
            }

            if (_stage == BookStage.Open && _spreadIndex == 0)
                _orbMain.TickAnimation(_busy);

            _bgTickMod++;
            if (_bgTickMod >= 4)
            {
                _bgTickMod = 0;
                Invalidate();
            }
        }

        private void OnFormMouseMove(object sender, MouseEventArgs e)
        {
            if (_stage != BookStage.Open)
            {
                if (_hoverTab != -1) { _hoverTab = -1; Cursor = Cursors.Default; }
                return;
            }

            int nt = -1;
            var pageFoot = new Rectangle(OpenX + OpenW - 110, BaseY + 610, 90, 32);
            if (_tabInstallRect.Contains(e.Location)) nt = 0;
            else if (_tabNotesRect.Contains(e.Location)) nt = 1;
            else if (pageFoot.Contains(e.Location)) nt = (_spreadIndex == 0) ? 1 : 0;

            if (nt != _hoverTab)
            {
                _hoverTab = nt;
                Cursor = (nt >= 0) ? Cursors.Hand : Cursors.Default;
                if (nt >= 0 && nt != _spreadIndex) SoundBank.PlayHover();
                Invalidate();
            }
        }

        private void OnFormMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            if (_stage == BookStage.Closed)
            {
                var dragTop = new Rectangle(ClosedX, BaseY, ClosedW, 64);
                var coverBody = new Rectangle(ClosedX, BaseY + 64, ClosedW, ClosedH - 88);
                if (dragTop.Contains(e.Location))
                {
                    ReleaseCapture();
                    SendMessage(Handle, 0xA1, 0x2, 0);
                }
                else if (coverBody.Contains(e.Location))
                {
                    BeginOpenBook();
                }
                return;
            }

            if (_stage == BookStage.Open)
            {
                // Bookmark tabs on right outer edge + bottom-right page number switch spreads!
                var pageFoot = new Rectangle(OpenX + OpenW - 110, BaseY + 610, 90, 32);
                if (_tabInstallRect.Contains(e.Location)) { FlipToSpread(0); return; }
                if (_tabNotesRect.Contains(e.Location))   { FlipToSpread(1); return; }
                if (pageFoot.Contains(e.Location))        { FlipToSpread(_spreadIndex == 0 ? 1 : 0); return; }

                var bookRect = new Rectangle(OpenX, BaseY, OpenW, OpenH - 24);
                if (bookRect.Contains(e.Location))
                {
                    ReleaseCapture();
                    SendMessage(Handle, 0xA1, 0x2, 0);
                }
            }
        }

        private Button MakeChromeBtn(string txt, int x, int y, bool close, int width)
        {
            var b = new Button
            {
                Text = txt,
                Location = new Point(x, y),
                Size = new Size(width, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = Palette.OledBlack,
                ForeColor = Palette.InkHead,
                Font = GameFont.Create(close ? 20f : 18f),
                Cursor = Cursors.Hand,
                TabStop = false
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = close ? Palette.Red : Color.FromArgb(26, 24, 28);
            b.FlatAppearance.MouseDownBackColor = close ? Palette.RedDark : Color.FromArgb(16, 14, 18);
            b.MouseEnter += (s, e) => { b.ForeColor = Color.White; SoundBank.PlayHover(); };
            b.MouseLeave += (s, e) => b.ForeColor = (b == _btnMute && SoundBank.Muted) ? Palette.BorderDim : Palette.InkHead;
            return b;
        }

        private void DrawFlanWithPulsingEyes(Graphics g, int x, int y, int w, int h, float alpha01, float eyeBoost01)
        {
            if (_flanArt == null || alpha01 <= 0.01f) return;
            var oldInterp = g.InterpolationMode;
            var oldOffset = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            if (alpha01 >= 0.99f)
            {
                g.DrawImage(_flanArt, x, y, w, h);
            }
            else
            {
                var cmA = new ColorMatrix();
                cmA.Matrix33 = alpha01;
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cmA);
                    g.DrawImage(_flanArt, new Rectangle(x, y, w, h), 0, 0, _flanArt.Width, _flanArt.Height, GraphicsUnit.Pixel, ia);
                }
            }

            if (_flanEyes != null && eyeBoost01 > 0.01f)
            {
                float pulse = (0.76f + 0.24f * (float)Math.Sin(_clock * 2.5f)) * eyeBoost01;
                var cm = new ColorMatrix();
                cm.Matrix33 = Clamp01(pulse);
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    g.DrawImage(_flanEyes, new Rectangle(x, y, w, h), 0, 0, _flanEyes.Width, _flanEyes.Height, GraphicsUnit.Pixel, ia);
                }
            }

            g.InterpolationMode = oldInterp;
            g.PixelOffsetMode = oldOffset;
        }

        private void DrawStarsInRect(Graphics g, Rectangle clipRect, float alpha01)
        {
            if (alpha01 <= 0.01f) return;
            var stSave = g.Save();
            g.SetClip(clipRect);
            g.SmoothingMode = SmoothingMode.None;
            for (int i = 0; i < _stars.Length; i++)
            {
                var st = _stars[i];
                int sx = OpenX + st.X;
                int sy = BaseY + st.Y;
                if (!clipRect.Contains(sx, sy)) continue;
                float tw = 0.25f + 0.75f * (0.5f + 0.5f * (float)Math.Sin(_clock * st.Speed + st.Phase));
                int alpha = (int)(tw * 140 * alpha01);
                if (alpha < 12) continue;
                using (var br = new SolidBrush(Color.FromArgb(alpha, st.Color)))
                {
                    g.FillRectangle(br, sx, sy, 2, 2);
                    if (st.Size == 2)
                    {
                        using (var brDim = new SolidBrush(Color.FromArgb(alpha / 2, st.Color)))
                        {
                            g.FillRectangle(brDim, sx - 2, sy, 2, 2);
                            g.FillRectangle(brDim, sx + 2, sy, 2, 2);
                            g.FillRectangle(brDim, sx, sy - 2, 2, 2);
                            g.FillRectangle(brDim, sx, sy + 2, 2, 2);
                        }
                    }
                }
            }
            g.Restore(stSave);
        }

        /// <summary>Draws physical Collector's Booklet bookmark tabs protruding from the right book edge!</summary>
        private void DrawBookmarkTabs(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.None;
            DrawSingleTab(g, _tabInstallRect, "I",  Palette.Red,  _spreadIndex == 0, _hoverTab == 0);
            DrawSingleTab(g, _tabNotesRect,   "II", Palette.Gold, _spreadIndex == 1, _hoverTab == 1);
        }

        private static void DrawSingleTab(Graphics g, Rectangle baseRect, string numeral, Color accent, bool active, bool hovered)
        {
            int stick = active ? 32 : (hovered ? 26 : 20);
            var r = new Rectangle(baseRect.X, baseRect.Y, stick, baseRect.Height);

            using (var br = new SolidBrush(Palette.OledBlack))
                g.FillRectangle(br, r);
            using (var pen = new Pen(active || hovered ? Palette.InkPri : Palette.BorderDim, 1f))
            {
                g.DrawLine(pen, r.Left, r.Top, r.Right - 1, r.Top);
                g.DrawLine(pen, r.Right - 1, r.Top, r.Right - 1, r.Bottom - 1);
                g.DrawLine(pen, r.Left, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
            }

            // Colored right-edge silk tip
            int tipW = active ? 6 : 4;
            using (var brA = new SolidBrush(active || hovered ? accent : Palette.BorderDim))
                g.FillRectangle(brA, r.Right - tipW - 2, r.Top + 3, tipW, r.Height - 6);

            // Numeral inside tab
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            using (var f = GameFont.Create(11f))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var brT = new SolidBrush(active ? Color.White : (hovered ? Palette.InkPri : Palette.InkNote)))
                g.DrawString(numeral, f, brT, new RectangleF(r.Left, r.Top, r.Width - tipW - 2, r.Height), sf);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Palette.ChromaKey);

            if (_stage == BookStage.Intro)
            {
                float rise = (1f - EaseOutCubic(Seg(_animT, 0f, 0.55f))) * 74f;
                DrawClosedCoverAt(g, ClosedX, BaseY + (int)Math.Round(rise), _animT, true);
            }
            else if (_stage == BookStage.Closed)
            {
                DrawClosedCoverAt(g, ClosedX, BaseY, 1f, true);
            }
            else if (_stage == BookStage.Opening)
            {
                DrawFlipAnimation(g, EaseInOut(_animT));
            }
            else if (_stage == BookStage.Closing)
            {
                DrawFlipAnimation(g, 1f - EaseInOut(_animT));
            }
            else if (_stage == BookStage.PageFlip)
            {
                DrawInnerPageTurn(g, EaseInOut(_animT), _flipForward);
            }
            else if (_stage == BookStage.OpenReveal)
            {
                DrawOpenBook(g, _animT);
            }
            else
            {
                DrawOpenBook(g, 1f);
            }
        }

        private void DrawClosedCoverAt(Graphics g, int bx, int by, float revealT, bool drawLivePrompt)
        {
            if (_bookClosed != null)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_bookClosed, bx, by, ClosedW, ClosedH);
            }

            DrawStarsInRect(g, new Rectangle(bx + 52, by + 24, ClosedW - 88, ClosedH - 68), Seg(revealT, 0.10f, 0.60f));

            float cx = bx + 277f;

            // 1. Clean 1:1 Flan_MainPic + breathing crimson eyes
            float flanA = EaseOutCubic(Seg(revealT, 0.14f, 0.58f));
            float eyeA  = EaseOutCubic(Seg(revealT, 0.30f, 0.72f));
            int fw = 420, fh = 281;
            int fx = (int)Math.Round(cx - fw / 2f);
            int fy = by + 56;
            DrawFlanWithPulsingEyes(g, fx, fy, fw, fh, flanA, eyeA);

            // "TR Yama" centered inside the book/board Flan holds (matching in-game main menu text!)
            if (flanA > 0.25f)
            {
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                using (var fBoard = GameFont.Create(22f))
                    GameFont.DrawMenuGlowText(g, "TR Yama", fBoard, Palette.InkPri, Palette.RedDark, cx - 5f, fy + 162f, true, flanA);
            }

            // 2. Colorful Flandre 7-crystal title
            float titleQ = EaseOutCubic(Seg(revealT, 0.36f, 0.80f));
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            using (var fTitle = GameFont.Create(44f))
                GameFont.DrawCrystalTitle(g, "Flan's BN", fTitle, cx, by + 356f, titleQ);

            // 3. Crimson subtitle
            float subQ = EaseOutCubic(Seg(revealT, 0.48f, 0.85f));
            using (var fSub = GameFont.Create(22f))
                GameFont.DrawMenuGlowText(g, "TÜRKÇE YAMA", fSub, Palette.RedHi, Palette.RedDark, cx, by + 414f, true, subQ);

            // 4. Clean dotted divider + crimson diamond
            float divQ = EaseOutCubic(Seg(revealT, 0.55f, 0.90f));
            int divY = by + 458;
            int halfSpan = (int)Math.Round(148f * divQ);
            if (halfSpan > 16)
            {
                GameFont.DrawDottedLine(g, (int)cx - halfSpan, (int)cx - 18, divY, Palette.BorderDim, 6, 2);
                GameFont.DrawDottedLine(g, (int)cx + 18, (int)cx + halfSpan, divY, Palette.BorderDim, 6, 2);
            }
            if (divQ > 0.1f)
                GameFont.DrawPixelDiamond(g, (int)cx, divY, 5, Palette.Red, true);

            // 5. Minimal edition seal
            float verQ = EaseOutCubic(Seg(revealT, 0.62f, 0.95f));
            if (verQ > 0.02f)
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var fVer = GameFont.Create(15f))
                using (var sf = GameFont.TypographicMeasure())
                {
                    string vLine = "v" + InstallerCore.MainVersion + "  \u00B7  Secret v" + InstallerCore.SecretVersion;
                    float vw = g.MeasureString(vLine, fVer, 1000, sf).Width;
                    using (var br = new SolidBrush(Color.FromArgb((int)(255 * verQ), Palette.Gold)))
                        g.DrawString(vLine, fVer, br, (float)Math.Round(cx - vw / 2f), by + 480f, sf);
                }
            }

            // 6. Intro preview of "Okumaya Başla" before the live button appears
            if (drawLivePrompt && _stage == BookStage.Intro)
            {
                float btnQ = EaseOutCubic(Seg(revealT, 0.72f, 1.0f));
                if (btnQ > 0.05f)
                {
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    using (var fBtn = GameFont.Create(26f))
                        GameFont.DrawMenuGlowText(g, "Okumaya Başla", fBtn, Palette.InkPri, Palette.RedDark, cx, by + 556f, true, btnQ);
                }
            }
        }

        private void DrawFlipAnimation(Graphics g, float u)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;

            int spineX = (int)Math.Round(ClosedX + (SpineOpenX - ClosedX) * u);
            int halfW = ClosedW;
            int bodyH = OpenH - 24;

            if (_bookOpenRight != null)
                g.DrawImage(_bookOpenRight, spineX, BaseY, halfW, bodyH);

            if (u < 0.5f)
            {
                float coverScale = 1f - 2f * u;
                int cw = Math.Max(4, (int)Math.Round(ClosedW * coverScale));
                int lift = (int)Math.Round(Math.Sin(u * Math.PI) * 10f);
                Bitmap src = _coverFlipSnapshot != null ? _coverFlipSnapshot : _bookClosed;
                if (src != null)
                    g.DrawImage(src, spineX, BaseY - lift / 2, cw, bodyH);

                using (var brEdge = new SolidBrush(Palette.InkPri))
                    g.FillRectangle(brEdge, spineX + cw - 3, BaseY - lift / 2 + 2, 3, bodyH - 4);
            }
            else
            {
                float leftScale = 2f * u - 1f;
                int lw = Math.Max(4, (int)Math.Round(halfW * leftScale));
                int lift = (int)Math.Round(Math.Sin(u * Math.PI) * 10f);
                if (_bookOpenLeft != null)
                    g.DrawImage(_bookOpenLeft, spineX - lw, BaseY - lift / 2, lw, bodyH);

                using (var brEdge = new SolidBrush(Palette.InkPri))
                    g.FillRectangle(brEdge, spineX - lw, BaseY - lift / 2 + 2, 3, bodyH - 4);
            }

            using (var brSp = new SolidBrush(Palette.Red))
                g.FillRectangle(brSp, spineX - 1, BaseY + 4, 2, bodyH - 8);
        }

        /// <summary>Smooth single-leaf page turn between Spread I (Kurulum) and Spread II (Nüsha)!</summary>
        private void DrawInnerPageTurn(Graphics g, float u, bool forward)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;

            if (_bookOpen != null)
                g.DrawImage(_bookOpen, OpenX, BaseY, OpenW, OpenH);
            DrawBookmarkTabs(g);

            int halfW = ClosedW - 14;
            int bodyH = OpenH - 34;
            float p = forward ? u : (1f - u);
            int lift = (int)Math.Round(Math.Sin(p * Math.PI) * 12f);

            if (p < 0.5f)
            {
                int w = Math.Max(4, (int)Math.Round(halfW * (1f - 2f * p)));
                using (var br = new SolidBrush(Color.FromArgb(10, 9, 12)))
                    g.FillRectangle(br, SpineOpenX, BaseY + 6 - lift / 2, w, bodyH);
                using (var pen = new Pen(Palette.InkPri, 2f))
                    g.DrawRectangle(pen, SpineOpenX, BaseY + 6 - lift / 2, w, bodyH);
                GameFont.DrawDottedLine(g, SpineOpenX + 12, SpineOpenX + w - 12, BaseY + 24 - lift / 2, Palette.BorderDim, 6, 2);
            }
            else
            {
                int w = Math.Max(4, (int)Math.Round(halfW * (2f * p - 1f)));
                using (var br = new SolidBrush(Color.FromArgb(10, 9, 12)))
                    g.FillRectangle(br, SpineOpenX - w, BaseY + 6 - lift / 2, w, bodyH);
                using (var pen = new Pen(Palette.InkPri, 2f))
                    g.DrawRectangle(pen, SpineOpenX - w, BaseY + 6 - lift / 2, w, bodyH);
                GameFont.DrawDottedLine(g, SpineOpenX - w + 12, SpineOpenX - 12, BaseY + 24 - lift / 2, Palette.BorderDim, 6, 2);
            }
        }

        private void DrawOpenBook(Graphics g, float revealT)
        {
            if (_bookOpen != null)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_bookOpen, OpenX, BaseY, OpenW, OpenH);
            }

            // Right-edge physical bookmark tabs
            DrawBookmarkTabs(g);

            // Quiet OLED starfield inside both pages
            DrawStarsInRect(g, new Rectangle(OpenX + 34, BaseY + 24, 480, OpenH - 68), 0.78f);
            DrawStarsInRect(g, new Rectangle(OpenX + 566, BaseY + 24, 480, OpenH - 68), 0.78f);

            if (_spreadIndex == 0)
                DrawSpreadInstall(g, revealT);
            else
                DrawSpreadBooklet(g, revealT);
        }

        private void DrawSpreadInstall(Graphics g, float revealT)
        {
            // =====================================================================
            // LEFT PAGE: Iconic Flan + 7-crystal title + 3 spacious clean highlights
            // =====================================================================
            float lcx = 290f;

            float flanQ = EaseOutCubic(Seg(revealT, 0.0f, 0.48f));
            int fw = 402, fh = 268;
            int fx = (int)Math.Round(lcx - fw / 2f);
            int fy = BaseY + 42;
            DrawFlanWithPulsingEyes(g, fx, fy, fw, fh, flanQ, flanQ);

            if (flanQ > 0.25f)
            {
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                using (var fBoard = GameFont.Create(22f))
                    GameFont.DrawMenuGlowText(g, "TR Yama", fBoard, Palette.InkPri, Palette.RedDark, lcx - 5f, fy + 154f, true, flanQ);
            }

            float titleQ = EaseOutCubic(Seg(revealT, 0.12f, 0.58f));
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            using (var fTitle = GameFont.Create(44f))
                GameFont.DrawCrystalTitle(g, "Flan's BN", fTitle, lcx, BaseY + 320f, titleQ);

            float subQ = EaseOutCubic(Seg(revealT, 0.22f, 0.65f));
            using (var fSub = GameFont.Create(22f))
                GameFont.DrawMenuGlowText(g, "TÜRKÇE YAMA", fSub, Palette.RedHi, Palette.RedDark, lcx, BaseY + 374f, true, subQ);

            if (subQ > 0.05f)
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var fVer = GameFont.Create(14f))
                using (var sf = GameFont.TypographicMeasure())
                {
                    string ver = "v" + InstallerCore.MainVersion + "  \u00B7  Secret v" + InstallerCore.SecretVersion;
                    float vw = g.MeasureString(ver, fVer, 1000, sf).Width;
                    using (var br = new SolidBrush(Color.FromArgb((int)(255 * subQ), Palette.Gold)))
                        g.DrawString(ver, fVer, br, (float)Math.Round(lcx - vw / 2f), BaseY + 406f, sf);
                }
            }

            float divQ = EaseOutCubic(Seg(revealT, 0.26f, 0.68f));
            int divY = BaseY + 436;
            int dSpan = (int)Math.Round(176f * divQ);
            if (dSpan > 16)
            {
                GameFont.DrawDottedLine(g, (int)lcx - dSpan, (int)lcx - 16, divY, Palette.BorderDim, 6, 2);
                GameFont.DrawDottedLine(g, (int)lcx + 16, (int)lcx + dSpan, divY, Palette.BorderDim, 6, 2);
            }
            if (divQ > 0.1f)
                GameFont.DrawPixelDiamond(g, (int)lcx, divY, 4, Palette.Red, true);

            // 3 airy, high-contrast editorial highlights (much cleaner than 5 dense lines!)
            var features = new[]
            {
                Tuple.Create(Palette.RedHi,  "7. Dil Slotu",           "\u2014 CN\u2013Sp orijinal kalır"),
                Tuple.Create(Palette.Cyan,   "4.409 Metin & 24 Görsel", "\u2014 özel Türkçe glifler"),
                Tuple.Create(Palette.Gold,   "Kayıtlar %100 Güvende",  "\u2014 tek tıkla geri alınır")
            };

            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var fItem = GameFont.Create(16f))
            using (var sf = GameFont.TypographicMeasure())
            {
                int by = BaseY + 462;
                for (int i = 0; i < features.Length; i++)
                {
                    float iq = EaseOutCubic(Seg(revealT, 0.30f + i * 0.10f, 0.68f + i * 0.10f));
                    if (iq > 0.02f)
                    {
                        var item = features[i];
                        int slideX = (int)Math.Round((1f - iq) * -14f);
                        int a = (int)(255 * iq);
                        GameFont.DrawPixelDiamond(g, 82 + slideX, by + 10, 4, Color.FromArgb(a, item.Item1), true);
                        float kw = g.MeasureString(item.Item2, fItem, 1000, sf).Width;
                        using (var brK = new SolidBrush(Color.FromArgb(a, item.Item1)))
                            g.DrawString(item.Item2, fItem, brK, 96 + slideX, by + 1, sf);
                        using (var brR = new SolidBrush(Color.FromArgb(a, Palette.InkChoice)))
                            g.DrawString(item.Item3, fItem, brR, 96 + slideX + kw + 6f, by + 1, sf);
                    }
                    by += 36;
                }
            }

            // =====================================================================
            // RIGHT PAGE: Clean, Borderless Editorial Control Layout!
            // =====================================================================
            float hdrQ = EaseOutCubic(Seg(revealT, 0.05f, 0.55f));
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var fHdr = GameFont.Create(24f))
            using (var sf = GameFont.TypographicMeasure())
            {
                string hdr = "KURULUM";
                GameFont.DrawMenuGlowText(g, hdr, fHdr, Palette.InkPri, Palette.Red, 594, BaseY + 46, false, hdrQ);
                float hw = g.MeasureString(hdr, fHdr, 1000, sf).Width;
                int dotStart = (int)(594 + hw + 16);
                int dotEnd = dotStart + (int)Math.Round((944 - dotStart) * EaseOutCubic(Seg(revealT, 0.15f, 0.72f)));
                GameFont.DrawDottedLine(g, dotStart, dotEnd, BaseY + 60, Palette.Red, 6, 2);
            }

            float bodyQ = EaseOutCubic(Seg(revealT, 0.25f, 0.85f));
            if (bodyQ > 0.05f)
            {
                int aB = (int)(255 * bodyQ);
                using (var fLbl = GameFont.Create(14f))
                using (var br = new SolidBrush(Color.FromArgb(aB, Palette.InkHead)))
                    g.DrawString("Oyun Klasörü (Flan's BN.exe)", fLbl, br, 594, BaseY + 96);

                // Subtle dotted underline beneath borderless OLED path box (replaces clunky Win32 rectangle!)
                GameFont.DrawDottedLine(g, 594, 944, BaseY + 148, Color.FromArgb(aB, Palette.BorderMid), 4, 2);

                // Live status indicator
                GameFont.DrawPixelDiamond(g, 602, BaseY + 172, 4, Color.FromArgb(aB, _statusColor), true);
                using (var fSt = GameFont.Create(15f))
                using (var br = new SolidBrush(Color.FromArgb(aB, _statusColor)))
                    g.DrawString(_statusText, fSt, br, 616, BaseY + 162);

                // Clean borderless live status feed below progress bar (replaces big empty log box!)
                int logY = BaseY + 486;
                using (var fLog = GameFont.Create(14f))
                {
                    int startIdx = Math.Max(0, _logLines.Count - 4);
                    for (int i = startIdx; i < _logLines.Count; i++)
                    {
                        bool newest = (i == _logLines.Count - 1);
                        Color lc = newest ? Palette.InkPri : Palette.InkNote;
                        using (var br = new SolidBrush(Color.FromArgb(aB, lc)))
                            g.DrawString(_logLines[i], fLog, br, 594, logY);
                        logY += 24;
                    }
                }

                // Bottom tip + subtle page folio ("01 / 02")
                GameFont.DrawDottedLine(g, 594, 1054, BaseY + 596, Color.FromArgb(aB, Palette.BorderDim), 6, 2);
                using (var fTip = GameFont.Create(14f))
                using (var sf = GameFont.TypographicMeasure())
                {
                    string t1 = "Oyunda: Ayarlar \u2192 Dil \u2192";
                    string t2 = "'Türkçe'";
                    float w1 = g.MeasureString(t1, fTip, 1000, sf).Width;
                    using (var br1 = new SolidBrush(Color.FromArgb(aB, Palette.InkHead)))
                        g.DrawString(t1, fTip, br1, 594, BaseY + 610, sf);
                    using (var br2 = new SolidBrush(Color.FromArgb(aB, Palette.RedHi)))
                        g.DrawString(t2, fTip, br2, 594 + w1 + 6f, BaseY + 610, sf);

                    string folio = "01 / 02 \u2192";
                    float fw2 = g.MeasureString(folio, fTip, 1000, sf).Width;
                    using (var brF = new SolidBrush(Color.FromArgb(aB, _hoverTab == 1 ? Palette.Gold : Palette.InkHead)))
                        g.DrawString(folio, fTip, brF, 1054 - fw2, BaseY + 610, sf);
                }
            }
        }

        /// <summary>
        /// Spread II ("II. NÜSHA"): Old-school boxed-game bonus booklet & translator's note!
        /// </summary>
        private void DrawSpreadBooklet(Graphics g, float revealT)
        {
            float q = EaseOutCubic(Seg(revealT, 0.05f, 0.75f));
            int a = (int)(255 * q);
            if (a < 8) return;

            // =====================================================================
            // LEFT PAGE: "GECE YARISI NÜSHASI" — Translator's Collector Note
            // =====================================================================
            float lcx = 290f;

            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            using (var fTop = GameFont.Create(11f))
            using (var sf = GameFont.TypographicMeasure())
            {
                string tag = "KOLEKSİYON EK KİTAPÇIĞI";
                float tw = g.MeasureString(tag, fTop, 1000, sf).Width;
                using (var br = new SolidBrush(Color.FromArgb(a, Palette.Gold)))
                    g.DrawString(tag, fTop, br, (float)Math.Round(lcx - tw / 2f), BaseY + 46f, sf);
            }

            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var fH = GameFont.Create(28f))
                GameFont.DrawMenuGlowText(g, "GECE YARISI NÜSHASI", fH, Palette.InkPri, Palette.Red, lcx, BaseY + 70f, true, q);

            int dSpan = (int)Math.Round(186f * q);
            if (dSpan > 16)
            {
                GameFont.DrawDottedLine(g, (int)lcx - dSpan, (int)lcx - 16, BaseY + 114, Palette.Red, 6, 2);
                GameFont.DrawDottedLine(g, (int)lcx + 16, (int)lcx + dSpan, BaseY + 114, Palette.Red, 6, 2);
            }
            GameFont.DrawPixelDiamond(g, (int)lcx, BaseY + 114, 4, Palette.Gold, true);

            // Author's personal collector's booklet foreword
            string[] paragraphs = new[]
            {
                "Bu Türkçe yama, Flan's BN'in karanlık ama sıcacık masalını kendi öz Türkçemizde eksiksiz okuyabilmek için doğrudan Çinceden yani geliştiricinin asıl dilinden ve o dilin gerekliliklerine sadık kalınarak çevrilmiştir.",
                "Mevcut 6 orijinal dilin hiçbirine dokunmadan bağımsız 7. bir dil slotu eklenip eksiksiz bir şekilde İ, ı, Ş, ş harfleri piksel piksel oyunun kendi yazı tipine işlenmiştir.",
                "İyi okumalar! Gece yarısı Flan'ın bodrumunda sayfaların arasında kaybolmamaya dikkat edin."
            };

            using (var fBody = GameFont.Create(15.5f))
            using (var br = new SolidBrush(Color.FromArgb(a, Palette.InkChoice)))
            {
                float py = BaseY + 136f;
                foreach (string para in paragraphs)
                {
                    SizeF psz = g.MeasureString(para, fBody, 428);
                    g.DrawString(para, fBody, br, new RectangleF(76, py, 428, psz.Height + 6f));
                    py += psz.Height + 20f;
                }
            }

            // Signature line
            using (var fSig = GameFont.Create(18f))
            using (var sf = GameFont.TypographicMeasure())
            {
                string sig = "\u2014 Astrolyne";
                float sw = g.MeasureString(sig, fSig, 1000, sf).Width;
                GameFont.DrawMenuGlowText(g, sig, fSig, Palette.RedHi, Palette.RedDark, 500 - sw, BaseY + 434f, false, q);
            }

            // 3 crisp pixel collector stat seals along bottom of left page
            GameFont.DrawDottedLine(g, 76, 504, BaseY + 474, Color.FromArgb(a, Palette.BorderDim), 6, 2);
            var seals = new[]
            {
                Tuple.Create("4.409", "METİN SATIRI", Palette.Gold),
                Tuple.Create("24",    "TÜRKÇE GÖRSEL", Palette.Violet),
                Tuple.Create("7.",    "BAĞIMSIZ DİL",  Palette.Cyan)
            };
            int sx = 78;
            foreach (var sl in seals)
            {
                var box = new Rectangle(sx, BaseY + 498, 132, 74);
                using (var p = new Pen(Color.FromArgb(a, Palette.BorderDim), 1f))
                    g.DrawRectangle(p, box);
                using (var fNum = GameFont.Create(26f))
                using (var fCap = GameFont.Create(11f))
                using (var sfC = new StringFormat { Alignment = StringAlignment.Center })
                {
                    using (var brN = new SolidBrush(Color.FromArgb(a, sl.Item3)))
                        g.DrawString(sl.Item1, fNum, brN, new RectangleF(box.X, box.Y + 10, box.Width, 34), sfC);
                    using (var brC = new SolidBrush(Color.FromArgb(a, Palette.InkHead)))
                        g.DrawString(sl.Item2, fCap, brC, new RectangleF(box.X, box.Y + 48, box.Width, 18), sfC);
                }
                sx += 146;
            }

            using (var fFoot = GameFont.Create(13f))
            using (var brF = new SolidBrush(Color.FromArgb(a, Palette.InkNote)))
                g.DrawString("Flan's BN v" + InstallerCore.MainVersion + "  \u00B7  Secret Room v" + InstallerCore.SecretVersion, fFoot, brF, 78, BaseY + 612);

            // =====================================================================
            // RIGHT PAGE: Usage Guide & Live Booklet Diagnostics
            // =====================================================================
            using (var fHdr = GameFont.Create(24f))
            using (var sf = GameFont.TypographicMeasure())
            {
                string hdr = "KULLANIM REHBERİ";
                GameFont.DrawMenuGlowText(g, hdr, fHdr, Palette.Gold, Palette.RedDark, 594, BaseY + 46, false, q);
                float hw = g.MeasureString(hdr, fHdr, 1000, sf).Width;
                int dotStart = (int)(594 + hw + 16);
                int dotEnd = dotStart + (int)Math.Round((944 - dotStart) * q);
                GameFont.DrawDottedLine(g, dotStart, dotEnd, BaseY + 60, Palette.Gold, 6, 2);
            }

            var steps = new[]
            {
                Tuple.Create("01", Palette.RedHi,  "İlk sayfadan KUR (veya ONAR) küresine tıkla."),
                Tuple.Create("02", Palette.Gold,   "Oyunu aç; Ayarlar \u2192 Dil menüsünden 'Türkçe' seç."),
                Tuple.Create("03", Palette.Cyan,   "Secret Room aynı dil ayarını otomatik izler."),
                Tuple.Create("04", Palette.Green,  "Kayıtlar ve orijinal dosyalar hiç değişmez.")
            };

            using (var fNum = GameFont.Create(18f))
            using (var fTxt = GameFont.Create(16f))
            {
                int sy = BaseY + 106;
                for (int i = 0; i < steps.Length; i++)
                {
                    float iq = EaseOutCubic(Seg(revealT, 0.15f + i * 0.10f, 0.60f + i * 0.10f));
                    int ia = (int)(255 * iq);
                    if (ia > 8)
                    {
                        var st = steps[i];
                        using (var brN = new SolidBrush(Color.FromArgb(ia, st.Item2)))
                            g.DrawString(st.Item1, fNum, brN, 594, sy);
                        using (var brT = new SolidBrush(Color.FromArgb(ia, Palette.InkPri)))
                            g.DrawString(st.Item3, fTxt, brT, 634, sy + 2);
                    }
                    sy += 46;
                }
            }

            // Live Booklet Diagnostics
            GameFont.DrawDottedLine(g, 594, 1054, BaseY + 302, Color.FromArgb(a, Palette.BorderDim), 6, 2);

            string dir = _txtPath.Text.Trim();
            bool mainOk = InstallerCore.IsPatchInstalled(dir);
            bool secHas = InstallerCore.HasSecretRoom(dir);
            bool secOk  = InstallerCore.IsSecretPatchInstalled(dir);

            using (var fSub = GameFont.Create(16f))
                GameFont.DrawMenuGlowText(g, "NÜSHA DURUMU", fSub, Palette.InkPri, Palette.RedDark, 594, BaseY + 322, false, q);

            using (var fRow = GameFont.Create(15f))
            {
                DrawDiagRow(g, fRow, 594, BaseY + 358, "Ana Oyun (v" + InstallerCore.MainVersion + ")", mainOk ? "Kurulu" : "Kurulu değil", mainOk ? Palette.Green : Palette.Gold, a);
                DrawDiagRow(g, fRow, 594, BaseY + 388, "Secret Room (v" + InstallerCore.SecretVersion + ")", secOk ? "Kurulu" : (secHas ? "Kurulu değil" : "Bulunamadı"), secOk ? Palette.Green : Palette.InkHead, a);
                DrawDiagRow(g, fRow, 594, BaseY + 418, "Dil Slotu", "Slot 6 ('Türkçe' — Bağımsız)", Palette.Cyan, a);
            }

            // Bottom folio ("← 02 / 02")
            GameFont.DrawDottedLine(g, 594, 1054, BaseY + 596, Color.FromArgb(a, Palette.BorderDim), 6, 2);
            using (var fTip = GameFont.Create(14f))
            using (var sf = GameFont.TypographicMeasure())
            {
                using (var brL = new SolidBrush(Color.FromArgb(a, Palette.InkNote)))
                    g.DrawString("Sol/Sağ ok tuşlarıyla da sayfa çevirebilirsin.", fTip, brL, 594, BaseY + 610, sf);

                string folio = "\u2190 02 / 02";
                float fw2 = g.MeasureString(folio, fTip, 1000, sf).Width;
                using (var brF = new SolidBrush(Color.FromArgb(a, _hoverTab == 0 ? Palette.RedHi : Palette.Gold)))
                    g.DrawString(folio, fTip, brF, 1054 - fw2, BaseY + 610, sf);
            }
        }

        private static void DrawDiagRow(Graphics g, Font f, int x, int y, string label, string val, Color valCol, int alpha)
        {
            GameFont.DrawPixelDiamond(g, x + 6, y + 9, 3, Color.FromArgb(alpha, valCol), true);
            using (var brL = new SolidBrush(Color.FromArgb(alpha, Palette.InkHead)))
                g.DrawString(label + ":", f, brL, x + 18, y);
            using (var brV = new SolidBrush(Color.FromArgb(alpha, valCol)))
                g.DrawString(val, f, brV, x + 220, y);
        }

        private void RefreshState()
        {
            string dir = _txtPath.Text.Trim();
            bool valid = InstallerCore.IsValidGameDir(dir);
            bool hasSecret = valid && InstallerCore.HasSecretRoom(dir);
            bool installed = valid && InstallerCore.IsPatchInstalled(dir);
            string running = InstallerCore.GetRunningGameProcess();

            if (!valid)
            {
                _statusColor = Palette.RedHi;
                _statusText = "Bu klasörde 'Flan's BN.exe' bulunamadı.";
                _chkSecret.Enabled = false;
                _chkSecret.Badge = "(oyun klasörü seçin)";
                _orbMain.LabelText = "KUR";
                _orbMain.Enabled = false;
                _btnUninstall.Enabled = false;
                _btnLaunch.Enabled = false;
                _btnOpenFolder.Enabled = Directory.Exists(dir);
            }
            else if (running != null)
            {
                _statusColor = Palette.Gold;
                _statusText = running + " açık — işlem öncesi kapatın.";
                _chkSecret.Enabled = hasSecret && !_busy;
                _chkSecret.Badge = hasSecret ? "(algılandı)" : "(yok)";
                _orbMain.LabelText = installed ? "ONAR" : "KUR";
                _orbMain.Enabled = !_busy;
                _btnUninstall.Enabled = installed && !_busy;
                _btnLaunch.Enabled = false;
                _btnOpenFolder.Enabled = true;
            }
            else
            {
                _statusColor = Palette.Green;
                _statusText = installed
                    ? "Türkçe yama kurulu — Onarabilir veya Kaldırabilirsiniz."
                    : "Oyun doğrulandı — kuruluma hazır.";
                _chkSecret.Enabled = hasSecret && !_busy;
                _chkSecret.Badge = hasSecret ? "(algılandı)" : "(bulunamadı)";
                _orbMain.LabelText = installed ? "ONAR" : "KUR";
                _orbMain.Enabled = !_busy;
                _btnUninstall.Enabled = installed && !_busy;
                _btnLaunch.Enabled = !_busy;
                _btnOpenFolder.Enabled = true;
            }
            _orbMain.Invalidate();
            _btnUninstall.Invalidate();
            _btnLaunch.Invalidate();
            _btnOpenFolder.Invalidate();
            Invalidate();
        }

        private void BrowseFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Flan's BN oyun klasörünü seçin (Flan's BN.exe içeren klasör)";
                if (!string.IsNullOrWhiteSpace(_txtPath.Text) && Directory.Exists(_txtPath.Text))
                    dlg.SelectedPath = _txtPath.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtPath.Text = dlg.SelectedPath;
                    AppendLog("Klasör seçildi: " + dlg.SelectedPath);
                }
            }
        }

        private void OpenGameFolder()
        {
            try
            {
                string dir = _txtPath.Text.Trim();
                if (Directory.Exists(dir))
                    Process.Start("explorer.exe", dir);
            }
            catch { }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _txtPath.Enabled = !busy;
            _btnBrowse.Enabled = !busy;
            _btnBackCover.Enabled = !busy;
            RefreshState();
        }

        private void AppendLog(string msg)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(AppendLog), msg); return; }
            _logLines.Add("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg);
            if (_logLines.Count > 24) _logLines.RemoveAt(0);
            Invalidate(new Rectangle(590, BaseY + 480, 470, 112));
        }

        private void SetProgress(int pct, string msg)
        {
            if (InvokeRequired) { BeginInvoke(new Action<int, string>(SetProgress), pct, msg); return; }
            _progress.Value = pct;
            AppendLog(msg);
        }

        private async Task DoInstallOrRepairAsync()
        {
            if (_busy) return;
            string dir = _txtPath.Text.Trim();
            bool doSecret = _chkSecret.Enabled && _chkSecret.Checked;
            string action = InstallerCore.IsPatchInstalled(dir) ? "Onarım" : "Kurulum";

            SetBusy(true);
            _progress.Value = 0;
            AppendLog(action + " başlatılıyor...");
            try
            {
                await Task.Run(() => InstallerCore.InstallOrRepair(dir, doSecret, SetProgress));
                SoundBank.PlayDone();
                AppendLog("Hazır! Oyunda Ayarlar \u2192 Dil \u2192 'Türkçe' seçin.");
            }
            catch (Exception ex)
            {
                _progress.Value = 0;
                AppendLog("HATA: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task DoUninstallAsync()
        {
            if (_busy) return;
            string dir = _txtPath.Text.Trim();
            using (var confirm = new OledConfirmDialog(
                "Yamayı Kaldır",
                "Türkçe yama (ve varsa Secret Room eklentisi) beyaz liste ile temizce kaldırılacak. Kayıt dosyalarınız ve orijinal oyun dosyalarınız hiç değiştirilmeyecek.",
                "Evet, Kaldır",
                "Vazgeç"))
            {
                if (confirm.ShowDialog(this) != DialogResult.Yes)
                    return;
            }

            SetBusy(true);
            _progress.Value = 0;
            AppendLog("Kaldırma başlatılıyor...");
            try
            {
                await Task.Run(() => InstallerCore.Uninstall(dir, SetProgress));
                SoundBank.PlayPageFlip();
            }
            catch (Exception ex)
            {
                _progress.Value = 0;
                AppendLog("HATA: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void LaunchGame()
        {
            try
            {
                string dir = _txtPath.Text.Trim();
                string exe = Path.Combine(dir, "Flan's BN.exe");
                if (!File.Exists(exe)) return;
                SoundBank.PlayBookOpen();
                Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = dir });
                AppendLog("Flan's BN başlatıldı.");
            }
            catch (Exception ex)
            {
                AppendLog("HATA: Oyun başlatılamadı: " + ex.Message);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_animTimer != null) { _animTimer.Stop(); _animTimer.Dispose(); }
                if (_bookClosed != null) _bookClosed.Dispose();
                if (_bookOpen != null) _bookOpen.Dispose();
                if (_bookOpenLeft != null) _bookOpenLeft.Dispose();
                if (_bookOpenRight != null) _bookOpenRight.Dispose();
                if (_flanArt != null) _flanArt.Dispose();
                if (_flanEyes != null) _flanEyes.Dispose();
                if (_energyRim != null) _energyRim.Dispose();
                if (_coverFlipSnapshot != null) _coverFlipSnapshot.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        private static void CaptureShot(BookStage stage, int spread, float animT, bool previewHover, string outPng)
        {
            using (var f = new SetupForm(stage, spread, animT, true, previewHover))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-3000, -3000);
                f.Show();
                Application.DoEvents();
                using (var bmp = new Bitmap(f.Width, f.Height, PixelFormat.Format32bppArgb))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    for (int y = 0; y < bmp.Height; y++)
                    {
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            Color c = bmp.GetPixel(x, y);
                            if (c.R == 255 && c.G == 0 && c.B == 255)
                                bmp.SetPixel(x, y, Color.FromArgb(0, 0, 0, 0));
                        }
                    }
                    bmp.Save(outPng, ImageFormat.Png);
                }
                f.Close();
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length >= 2 && args[0] == "--smoke-dir")
            {
                string testDir = args[1];
                InstallerCore.InstallOrRepair(testDir, true, (p, m) => Console.WriteLine(p + "% " + m));
                if (!InstallerCore.IsPatchInstalled(testDir)) return 2;
                InstallerCore.InstallOrRepair(testDir, true, (p, m) => Console.WriteLine("REPAIR " + p + "% " + m));
                InstallerCore.Uninstall(testDir, (p, m) => Console.WriteLine("UNINST " + p + "% " + m));
                if (InstallerCore.IsPatchInstalled(testDir)) return 3;
                Console.WriteLine("SMOKE_OK");
                return 0;
            }

            if (args.Length >= 2 && args[0] == "--screenshot-cover")
            {
                CaptureShot(BookStage.Closed, 0, 1f, false, args[1]);
                return 0;
            }
            if (args.Length >= 2 && args[0] == "--screenshot-cover-hover")
            {
                CaptureShot(BookStage.Closed, 0, 1f, true, args[1]);
                return 0;
            }
            if (args.Length >= 2 && args[0] == "--screenshot-open")
            {
                CaptureShot(BookStage.Open, 0, 1f, false, args[1]);
                return 0;
            }
            if (args.Length >= 2 && args[0] == "--screenshot-open-hover")
            {
                CaptureShot(BookStage.Open, 0, 1f, true, args[1]);
                return 0;
            }
            if (args.Length >= 2 && args[0] == "--screenshot-notes")
            {
                CaptureShot(BookStage.Open, 1, 1f, false, args[1]);
                return 0;
            }

            Application.Run(new SetupForm(BookStage.Intro, 0, 0f, false, false));
            return 0;
        }
    }
}
