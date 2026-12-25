using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlansBN.Turkish
{
    public static class FontFallbackManager
    {
        private const string ProbeChars = "ÇçĞğİıÖöŞşÜüÂâÎîÛû“”‘’…—–«»×《》◇☆";
        private const string FontLana = "LanaPixel SDF";
        private const string FontSilver = "Silver_cn SDF";
        private const string FontChill = "ChillBitmap_7px SDF";

        private static readonly HashSet<int> LoggedFontIds = new HashSet<int>();
        private static readonly Dictionary<int, (Text Comp, Font Orig)> SwappedLegacyFonts = new Dictionary<int, (Text, Font)>();
        private static bool _loggedLegacySummary;
        private static bool _warnedMissingSourceFont;
        private static TMP_FontAsset _cachedFullTrFont;

        public static TMP_FontAsset GetFullTurkishPixelFont()
        {
            if (_cachedFullTrFont != null) return _cachedFullTrFont;
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (fonts == null) return null;
            TMP_FontAsset lana = null, chill = null;
            foreach (var f in fonts)
            {
                if (f == null) continue;
                string n = f.name ?? string.Empty;
                if (string.Equals(n, FontSilver, StringComparison.Ordinal))
                {
                    _cachedFullTrFont = f;
                    return f;
                }
                if (string.Equals(n, FontLana, StringComparison.Ordinal)) lana = f;
                else if (string.Equals(n, FontChill, StringComparison.Ordinal)) chill = f;
            }
            _cachedFullTrFont = lana ?? chill;
            return _cachedFullTrFont;
        }

        public static void ApplyAllLoadedFonts(string reason)
        {
            try
            {
                var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                if (fonts == null || fonts.Length == 0)
                {
                    Plugin.Log.LogInfo($"[TR-Font] ({reason}) no TMP_FontAsset loaded yet.");
                    return;
                }

                TMP_FontAsset lana = null;
                TMP_FontAsset silver = null;
                TMP_FontAsset chill = null;

                foreach (var f in fonts)
                {
                    if (f == null) continue;
                    string n = f.name ?? string.Empty;
                    if (n.EndsWith(" [TR-Synth]", StringComparison.Ordinal)) continue;
                    if (string.Equals(n, FontLana, StringComparison.Ordinal)) lana = f;
                    else if (string.Equals(n, FontSilver, StringComparison.Ordinal)) silver = f;
                    else if (string.Equals(n, FontChill, StringComparison.Ordinal)) chill = f;
                }

                if (silver != null) _cachedFullTrFont = silver;
                else if (lana != null && _cachedFullTrFont == null) _cachedFullTrFont = lana;

                // Append-only fallback chains — NEVER clear existing entries (preserves Silver - Rogue CJK Supplement & ark->fusion!).
                var pixelChain = BuildUniqueList(lana, silver, chill);
                var symbolTail = BuildUniqueList(silver, chill);

                int addedLinks = 0;
                foreach (var f in fonts)
                {
                    if (f == null) continue;
                    string n = f.name ?? string.Empty;
                    if (n.EndsWith(" [TR-Synth]", StringComparison.Ordinal)) continue;

                    // Synthesize pixel-identical İ, ı, Ş, ş SDF glyphs at fallback index 0 for ark-pixel & fusion-pixel fonts!
                    if (TurkishGlyphSynthesizer.EnsureSynthesizedFallback(f))
                        addedLinks++;

                    // Choose tail list per font group.
                    List<TMP_FontAsset> toAppend = null;
                    if (n.StartsWith("fusion_", StringComparison.Ordinal) ||
                        n.StartsWith("ark_", StringComparison.Ordinal) ||
                        n.StartsWith("Chusung", StringComparison.Ordinal) ||
                        n.StartsWith("Bangers", StringComparison.Ordinal))
                    {
                        toAppend = pixelChain;
                    }
                    else if (string.Equals(n, FontLana, StringComparison.Ordinal) ||
                             string.Equals(n, "LiberationSans SDF - Fallback", StringComparison.Ordinal) ||
                             string.Equals(n, "LiberationSans SDF", StringComparison.Ordinal) ||
                             string.Equals(n, "Roboto-Bold SDF", StringComparison.Ordinal))
                    {
                        toAppend = symbolTail;
                    }

                    if (toAppend != null && toAppend.Count > 0)
                    {
                        if (f.fallbackFontAssetTable == null)
                            f.fallbackFontAssetTable = new List<TMP_FontAsset>();

                        foreach (var fb in toAppend)
                        {
                            if (fb == null || ReferenceEquals(fb, f)) continue;
                            if (!f.fallbackFontAssetTable.Contains(fb))
                            {
                                f.fallbackFontAssetTable.Add(fb);
                                addedLinks++;
                            }
                        }
                    }

                    // Ensure dynamic probe adds glyphs on newly-wired fonts & log verification matrix once per font.
                    if (Plugin.Store != null && Plugin.Store.Config.LogGlyphMatrix && LoggedFontIds.Add(f.GetInstanceID()))
                    {
                        if (n.StartsWith("fusion_", StringComparison.Ordinal) ||
                            n.StartsWith("ark_", StringComparison.Ordinal) ||
                            n.StartsWith("Chusung", StringComparison.Ordinal) ||
                            n.StartsWith("Bangers", StringComparison.Ordinal) ||
                            string.Equals(n, FontLana, StringComparison.Ordinal) ||
                            string.Equals(n, FontSilver, StringComparison.Ordinal) ||
                            string.Equals(n, FontChill, StringComparison.Ordinal) ||
                            string.Equals(n, "LiberationSans SDF - Fallback", StringComparison.Ordinal) ||
                            string.Equals(n, "Roboto-Bold SDF", StringComparison.Ordinal))
                        {
                            LogFontProbe(f, reason);
                        }
                    }
                }

                // Append Silver_cn -> ChillBitmap_7px to TMP_Settings global fallback list (non-destructive).
                if (symbolTail.Count > 0 && TMP_Settings.instance != null)
                {
                    if (TMP_Settings.fallbackFontAssets == null)
                    {
                        // TMP_Settings.fallbackFontAssets may be empty list; access safely.
                    }
                    else
                    {
                        foreach (var fb in symbolTail)
                        {
                            if (fb != null && !TMP_Settings.fallbackFontAssets.Contains(fb))
                            {
                                TMP_Settings.fallbackFontAssets.Add(fb);
                                addedLinks++;
                            }
                        }
                    }
                }

                // Swap legacy UnityEngine.UI.Text using Chusung* or known Turkish prose controls (BattleHandle.textTipText, TurnEnd.buttonText).
                int legacySwapped = SwapLegacyUiFonts(silver, lana, chill);

                // Optional atlas material normalization (disabled by default; enable in config.json only if live test shows corruption).
                if (Plugin.Store != null && Plugin.Store.Config.NormalizeAtlasMaterials)
                {
                    NormalizeTmpAtlasMaterials();
                }

                Plugin.Log.LogInfo($"[TR-Font] ({reason}) fonts={fonts.Length} lana={(lana != null)} silver={(silver != null)} chill={(chill != null)} addedLinks={addedLinks} legacySwapped={legacySwapped}");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[TR-Font] ({reason}) error: {ex.Message}");
            }
        }

        private static List<TMP_FontAsset> BuildUniqueList(params TMP_FontAsset[] items)
        {
            var res = new List<TMP_FontAsset>();
            foreach (var it in items)
            {
                if (it != null && !res.Contains(it)) res.Add(it);
            }
            return res;
        }

        private static void LogFontProbe(TMP_FontAsset f, string reason)
        {
            try
            {
                var missing = new StringBuilder();
                int ok = 0;
                foreach (char ch in ProbeChars)
                {
                    bool has = f.HasCharacter(ch, true, true);
                    if (has) ok++;
                    else missing.Append(ch);
                }
                string fbNames = string.Empty;
                if (f.fallbackFontAssetTable != null && f.fallbackFontAssetTable.Count > 0)
                {
                    var parts = new List<string>(f.fallbackFontAssetTable.Count);
                    foreach (var x in f.fallbackFontAssetTable)
                        if (x != null) parts.Add(x.name);
                    fbNames = string.Join(" -> ", parts);
                }
                Plugin.Log.LogInfo($"[TR-Glyph] ({reason}) '{f.name}': {ok}/{ProbeChars.Length} missing=[{missing}] fb=[{fbNames}]");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[TR-Glyph] probe failed on '{f?.name}': {ex.Message}");
            }
        }

        public static void RestoreLegacyUiFonts()
        {
            if (SwappedLegacyFonts.Count == 0) return;
            foreach (var kv in SwappedLegacyFonts)
            {
                if (kv.Value.Comp != null && kv.Value.Orig != null)
                    kv.Value.Comp.font = kv.Value.Orig;
            }
            SwappedLegacyFonts.Clear();
            _loggedLegacySummary = false;
        }

        private static int SwapLegacyUiFonts(TMP_FontAsset silver, TMP_FontAsset lana, TMP_FontAsset chill)
        {
            var gdm = Singleton<GameDataManager>.m_Instence;
            if (!Plugin.IsTurkish(gdm)) return 0;

            Font replacement = (silver != null && silver.sourceFontFile != null) ? silver.sourceFontFile :
                               (lana != null && lana.sourceFontFile != null) ? lana.sourceFontFile :
                               (chill != null && chill.sourceFontFile != null) ? chill.sourceFontFile : null;
            if (replacement == null)
            {
                if (!_warnedMissingSourceFont)
                {
                    _warnedMissingSourceFont = true;
                    Plugin.Log?.LogWarning("[TR-Font] No sourceFontFile available on Silver/Lana/Chill for legacy UI.Text swap.");
                }
                return 0;
            }

            // Explicitly ensure known Turkish prose UI.Text fields (BattleHandle.textTipText & TurnEnd.buttonText) get a Turkish font.
            var targetedLegacyIds = new HashSet<int>();
            foreach (var bh in Resources.FindObjectsOfTypeAll<Flan_BN.Battle.BattleHandle>())
                if (bh != null && bh.textTipText != null) targetedLegacyIds.Add(bh.textTipText.GetInstanceID());
            foreach (var te in Resources.FindObjectsOfTypeAll<Flan_BN.Battle.TurnEnd>())
                if (te != null && te.buttonText != null) targetedLegacyIds.Add(te.buttonText.GetInstanceID());

            int swapped = 0;
            bool includeNumeric = Plugin.Store != null && Plugin.Store.Config.PatchLegacyNumericUi;
            var texts = Resources.FindObjectsOfTypeAll<Text>();
            if (texts == null) return 0;

            foreach (var t in texts)
            {
                if (t == null || t.font == null) continue;
                int id = t.GetInstanceID();
                if (SwappedLegacyFonts.ContainsKey(id)) continue;

                string fn = t.font.name ?? string.Empty;
                bool isChusung = fn.StartsWith("Chusung", StringComparison.Ordinal);
                bool isTargeted = targetedLegacyIds.Contains(id);
                bool isNumericRisk = includeNumeric && (fn.StartsWith("fusion_", StringComparison.Ordinal) || fn.StartsWith("ark_", StringComparison.Ordinal));
                if (!isChusung && !isTargeted && !isNumericRisk) continue;
                if (ReferenceEquals(t.font, replacement)) continue;

                SwappedLegacyFonts[id] = (t, t.font);
                t.font = replacement;
                swapped++;
                if (!_loggedLegacySummary)
                {
                    Plugin.Log.LogInfo($"[TR-Font] Legacy UI.Text swapped: '{t.gameObject.name}' ({fn} -> {replacement.name})");
                }
            }
            if (swapped > 0) _loggedLegacySummary = true;
            return swapped;
        }

        private static void NormalizeTmpAtlasMaterials()
        {
            var tmps = Resources.FindObjectsOfTypeAll<TMP_Text>();
            if (tmps == null) return;
            foreach (var t in tmps)
            {
                if (t == null || t.font == null || t.font.material == null) continue;
                var atlas = (t.font.atlasTextures != null && t.font.atlasTextures.Length > 0) ? t.font.atlasTextures[0] : null;
                if (atlas == null || t.fontSharedMaterial == null) continue;
                if (!t.fontSharedMaterial.HasProperty(ShaderUtilities.ID_MainTex)) continue;
                if (t.fontSharedMaterial.GetTexture(ShaderUtilities.ID_MainTex) != atlas)
                {
                    t.fontSharedMaterial = t.font.material;
                }
            }
        }
    }
}
