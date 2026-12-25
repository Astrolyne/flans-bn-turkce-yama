using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace FlansBN.Turkish
{
    /// <summary>
    /// Synthesizes pixel-identical TMP SDF glyphs for the 4 Turkish characters missing from
    /// ark-pixel-12px and fusion-pixel-12px (İ, ı, Ş, ş), derived directly from each font's
    /// native I, i, S, s, Ç, ç pixel grids and matching the host SDF slope (pad=16, spread=17).
    /// Zero original assets are modified and zero external fonts are bundled.
    /// </summary>
    public static class TurkishGlyphSynthesizer
    {
        private const int AtlasW = 512;
        private const int AtlasH = 256;
        private const int Pad = 16;
        private const float Spread = 17.0f;
        private const float DefaultCell = 7.5f; // 90pt / 12px

        private sealed class GlyphSpec
        {
            public char Ch;
            public string[] Rows;
            public float BearingY;
            public float Advance;
            public int SlotX;
        }

        // Exact native 12px grids matching ark-pixel-12px-monospaced & fusion-pixel-12px-monospaced.
        private static readonly GlyphSpec[] MonoSpecs =
        {
            new GlyphSpec
            {
                Ch = 'İ',
                BearingY = 75.0f,
                Advance = 45.0f,
                SlotX = 0,
                Rows = new[]
                {
                    "..#..",
                    ".....",
                    "#####",
                    "..#..",
                    "..#..",
                    "..#..",
                    "..#..",
                    "..#..",
                    "..#..",
                    "#####",
                },
            },
            new GlyphSpec
            {
                Ch = 'ı',
                BearingY = 45.0f,
                Advance = 45.0f,
                SlotX = 96,
                Rows = new[]
                {
                    "###..",
                    "..#..",
                    "..#..",
                    "..#..",
                    "..#..",
                    "#####",
                },
            },
            new GlyphSpec
            {
                Ch = 'Ş',
                BearingY = 60.0f,
                Advance = 45.0f,
                SlotX = 192,
                Rows = new[]
                {
                    ".###.",
                    "#...#",
                    "#....",
                    ".##..",
                    "...#.",
                    "....#",
                    "#...#",
                    ".###.",
                    "..#..",
                    ".#...",
                },
            },
            new GlyphSpec
            {
                Ch = 'ş',
                BearingY = 45.0f,
                Advance = 45.0f,
                SlotX = 288,
                Rows = new[]
                {
                    ".###.",
                    "#...#",
                    ".##..",
                    "...#.",
                    "#...#",
                    ".###.",
                    "..#..",
                    ".#...",
                },
            },
        };

        // Exact native 12px grids matching ark-pixel-12px-proportional & fusion-pixel-12px-proportional.
        private static readonly GlyphSpec[] PropSpecs =
        {
            new GlyphSpec
            {
                Ch = 'İ',
                BearingY = 82.5f,
                Advance = 30.0f,
                SlotX = 0,
                Rows = new[]
                {
                    ".#.",
                    "...",
                    "###",
                    ".#.",
                    ".#.",
                    ".#.",
                    ".#.",
                    ".#.",
                    ".#.",
                    ".#.",
                    "###",
                },
            },
            new GlyphSpec
            {
                Ch = 'ı',
                BearingY = 45.0f,
                Advance = 30.0f,
                SlotX = 96,
                Rows = new[]
                {
                    "##.",
                    ".#.",
                    ".#.",
                    ".#.",
                    ".#.",
                    "###",
                },
            },
            new GlyphSpec
            {
                Ch = 'Ş',
                BearingY = 67.5f,
                Advance = 52.5f,
                SlotX = 192,
                Rows = new[]
                {
                    ".####.",
                    "#....#",
                    "#.....",
                    ".#....",
                    "..##..",
                    "....#.",
                    ".....#",
                    "#....#",
                    ".####.",
                    "...#..",
                    "..#...",
                },
            },
            new GlyphSpec
            {
                Ch = 'ş',
                BearingY = 45.0f,
                Advance = 45.0f,
                SlotX = 288,
                Rows = new[]
                {
                    ".###.",
                    "#...#",
                    ".##..",
                    "...#.",
                    "#...#",
                    ".###.",
                    "..#..",
                    ".#...",
                },
            },
        };

        private static readonly Dictionary<int, TMP_FontAsset> SynthCache = new Dictionary<int, TMP_FontAsset>();

        public static void Dispose()
        {
            foreach (var kv in SynthCache)
            {
                var fa = kv.Value;
                if (fa == null) continue;
                try
                {
                    if (fa.atlasTextures != null)
                    {
                        foreach (var t in fa.atlasTextures)
                            if (t != null) UnityEngine.Object.Destroy(t);
                    }
                    if (fa.material != null) UnityEngine.Object.Destroy(fa.material);
                    UnityEngine.Object.Destroy(fa);
                }
                catch { }
            }
            SynthCache.Clear();
        }

        public static bool EnsureSynthesizedFallback(TMP_FontAsset host)
        {
            if (host == null || host.material == null) return false;
            string n = host.name ?? string.Empty;
            if (n.EndsWith(" (Instance)", StringComparison.Ordinal))
                n = n.Substring(0, n.Length - " (Instance)".Length);

            GlyphSpec[] specs = null;
            if (string.Equals(n, "ark_monospaced_cn SDF", StringComparison.Ordinal) ||
                string.Equals(n, "fusion_12px_monospaced_cn SDF", StringComparison.Ordinal))
            {
                specs = MonoSpecs;
            }
            else if (string.Equals(n, "ark_proportional_cn SDF", StringComparison.Ordinal) ||
                     string.Equals(n, "fusion_12px_proportional_cn SDF", StringComparison.Ordinal))
            {
                specs = PropSpecs;
            }
            else
            {
                return false;
            }

            if (host.fallbackFontAssetTable == null)
                host.fallbackFontAssetTable = new List<TMP_FontAsset>();

            int key = host.GetInstanceID();
            if (!SynthCache.TryGetValue(key, out var synth) || synth == null)
            {
                synth = BuildCompanionAsset(host, specs);
                if (synth == null) return false;
                SynthCache[key] = synth;
            }

            // Guarantee index 0 so İ, ı, Ş, ş resolve to native-weight glyphs BEFORE LanaPixel/Silver/Chill!
            int existingIdx = host.fallbackFontAssetTable.IndexOf(synth);
            if (existingIdx == 0) return false;
            if (existingIdx > 0) host.fallbackFontAssetTable.RemoveAt(existingIdx);
            host.fallbackFontAssetTable.Insert(0, synth);
            return true;
        }

        private static TMP_FontAsset BuildCompanionAsset(TMP_FontAsset host, GlyphSpec[] specs)
        {
            try
            {
                float cell = host.faceInfo.pointSize > 0 ? (host.faceInfo.pointSize / 12.0f) : DefaultCell;
                var pixels = new byte[AtlasW * AtlasH];
                var glyphs = new List<Glyph>(specs.Length);
                var chars = new List<TMP_Character>(specs.Length);

                for (int i = 0; i < specs.Length; i++)
                {
                    var spec = specs[i];
                    int rows = spec.Rows.Length;
                    int cols = spec.Rows[0].Length;
                    int gw = Mathf.CeilToInt(cols * cell);
                    int gh = Mathf.CeilToInt(rows * cell);

                    RasterizeExactSdf(pixels, spec.SlotX, 0, spec.Rows, rows, cols, gw, gh, cell);

                    uint glyphIndex = (uint)(i + 1);
                    var rect = new GlyphRect(spec.SlotX + Pad, Pad, gw, gh);
                    float scaleFactor = cell / DefaultCell;
                    var metrics = new GlyphMetrics(cols * cell, rows * cell, 0f, spec.BearingY * scaleFactor, spec.Advance * scaleFactor);
                    var glyph = new Glyph(glyphIndex, metrics, rect, 1.0f, 0);
                    glyphs.Add(glyph);
                    chars.Add(new TMP_Character(spec.Ch, glyph) { scale = 1.0f });
                }

                var tex = new Texture2D(AtlasW, AtlasH, TextureFormat.Alpha8, false)
                {
                    name = host.name + " [TR-Synth] Atlas",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                tex.SetPixelData(pixels, 0);
                tex.Apply(false, false);

                var mat = new Material(host.material)
                {
                    name = host.name + " [TR-Synth] Material",
                    hideFlags = HideFlags.HideAndDontSave,
                };
                mat.SetTexture(ShaderUtilities.ID_MainTex, tex);
                mat.SetFloat(ShaderUtilities.ID_TextureWidth, AtlasW);
                mat.SetFloat(ShaderUtilities.ID_TextureHeight, AtlasH);
                mat.SetFloat(ShaderUtilities.ID_GradientScale, Spread);
                ShaderUtilities.UpdateShaderRatios(mat);

                var fa = ScriptableObject.CreateInstance<TMP_FontAsset>();
                fa.name = host.name + " [TR-Synth]";
                fa.hideFlags = HideFlags.HideAndDontSave;
                fa.faceInfo = host.faceInfo;
                fa.atlasPopulationMode = AtlasPopulationMode.Static;
                AccessTools.Field(typeof(TMP_FontAsset), "m_Version")?.SetValue(fa, "1.1.0");
                AccessTools.Field(typeof(TMP_FontAsset), "m_AtlasWidth")?.SetValue(fa, AtlasW);
                AccessTools.Field(typeof(TMP_FontAsset), "m_AtlasHeight")?.SetValue(fa, AtlasH);
                AccessTools.Field(typeof(TMP_FontAsset), "m_AtlasPadding")?.SetValue(fa, Pad);
                AccessTools.Field(typeof(TMP_FontAsset), "m_AtlasRenderMode")?.SetValue(fa, GlyphRenderMode.SDFAA);
                AccessTools.Field(typeof(TMP_FontAsset), "m_AtlasTexture")?.SetValue(fa, tex);
                fa.atlasTextures = new[] { tex };
                fa.material = mat;

                fa.glyphTable.Clear();
                fa.characterTable.Clear();
                foreach (var g in glyphs) fa.glyphTable.Add(g);
                foreach (var c in chars) fa.characterTable.Add(c);
                fa.ReadFontAssetDefinition();

                Plugin.Log?.LogInfo($"[TR-Synth] Built '{fa.name}' ({specs.Length} glyphs: İıŞş, {AtlasW}x{AtlasH} cell={cell:0.##} SDFAA)");
                return fa;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[TR-Synth] Failed on '{host.name}': {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Exact Euclidean signed distance to the continuous union of filled grid cells (Cell x Cell px),
        /// encoded with TMP's exact slope: byte = round(127.5 + signedDist * (127.5 / Spread)).
        /// </summary>
        private static void RasterizeExactSdf(byte[] atlas, int originX, int originY, string[] grid, int rows, int cols, int gw, int gh, float cell)
        {
            int boxW = gw + Pad * 2;
            int boxH = gh + Pad * 2;
            float slope = 127.5f / Spread;

            // Precompute filled & empty cell rectangles in glyph-local bottom-up coordinates.
            var filled = new bool[rows * cols];
            for (int r = 0; r < rows; r++)
            {
                string rowStr = grid[r];
                int by = rows - 1 - r; // Unity Y=0 is bottom row
                for (int c = 0; c < cols; c++)
                    filled[by * cols + c] = rowStr[c] == '#';
            }

            for (int py = 0; py < boxH; py++)
            {
                int ay = originY + py;
                if (ay < 0 || ay >= AtlasH) continue;
                float ly = py + 0.5f - Pad;

                for (int px = 0; px < boxW; px++)
                {
                    int ax = originX + px;
                    if (ax < 0 || ax >= AtlasW) continue;
                    float lx = px + 0.5f - Pad;

                    int cc = Mathf.FloorToInt(lx / cell);
                    int cy = Mathf.FloorToInt(ly / cell);
                    bool inside = cc >= 0 && cc < cols && cy >= 0 && cy < rows && filled[cy * cols + cc];

                    float minDistSq = float.MaxValue;
                    if (inside)
                    {
                        // Nearest boundary to outside (empty neighbor cell or glyph bounding edge).
                        float dLeft = lx;
                        float dRight = cols * cell - lx;
                        float dBot = ly;
                        float dTop = rows * cell - ly;
                        float minEdge = Mathf.Min(Mathf.Min(dLeft, dRight), Mathf.Min(dBot, dTop));
                        minDistSq = minEdge * minEdge;

                        for (int y = 0; y < rows; y++)
                        {
                            float y0 = y * cell;
                            float y1 = (y + 1) * cell;
                            float dy = ly < y0 ? y0 - ly : (ly > y1 ? ly - y1 : 0f);
                            if (dy * dy >= minDistSq) continue;
                            for (int x = 0; x < cols; x++)
                            {
                                if (filled[y * cols + x]) continue;
                                float x0 = x * cell;
                                float x1 = (x + 1) * cell;
                                float dx = lx < x0 ? x0 - lx : (lx > x1 ? lx - x1 : 0f);
                                float dSq = dx * dx + dy * dy;
                                if (dSq < minDistSq) minDistSq = dSq;
                            }
                        }
                    }
                    else
                    {
                        for (int y = 0; y < rows; y++)
                        {
                            float y0 = y * cell;
                            float y1 = (y + 1) * cell;
                            float dy = ly < y0 ? y0 - ly : (ly > y1 ? ly - y1 : 0f);
                            if (dy * dy >= minDistSq) continue;
                            for (int x = 0; x < cols; x++)
                            {
                                if (!filled[y * cols + x]) continue;
                                float x0 = x * cell;
                                float x1 = (x + 1) * cell;
                                float dx = lx < x0 ? x0 - lx : (lx > x1 ? lx - x1 : 0f);
                                float dSq = dx * dx + dy * dy;
                                if (dSq < minDistSq) minDistSq = dSq;
                            }
                        }
                    }

                    float dist = minDistSq < float.MaxValue ? Mathf.Sqrt(minDistSq) : Spread;
                    float signed = inside ? dist : -dist;
                    int val = Mathf.Clamp(Mathf.RoundToInt(127.5f + signed * slope), 0, 255);
                    atlas[ay * AtlasW + ax] = (byte)val;
                }
            }
        }
    }
}
