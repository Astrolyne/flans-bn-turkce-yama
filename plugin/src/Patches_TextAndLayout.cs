using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using DG.Tweening;
using Flan_BN.Battle;
using Flan_BN.GameSaveLoad;
using Flan_BN.MainGame;
using Flan_BN.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.UI;

namespace FlansBN.Turkish
{
    public static class Patches_TextAndLayout
    {
        private const string TrLetters = "A-Za-zÇĞİÖŞÜçğıöşüÂâÎîÛû";
        private static Regex _trKeywordRegex;
        private static readonly Regex LinkAttrRegex = new Regex("<link=\"([^\"]+)\">", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static HashSet<string> _trDisplayKeywords = new HashSet<string>(StringComparer.Ordinal);
        private static string _trUsedCondition;
        private static readonly HashSet<string> WarnedSites = new HashSet<string>(StringComparer.Ordinal);

        private static void WarnOnce(string site, Exception ex)
        {
            if (WarnedSites.Add(site))
                Plugin.Log?.LogWarning($"[TR-Layout] {site}: {ex.Message}");
        }

        private sealed class TipBannerOrigState
        {
            public bool Wrap;
            public float Width;
        }

        private sealed class PatchStoreOrigState
        {
            public RectTransform Det;
            public Vector2 DetAnchoredPos;
            public RectTransform Crt;
            public Vector2 CrtSizeDelta;
            public VerticalLayoutGroup Vlg;
            public TextAnchor VlgAlign;
            public RectOffset VlgPadding;
            public TMP_Text Desc;
            public TextAlignmentOptions DescAlign;
            public float DescLineSpacing;
            public bool DescAutoSize;
            public float DescMin;
            public float DescMax;
        }

        private sealed class CardNameOrigState
        {
            public TMP_Text Comp;
            public bool Wrap;
            public TextOverflowModes Overflow;
            public Vector4 Margin;
            public bool AutoSize;
            public float Min;
            public float Max;
        }

        private sealed class EnemyCardOrigState
        {
            public EnemyEXaction Comp;
            public Vector2 DescSize;
            public Vector2 DescPos;
            public bool DescWrap;
            public TextOverflowModes DescOverflow;
            public bool DescAutoSize;
            public float DescFontSize;
            public Vector2 NameSize;
            public Vector2 NamePos;
            public bool NameWrap;
            public TextOverflowModes NameOverflow;
            public Vector4 NameMargin;
            public bool NameAutoSize;
            public float NameMin;
            public float NameMax;
        }

        private static readonly Dictionary<int, TipBannerOrigState> OrigTipBanner = new Dictionary<int, TipBannerOrigState>();
        private static readonly Dictionary<int, (TMP_Text Comp, TMP_FontAsset Orig)> OrigBattleItemFonts = new Dictionary<int, (TMP_Text, TMP_FontAsset)>();
        private static readonly Dictionary<int, PatchStoreOrigState> OrigPatchStore = new Dictionary<int, PatchStoreOrigState>();
        private static readonly Dictionary<int, (TMP_Text Comp, string Orig)> OrigAyaTitles = new Dictionary<int, (TMP_Text, string)>();
        private static readonly Dictionary<int, (RectTransform Rt, Vector2 Pos)> OrigPatchCardHeaderPos = new Dictionary<int, (RectTransform, Vector2)>();
        private static readonly Dictionary<int, CardNameOrigState> OrigCardNames = new Dictionary<int, CardNameOrigState>();
        private static readonly Dictionary<int, EnemyCardOrigState> OrigEnemyCards = new Dictionary<int, EnemyCardOrigState>();

        public static void ClearCaches()
        {
            ClearTurkishKeywordRegex();
            CardNameFitCache.Clear();
            EnemyCardCache.Clear();
            OrigTipBanner.Clear();
            OrigBattleItemFonts.Clear();
            OrigPatchStore.Clear();
            OrigAyaTitles.Clear();
            OrigPatchCardHeaderPos.Clear();
            OrigCardNames.Clear();
            OrigEnemyCards.Clear();
            WarnedSites.Clear();
        }

        public static void ClearLayoutCachesAndRestore()
        {
            foreach (var kv in OrigBattleItemFonts)
            {
                if (kv.Value.Comp != null && kv.Value.Orig != null)
                    kv.Value.Comp.font = kv.Value.Orig;
            }
            OrigBattleItemFonts.Clear();

            foreach (var kv in OrigAyaTitles)
            {
                if (kv.Value.Comp != null && kv.Value.Orig != null)
                    kv.Value.Comp.text = kv.Value.Orig;
            }
            OrigAyaTitles.Clear();

            foreach (var kv in OrigPatchCardHeaderPos)
            {
                if (kv.Value.Rt != null)
                    kv.Value.Rt.anchoredPosition = kv.Value.Pos;
            }
            OrigPatchCardHeaderPos.Clear();

            foreach (var kv in OrigPatchStore)
            {
                var st = kv.Value;
                if (st.Det != null) st.Det.anchoredPosition = st.DetAnchoredPos;
                if (st.Crt != null) st.Crt.sizeDelta = st.CrtSizeDelta;
                if (st.Vlg != null)
                {
                    st.Vlg.childAlignment = st.VlgAlign;
                    if (st.VlgPadding != null) st.Vlg.padding = st.VlgPadding;
                }
                if (st.Desc != null)
                {
                    st.Desc.alignment = st.DescAlign;
                    st.Desc.lineSpacing = st.DescLineSpacing;
                    st.Desc.enableAutoSizing = st.DescAutoSize;
                    st.Desc.fontSizeMin = st.DescMin;
                    st.Desc.fontSizeMax = st.DescMax;
                }
            }
            OrigPatchStore.Clear();

            foreach (var kv in OrigCardNames)
            {
                var st = kv.Value;
                if (st.Comp == null) continue;
                st.Comp.enableWordWrapping = st.Wrap;
                st.Comp.overflowMode = st.Overflow;
                st.Comp.margin = st.Margin;
                st.Comp.enableAutoSizing = st.AutoSize;
                st.Comp.fontSizeMin = st.Min;
                st.Comp.fontSizeMax = st.Max;
            }
            OrigCardNames.Clear();
            CardNameFitCache.Clear();

            foreach (var kv in OrigEnemyCards)
            {
                var st = kv.Value;
                if (st.Comp == null) continue;
                if (st.Comp.exCardDescription != null)
                {
                    var d = st.Comp.exCardDescription;
                    d.rectTransform.sizeDelta = st.DescSize;
                    d.rectTransform.anchoredPosition = st.DescPos;
                    d.enableWordWrapping = st.DescWrap;
                    d.overflowMode = st.DescOverflow;
                    d.enableAutoSizing = st.DescAutoSize;
                    d.fontSize = st.DescFontSize;
                }
                if (st.Comp.excardName != null)
                {
                    var n = st.Comp.excardName;
                    n.rectTransform.sizeDelta = st.NameSize;
                    n.rectTransform.anchoredPosition = st.NamePos;
                    n.enableWordWrapping = st.NameWrap;
                    n.overflowMode = st.NameOverflow;
                    n.margin = st.NameMargin;
                    n.enableAutoSizing = st.NameAutoSize;
                    n.fontSizeMin = st.NameMin;
                    n.fontSizeMax = st.NameMax;
                }
                if (!IsRogueBattleActiveSafe())
                {
                    if (FiEnemyBodyStrip?.GetValue(st.Comp) is RawImage bs && bs != null) bs.gameObject.SetActive(false);
                    if (FiEnemyNameStrip?.GetValue(st.Comp) is RawImage ns && ns != null) ns.gameObject.SetActive(false);
                }
            }
            OrigEnemyCards.Clear();
            EnemyCardCache.Clear();
        }

        public static void ClearTurkishKeywordRegex()
        {
            _trKeywordRegex = null;
            _trDisplayKeywords.Clear();
            _trUsedCondition = null;
        }

        public static void RebuildTurkishKeywordRegex(GameDataManager gdm)
        {
            var terms = new List<string>();
            _trDisplayKeywords.Clear();
            _trUsedCondition = null;

            if (!string.IsNullOrWhiteSpace(gdm.usedCondition))
            {
                _trUsedCondition = gdm.usedCondition.Trim();
                terms.Add(_trUsedCondition);
            }

            if (gdm.cardKeyWord != null)
            {
                foreach (var kw in gdm.cardKeyWord)
                {
                    if (string.IsNullOrWhiteSpace(kw)) continue;
                    string trimmed = kw.Trim();
                    if (_trDisplayKeywords.Add(trimmed))
                        terms.Add(trimmed);
                }
            }

            if (terms.Count == 0)
            {
                _trKeywordRegex = null;
                return;
            }

            // Longest-first avoids partial overlap inside compound Turkish keywords.
            var sorted = terms.Distinct(StringComparer.Ordinal).OrderByDescending(s => s.Length).Select(Regex.Escape);
            string pattern = "<[^>]+>|(?<![" + TrLetters + "])(" + string.Join("|", sorted) + ")(?![" + TrLetters + "])";
            _trKeywordRegex = new Regex(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant);
        }

        private static string FormatWithColor(string text, string colorTag)
        {
            if (string.IsNullOrEmpty(text) || _trKeywordRegex == null) return text;
            return _trKeywordRegex.Replace(text, m =>
            {
                if (m.Value[0] == '<') return m.Value;
                return "<color=" + colorTag + "><link=\"" + m.Value + "\">" + m.Value + "</link></color>";
            });
        }

        // --- 1. Turkish-boundary keyword formatting & lookup ---

        [HarmonyPatch(typeof(GameDataManager), "FormatCardKeywords")]
        public static class GameDataManager_FormatCardKeywords_Patch
        {
            public static bool Prefix(GameDataManager __instance, string text, ref string __result)
            {
                if (__instance == null || !Plugin.IsTurkish(__instance) || _trKeywordRegex == null)
                    return true;
                if (string.IsNullOrEmpty(text) || text.IndexOf("<link=", StringComparison.Ordinal) >= 0)
                {
                    __result = text;
                    return false;
                }
                // EXACT format required by CardFaceView: <color=red><link="WORD">WORD</link></color>
                __result = FormatWithColor(text, "red");
                return false;
            }
        }

        [HarmonyPatch(typeof(GameDataManager), "CardKeywordsIn")]
        public static class GameDataManager_CardKeywordsIn_Patch
        {
            public static bool Prefix(GameDataManager __instance, string text, ref IEnumerable<string> __result)
            {
                if (__instance == null || !Plugin.IsTurkish(__instance) || _trKeywordRegex == null)
                    return true;
                if (string.IsNullOrEmpty(text))
                {
                    __result = Enumerable.Empty<string>();
                    return false;
                }
                if (text.IndexOf("<link=\"", StringComparison.Ordinal) >= 0)
                {
                    var found = new List<string>();
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (Match m in LinkAttrRegex.Matches(text))
                    {
                        string w = m.Groups[1].Value;
                        if (_trDisplayKeywords.Contains(w) && seen.Add(w))
                            found.Add(w);
                    }
                    __result = found;
                    return false;
                }

                var set = new HashSet<string>(StringComparer.Ordinal);
                foreach (Match m in _trKeywordRegex.Matches(text))
                {
                    if (m.Value[0] == '<') continue;
                    if (_trUsedCondition != null && string.Equals(m.Value, _trUsedCondition, StringComparison.Ordinal)) continue;
                    set.Add(m.Value);
                }
                __result = set;
                return false;
            }
        }

        // --- 2. FindCardUnit bypass fix (uses Turkish boundary regex instead of raw Replace!) ---

        [HarmonyPatch(typeof(FindCardUnit), "InitCard")]
        public static class FindCardUnit_InitCard_Patch
        {
            public static void Postfix(FindCardUnit __instance, Card card)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || card == null || !Plugin.IsTurkish(gdm) || _trKeywordRegex == null)
                    return;
                if (__instance.cardDescription == null) return;
                string valText = __instance.ReplaceValue(card);
                __instance.cardDescription.text = FormatWithColor(valText, "white");
                PolishKeywordNote(__instance.keyWordTipText);
                PolishKeywordNote(__instance.keywWorkTipText01);
                PolishKeywordNote(__instance.keywWorkTipText02);
            }
        }

