using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace FlansBN.SecretTurkish
{
    /// <summary>
    /// Pure-Unity (no-Harmony) runtime Euclidean SDF glyph synthesizer for fusion-pixel-12px-monospaced,
    /// adding exact native-weight [İ, ı, Ş, ş] glyphs at fallback index 0 ahead of LiberationSans.
    /// Zero original assets are modified and zero external fonts are bundled.
    /// </summary>
    internal static class SecretTurkishGlyphSynthesizer
    {
        private const int AtlasW = 512;
        private const int AtlasH = 256;
        private const int Pad = 16;
        private const float Spread = 17.0f;
        private const float DefaultCell = 7.5f;

        private sealed class GlyphSpec
        {
            public char Ch;
            public string[] Rows;
            public float BearingY;
            public float Advance;
            public int SlotX;
        }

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
            if (n.EndsWith(" [TR-Synth]", StringComparison.Ordinal)) return false;
            if (n.IndexOf("fusion-pixel", StringComparison.OrdinalIgnoreCase) < 0) return false;

            if (host.fallbackFontAssetTable == null)
                host.fallbackFontAssetTable = new List<TMP_FontAsset>();

            int key = host.GetInstanceID();
            if (!SynthCache.TryGetValue(key, out var synth) || synth == null)
            {
                synth = BuildCompanionAsset(host);
                if (synth == null) return false;
                SynthCache[key] = synth;
            }

            int idx = host.fallbackFontAssetTable.IndexOf(synth);
            if (idx == 0) return false;
            if (idx > 0) host.fallbackFontAssetTable.RemoveAt(idx);
            host.fallbackFontAssetTable.Insert(0, synth);
            return true;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            fi?.SetValue(target, value);
        }

        private static TMP_FontAsset BuildCompanionAsset(TMP_FontAsset host)
        {
            try
            {
                float cell = host.faceInfo.pointSize > 0 ? (host.faceInfo.pointSize / 12.0f) : DefaultCell;
                float scaleFactor = cell / DefaultCell;
                var pixels = new byte[AtlasW * AtlasH];
                var glyphs = new List<Glyph>(MonoSpecs.Length);
                var chars = new List<TMP_Character>(MonoSpecs.Length);

                for (int i = 0; i < MonoSpecs.Length; i++)
                {
                    var spec = MonoSpecs[i];
                    int rows = spec.Rows.Length;
                    int cols = spec.Rows[0].Length;
                    int gw = Mathf.CeilToInt(cols * cell);
                    int gh = Mathf.CeilToInt(rows * cell);

                    RasterizeExactSdf(pixels, spec.SlotX, 0, spec.Rows, rows, cols, gw, gh, cell);

                    uint glyphIndex = (uint)(i + 1);
                    var rect = new GlyphRect(spec.SlotX + Pad, Pad, gw, gh);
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
                SetPrivateField(fa, "m_Version", "1.1.0");
                SetPrivateField(fa, "m_AtlasWidth", AtlasW);
                SetPrivateField(fa, "m_AtlasHeight", AtlasH);
                SetPrivateField(fa, "m_AtlasPadding", Pad);
                SetPrivateField(fa, "m_AtlasRenderMode", GlyphRenderMode.SDFAA);
                SetPrivateField(fa, "m_AtlasTexture", tex);
                fa.atlasTextures = new[] { tex };
                fa.material = mat;

                fa.glyphTable.Clear();
                fa.characterTable.Clear();
                foreach (var g in glyphs) fa.glyphTable.Add(g);
                foreach (var c in chars) fa.characterTable.Add(c);
                fa.ReadFontAssetDefinition();

                Plugin.Log?.LogInfo($"[SecretTR-Synth] Built '{fa.name}' (4 glyphs: İıŞş, {AtlasW}x{AtlasH} cell={cell:0.##} SDFAA)");
                return fa;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[SecretTR-Synth] Failed on '{host.name}': {ex.Message}");
                return null;
            }
        }

        private static void RasterizeExactSdf(byte[] atlas, int originX, int originY, string[] grid, int rows, int cols, int gw, int gh, float cell)
        {
            int boxW = gw + Pad * 2;
            int boxH = gh + Pad * 2;
            float slope = 127.5f / Spread;

            var filled = new bool[rows * cols];
            for (int r = 0; r < rows; r++)
            {
                string rowStr = grid[r];
                int by = rows - 1 - r;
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
                        float minEdge = Mathf.Min(Mathf.Min(lx, cols * cell - lx), Mathf.Min(ly, rows * cell - ly));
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
                    atlas[ay * AtlasW + ax] = (byte)Mathf.Clamp(Mathf.RoundToInt(127.5f + signed * slope), 0, 255);
                }
            }
        }
    }
}
