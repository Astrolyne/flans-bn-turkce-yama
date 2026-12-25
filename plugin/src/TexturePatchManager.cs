using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Flan_BN.UI;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace FlansBN.Turkish
{
    public static class TexturePatchManager
    {
        private sealed class EraseRect
        {
            public int X;
            public int Y;
            public int W;
            public int H;
            public Color32 Color;
        }

        private sealed class OverlayEntry
        {
            public string TextureName;
            public string OverlayPath;
            public int Width;
            public int Height;
            public List<EraseRect> EraseRects = new List<EraseRect>();
        }

        private static readonly Dictionary<string, OverlayEntry> Entries = new Dictionary<string, OverlayEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Texture2D> PatchedTexCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, Sprite> PatchedSpriteCache = new Dictionary<int, Sprite>();
        private static readonly HashSet<int> PatchedTexIds = new HashSet<int>();
        private static readonly HashSet<int> PatchedSpriteIds = new HashSet<int>();
        private static readonly Dictionary<int, (Image Comp, Sprite Orig)> OrigImageSprites = new Dictionary<int, (Image, Sprite)>();
        private static readonly Dictionary<int, (RawImage Comp, Texture Orig)> OrigRawTextures = new Dictionary<int, (RawImage, Texture)>();

        public static int LoadedCount => Entries.Count;

        public static void Dispose()
        {
            foreach (var kv in PatchedSpriteCache)
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            PatchedSpriteCache.Clear();
            PatchedSpriteIds.Clear();

            foreach (var kv in PatchedTexCache)
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            PatchedTexCache.Clear();
            PatchedTexIds.Clear();

            OrigImageSprites.Clear();
            OrigRawTextures.Clear();
            Entries.Clear();
        }

        public static void InvalidateGameStaticTextureCaches()
        {
            // Best-effort clear of game static sprite/texture caches on TR <-> non-TR switch so stale language art never sticks.
            ClearStaticDictField("Flan_BN.UI.StoryBookStyle", "cache");
            ClearStaticDictField("Flan_BN.UI.PackOpenSkin", "cache");
            ClearStaticDictField("Flan_BN.Battle.BattleFlowFx", "fxSprites");
            ClearStaticDictField("Flan_BN.Battle.BattleFlowFx", "giSprites");
            ClearStaticDictField("Flan_BN.Battle.BattleFlowFx", "sbLays");
            ClearStaticDictField("Flan_BN.UI.SaveBookUI", "lays");
            ClearStaticDictField("Flan_BN.Battle.EnemyCardFx", "supArt");
            ClearStaticDictField("Flan_BN.Battle.BattleDiceFx", "art");
        }

        private static void ClearStaticDictField(string typeName, string fieldName)
        {
            try
            {
                var t = AccessTools.TypeByName(typeName);
                var fi = t != null ? AccessTools.Field(t, fieldName) : null;
                var val = fi != null && fi.IsStatic ? fi.GetValue(null) : null;
                if (val is System.Collections.IDictionary dict) dict.Clear();
            }
            catch { }
        }

        public static void LoadManifest(string overlaysDir)
        {
            Dispose();

            string manifestPath = Path.Combine(overlaysDir, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                Plugin.Log?.LogInfo("[TR-Tex] No overlays/manifest.json found (skipping image overrides).");
                return;
            }

            try
            {
                var root = JObject.Parse(File.ReadAllText(manifestPath));
                if (!(root["assets"] is JArray arr)) return;

                foreach (var tok in arr)
                {
                    if (!(tok is JObject obj)) continue;
                    string tex = obj["texture"]?.ToString();
                    string ovFile = obj["overlay"]?.ToString();
                    if (string.IsNullOrEmpty(tex) || string.IsNullOrEmpty(ovFile)) continue;

                    string ovPath = Path.Combine(overlaysDir, ovFile);
                    if (!File.Exists(ovPath))
                    {
                        Plugin.Log?.LogWarning($"[TR-Tex] Missing overlay PNG for '{tex}': {ovPath}");
                        continue;
                    }

                    var entry = new OverlayEntry
                    {
                        TextureName = tex,
                        OverlayPath = ovPath,
                        Width = obj["width"]?.ToObject<int>() ?? 0,
                        Height = obj["height"]?.ToObject<int>() ?? 0,
                    };

                    if (obj["eraseRects"] is JArray rects)
                    {
                        foreach (var rtok in rects)
                        {
                            if (!(rtok is JObject ro)) continue;
                            string hex = ro["color"]?.ToString() ?? "#000000";
                            if (!ColorUtility.TryParseHtmlString(hex, out Color c)) c = Color.black;
                            entry.EraseRects.Add(new EraseRect
                            {
                                X = ro["x"]?.ToObject<int>() ?? 0,
                                Y = ro["y"]?.ToObject<int>() ?? 0,
                                W = ro["w"]?.ToObject<int>() ?? 0,
                                H = ro["h"]?.ToObject<int>() ?? 0,
                                Color = (Color32)c,
                            });
                        }
                    }

                    Entries[tex] = entry;
                }

                Plugin.Log?.LogInfo($"[TR-Tex] Loaded {Entries.Count} overlay manifest entries.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError("[TR-Tex] Failed to load overlays manifest: " + ex.Message);
            }
        }

        private static Texture2D GetOrBuildPatchedTexture(Texture origTex, OverlayEntry entry)
        {
            if (origTex == null || entry == null) return null;
            if (PatchedTexCache.TryGetValue(entry.TextureName, out var cached) && cached != null)
                return cached;

            try
            {
                int w = origTex.width;
                int h = origTex.height;
                if (w <= 0 || h <= 0) return null;

                // GPU blit -> readable uncompressed RGBA32 copy (works on DXT/BC/non-readable assets!).
                var prevRt = RenderTexture.active;
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Texture2D dst;
                try
                {
                    RenderTexture.active = rt;
                    GL.Clear(true, true, Color.clear);
                    Graphics.Blit(origTex, rt);
                    RenderTexture.active = rt;

                    dst = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
                    dst.name = origTex.name + "_TR";
                    dst.filterMode = FilterMode.Point;
                    dst.wrapMode = origTex.wrapMode;
                    dst.hideFlags = HideFlags.HideAndDontSave;
                    dst.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    dst.Apply(false, false);
                }
                finally
                {
                    RenderTexture.active = prevRt;
                    RenderTexture.ReleaseTemporary(rt);
                }

                Color32[] pixels = dst.GetPixels32();

                // 1. Paint flat erase rectangles (converting top-left PNG coordinates to Unity bottom-left!)
                foreach (var er in entry.EraseRects)
                {
                    int x0 = Mathf.Clamp(er.X, 0, w);
                    int x1 = Mathf.Clamp(er.X + er.W, 0, w);
                    int yBot = Mathf.Clamp(h - er.Y - er.H, 0, h);
                    int yTop = Mathf.Clamp(h - er.Y, 0, h);
                    for (int y = yBot; y < yTop; y++)
                    {
                        int row = y * w;
                        for (int x = x0; x < x1; x++)
                            pixels[row + x] = er.Color;
                    }
                }

                // 2. Alpha-blend our original transparent Turkish-text-only PNG overlay
                byte[] pngBytes = File.ReadAllBytes(entry.OverlayPath);
                var ovTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                if (ImageConversion.LoadImage(ovTex, pngBytes, false))
                {
                    if (ovTex.width == w && ovTex.height == h)
                    {
                        Color32[] ovPx = ovTex.GetPixels32();
                        for (int i = 0; i < pixels.Length; i++)
                        {
                            byte a = ovPx[i].a;
                            if (a == 0) continue;
                            if (a == 255)
                            {
                                pixels[i] = ovPx[i];
                            }
                            else
                            {
                                float fa = a / 255f;
                                float ia = 1f - fa;
                                Color32 b = pixels[i];
                                Color32 f = ovPx[i];
                                if (b.a == 0)
                                {
                                    pixels[i] = f;
                                }
                                else
                                {
                                    pixels[i] = new Color32(
                                        (byte)Mathf.Clamp(Mathf.RoundToInt(f.r * fa + b.r * ia), 0, 255),
                                        (byte)Mathf.Clamp(Mathf.RoundToInt(f.g * fa + b.g * ia), 0, 255),
                                        (byte)Mathf.Clamp(Mathf.RoundToInt(f.b * fa + b.b * ia), 0, 255),
                                        (byte)Mathf.Max(b.a, a));
                                }
                            }
                        }
                    }
                    else
                    {
                        Plugin.Log?.LogWarning($"[TR-Tex] Size mismatch for {entry.TextureName}: orig={w}x{h} ov={ovTex.width}x{ovTex.height}");
                    }
                }
                UnityEngine.Object.Destroy(ovTex);

                dst.SetPixels32(pixels);
                dst.Apply(false, false); // keep readable so SaveBookUI.GetPixels32() works on sb_cover!
                PatchedTexCache[entry.TextureName] = dst;
                PatchedTexIds.Add(dst.GetInstanceID());
                Plugin.Log?.LogInfo($"[TR-Tex] Patched texture '{entry.TextureName}' ({w}x{h}).");
                return dst;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[TR-Tex] Patch failed for '{entry.TextureName}': {ex.Message}");
                return null;
            }
        }

        public static Texture2D GetOrBuildPatchedTexture(Texture2D origTex)
        {
            if (origTex == null) return null;
            if (!Entries.TryGetValue(origTex.name, out var entry)) return origTex;
            return GetOrBuildPatchedTexture(origTex, entry) ?? origTex;
        }

        public static Sprite GetOrBuildPatchedSprite(Sprite origSprite)
        {
            if (origSprite == null || origSprite.texture == null) return origSprite;
            string texName = origSprite.texture.name;
            if (!Entries.TryGetValue(texName, out var entry)) return origSprite;

            int sid = origSprite.GetInstanceID();
            if (PatchedSpriteCache.TryGetValue(sid, out var cached) && cached != null)
                return cached;

            var patchedTex = GetOrBuildPatchedTexture(origSprite.texture, entry);
            if (patchedTex == null) return origSprite;

            Rect r = origSprite.rect;
            Vector2 normPivot = new Vector2(
                r.width > 0f ? origSprite.pivot.x / r.width : 0.5f,
                r.height > 0f ? origSprite.pivot.y / r.height : 0.5f);
            var sp = Sprite.Create(patchedTex, r, normPivot, origSprite.pixelsPerUnit, 0u, SpriteMeshType.FullRect, origSprite.border);
            sp.name = origSprite.name + "_TR";
            sp.hideFlags = HideFlags.HideAndDontSave;
            PatchedSpriteCache[sid] = sp;
            PatchedSpriteIds.Add(sp.GetInstanceID());
            return sp;
        }

        public static void ApplyToImage(Image img)
        {
            if (img == null || img.sprite == null) return;
            bool isTr = Plugin.IsTurkish();
            int iid = img.GetInstanceID();
            int curSid = img.sprite.GetInstanceID();

            if (isTr)
            {
                if (PatchedSpriteIds.Contains(curSid)) return;
                if (img.sprite.texture == null || !Entries.ContainsKey(img.sprite.texture.name))
                    return;
                // Always update backup when a non-patched sprite is assigned (fixes pooled Image reuse bug!).
                OrigImageSprites[iid] = (img, img.sprite);
                var patched = GetOrBuildPatchedSprite(img.sprite);
                if (patched != null && img.sprite != patched)
                    img.sprite = patched;
            }
            else if (PatchedSpriteIds.Contains(curSid) &&
                     OrigImageSprites.TryGetValue(iid, out var saved) && saved.Orig != null)
            {
                img.sprite = saved.Orig;
            }
        }

        public static void ApplyToRawImage(RawImage raw)
        {
            if (raw == null || raw.texture == null) return;
            int iid = raw.GetInstanceID();
            int curTid = raw.texture.GetInstanceID();
            if (IsTurkishActive())
            {
                if (PatchedTexIds.Contains(curTid)) return;
                if (!Entries.ContainsKey(raw.texture.name)) return;
                OrigRawTextures[iid] = (raw, raw.texture);
                if (raw.texture is Texture2D t2d)
                {
                    var patched = GetOrBuildPatchedTexture(t2d);
                    if (patched != null && raw.texture != patched)
                        raw.texture = patched;
                }
            }
            else if (PatchedTexIds.Contains(curTid) &&
                     OrigRawTextures.TryGetValue(iid, out var saved) && saved.Orig != null)
            {
                raw.texture = saved.Orig;
            }
        }

        private static void PruneDestroyedBackups()
        {
            if (OrigImageSprites.Count > 128)
            {
                var dead = new List<int>();
                foreach (var kv in OrigImageSprites)
                    if (kv.Value.Comp == null || kv.Value.Orig == null) dead.Add(kv.Key);
                foreach (var k in dead) OrigImageSprites.Remove(k);
            }
            if (OrigRawTextures.Count > 128)
            {
                var dead = new List<int>();
                foreach (var kv in OrigRawTextures)
                    if (kv.Value.Comp == null || kv.Value.Orig == null) dead.Add(kv.Key);
                foreach (var k in dead) OrigRawTextures.Remove(k);
            }
        }

        public static void ApplySceneImages()
        {
            if (Entries.Count == 0) return;
            try
            {
                PruneDestroyedBackups();
                var imgs = Resources.FindObjectsOfTypeAll<Image>();
                if (imgs != null)
                {
                    foreach (var img in imgs)
                    {
                        if (img == null || img.sprite == null || img.sprite.texture == null) continue;
                        if (Entries.ContainsKey(img.sprite.texture.name) || PatchedSpriteIds.Contains(img.sprite.GetInstanceID()))
                            ApplyToImage(img);
                    }
                }
                var raws = Resources.FindObjectsOfTypeAll<RawImage>();
                if (raws != null)
                {
                    foreach (var raw in raws)
                    {
                        if (raw == null || raw.texture == null) continue;
                        if (Entries.ContainsKey(raw.texture.name) || PatchedTexIds.Contains(raw.texture.GetInstanceID()))
                            ApplyToRawImage(raw);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning("[TR-Tex] ApplySceneImages error: " + ex.Message);
            }
        }

        // --- Harmony Hooks ---

        [HarmonyPatch]
        public static class LocalizedTutorialImage_Refresh_Patch
        {
            private static MethodBase TargetMethod()
            {
                var t = AccessTools.TypeByName("Flan_BN.UI.LocalizedTutorialImage");
                return t != null ? AccessTools.Method(t, "Refresh") : null;
            }

            private static bool Prepare() => TargetMethod() != null;

            public static void Postfix(MonoBehaviour __instance)
            {
                if (__instance == null || Entries.Count == 0) return;
                var img = __instance.GetComponent<Image>();
                if (img != null) ApplyToImage(img);
            }
        }

        [HarmonyPatch(typeof(AyaBackAction), "InitAction")]
        public static class AyaBackAction_InitAction_Patch
        {
            public static void Postfix(AyaBackAction __instance)
            {
                if (__instance == null || Entries.Count == 0 || __instance.titleImage == null) return;
                ApplyToImage(__instance.titleImage);
            }
        }

        [HarmonyPatch(typeof(AyaInterViewAction), "UpdateText_Anima_00")]
        public static class AyaInterViewAction_UpdateText_Anima_00_Patch
        {
            public static void Postfix(AyaInterViewAction __instance)
            {
                if (__instance == null || Entries.Count == 0) return;
                ApplyToImage(__instance.image_00);
                ApplyToImage(__instance.image_01);
                ApplyToImage(__instance.image_02);
            }
        }

        [HarmonyPatch(typeof(StoryBookStyle), "Load")]
        public static class StoryBookStyle_Load_Patch
        {
            public static void Postfix(string name, ref Sprite __result)
            {
                if (__result == null || Entries.Count == 0 || string.IsNullOrEmpty(name)) return;
                if (!Entries.ContainsKey(name) && (__result.texture == null || !Entries.ContainsKey(__result.texture.name))) return;
                if (IsTurkishActive())
                {
                    __result = GetOrBuildPatchedSprite(__result);
                }
            }
        }

        [HarmonyPatch]
        public static class BagSkin_AddBadge_Patch
        {
            private static MethodBase TargetMethod()
            {
                var t = AccessTools.TypeByName("Flan_BN.UI.BagSkin");
                return t != null ? AccessTools.Method(t, "AddBadge") : null;
            }

            private static bool Prepare() => TargetMethod() != null;

            public static void Postfix(string kind, MonoBehaviour mb)
            {
                if (mb == null || string.IsNullOrEmpty(kind) || Entries.Count == 0) return;
                var tr = mb.transform.Find("PxBadge_" + kind + "/Label");
                if (tr != null)
                {
                    var raw = tr.GetComponent<RawImage>();
                    if (raw != null) ApplyToRawImage(raw);
                }
            }
        }

        [HarmonyPatch]
        public static class Resources_Load_SealYou_Patch
        {
            private static MethodBase TargetMethod()
            {
                return AccessTools.Method(typeof(Resources), "Load", new[] { typeof(string), typeof(Type) });
            }

            private static bool Prepare() => TargetMethod() != null;

            public static void Postfix(string path, ref UnityEngine.Object __result)
            {
                if (__result == null || Entries.Count == 0 || string.IsNullOrEmpty(path)) return;
                if (!string.Equals(path, "BattleDice/seal_you", StringComparison.Ordinal)) return;
                if (IsTurkishActive() && __result is Texture2D t2d)
                    __result = GetOrBuildPatchedTexture(t2d);
            }
        }

        private static bool IsTurkishActive() => Plugin.IsTurkish();

        [HarmonyPatch]
        public static class BattleFlowFx_SF_Patch
        {
            private static MethodBase TargetMethod()
            {
                var t = AccessTools.TypeByName("Flan_BN.Battle.BattleFlowFx");
                return t != null ? AccessTools.Method(t, "SF", new[] { typeof(string) }) : null;
            }

            private static bool Prepare() => TargetMethod() != null;

            public static void Postfix(ref Sprite __result)
            {
                if (__result == null || Entries.Count == 0 || !IsTurkishActive()) return;
                if (__result.texture != null && Entries.ContainsKey(__result.texture.name))
                    __result = GetOrBuildPatchedSprite(__result);
            }
        }

        [HarmonyPatch]
        public static class BattleFlowFx_GF_Patch
        {
            private static MethodBase TargetMethod()
            {
                var t = AccessTools.TypeByName("Flan_BN.Battle.BattleFlowFx");
                return t != null ? AccessTools.Method(t, "GF", new[] { typeof(string) }) : null;
            }

            private static bool Prepare() => TargetMethod() != null;

            public static void Postfix(ref Sprite __result)
            {
                if (__result == null || Entries.Count == 0 || !IsTurkishActive()) return;
                if (__result.texture != null && Entries.ContainsKey(__result.texture.name))
                    __result = GetOrBuildPatchedSprite(__result);
            }
        }

        [HarmonyPatch]
        public static class PackOpenSkin_R_Patch
        {
            private static MethodBase TargetMethod()
            {
                var t = AccessTools.TypeByName("Flan_BN.UI.PackOpenSkin");
                return t != null ? AccessTools.Method(t, "R", new[] { typeof(string) }) : null;
            }

            private static bool Prepare() => TargetMethod() != null;

            public static void Postfix(ref Sprite __result)
            {
                if (__result == null || Entries.Count == 0 || !IsTurkishActive()) return;
                if (__result.texture != null && Entries.ContainsKey(__result.texture.name))
                    __result = GetOrBuildPatchedSprite(__result);
            }
        }

        [HarmonyPatch]
        public static class EnemyCardFx_SupPubArt_Patch
        {
            private static MethodBase TargetMethod()
            {
                var t = AccessTools.TypeByName("Flan_BN.Battle.EnemyCardFx");
                return t != null ? AccessTools.Method(t, "SupPubArt", new[] { typeof(string) }) : null;
            }

            private static bool Prepare() => TargetMethod() != null;

            public static void Postfix(ref Texture2D __result)
            {
                if (__result == null || Entries.Count == 0 || !IsTurkishActive()) return;
                if (Entries.ContainsKey(__result.name))
                    __result = GetOrBuildPatchedTexture(__result);
            }
        }
    }
}