        [HarmonyPatch(typeof(FindCardUnit), "ReplaceKeyword")]
        public static class FindCardUnit_ReplaceKeyword_Patch
        {
            public static bool Prefix(FindCardUnit __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm) || _trKeywordRegex == null)
                    return true;
                if (__instance.cardDescription == null) return false;
                if (__instance.cardDescription.text != null && __instance.cardDescription.text.IndexOf("<link=", StringComparison.Ordinal) >= 0)
                    return false;
                __instance.cardDescription.text = FormatWithColor(__instance.cardDescription.text, "white");
                return false;
            }
        }

        // --- 3. BagBookKit.Glyph() Postfix: resolve İıŞş metrics via fallbackFontAssetTable! ---

        [HarmonyPatch(typeof(BagBookKit), "Glyph")]
        public static class BagBookKit_Glyph_Patch
        {
            private static float Q(float v) => Mathf.Round(v * 64f) / 64f;

            public static void Postfix(TMP_FontAsset f, char ch, int size, ref BagBookKit.GlyphBox __result)
            {
                if (__result.Valid || f == null || f.fallbackFontAssetTable == null) return;
                var visited = new HashSet<TMP_FontAsset> { f };
                if (TryResolveFallbackGlyph(f.fallbackFontAssetTable, ch, size, visited, 0, out var resolved))
                    __result = resolved;
            }

            private static bool TryResolveFallbackGlyph(List<TMP_FontAsset> table, char ch, int size, HashSet<TMP_FontAsset> visited, int depth, out BagBookKit.GlyphBox box)
            {
                box = default;
                if (table == null || depth > 3) return false;

                foreach (var fb in table)
                {
                    if (fb == null || !visited.Add(fb)) continue;
                    try
                    {
                        var fi = fb.faceInfo;
                        if (fi.pointSize > 0f && fb.HasCharacter(ch, false, true) &&
                            fb.characterLookupTable != null &&
                            fb.characterLookupTable.TryGetValue((uint)ch, out var tc) &&
                            tc != null && tc.glyph != null)
                        {
                            float scale = (float)size / fi.pointSize * fi.scale * tc.scale;
                            GlyphMetrics m = tc.glyph.metrics;
                            box.BearingX = Q(m.horizontalBearingX * scale);
                            box.BearingY = Q(m.horizontalBearingY * scale);
                            box.Width = Q(m.width * scale);
                            box.Height = Q(m.height * scale);
                            box.Advance = Q(m.horizontalAdvance * scale);
                            box.Valid = true;
                            return true;
                        }
                        if (TryResolveFallbackGlyph(fb.fallbackFontAssetTable, ch, size, visited, depth + 1, out box))
                            return true;
                    }
                    catch (Exception ex)
                    {
                        WarnOnce("BagBookKit.Glyph", ex);
                    }
                }
                return false;
            }
        }

        // --- 4. SpecialVFXHandle.ShowNextTimeCoroutine: dynamic dayRect positioning for Turkish (mirrors RU L844-846) ---

        [HarmonyPatch(typeof(SpecialVFXHandle), "ShowNextTimeCoroutine")]
        public static class SpecialVFXHandle_ShowNextTimeCoroutine_Patch
        {
            private static readonly FieldInfo FiTimeText = AccessTools.Field(typeof(SpecialVFXHandle), "theTimeText");
            private static readonly FieldInfo FiDayRect = AccessTools.Field(typeof(SpecialVFXHandle), "dayRect");

            public static void Postfix(SpecialVFXHandle __instance, ref IEnumerator __result)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm) || __result == null) return;
                __result = Wrap(__instance, __result);
            }

            private static IEnumerator Wrap(SpecialVFXHandle inst, IEnumerator inner)
            {
                bool first = true;
                while (inner.MoveNext())
                {
                    if (first)
                    {
                        first = false;
                        try
                        {
                            var tt = FiTimeText?.GetValue(inst) as TMP_Text;
                            var dr = FiDayRect?.GetValue(inst) as RectTransform;
                            if (tt != null && dr != null)
                            {
                                tt.fontSize = 18f;
                                float halfW = tt.GetPreferredValues(tt.text).x * 0.5f;
                                dr.localPosition = new Vector3(halfW + dr.rect.width * 0.5f, 0f, 0f);
                            }
                        }
                        catch (Exception ex) { WarnOnce("SpecialVFXHandle.ShowNextTime", ex); }
                    }
                    yield return inner.Current;
                }
            }
        }

        // --- 5. FindCardAddAction.ShowPage: replace hardcoded PouchGuide interpolated text in slot 1 ---

        [HarmonyPatch(typeof(FindCardAddAction), "ShowPage")]
        public static class FindCardAddAction_ShowPage_Patch
        {
            private static readonly FieldInfo FiIsFastBag = AccessTools.Field(typeof(FindCardAddAction), "isFastBag");
            private static readonly FieldInfo FiAddTmp = AccessTools.Field(typeof(FindCardAddAction), "addTMP");
            private static readonly FieldInfo FiLimit = AccessTools.Field(typeof(FindCardAddAction), "addCardNumLimit");

            public static void Postfix(FindCardAddAction __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm) || Plugin.Store == null) return;
                if (!Plugin.Store.InlineStrings.TryGetValue("FindCardAddAction.fastBagTakeUpTo", out string tpl)) return;

                try
                {
                    bool isFast = FiIsFastBag != null && (bool)FiIsFastBag.GetValue(__instance);
                    if (!isFast) return;
                    var tmp = FiAddTmp?.GetValue(__instance) as TMP_Text;
                    if (tmp == null) return;
                    int limit = FiLimit != null ? (int)FiLimit.GetValue(__instance) : 0;
                    tmp.text = string.Format(System.Globalization.CultureInfo.InvariantCulture, tpl, limit);
                }
                catch (Exception ex) { WarnOnce("FindCardAddAction.ShowPage", ex); }
            }
        }

        // --- 6. PouchGuide.Text: funnel for BagBookSpread2 denial + PouchGuide + FastCardBag inline strings ---

        [HarmonyPatch]
        public static class PouchGuide_Text_Patch
        {
            private static MethodBase TargetMethod()
            {
                var t = AccessTools.TypeByName("Flan_BN.UI.PouchGuide");
                return t != null ? AccessTools.Method(t, "Text", new[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(string) }) : null;
            }

            private static bool Prepare() => TargetMethod() != null;
            private static readonly Dictionary<string, string> EnToKey = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // BagBookSpread2.ShowPouchDenial
                ["Quick Pouch locked"] = "BagBookSpread2_PouchDenial.FastLocked",
                ["Pouch full"] = "BagBookSpread2_PouchDenial.FastFull",
                ["This card is locked"] = "BagBookSpread2_PouchDenial.Locked",
                ["Cannot put this card in the pouch"] = "BagBookSpread2_PouchDenial.Invalid",
                // PouchGuide.ShowStep
                ["On your turn, {0} to open the pouch. Pick cards and confirm to add them to your hand for free."] = "PouchGuide.line193",
                ["press RB"] = "PouchGuide.line194.pad",
                ["click here"] = "PouchGuide.line194.mouse",
                ["<color=red>Click this card</color> to move it from your deck to the Collection on the right. Keep at least {0} cards in your deck."] = "PouchGuide.line199",
                ["In your Collection, use\n{0} on a <color=red>Burn</color> or\n<color=red>Temporary Burn</color> card to put it\nin the Quick Pouch."] = "PouchGuide.line204",
                ["Ctrl + left-click"] = "PouchGuide.line205",
                ["{0} to return it to your Collection. On your turn, open the pouch at the bottom right to take cards. Select <color=red>?</color> for help."] = "PouchGuide.line210",
                ["Select a pouch card and press X"] = "PouchGuide.line211.pad",
                ["Click a card in the pouch"] = "PouchGuide.line211.mouse",
                // FastCardBag.TipText
                ["Pouch empty.\nAdd Burn cards in Collection."] = "FastCardBag.line98",
                ["Hand full.\nMake room first."] = "FastCardBag.line102",
                ["On your turn, add cards\nfrom the pouch to your hand."] = "FastCardBag.line104",
            };

            public static void Postfix(string en, ref string __result)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm) || Plugin.Store == null || string.IsNullOrEmpty(en))
                    return;
                if (EnToKey.TryGetValue(en, out string key) &&
                    Plugin.Store.InlineStrings.TryGetValue(key, out string tr) &&
                    !string.IsNullOrEmpty(tr))
                {
                    __result = tr;
                }
            }
        }

        // --- 7. ActionHandle.ShowTextTipInMainGame: auto-fit dark banner width for long CD / item unlock tips ---

        [HarmonyPatch(typeof(ActionHandle), "ShowTextTipInMainGame")]
        public static class ActionHandle_ShowTextTipInMainGame_Patch
        {
            public static bool Prefix(ActionHandle __instance, string textTip, float delayTime)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm))
                    return true;
                if (__instance.DeputyGetItemTipText == null || __instance.DeputyGetItemTipBKrect == null)
                    return true;

                try
                {
                    var txt = __instance.DeputyGetItemTipText;
                    var bk = __instance.DeputyGetItemTipBKrect;

                    DOTween.Kill(txt);
                    DOTween.Kill(bk);

                    int tid = txt.GetInstanceID();
                    var trt = txt.rectTransform;
                    if (!OrigTipBanner.TryGetValue(tid, out var origState))
                    {
                        origState = new TipBannerOrigState
                        {
                            Wrap = txt.enableWordWrapping,
                            Width = trt != null ? trt.sizeDelta.x : 220f,
                        };
                        OrigTipBanner[tid] = origState;
                    }

                    // Always reset wrap before measuring so one short banner never latches wrap=false!
                    txt.enableWordWrapping = false;
                    txt.text = textTip;
                    float prefW = txt.GetPreferredValues(textTip).x;
                    float targetW = Mathf.Max(240f, Mathf.Min(600f, prefW + 32f));
                    txt.enableWordWrapping = prefW > 568f;
                    float overshootW = targetW + 20f;
                    float half = targetW * 0.5f;

                    if (trt != null)
                    {
                        float newW = Mathf.Max(origState.Width, targetW - 12f);
                        trt.sizeDelta = new Vector2(newW, trt.sizeDelta.y);
                    }

                    txt.color = new Color(0.9f, 0.9f, 0.9f, 0f);
                    bk.localPosition = new Vector3(-half, 0f, 0f);
                    bk.pivot = new Vector2(0f, 0.5f);
                    bk.sizeDelta = new Vector2(0f, 20f);

                    DOTween.To(() => bk != null ? bk.sizeDelta : Vector2.zero, v => { if (bk != null) bk.sizeDelta = v; }, new Vector2(overshootW, 20f), 0.33f)
                        .SetEase(Ease.OutCubic)
                        .SetTarget(bk)
                        .SetLink(bk.gameObject)
                        .OnComplete(() =>
                        {
                            if (bk == null) return;
                            DOTween.To(() => bk != null ? bk.sizeDelta : Vector2.zero, v => { if (bk != null) bk.sizeDelta = v; }, new Vector2(targetW, 20f), 0.05f)
                                .SetEase(Ease.InCubic)
                                .SetTarget(bk)
                                .SetLink(bk.gameObject);
                        });

                    DOTween.To(() => txt != null ? txt.color.a : 0f, a =>
                        {
                            if (txt == null) return;
                            var c = txt.color;
                            c.a = a;
                            txt.color = c;
                        }, 1f, 0.4f)
                        .SetTarget(txt)
                        .SetLink(txt.gameObject)
                        .OnComplete(() =>
                        {
                            if (txt == null || bk == null) return;
                            DOTween.To(() => txt != null ? txt.color.a : 0f, a =>
                                {
                                    if (txt == null) return;
                                    var c = txt.color;
                                    c.a = a;
                                    txt.color = c;
                                }, 0f, 0.4f)
                                .SetDelay(delayTime)
                                .SetTarget(txt)
                                .SetLink(txt.gameObject);
                            bk.pivot = new Vector2(1f, 0.5f);
                            bk.localPosition = new Vector3(half, 0f, 0f);
                            DOTween.To(() => bk != null ? bk.sizeDelta : Vector2.zero, v => { if (bk != null) bk.sizeDelta = v; }, new Vector2(0f, 20f), 0.4f)
                                .SetDelay(delayTime)
                                .SetEase(Ease.OutCubic)
                                .SetTarget(bk)
                                .SetLink(bk.gameObject);
                        });
                    return false;
                }
                catch (Exception ex)
                {
                    WarnOnce("ActionHandle.ShowTextTipInMainGame", ex);
                    return true;
                }
            }
        }

        // --- 8. BattleItemUnit: prevent [İıŞş] vanishing via TMP_SubMeshUI desync under maskable=false + DOFade ---

        private static void ApplyFullTurkishFontToItemTip(TMP_Text tmp)
        {
            if (tmp == null) return;
            var fullTr = FontFallbackManager.GetFullTurkishPixelFont();
            if (fullTr != null && tmp.font != fullTr)
            {
                int iid = tmp.GetInstanceID();
                if (!OrigBattleItemFonts.ContainsKey(iid) && tmp.font != null)
                    OrigBattleItemFonts[iid] = (tmp, tmp.font);
                tmp.font = fullTr;
            }
            tmp.ForceMeshUpdate(true);
            var subs = tmp.GetComponentsInChildren<TMP_SubMeshUI>(true);
            if (subs != null)
            {
                foreach (var sm in subs)
                {
                    if (sm != null) sm.maskable = false;
                }
            }
        }

        [HarmonyPatch(typeof(BattleItemUnit), "InitItemUnit")]
        public static class BattleItemUnit_InitItemUnit_Patch
        {
            public static void Postfix(BattleItemUnit __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                ApplyFullTurkishFontToItemTip(__instance.itemDescription);
            }
        }

        [HarmonyPatch(typeof(BattleItemUnit), "ShowSelectTip")]
        public static class BattleItemUnit_ShowSelectTip_Patch
        {
            public static void Postfix(BattleItemUnit __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                ApplyFullTurkishFontToItemTip(__instance.itemDescription);
            }
        }

        // --- 9. InteractiveEventSelect: auto-shrink long Turkish choices so text never clips right edge ---

        private static void FitChoiceText(InteractiveEventSelect inst, float baseSize)
        {
            if (inst == null || inst.selectTMP == null) return;
            var gdm = Singleton<GameDataManager>.m_Instence;
            if (!Plugin.IsTurkish(gdm)) return;
            var tmp = inst.selectTMP;
            var rt = tmp.rectTransform;
            if (rt == null || string.IsNullOrEmpty(tmp.text)) return;

            tmp.enableAutoSizing = false;
            tmp.fontSize = baseSize;
            float maxW = rt.rect.width - 4f;
            if (maxW <= 20f) return;

            float prefW = tmp.GetPreferredValues(tmp.text, 9999f, 40f).x;
            if (prefW > maxW)
            {
                tmp.fontSize = Mathf.Max(4.8f, baseSize * (maxW / prefW) * 0.96f);
            }
        }

        [HarmonyPatch(typeof(InteractiveEventSelect), "InitSelectData")]
        public static class InteractiveEventSelect_InitSelectData_Patch
        {
            public static void Postfix(InteractiveEventSelect __instance) => FitChoiceText(__instance, 7f);
        }

        [HarmonyPatch(typeof(InteractiveEventSelect), "ShowSelectBK")]
        public static class InteractiveEventSelect_ShowSelectBK_Patch
        {
            public static void Prefix(InteractiveEventSelect __instance) => FitChoiceText(__instance, 7.5f);
        }

        [HarmonyPatch(typeof(InteractiveEventSelect), "OnPointerEnter")]
        public static class InteractiveEventSelect_OnPointerEnter_Patch
        {
            public static void Postfix(InteractiveEventSelect __instance) => FitChoiceText(__instance, 7.5f);
        }

        [HarmonyPatch(typeof(InteractiveEventSelect), "OnPointerExit")]
        public static class InteractiveEventSelect_OnPointerExit_Patch
        {
            public static void Postfix(InteractiveEventSelect __instance) => FitChoiceText(__instance, 7f);
        }

        private static readonly FieldInfo FiIesInArea = AccessTools.Field(typeof(InteractiveEventSelect), "inArea");

        [HarmonyPatch(typeof(InteractiveEventSelect), "RefreshEventCost")]
        public static class InteractiveEventSelect_RefreshEventCost_Patch
        {
            public static void Postfix(InteractiveEventSelect __instance)
            {
                if (__instance == null) return;
                bool inArea = FiIesInArea != null && (bool)FiIesInArea.GetValue(__instance);
                FitChoiceText(__instance, inArea ? 7.5f : 7f);
            }
        }

        // --- 10. ActionHandle scene-name banner: break long "A - B" titles onto two balanced lines (no orphan word) ---

        private static void WrapSceneBanner(ActionHandle inst)
        {
            if (inst == null || inst.SceneNameText == null) return;
            var gdm = Singleton<GameDataManager>.m_Instence;
            if (!Plugin.IsTurkish(gdm)) return;
            var txt = inst.SceneNameText;
            string s = txt.text;
            if (string.IsNullOrEmpty(s) || s.IndexOf('\n') >= 0 || s.IndexOf(" - ", StringComparison.Ordinal) < 0)
                return;
            var rt = txt.rectTransform;
            float maxW = rt != null ? rt.rect.width : 0f;
            if (maxW <= 20f) return;
            if (txt.GetPreferredValues(s, 9999f, 60f).x > maxW)
            {
                txt.text = s.Replace(" - ", " -\n");
            }
        }

        [HarmonyPatch(typeof(ActionHandle), "ShowSceneName")]
        public static class ActionHandle_ShowSceneName_Patch
        {
            public static void Postfix(ActionHandle __instance) => WrapSceneBanner(__instance);
        }

        [HarmonyPatch(typeof(ActionHandle), "ShowChapter01SceneName")]
        public static class ActionHandle_ShowChapter01SceneName_Patch
        {
            public static void Postfix(ActionHandle __instance) => WrapSceneBanner(__instance);
        }

        [HarmonyPatch(typeof(ActionHandle), "ShowChapter03SceneName")]
        public static class ActionHandle_ShowChapter03SceneName_Patch
        {
            public static void Postfix(ActionHandle __instance) => WrapSceneBanner(__instance);
        }

        // --- 11. PatchStoreItemInfor: keep itemDescriptionText centered & prevent right details rows wrapping/overlapping ---

        [HarmonyPatch(typeof(PatchStoreItemInfor), "InitItemInfor")]
        public static class PatchStoreItemInfor_InitItemInfor_Patch
        {
            private const float DetailsPanelW = 78f;
            private const float DetailsPanelH = 100f;
            private const float DetailsPanelPosX = 89f;
            private const float DetailsRowW = 70f;

            public static void Postfix(PatchStoreItemInfor __instance)
            {
                if (__instance == null) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;

                try
                {
                    int iid = __instance.GetInstanceID();
                    if (!OrigPatchStore.ContainsKey(iid))
                    {
                        var vlg0 = __instance.itemInforDetailsContainer != null ? __instance.itemInforDetailsContainer.GetComponent<VerticalLayoutGroup>() : null;
                        var crt0 = __instance.itemInforDetailsContainer != null ? __instance.itemInforDetailsContainer.GetComponent<RectTransform>() : null;
                        var desc0 = __instance.itemDescriptionText;
                        OrigPatchStore[iid] = new PatchStoreOrigState
                        {
                            Det = __instance.itemInforDetails,
                            DetAnchoredPos = __instance.itemInforDetails != null ? __instance.itemInforDetails.anchoredPosition : Vector2.zero,
                            Crt = crt0,
                            CrtSizeDelta = crt0 != null ? crt0.sizeDelta : Vector2.zero,
                            Vlg = vlg0,
                            VlgAlign = vlg0 != null ? vlg0.childAlignment : TextAnchor.UpperLeft,
                            VlgPadding = vlg0 != null && vlg0.padding != null ? new RectOffset(vlg0.padding.left, vlg0.padding.right, vlg0.padding.top, vlg0.padding.bottom) : null,
                            Desc = desc0,
                            DescAlign = desc0 != null ? desc0.alignment : TextAlignmentOptions.TopLeft,
                            DescLineSpacing = desc0 != null ? desc0.lineSpacing : 0f,
                            DescAutoSize = desc0 != null && desc0.enableAutoSizing,
                            DescMin = desc0 != null ? desc0.fontSizeMin : 0f,
                            DescMax = desc0 != null ? desc0.fontSizeMax : 0f,
                        };
                    }

                    if (__instance.itemDescriptionText != null)
                    {
                        var desc = __instance.itemDescriptionText;
                        desc.alignment = TextAlignmentOptions.Center;
                        desc.lineSpacing = 4f;
                        desc.enableAutoSizing = true;
                        desc.fontSizeMin = 4.6f;
                        desc.fontSizeMax = 7f;
                        desc.ForceMeshUpdate(true);
                    }

                    if (__instance.itemInforDetails == null || !__instance.itemInforDetails.gameObject.activeSelf)
                        return;

                    if (__instance.itemInforDetailsContainer != null)
                    {
                        var crt = __instance.itemInforDetailsContainer.GetComponent<RectTransform>();
                        if (crt != null)
                            crt.sizeDelta = new Vector2(DetailsPanelW, DetailsPanelH);
                        var vlg = __instance.itemInforDetailsContainer.GetComponent<VerticalLayoutGroup>();
                        if (vlg != null)
                        {
                            vlg.childAlignment = TextAnchor.UpperCenter;
                            vlg.padding = new RectOffset(4, 4, 6, 6);
                        }
                    }

                    var det = __instance.itemInforDetails;
                    det.anchoredPosition = new Vector2(DetailsPanelPosX, det.anchoredPosition.y);
                    det.DOKill();
                    det.sizeDelta = new Vector2(DetailsPanelW, 0f);
                    DOTween.To(() => det != null ? det.sizeDelta : Vector2.zero, v => { if (det != null) det.sizeDelta = v; }, new Vector2(DetailsPanelW, DetailsPanelH), 0.2f)
                        .SetTarget(det)
                        .SetLink(det.gameObject)
                        .OnComplete(() =>
                        {
                            if (__instance == null || __instance.itemInforDetailsContainer == null) return;
                            __instance.itemInforDetailsContainer.SetActive(true);
                            FitPatchStoreRows(__instance);
                        });
                }
                catch (Exception ex) { WarnOnce("PatchStoreItemInfor.InitItemInfor", ex); }
            }

            private static void FitPatchStoreRows(PatchStoreItemInfor inst)
            {
                if (inst == null || inst.itemInforDetailsTexts == null) return;
                bool hasVlg = inst.itemInforDetailsContainer != null &&
                              inst.itemInforDetailsContainer.GetComponent<VerticalLayoutGroup>() != null;
                foreach (var t in inst.itemInforDetailsTexts)
                {
                    if (t == null || !t.gameObject.activeSelf) continue;
                    var rt = t.rectTransform;
                    if (rt != null)
                    {
                        rt.sizeDelta = new Vector2(DetailsRowW, rt.sizeDelta.y);
                        if (!hasVlg)
                            rt.anchoredPosition = new Vector2(DetailsPanelW * 0.5f, rt.anchoredPosition.y);
                    }
                    t.alignment = TextAlignmentOptions.Center;
                    t.enableWordWrapping = false;
                    t.overflowMode = TextOverflowModes.Overflow;
                    t.enableAutoSizing = false;
                    t.fontSize = 6f;
                    float prefW = t.GetPreferredValues(t.text, 9999f, 16f).x;
                    if (prefW > DetailsRowW - 4f)
                    {
                        t.fontSize = Mathf.Max(4.2f, 6f * ((DetailsRowW - 4f) / prefW) * 0.96f);
                    }
                }
            }
        }

        // --- 12. AyaInterViewAction: localize forgotten centerTitle ("文文\n新闻") & auto-fit newsInfor box ---

        private static void FitAyaNews(AyaInterViewAction inst)
        {
            if (inst == null || inst.newsInfor == null) return;
            var gdm = Singleton<GameDataManager>.m_Instence;
            if (!Plugin.IsTurkish(gdm)) return;

            var tmp = inst.newsInfor;
            tmp.lineSpacing = 2f;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 4.2f;
            tmp.fontSizeMax = 6.5f;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.ForceMeshUpdate(true);
        }

        [HarmonyPatch(typeof(AyaInterViewAction), "UpdateText_Anima_00")]
        public static class AyaInterViewAction_CenterTitle_Patch
        {
            public static void Postfix(AyaInterViewAction __instance)
            {
                if (__instance == null || __instance.centerTitle == null) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;

                try
                {
                    var ct = __instance.centerTitle;
                    int iid = ct.GetInstanceID();
                    if (!OrigAyaTitles.ContainsKey(iid) && ct.text != null)
                        OrigAyaTitles[iid] = (ct, ct.text);
                    string titleTr = (Plugin.Store != null &&
                                      Plugin.Store.InlineStrings.TryGetValue("AyaInterViewAction.centerTitle", out string customTitle) &&
                                      !string.IsNullOrEmpty(customTitle))
                        ? customTitle
                        : "Bunbun\nHaber";
                    ct.alignment = TextAlignmentOptions.Center;
                    ct.enableWordWrapping = false;
                    ct.enableAutoSizing = true;
                    ct.fontSizeMin = 6f;
                    ct.fontSizeMax = 10f;
                    ct.text = titleTr;
                    ct.ForceMeshUpdate(true);
                }
                catch (Exception ex) { WarnOnce("AyaInterViewAction.CenterTitle", ex); }
            }
        }

        [HarmonyPatch(typeof(AyaInterViewAction), "InitAction")]
        public static class AyaInterViewAction_InitAction_NewsFit_Patch
        {
            public static void Postfix(AyaInterViewAction __instance)
            {
                try { FitAyaNews(__instance); } catch { }
            }
        }

        [HarmonyPatch(typeof(AyaInterViewAction), "RecordFlanChoice")]
        public static class AyaInterViewAction_RecordFlanChoice_NewsFit_Patch
        {
            public static void Postfix(AyaInterViewAction __instance)
            {
                try { FitAyaNews(__instance); } catch { }
            }
        }

        // --- 13. PatchCardAction: fit labels inside narrow pills/header, keep HadSelected rows single-line & clean comma spacing ---

        private static void FitSingleLineTmp(TMP_Text tmp, float minSize, float maxSize)
        {
            if (tmp == null) return;
            tmp.enableWordWrapping = false;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = minSize;
            tmp.fontSizeMax = maxSize;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.ForceMeshUpdate(true);
        }

        private static string FormatPatchCardDesc(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            var parts = raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
                parts[i] = parts[i].Trim();
            return string.Join(", ", parts);
        }

        [HarmonyPatch(typeof(PatchCardAction), "InitAction")]
        public static class PatchCardAction_InitAction_Patch
        {
            public static void Postfix(PatchCardAction __instance)
            {
                if (__instance == null || __instance.LocalTextList == null) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;

                try
                {
                    var list = __instance.LocalTextList;
                    // [1] Bottom-right hint ("Patchouli Kartı yeniden düzenlenebilir") -> crisp single line
                    if (list.Count > 1 && list[1] != null)
                    {
                        FitSingleLineTmp(list[1], 5.0f, 8.0f);
                    }
                    // [5] "Kalan Puan", [8] "Etkiler", [9] "Seçilenler" inside 49x13 ribbons
                    if (list.Count > 5 && list[5] != null) FitSingleLineTmp(list[5], 4.5f, 7.0f);
                    if (list.Count > 8 && list[8] != null) FitSingleLineTmp(list[8], 4.5f, 7.0f);
                    if (list.Count > 9 && list[9] != null) FitSingleLineTmp(list[9], 4.5f, 7.0f);
                    // [7] "Puan" centered inside right half of header bar, clear of diagonal '/'
                    if (list.Count > 7 && list[7] != null)
                    {
                        var rt = list[7].rectTransform;
                        if (rt != null)
                        {
                            int rid = rt.GetInstanceID();
                            if (!OrigPatchCardHeaderPos.ContainsKey(rid))
                                OrigPatchCardHeaderPos[rid] = (rt, rt.anchoredPosition);
                            rt.anchoredPosition = new Vector2(27f, rt.anchoredPosition.y);
                        }
                        FitSingleLineTmp(list[7], 5.5f, 8.0f);
                    }
                }
                catch (Exception ex) { WarnOnce("PatchCardAction.InitAction", ex); }
            }
        }

        [HarmonyPatch(typeof(PatchCardEffectUnit), "InitUnit_HadSelected")]
        public static class PatchCardEffectUnit_InitUnit_HadSelected_Patch
        {
            public static void Postfix(PatchCardEffectUnit __instance)
            {
                if (__instance == null || __instance.theEffectInfor == null) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;

                try
                {
                    var tmp = __instance.theEffectInfor;
                    var rt = tmp.rectTransform;
                    if (rt == null || string.IsNullOrEmpty(tmp.text)) return;
                    tmp.enableWordWrapping = false;
                    tmp.enableAutoSizing = false;
                    tmp.fontSize = 7f;
                    float maxW = rt.rect.width - 2f;
                    if (maxW <= 10f) return;
                    float prefW = tmp.GetPreferredValues(tmp.text, 9999f, 20f).x;
                    if (prefW > maxW)
                        tmp.fontSize = Mathf.Max(4.5f, 7f * (maxW / prefW) * 0.96f);
                }
                catch (Exception ex) { WarnOnce("PatchCardEffectUnit.HadSelected", ex); }
            }
        }

        [HarmonyPatch(typeof(PatchCardAction), "GetCardDescription")]
        public static class PatchCardAction_GetCardDescription_Patch
        {
            public static void Postfix(ref string __result)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;
                __result = FormatPatchCardDesc(__result);
            }
        }

        [HarmonyPatch(typeof(SaveLoadManager), "GetCardDescription")]
        public static class SaveLoadManager_GetCardDescription_Patch
        {
            public static void Postfix(ref string __result)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;
                __result = FormatPatchCardDesc(__result);
            }
        }

        // --- 14. CardFaceView: fix off-by-one full-art sprite list (Körlük #108 / Magic Ring+ #106 + _Icon/_LowSprite) & auto-fit long card names ---

        private sealed class CardNameFitState
        {
            public string Text;
            public float Width;
        }

        private static bool _fullArtSetFixed;
        private static readonly Dictionary<int, CardNameFitState> CardNameFitCache = new Dictionary<int, CardNameFitState>();

        private static void EnsureFullArtSpriteSetFixed()
        {
            if (_fullArtSetFixed) return;
            _fullArtSetFixed = true;
            try
            {
                var fi = AccessTools.Field(typeof(CardFaceView), "full");
                if (fi?.GetValue(null) is HashSet<string> fullSet)
                {
                    // Verified against sharedassets0.assets Card_SO + pixel ribbon scan (all 7 full-art cards).
                    // Original game had off-by-one Card_107_Sprite (Magic Ring+) / missed Card_109_* (Körlük) and omitted _Icon/_LowSprite.
                    string[] prefixes = { "Card_017_", "Card_053_", "Card_054_", "Card_108_", "Card_109_", "Card_131_", "Card_132_" };
                    string[] suffixes = { "Sprite", "Icon", "LowSprite" };
                    fullSet.Clear();
                    foreach (var p in prefixes)
                        foreach (var s in suffixes)
                            fullSet.Add(p + s);
                }
            }
            catch { }
        }

        private static readonly FieldInfo FiCfvTagRoot = AccessTools.Field(typeof(CardFaceView), "tagRoot");

        [HarmonyPatch(typeof(CardFaceView), "Apply")]
        public static class CardFaceView_Apply_Patch
        {
            public static void Prefix(CardFaceView __instance)
            {
                EnsureFullArtSpriteSetFixed();
                // Unity Instantiate() clones child "CardFaceTags" while private tagRoot stays null on the clone,
                // leaving a stale crimson "Yakma" badge stuck behind unrelated cards like "Aşkın Gömülü Ateşi".
                if (__instance != null && __instance.cardImage != null && FiCfvTagRoot != null)
                {
                    try
                    {
                        var tr = __instance.cardImage.rectTransform;
                        if (tr != null && FiCfvTagRoot.GetValue(__instance) == null)
                        {
                            for (int i = tr.childCount - 1; i >= 0; i--)
                            {
                                var ch = tr.GetChild(i);
                                if (ch != null && ch.name == "CardFaceTags")
                                {
                                    ch.gameObject.SetActive(false);
                                    UnityEngine.Object.Destroy(ch.gameObject);
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            public static void Postfix(CardFaceView __instance)
            {
                if (__instance == null || __instance.cardName == null) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;

                try
                {
                    var cn = __instance.cardName;
                    var rt = cn.rectTransform;
                    if (rt == null) return;
                    string txt = cn.text;
                    if (string.IsNullOrEmpty(txt)) return;

                    float w = rt.rect.width;
                    if (w <= 12f) return;

                    int id = cn.GetInstanceID();
                    Vector4 targetMargin = __instance.mini ? new Vector4(1f, 0f, 1f, 0f) : new Vector4(3f, 0f, 3f, 0f);
                    float targetMin = __instance.mini ? 2.0f : 3.5f;
                    float targetMax = __instance.mini ? 5.2f : 12.0f;

                    if (CardNameFitCache.TryGetValue(id, out var st) &&
                        string.Equals(st.Text, txt, StringComparison.Ordinal) &&
                        Mathf.Abs(st.Width - w) < 0.5f &&
                        cn.enableAutoSizing &&
                        !cn.enableWordWrapping &&
                        cn.overflowMode == TextOverflowModes.Overflow &&
                        cn.margin == targetMargin &&
                        Mathf.Abs(cn.fontSizeMin - targetMin) < 0.05f &&
                        Mathf.Abs(cn.fontSizeMax - targetMax) < 0.05f)
                    {
                        return;
                    }

                    if (!OrigCardNames.ContainsKey(id))
                    {
                        OrigCardNames[id] = new CardNameOrigState
                        {
                            Comp = cn,
                            Wrap = cn.enableWordWrapping,
                            Overflow = cn.overflowMode,
                            Margin = cn.margin,
                            AutoSize = cn.enableAutoSizing,
                            Min = cn.fontSizeMin,
                            Max = cn.fontSizeMax,
                        };
                    }

                    // TMP ignores fontSize when enableAutoSizing=true; CardDetails prefabs shipped with fontSizeMin=6.0,
                    // which clipped long names like "Kızıl Yaprak Yelpaze Rüzgârı" past the 84px cream ribbon.
                    cn.enableWordWrapping = false;
                    cn.overflowMode = TextOverflowModes.Overflow;
                    cn.margin = targetMargin;
                    cn.enableAutoSizing = true;
                    cn.fontSizeMin = targetMin;
                    cn.fontSizeMax = targetMax;
                    cn.ForceMeshUpdate(true);

                    if (st == null)
                    {
                        if (CardNameFitCache.Count > 512) CardNameFitCache.Clear();
                        st = new CardNameFitState();
                        CardNameFitCache[id] = st;
                    }
                    st.Text = txt;
                    st.Width = w;
                }
                catch { }
            }
        }

        // --- 15. CardDetails & CardStackUnit keyword sticky notes: add margin & ensure autoSize on all prefabs ---

        private static void PolishKeywordNote(TMP_Text tmp)
        {
            if (tmp == null) return;
            tmp.margin = new Vector4(3f, 4f, 3f, 4f);
            tmp.lineSpacing = 0f;
            tmp.enableWordWrapping = true;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 3.8f;
            tmp.fontSizeMax = 6.0f;
            tmp.overflowMode = TextOverflowModes.Overflow;
            if (tmp.gameObject.activeInHierarchy)
                tmp.ForceMeshUpdate(true);
        }

        [HarmonyPatch(typeof(CardStackUnit), "ShowCardNotes")]
        public static class CardStackUnit_ShowCardNotes_NotePatch
        {
            public static void Postfix(CardStackUnit __instance)
            {
                if (__instance == null) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;

                try
                {
                    PolishKeywordNote(__instance.keyWordTipText);
                    PolishKeywordNote(__instance.keywWorkTipText01);
                    PolishKeywordNote(__instance.keywWorkTipText02);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(CardStackUnit), "ShowChildDetails")]
        public static class CardStackUnit_ShowChildDetails_NotePatch
        {
            public static void Postfix(CardStackUnit __instance)
            {
                if (__instance == null || __instance.keyWordTip == null || !__instance.keyWordTip.activeSelf) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;

                try
                {
                    var t = __instance.keyWordTipText;
                    if (t != null && (!t.enableAutoSizing || Mathf.Abs(t.fontSizeMax - 6.0f) > 0.05f))
                        PolishKeywordNote(t);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(CardDetails), "InitCardDetails", new[] { typeof(Card) })]
        public static class CardDetails_InitCardDetails_NotePatch
        {
            public static void Postfix(CardDetails __instance)
            {
                if (__instance == null) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;

                try
                {
                    PolishKeywordNote(__instance.keyWordTipText);
                    PolishKeywordNote(__instance.keyWordTipText01);
                    PolishKeywordNote(__instance.keyWordTipText02);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(CardDetails), "InitCardDetails", new[] { typeof(Card), typeof(Transform) })]
        public static class CardDetails_InitCardDetails2_NotePatch
        {
            public static void Postfix(CardDetails __instance)
            {
                if (__instance == null) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;

                try
                {
                    PolishKeywordNote(__instance.keyWordTipText);
                    PolishKeywordNote(__instance.keyWordTipText01);
                    PolishKeywordNote(__instance.keyWordTipText02);
                }
                catch { }
            }
        }

        // --- 16. EnemyEXaction: Story Mode auto-expanding card body/name strips + excardName auto-fit ---

        private sealed class EnemyCardLayoutState
        {
            public string Text;
            public string Name;
            public Sprite Sprite;
            public bool RogueActive;
            public float BaseDescSize;
            public bool VerifiedActive;
        }

        private static readonly FieldInfo FiEnemyBodyStrip = AccessTools.Field(typeof(EnemyEXaction), "bodyStrip");
        private static readonly FieldInfo FiEnemyNameStrip = AccessTools.Field(typeof(EnemyEXaction), "nameStrip");
        private static readonly MethodInfo MiEnemyAddStrip = AccessTools.Method(typeof(EnemyEXaction), "AddCardStrip", new[] { typeof(string) });
        private static readonly PropertyInfo PiRogueBattleActive = AccessTools.Property(AccessTools.TypeByName("Flan_BN.Battle.RogueBattleRuntime"), "IsActive");
        private static readonly Dictionary<int, EnemyCardLayoutState> EnemyCardCache = new Dictionary<int, EnemyCardLayoutState>();

        private static bool IsRogueBattleActiveSafe()
        {
            try { return PiRogueBattleActive != null && (bool)PiRogueBattleActive.GetValue(null); }
            catch { return false; }
        }

        private static void SetCardStripUv(RawImage strip, Sprite face, float top, float bottom)
        {
            Vector4 outerUV = UnityEngine.Sprites.DataUtility.GetOuterUV(face);
            strip.texture = face.texture;
            strip.uvRect = Rect.MinMaxRect(
                outerUV.x,
                Mathf.Lerp(outerUV.w, outerUV.y, bottom / 72f),
                outerUV.z,
                Mathf.Lerp(outerUV.w, outerUV.y, top / 72f));
        }

        private static void FitEnemyCardName(TMP_Text nameTmp, bool isRogue)
        {
            if (nameTmp == null) return;
            nameTmp.enableWordWrapping = false;
            nameTmp.overflowMode = TextOverflowModes.Overflow;
            nameTmp.margin = new Vector4(2f, 0f, 2f, 0f);
            nameTmp.enableAutoSizing = true;
            nameTmp.fontSizeMin = 2.8f;
            nameTmp.fontSizeMax = isRogue ? 9.5f : 7.8f;
            if (nameTmp.gameObject.activeInHierarchy)
                nameTmp.ForceMeshUpdate(true);
        }

        private static void ApplyEnemyCardPolish(EnemyEXaction inst)
        {
            if (inst == null || inst.exCardImage == null || inst.exCardDescription == null) return;
            bool isRogue = IsRogueBattleActiveSafe();
            var desc = inst.exCardDescription;
            var nameTmp = inst.excardName;
            string text = desc.text ?? string.Empty;
            string nameStr = nameTmp != null ? (nameTmp.text ?? string.Empty) : string.Empty;
            Sprite sprite = inst.exCardImage.sprite;

            int id = inst.GetInstanceID();
            bool isActive = desc.gameObject.activeInHierarchy;
            if (EnemyCardCache.TryGetValue(id, out var st) &&
                st.RogueActive == isRogue &&
                string.Equals(st.Text, text, StringComparison.Ordinal) &&
                string.Equals(st.Name, nameStr, StringComparison.Ordinal) &&
                ReferenceEquals(st.Sprite, sprite) &&
                (isRogue || !isActive || st.VerifiedActive))
            {
                return;
            }

            if (st == null)
            {
                if (EnemyCardCache.Count > 256) EnemyCardCache.Clear();
                st = new EnemyCardLayoutState
                {
                    BaseDescSize = desc.fontSize > 0.5f ? desc.fontSize : 4.2f,
                };
                EnemyCardCache[id] = st;
            }

            if (!OrigEnemyCards.ContainsKey(id))
            {
                OrigEnemyCards[id] = new EnemyCardOrigState
                {
                    Comp = inst,
                    DescSize = desc.rectTransform.sizeDelta,
                    DescPos = desc.rectTransform.anchoredPosition,
                    DescWrap = desc.enableWordWrapping,
                    DescOverflow = desc.overflowMode,
                    DescAutoSize = desc.enableAutoSizing,
                    DescFontSize = desc.fontSize,
                    NameSize = nameTmp != null ? nameTmp.rectTransform.sizeDelta : Vector2.zero,
                    NamePos = nameTmp != null ? nameTmp.rectTransform.anchoredPosition : Vector2.zero,
                    NameWrap = nameTmp != null && nameTmp.enableWordWrapping,
                    NameOverflow = nameTmp != null ? nameTmp.overflowMode : TextOverflowModes.Overflow,
                    NameMargin = nameTmp != null ? nameTmp.margin : Vector4.zero,
                    NameAutoSize = nameTmp != null && nameTmp.enableAutoSizing,
                    NameMin = nameTmp != null ? nameTmp.fontSizeMin : 0f,
                    NameMax = nameTmp != null ? nameTmp.fontSizeMax : 0f,
                };
            }

            st.Text = text;
            st.Name = nameStr;
            st.Sprite = sprite;
            st.RogueActive = isRogue;
            st.VerifiedActive = isActive;

            FitEnemyCardName(nameTmp, isRogue);

            // Rogue Mode already runs its own auto-expanding strip layout inside EnemyEXaction.UpdateCardLayout().
            if (isRogue) return;

            const float descW = 44f;
            const float descH = 22f;
            const float maxGrow = 34f;
            var cardRect = inst.exCardImage.rectTransform;
            var descRect = desc.rectTransform;
            var nameRect = nameTmp != null ? nameTmp.rectTransform : null;

            desc.enableWordWrapping = true;
            desc.overflowMode = TextOverflowModes.Overflow;
            desc.enableAutoSizing = false;
            desc.fontSize = st.BaseDescSize;

            float grow = Mathf.Clamp(Mathf.Ceil(desc.GetPreferredValues(text, descW, 1000f).y + 1f - descH), 0f, maxGrow);
            descRect.sizeDelta = new Vector2(descW, descH + grow);
            descRect.anchoredPosition = new Vector2(0f, -21f + grow * 0.5f);

            if (desc.gameObject.activeInHierarchy)
            {
                desc.ForceMeshUpdate(true);
                float minY = descRect.rect.yMin;
                var ti = desc.textInfo;
                for (int j = 0; j < ti.characterCount; j++)
                {
                    if (ti.characterInfo[j].isVisible)
                        minY = Mathf.Min(minY, ti.characterInfo[j].bottomLeft.y);
                }
                float overflow = descRect.rect.yMin - minY;
                if (overflow > 0.1f && grow < maxGrow)
                {
                    grow = Mathf.Min(maxGrow, grow + Mathf.Ceil(overflow + 1f));
                    descRect.sizeDelta = new Vector2(descW, descH + grow);
                    descRect.anchoredPosition = new Vector2(0f, -21f + grow * 0.5f);
                    desc.ForceMeshUpdate(true);
                    minY = descRect.rect.yMin;
                    ti = desc.textInfo;
                    for (int j = 0; j < ti.characterCount; j++)
                    {
                        if (ti.characterInfo[j].isVisible)
                            minY = Mathf.Min(minY, ti.characterInfo[j].bottomLeft.y);
                    }
                    overflow = descRect.rect.yMin - minY;
                }
                // Safety net for exceptionally long cards past maxGrow: shrink gently rather than clipping.
                if (overflow > 0.1f)
                {
                    desc.enableAutoSizing = true;
                    desc.fontSizeMin = 2.6f;
                    desc.fontSizeMax = st.BaseDescSize;
                    desc.ForceMeshUpdate(true);
                }
            }

            if (nameRect != null)
            {
                nameRect.sizeDelta = new Vector2(45f, 10f);
                nameRect.anchoredPosition = new Vector2(0f, -4.1f + grow);
            }

            var bodyStrip = FiEnemyBodyStrip?.GetValue(inst) as RawImage;
            var nameStrip = FiEnemyNameStrip?.GetValue(inst) as RawImage;
            bool needStrips = grow > 0f && sprite != null;
            if (needStrips)
            {
                if (bodyStrip == null && MiEnemyAddStrip != null)
                {
                    bodyStrip = MiEnemyAddStrip.Invoke(inst, new object[] { "DescriptionPanel" }) as RawImage;
                    FiEnemyBodyStrip?.SetValue(inst, bodyStrip);
                }
                if (nameStrip == null && MiEnemyAddStrip != null)
                {
                    nameStrip = MiEnemyAddStrip.Invoke(inst, new object[] { "NameStrip" }) as RawImage;
                    FiEnemyNameStrip?.SetValue(inst, nameStrip);
                }
                if (bodyStrip != null)
                {
                    SetCardStripUv(bodyStrip, sprite, 45f, 72f);
                    bodyStrip.rectTransform.sizeDelta = new Vector2(cardRect.rect.width, 27f + grow);
                    bodyStrip.rectTransform.anchoredPosition = Vector2.zero;
                    bodyStrip.gameObject.SetActive(true);
                }
                if (nameStrip != null)
                {
                    SetCardStripUv(nameStrip, sprite, 34f, 45f);
                    nameStrip.rectTransform.sizeDelta = new Vector2(cardRect.rect.width, 11f);
                    nameStrip.rectTransform.anchoredPosition = new Vector2(0f, 27f + grow);
                    nameStrip.gameObject.SetActive(true);
                }
            }
            else
            {
                if (bodyStrip != null) bodyStrip.gameObject.SetActive(false);
                if (nameStrip != null) nameStrip.gameObject.SetActive(false);
            }
        }

        [HarmonyPatch(typeof(EnemyEXaction), "InitExcard")]
        public static class EnemyEXaction_InitExcard_Patch
        {
            public static void Postfix(EnemyEXaction __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    EnemyCardCache.Remove(__instance.GetInstanceID());
                    FitEnemyCardName(__instance.excardName, IsRogueBattleActiveSafe());
                    PolishKeywordNote(__instance.tipText00);
                    PolishKeywordNote(__instance.tipText01);
                }
                catch { }
            }
        }

        private static void PolishKeywordNoteGuarded(TMP_Text t)
        {
            if (t != null && (!t.enableAutoSizing || Mathf.Abs(t.fontSizeMax - 6.0f) > 0.05f))
                PolishKeywordNote(t);
        }

        [HarmonyPatch(typeof(FindCardUnit), "ShowChildDetailsFromController")]
        public static class FindCardUnit_ShowChildDetailsCtrl_NotePatch
        {
            public static void Postfix(FindCardUnit __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    PolishKeywordNoteGuarded(__instance.keyWordTipText);
                    PolishKeywordNoteGuarded(__instance.keywWorkTipText01);
                    PolishKeywordNoteGuarded(__instance.keywWorkTipText02);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(HandCardSlot), "ShowAllDetailsForController")]
        public static class HandCardSlot_ShowAllDetails_NotePatch
        {
            public static void Postfix(HandCardSlot __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    PolishKeywordNoteGuarded(__instance.keyWordTipText);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText01);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText02);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(HandCardSlot), "ShowChildDetails")]
        public static class HandCardSlot_ShowChildDetails_NotePatch
        {
            public static void Postfix(HandCardSlot __instance)
            {
                if (__instance == null || __instance.keyWordTip == null || !__instance.keyWordTip.activeSelf) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;
                try { PolishKeywordNoteGuarded(__instance.keyWordTipText); } catch { }
            }
        }

        [HarmonyPatch(typeof(LinkCardUnit), "InitCardDetails", new[] { typeof(Card) })]
        public static class LinkCardUnit_InitCardDetails1_NotePatch
        {
            public static void Postfix(LinkCardUnit __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    PolishKeywordNoteGuarded(__instance.keyWordTipText);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText01);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText02);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(LinkCardUnit), "InitCardDetails", new[] { typeof(Card), typeof(Vector3) })]
        public static class LinkCardUnit_InitCardDetails2_NotePatch
        {
            public static void Postfix(LinkCardUnit __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    PolishKeywordNoteGuarded(__instance.keyWordTipText);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText01);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText02);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(LinkCardUnit), "ShowChildDetails")]
        public static class LinkCardUnit_ShowChildDetails_NotePatch
        {
            public static void Postfix(LinkCardUnit __instance)
            {
                if (__instance == null || __instance.keyWordTip == null || !__instance.keyWordTip.activeSelf) return;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (!Plugin.IsTurkish(gdm)) return;
                try { PolishKeywordNoteGuarded(__instance.keyWordTipText); } catch { }
            }
        }

        [HarmonyPatch(typeof(SureItemUnit), "ShowAllDetailsForController")]
        public static class SureItemUnit_ShowAllDetails_NotePatch
        {
            public static void Postfix(SureItemUnit __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    PolishKeywordNoteGuarded(__instance.tip00Text);
                    PolishKeywordNoteGuarded(__instance.tip01Text);
                    PolishKeywordNoteGuarded(__instance.tip02Text);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(UpdateShowCard), "InitShowCard")]
        public static class UpdateShowCard_InitShowCard_NotePatch
        {
            public static void Postfix(UpdateShowCard __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    PolishKeywordNoteGuarded(__instance.keyWordTipText);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText01);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText02);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(UpdateShowCard), "InitUpdateCard")]
        public static class UpdateShowCard_InitUpdateCard_NotePatch
        {
            public static void Postfix(UpdateShowCard __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    PolishKeywordNoteGuarded(__instance.keyWordTipText);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText01);
                    PolishKeywordNoteGuarded(__instance.keyWordTipText02);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(EnemyEXaction), "UpdateCardLayout")]
        public static class EnemyEXaction_UpdateCardLayout_Patch
        {
            public static void Postfix(EnemyEXaction __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    ApplyEnemyCardPolish(__instance);
                }
                catch { }
            }
        }

        // --- Rogue Milestone rows: fix FitColumns() measuring 0px while page/rows are inactive ---

        private static readonly FieldInfo FiMsDef = AccessTools.Field(typeof(RogueMilestoneRow), "def");
        private static readonly FieldInfo FiMsRewardBase = AccessTools.Field(typeof(RogueMilestoneRow), "rewardBase");
        private static readonly FieldInfo FiMsGiftX = AccessTools.Field(typeof(RogueMilestoneRow), "giftX");
        private static readonly FieldInfo FiMsNameSize = AccessTools.Field(typeof(RogueMilestoneRow), "nameSize");
        private static readonly FieldInfo FiMsRewardSize = AccessTools.Field(typeof(RogueMilestoneRow), "rewardSize");
        private static readonly FieldInfo FiMsIsGift = AccessTools.Field(AccessTools.TypeByName("Flan_BN.Rogue.RogueMilestoneDef"), "isGift");

        internal static void RefitRogueMilestoneRow(RogueMilestoneRow row)
        {
            if (row == null) return;
            var gdm = Singleton<GameDataManager>.m_Instence;
            if (!Plugin.IsTurkish(gdm)) return;
            if (row.nameText == null || row.rewardText == null || row.claimBg == null) return;

            var defObj = FiMsDef?.GetValue(row);
            if (defObj == null) return;

            if (!row.gameObject.activeInHierarchy)
            {
                var deferred = row.GetComponent<RogueMilestoneRowRefitter>() ?? row.gameObject.AddComponent<RogueMilestoneRowRefitter>();
                deferred.MarkDirty(row, resetRetries: true);
                return;
            }

            bool isGift = FiMsIsGift != null && (bool)FiMsIsGift.GetValue(defObj);
            Vector2 rewardBase = FiMsRewardBase != null ? (Vector2)FiMsRewardBase.GetValue(row) : row.rewardText.rectTransform.anchoredPosition;
            float giftX = FiMsGiftX != null ? (float)FiMsGiftX.GetValue(row) : (row.giftIcon != null ? row.giftIcon.rectTransform.anchoredPosition.x : 0f);
            float nameSize = FiMsNameSize != null ? (float)FiMsNameSize.GetValue(row) : row.nameText.fontSize;
            float rewardSize = FiMsRewardSize != null ? (float)FiMsRewardSize.GetValue(row) : row.rewardText.fontSize;
            if (nameSize <= 0f) nameSize = 12f;
            if (rewardSize <= 0f) rewardSize = 12f;

            var nameT = row.nameText;
            var rewT = row.rewardText;
            nameT.enableWordWrapping = false;
            rewT.enableWordWrapping = false;
            nameT.enableAutoSizing = false;
            rewT.enableAutoSizing = false;
            nameT.overflowMode = TextOverflowModes.Overflow;
            rewT.overflowMode = TextOverflowModes.Overflow;

            RectTransform claimRt = row.claimBg.rectTransform;
            float leftX = nameT.rectTransform.anchoredPosition.x;
            float rightEdge = claimRt.anchoredPosition.x + claimRt.rect.xMin - 3f;
            float giftW = isGift ? row.giftOffset : 0f;
            const float gap = 5f;
            float avail = rightEdge - leftX - gap - giftW;
            if (avail <= 10f) return;

            nameT.fontSize = nameSize;
            rewT.fontSize = rewardSize;
            nameT.ForceMeshUpdate(true);
            rewT.ForceMeshUpdate(true);

            float wN = nameT.GetPreferredValues(nameT.text, 9999f, 24f).x;
            float wR = rewT.GetPreferredValues(rewT.text, 9999f, 24f).x;

            // If TMP hasn't initialized glyph metrics yet on this frame, retry a few times in LateUpdate.
            if ((wN <= 0.1f && !string.IsNullOrEmpty(nameT.text)) || (wR <= 0.1f && !string.IsNullOrEmpty(rewT.text)))
            {
                var deferred = row.GetComponent<RogueMilestoneRowRefitter>() ?? row.gameObject.AddComponent<RogueMilestoneRowRefitter>();
                deferred.ScheduleRetry(row);
                return;
            }

            float scale = Mathf.Min(1f, avail / Mathf.Max(1f, wN + wR));
            float szN = Mathf.Max(6.5f, Mathf.Floor(nameSize * scale * 2f) * 0.5f);
            float szR = Mathf.Max(6.5f, Mathf.Floor(rewardSize * scale * 2f) * 0.5f);
            nameT.fontSize = szN;
            rewT.fontSize = szR;
            nameT.ForceMeshUpdate(true);
            rewT.ForceMeshUpdate(true);
            wN = nameT.GetPreferredValues(nameT.text, 9999f, 24f).x;
            wR = rewT.GetPreferredValues(rewT.text, 9999f, 24f).x;

            for (int step = 0; step < 12 && (wN + wR > avail) && (szN > 6.5f || szR > 6.5f); step++)
            {
                szN = Mathf.Max(6.5f, szN - 0.5f);
                szR = Mathf.Max(6.5f, szR - 0.5f);
                nameT.fontSize = szN;
                rewT.fontSize = szR;
                nameT.ForceMeshUpdate(true);
                rewT.ForceMeshUpdate(true);
                wN = nameT.GetPreferredValues(nameT.text, 9999f, 24f).x;
                wR = rewT.GetPreferredValues(rewT.text, 9999f, 24f).x;
            }

            float minRx = leftX + wN + gap;
            float maxRx = rightEdge - wR - giftW;
            float rx;
            if (maxRx >= minRx)
            {
                rx = Mathf.Clamp(rewardBase.x, minRx, maxRx);
            }
            else
            {
                // Both columns hit 6.5f floor: keep reward clear of claimBg and ellipsis-clamp nameText.
                rx = Mathf.Max(leftX + 10f, maxRx);
                nameT.rectTransform.sizeDelta = new Vector2(Mathf.Max(10f, rx - leftX - gap), nameT.rectTransform.sizeDelta.y);
                nameT.overflowMode = TextOverflowModes.Ellipsis;
            }
            rewT.rectTransform.anchoredPosition = new Vector2(rx + giftW, rewardBase.y);
            if (row.giftIcon != null)
            {
                var gp = row.giftIcon.rectTransform.anchoredPosition;
                row.giftIcon.rectTransform.anchoredPosition = new Vector2(giftX + rx - rewardBase.x, gp.y);
            }
        }

        private sealed class RogueMilestoneRowRefitter : MonoBehaviour
        {
            private RogueMilestoneRow _row;
            private bool _dirty;
            private int _retries;

            public void MarkDirty(RogueMilestoneRow row, bool resetRetries)
            {
                _row = row;
                _dirty = true;
                if (resetRetries) _retries = 0;
            }

            public void ScheduleRetry(RogueMilestoneRow row)
            {
                _row = row;
                if (_retries < 5)
                {
                    _retries++;
                    _dirty = true;
                }
            }

            private void OnEnable()
            {
                if (_row != null)
                {
                    _retries = 0;
                    _dirty = true;
                }
            }

            private void LateUpdate()
            {
                if (!_dirty) return;
                _dirty = false;
                if (_row == null) return;
                try { RefitRogueMilestoneRow(_row); }
                catch (Exception ex) { WarnOnce("RogueMilestoneRowRefitter", ex); }
            }
        }

        [HarmonyPatch(typeof(RogueMilestoneRow), "Refresh")]
        public static class RogueMilestoneRow_Refresh_Patch
        {
            public static void Postfix(RogueMilestoneRow __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || !Plugin.IsTurkish(gdm)) return;
                try
                {
                    if (__instance.gameObject.activeInHierarchy)
                    {
                        RefitRogueMilestoneRow(__instance);
                    }
                    else
                    {
                        var deferred = __instance.GetComponent<RogueMilestoneRowRefitter>() ?? __instance.gameObject.AddComponent<RogueMilestoneRowRefitter>();
                        deferred.MarkDirty(__instance, resetRetries: true);
                    }
                }
                catch (Exception ex) { WarnOnce("RogueMilestoneRow.Refresh", ex); }
            }
        }

        // --- RogueStatusHud: RefreshLocalizedText() omits teamPocket.name (1242) & deckPocket.name (1243) ---

        private static readonly FieldInfo FiHudTeamPocket = AccessTools.Field(typeof(Flan_BN.Rogue.RogueStatusHud), "teamPocket");
        private static readonly FieldInfo FiHudDeckPocket = AccessTools.Field(typeof(Flan_BN.Rogue.RogueStatusHud), "deckPocket");
        private static readonly Type TypeHudPocket = typeof(Flan_BN.Rogue.RogueStatusHud).GetNestedType("Pocket", BindingFlags.NonPublic);
        private static readonly FieldInfo FiHudPocketName = TypeHudPocket != null ? AccessTools.Field(TypeHudPocket, "name") : null;
        private static readonly MethodInfo MiRogueTextGet = AccessTools.Method(AccessTools.TypeByName("RogueText"), "Get", new[] { typeof(int), typeof(string) });

        internal static void RefreshRogueHudPocketNames(Flan_BN.Rogue.RogueStatusHud hud)
        {
            if (hud == null || FiHudPocketName == null || MiRogueTextGet == null) return;
            try
            {
                var tp = FiHudTeamPocket?.GetValue(hud);
                if (tp != null && FiHudPocketName.GetValue(tp) is TMP_Text tName && tName != null)
                {
                    string s = MiRogueTextGet.Invoke(null, new object[] { 1242, null }) as string;
                    if (!string.IsNullOrEmpty(s)) tName.text = s;
                }
                Patches_RogueAudit.ResetHudPocketWidth(hud, "teamPocket");

                var dp = FiHudDeckPocket?.GetValue(hud);
                if (dp != null && FiHudPocketName.GetValue(dp) is TMP_Text dName && dName != null)
                {
                    string s = MiRogueTextGet.Invoke(null, new object[] { 1243, null }) as string;
                    if (!string.IsNullOrEmpty(s)) dName.text = s;
                }
                Patches_RogueAudit.ResetHudPocketWidth(hud, "deckPocket");
            }
            catch (Exception ex) { WarnOnce("RefreshRogueHudPocketNames", ex); }
        }

        [HarmonyPatch(typeof(Flan_BN.Rogue.RogueStatusHud), "RefreshLocalizedText")]
        public static class RogueStatusHud_RefreshLocalizedText_Patch
        {
            public static void Postfix()
            {
                RefreshRogueHudPocketNames(Flan_BN.Rogue.RogueStatusHud.I);
            }
        }
    }
}
