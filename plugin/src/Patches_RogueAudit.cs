using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Flan_BN.Battle;
using Flan_BN.Rogue;
using Flan_BN.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlansBN.Turkish
{
    public static class Patches_RogueAudit
    {
        private static readonly HashSet<string> Warned = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<int, Texture2D> ShieldTagCache = new Dictionary<int, Texture2D>();

        private static bool IsTr() => Plugin.IsTurkish();

        private static void WarnOnce(string site, Exception ex)
        {
            if (Warned.Add(site))
                Plugin.Log?.LogWarning($"[TR-Rogue] {site}: {ex.Message}");
        }

        internal static void ClearCaches()
        {
            foreach (var kv in ShieldTagCache)
            {
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            ShieldTagCache.Clear();
            HudHpSizeCache.Clear();
            Warned.Clear();
        }

        // --- Central refresh called on ChangeLanguageData & SceneLoaded ---
        internal static void RefreshAllRogueUi()
        {
            if (!IsTr()) return;
            try
            {
                // 1. RogueBloodLetter built TMPs
                foreach (var bl in Resources.FindObjectsOfTypeAll<RogueBloodLetter>())
                    if (bl != null) RefreshBloodLetterUi(bl);

                // 2. RogueMysMechFx & RogueL3MechFx strip size caches
                var fiMySized = AccessTools.Field(typeof(RogueMysMechFx), "fStripSized");
                foreach (var fx in Resources.FindObjectsOfTypeAll<RogueMysMechFx>())
                    if (fx != null) fiMySized?.SetValue(fx, false);

                var fiL3Sized = AccessTools.Field(typeof(RogueL3MechFx), "stripSized");
                var fiL3Rows = AccessTools.Field(typeof(RogueL3MechFx), "rows");
                var miL3NameOf = AccessTools.Method(typeof(RogueL3MechFx), "NameOf", new[] { typeof(int) });
                foreach (var fx in Resources.FindObjectsOfTypeAll<RogueL3MechFx>())
                {
                    if (fx == null) continue;
                    fiL3Sized?.SetValue(fx, false);
                    if (fiL3Rows?.GetValue(fx) is IEnumerable rowsEnum && miL3NameOf != null)
                    {
                        foreach (var r in rowsEnum)
                        {
                            if (r == null) continue;
                            var rt = r.GetType();
                            var nameTmp = AccessTools.Field(rt, "name")?.GetValue(r) as TMP_Text;
                            var idObj = AccessTools.Field(rt, "id")?.GetValue(r);
                            var fiLastEff = AccessTools.Field(rt, "lastEff");
                            if (nameTmp != null && idObj is int rid && rid > 0)
                            {
                                string nm = miL3NameOf.Invoke(null, new object[] { rid }) as string;
                                if (!string.IsNullOrEmpty(nm)) nameTmp.text = nm;
                            }
                            fiLastEff?.SetValue(r, null);
                        }
                    }
                }

                // 3. RogueLayerThreeEnemy buff tooltip (skip uninitialized/prefab instances whose battle/buffUnitList is null)
                var fiL3Battle = AccessTools.Field(typeof(RogueLayerThreeEnemy), "battle");
                var miRefreshBuff = AccessTools.Method(typeof(RogueLayerThreeEnemy), "RefreshBuffText");
                if (fiL3Battle != null && miRefreshBuff != null)
                {
                    foreach (var l3 in Resources.FindObjectsOfTypeAll<RogueLayerThreeEnemy>())
                    {
                        if (l3 == null || l3.gameObject == null || !l3.gameObject.scene.IsValid()) continue;
                        if (fiL3Battle.GetValue(l3) is BattleHandle bh && bh != null && bh.buffUnitList != null)
                            miRefreshBuff.Invoke(l3, null);
                    }
                }

                // 4. RogueMilestonePage / Row / Tab (451..454)
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (gdm != null)
                {
                    foreach (var mp in Resources.FindObjectsOfTypeAll<RogueMilestonePage>())
                    {
                        if (mp == null) continue;
                        if (mp.title != null) mp.title.text = gdm.GetReferenceText(451);
                        if (mp.subtitle != null) mp.subtitle.text = gdm.GetReferenceText(452);
                        mp.RefreshRows();
                    }
                    foreach (var mr in Resources.FindObjectsOfTypeAll<RogueMilestoneRow>())
                    {
                        if (mr == null) continue;
                        if (mr.claimText != null) mr.claimText.text = gdm.GetReferenceText(453);
                        if (mr.claimedText != null) mr.claimedText.text = gdm.GetReferenceText(454);
                        mr.Refresh();
                    }
                    foreach (var mt in Resources.FindObjectsOfTypeAll<RogueMilestoneTab>())
                    {
                        if (mt == null || mt.label == null) continue;
                        string s = gdm.GetReferenceText(451);
                        if (!string.IsNullOrEmpty(s))
                        {
                            mt.label.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                            var rt = mt.transform as RectTransform;
                            var fiSize = AccessTools.Field(typeof(RogueMilestoneTab), "labelSize");
                            Vector2 ls = fiSize != null ? (Vector2)fiSize.GetValue(mt) : mt.label.rectTransform.sizeDelta;
                            if (rt != null) mt.label.rectTransform.sizeDelta = new Vector2(rt.rect.height - 2f, ls.x);
                            mt.label.text = s;
                        }
                    }

                    // 5. BagBoxBehaviours.Atip (RT#350)
                    foreach (var bb in Resources.FindObjectsOfTypeAll<BagBoxBehaviours>())
                        if (bb != null && bb.Atip != null) bb.Atip.text = gdm.GetReferenceText(350);
                }

                // 6. BagSkin Heal header
                var fiHs = AccessTools.Field(typeof(BagSkin), "hs");
                foreach (var bs in Resources.FindObjectsOfTypeAll<BagSkin>())
                {
                    if (bs == null) continue;
                    var hs = fiHs?.GetValue(bs);
                    if (hs != null)
                    {
                        var hdr = AccessTools.Field(hs.GetType(), "header")?.GetValue(hs) as TMP_Text;
                        if (hdr != null && gdm != null) hdr.text = gdm.GetReferenceText(1345);
                    }
                }

                // 7. RogueDiceCheckTip cache invalidation
                var fiBuiltEvent = AccessTools.Field(typeof(RogueDiceCheckTip), "builtEvent");
                foreach (var dct in Resources.FindObjectsOfTypeAll<RogueDiceCheckTip>())
                    if (dct != null) fiBuiltEvent?.SetValue(dct, -1);

                // 8. RogueStatusHud pocket drawer widths reset
                var hud = RogueStatusHud.I;
                if (hud != null)
                {
                    ResetHudPocketWidth(hud, "teamPocket");
                    ResetHudPocketWidth(hud, "deckPocket");
                }
            }
            catch (Exception ex) { WarnOnce("RefreshAllRogueUi", ex.InnerException ?? ex); }
        }

        private static readonly Type TypeHudPocket = typeof(RogueStatusHud).GetNestedType("Pocket", BindingFlags.NonPublic);
        private static readonly FieldInfo FiHudPocketDrawerW = TypeHudPocket != null ? AccessTools.Field(TypeHudPocket, "drawerW") : null;
        private static readonly FieldInfo FiHudPocketClip = TypeHudPocket != null ? AccessTools.Field(TypeHudPocket, "clip") : null;

        internal static void ResetHudPocketWidth(RogueStatusHud hud, string fieldName)
        {
            if (hud == null || FiHudPocketDrawerW == null) return;
            var p = AccessTools.Field(typeof(RogueStatusHud), fieldName)?.GetValue(hud);
            if (p != null) FiHudPocketDrawerW.SetValue(p, -1);
        }

        // --- 1. BagBookUpgradePage (internal): widen "Sahip O…" countHeading + deferred currency icon reposition ---

        private static readonly Type TypeUpgradePage = AccessTools.TypeByName("Flan_BN.UI.BagBookUpgradePage");
        private static readonly FieldInfo FiUpCountHeading = TypeUpgradePage != null ? AccessTools.Field(TypeUpgradePage, "countHeading") : null;
        private static readonly FieldInfo FiUpBalance = TypeUpgradePage != null ? AccessTools.Field(TypeUpgradePage, "balance") : null;
        private static readonly FieldInfo FiUpCurrency = TypeUpgradePage != null ? AccessTools.Field(TypeUpgradePage, "currency") : null;

        [HarmonyPatch]
        public static class BagBookUpgradePage_BuildFrame_Patch
        {
            public static MethodBase TargetMethod() => TypeUpgradePage != null ? AccessTools.Method(TypeUpgradePage, "BuildFrame") : null;

            public static void Postfix(MonoBehaviour __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    if (FiUpCountHeading?.GetValue(__instance) is TMP_Text ch && ch != null)
                    {
                        var rt = ch.rectTransform;
                        // Original: x=232, w=38 (right edge 270). listHeading ends at 165 -> expand leftward to x=172, w=98!
                        rt.anchoredPosition = new Vector2(172f, rt.anchoredPosition.y);
                        rt.sizeDelta = new Vector2(98f, rt.sizeDelta.y);
                        ch.enableAutoSizing = true;
                        ch.fontSizeMin = 6f;
                        ch.fontSizeMax = 9f;
                        ch.enableWordWrapping = false;
                        ch.overflowMode = TextOverflowModes.Ellipsis;
                    }
                }
                catch (Exception ex) { WarnOnce("BagBookUpgradePage.BuildFrame", ex); }
            }
        }

        [HarmonyPatch]
        public static class BagBookUpgradePage_Refresh_Patch
        {
            public static MethodBase TargetMethod() => TypeUpgradePage != null ? AccessTools.Method(TypeUpgradePage, "Refresh", new[] { typeof(bool) }) : null;

            public static void Postfix(MonoBehaviour __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    var fixer = __instance.GetComponent<UpgradeCurrencyFixer>() ?? __instance.gameObject.AddComponent<UpgradeCurrencyFixer>();
                    fixer.MarkDirty(__instance);
                }
                catch (Exception ex) { WarnOnce("BagBookUpgradePage.Refresh", ex); }
            }
        }

        private sealed class UpgradeCurrencyFixer : MonoBehaviour
        {
            private MonoBehaviour _page;
            private bool _dirty;
            private int _frames;

            public void MarkDirty(MonoBehaviour page)
            {
                _page = page;
                _dirty = true;
                _frames = 0;
            }

            private void OnEnable()
            {
                if (_page != null) { _dirty = true; _frames = 0; }
            }

            private void LateUpdate()
            {
                if (!_dirty || _page == null) return;
                if (!_page.gameObject.activeInHierarchy) return;
                _frames++;
                try
                {
                    var bal = FiUpBalance?.GetValue(_page) as TMP_Text;
                    var cur = FiUpCurrency?.GetValue(_page) as Image;
                    if (bal != null && cur != null)
                    {
                        bal.ForceMeshUpdate(true);
                        float pw = bal.preferredWidth;
                        if (pw > 0.1f || _frames >= 3)
                        {
                            float x = 582f - Mathf.Min(pw, 81f) - 18f;
                            cur.rectTransform.anchoredPosition = new Vector2(x, -42f);
                            _dirty = false;
                        }
                    }
                    else
                    {
                        _dirty = false;
                    }
                }
                catch (Exception ex)
                {
                    _dirty = false;
                    WarnOnce("UpgradeCurrencyFixer", ex);
                }
            }
        }

        // --- 2. RogueStatusHud: expand fixed 220px RectMask2D clip to fit full TR drawer + auto-size rowName/rowHp ---

        [HarmonyPatch(typeof(RogueStatusHud), "UpdatePocket")]
        public static class RogueStatusHud_UpdatePocket_Patch
        {
            public static void Postfix(object p)
            {
                if (p == null || !IsTr() || FiHudPocketClip == null || FiHudPocketDrawerW == null) return;
                try
                {
                    var clip = FiHudPocketClip.GetValue(p) as RectTransform;
                    int dw = (int)FiHudPocketDrawerW.GetValue(p);
                    if (clip != null && dw > 0)
                    {
                        float needW = Mathf.Max(220f, dw + 6f);
                        if (Mathf.Abs(clip.sizeDelta.x - needW) > 0.5f)
                            clip.sizeDelta = new Vector2(needW, clip.sizeDelta.y);
                    }
                }
                catch (Exception ex) { WarnOnce("RogueStatusHud.UpdatePocket", ex); }
            }
        }

        private static readonly FieldInfo FiHudRowName = AccessTools.Field(typeof(RogueStatusHud), "rowName");
        private static readonly FieldInfo FiHudRowHp = AccessTools.Field(typeof(RogueStatusHud), "rowHp");
        private static readonly Dictionary<int, (string Text, float Size)> HudHpSizeCache = new Dictionary<int, (string, float)>();

        [HarmonyPatch(typeof(RogueStatusHud), "DrawTeam")]
        public static class RogueStatusHud_DrawTeam_Patch
        {
            public static void Postfix(RogueStatusHud __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    if (FiHudRowName?.GetValue(__instance) is TMP_Text[] names)
                    {
                        foreach (var t in names)
                        {
                            if (t == null) continue;
                            t.fontSizeMin = 7f;
                            t.fontSizeMax = 12f;
                            t.enableAutoSizing = true;
                        }
                    }
                    if (FiHudRowHp?.GetValue(__instance) is TMP_Text[] hps)
                    {
                        foreach (var t in hps)
                        {
                            if (t == null) continue;
                            // Keep vanilla width 60 so right edge stays pinned at x=126 (left edge=66 via TextAt).
                            // Shrinking sizeDelta shifts TopRight text LEFT into the red HP bar (x=70..94)!
                            if (Mathf.Abs(t.rectTransform.sizeDelta.x - 60f) > 0.5f)
                                t.rectTransform.sizeDelta = new Vector2(60f, 14f);
                            t.enableWordWrapping = false;
                            t.enableAutoSizing = false;
                            t.overflowMode = TextOverflowModes.Overflow;
                            if (t.gameObject.activeInHierarchy && !string.IsNullOrEmpty(t.text))
                            {
                                int iid = t.GetInstanceID();
                                if (HudHpSizeCache.TryGetValue(iid, out var cached) && cached.Text == t.text)
                                {
                                    if (Mathf.Abs(t.fontSize - cached.Size) > 0.05f) t.fontSize = cached.Size;
                                    continue;
                                }
                                // Reserve x=97..126 (29px) so HP text never touches the bar ending at x=94.
                                float sz = 12f;
                                t.fontSize = sz;
                                while (sz > 7f && t.GetPreferredValues(t.text, 999f, 16f).x > 29f)
                                {
                                    sz -= 0.5f;
                                    t.fontSize = sz;
                                }
                                HudHpSizeCache[iid] = (t.text, sz);
                            }
                        }
                    }
                }
                catch (Exception ex) { WarnOnce("RogueStatusHud.DrawTeam", ex); }
            }
        }

        // --- 3. RogueBloodLetter: fit task rows, reward labels, claim hint/lines & live refresh ---

        private static readonly FieldInfo FiBlTaskTxt = AccessTools.Field(typeof(RogueBloodLetter), "taskTxt");
        private static readonly FieldInfo FiBlStrikes = AccessTools.Field(typeof(RogueBloodLetter), "strikes");
        private static readonly FieldInfo FiBlRewardLbl = AccessTools.Field(typeof(RogueBloodLetter), "rewardLbl");
        private static readonly FieldInfo FiBlClaimRt = AccessTools.Field(typeof(RogueBloodLetter), "claimRt");
        private static readonly FieldInfo FiBlClaimLine1 = AccessTools.Field(typeof(RogueBloodLetter), "claimLine1");
        private static readonly FieldInfo FiBlClaimLine2 = AccessTools.Field(typeof(RogueBloodLetter), "claimLine2");
        private static readonly FieldInfo FiBlClaimHome1 = AccessTools.Field(typeof(RogueBloodLetter), "claimHome1");
        private static readonly FieldInfo FiBlClaimHome2 = AccessTools.Field(typeof(RogueBloodLetter), "claimHome2");
        private static readonly FieldInfo FiBlContentRt = AccessTools.Field(typeof(RogueBloodLetter), "contentRt");

        private static void FitCenterTmp(TMP_Text t, float cx, float w, float minSz, float maxSz)
        {
            if (t == null) return;
            var rt = t.rectTransform;
            rt.sizeDelta = new Vector2(w, rt.sizeDelta.y);
            rt.anchoredPosition = new Vector2(Mathf.Round(cx - w * 0.5f), rt.anchoredPosition.y);
            t.enableWordWrapping = false;
            t.enableAutoSizing = true;
            t.fontSizeMin = minSz;
            t.fontSizeMax = maxSz;
            t.overflowMode = TextOverflowModes.Overflow;
        }

        private static void PolishBloodLetter(RogueBloodLetter bl)
        {
            if (bl == null) return;
            int[] cols = { 66, 158, 250 };

            if (FiBlContentRt?.GetValue(bl) is RectTransform crt && crt != null)
            {
                var allT = crt.GetComponentsInChildren<TextMeshProUGUI>(true);
                foreach (var t in allT)
                {
                    if (t == null || t.transform.parent != crt) continue;
                    float y = -t.rectTransform.anchoredPosition.y;
                    if (y < 25f) FitCenterTmp(t, 158f, 240f, 12f, 24f); // Title
                    else if (y > 150f && y < 175f) FitCenterTmp(t, 158f, 140f, 8f, 12f); // Gift header
                }
            }

            if (FiBlTaskTxt?.GetValue(bl) is TextMeshProUGUI[] tasks)
            {
                var strikes = FiBlStrikes?.GetValue(bl) as Image[];
                for (int i = 0; i < tasks.Length; i++)
                {
                    var t = tasks[i];
                    if (t == null) continue;
                    t.rectTransform.sizeDelta = new Vector2(272f, 18f);
                    t.enableWordWrapping = false;
                    t.enableAutoSizing = true;
                    t.fontSizeMin = 6f;
                    t.fontSizeMax = 12f;
                    t.overflowMode = TextOverflowModes.Overflow;
                    if (strikes != null && i < strikes.Length && strikes[i] != null)
                    {
                        float maxW = 272f;
                        strikes[i].rectTransform.sizeDelta = new Vector2(Mathf.Min(strikes[i].rectTransform.sizeDelta.x, maxW + 4f), strikes[i].rectTransform.sizeDelta.y);
                    }
                }
            }

            if (FiBlRewardLbl?.GetValue(bl) is RectTransform[] lbls)
            {
                for (int k = 0; k < lbls.Length && k < 3; k++)
                {
                    if (lbls[k] == null) continue;
                    foreach (var t in lbls[k].GetComponentsInChildren<TextMeshProUGUI>(true))
                        FitCenterTmp(t, cols[k], 88f, 6.5f, 12f);
                }
            }

            if (FiBlClaimRt?.GetValue(bl) is RectTransform claimRt && claimRt != null)
            {
                foreach (var t in claimRt.GetComponentsInChildren<TextMeshProUGUI>(true))
                    FitCenterTmp(t, 158f, 260f, 8f, 12f);
            }

            if (FiBlClaimLine1?.GetValue(bl) is TextMeshProUGUI c1 && c1 != null)
            {
                // Width 292 keeps 286.7px reward line at crisp 12px centered at x=158 (~14.6px L/R margin).
                // Sync cached claimHome1 so Emerge() / ApplyState() do not snap back to vanilla x=28!
                FitCenterTmp(c1, 158f, 292f, 6.5f, 12f);
                FiBlClaimHome1?.SetValue(bl, c1.rectTransform.anchoredPosition);
            }
            if (FiBlClaimLine2?.GetValue(bl) is TextMeshProUGUI c2 && c2 != null)
            {
                // Sync cached claimHome2 so "Açıldı" stays centered at x=158 instead of vanilla x=98 (+50px shift)!
                FitCenterTmp(c2, 158f, 220f, 8f, 12f);
                FiBlClaimHome2?.SetValue(bl, c2.rectTransform.anchoredPosition);
            }
        }

        private static void RefreshBloodLetterUi(RogueBloodLetter bl)
        {
            if (bl == null) return;
            var taskTexts = AccessTools.Field(typeof(RogueBloodLetter), "TaskTexts")?.GetValue(null) as string[];
            if (FiBlTaskTxt?.GetValue(bl) is TextMeshProUGUI[] tasks && taskTexts != null)
            {
                for (int i = 0; i < tasks.Length && i < taskTexts.Length; i++)
                    if (tasks[i] != null && !string.IsNullOrEmpty(taskTexts[i]))
                        tasks[i].text = taskTexts[i];
            }
            var rNames = AccessTools.Field(typeof(RogueBloodLetter), "RewardNames")?.GetValue(null) as string[];
            var rTags = AccessTools.Field(typeof(RogueBloodLetter), "RewardTags")?.GetValue(null) as string[];
            if (FiBlRewardLbl?.GetValue(bl) is RectTransform[] lbls && rNames != null && rTags != null)
            {
                for (int k = 0; k < lbls.Length && k < 3; k++)
                {
                    if (lbls[k] == null) continue;
                    var ts = lbls[k].GetComponentsInChildren<TextMeshProUGUI>(true);
                    if (ts.Length > 0 && !string.IsNullOrEmpty(rNames[k])) ts[0].text = rNames[k];
                    if (ts.Length > 1 && !string.IsNullOrEmpty(rTags[k])) ts[1].text = rTags[k];
                }
            }
            string cl = AccessTools.Field(typeof(RogueBloodLetter), "ClaimText")?.GetValue(null) as string;
            if (FiBlClaimRt?.GetValue(bl) is RectTransform crt && crt != null && !string.IsNullOrEmpty(cl))
                foreach (var t in crt.GetComponentsInChildren<TextMeshProUGUI>(true)) t.text = cl;
            string l1 = AccessTools.Field(typeof(RogueBloodLetter), "ClaimedLine1")?.GetValue(null) as string;
            string l2 = AccessTools.Field(typeof(RogueBloodLetter), "ClaimedLine2")?.GetValue(null) as string;
            if (FiBlClaimLine1?.GetValue(bl) is TextMeshProUGUI c1 && c1 != null && !string.IsNullOrEmpty(l1)) c1.text = l1;
            if (FiBlClaimLine2?.GetValue(bl) is TextMeshProUGUI c2 && c2 != null && !string.IsNullOrEmpty(l2)) c2.text = l2;
            string title = AccessTools.Field(typeof(RogueBloodLetter), "TitleText")?.GetValue(null) as string;
            string gift = AccessTools.Field(typeof(RogueBloodLetter), "GiftText")?.GetValue(null) as string;
            if (FiBlContentRt?.GetValue(bl) is RectTransform ct && ct != null)
            {
                foreach (var t in ct.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    if (t.transform.parent != ct) continue;
                    float y = -t.rectTransform.anchoredPosition.y;
                    if (y < 25f && !string.IsNullOrEmpty(title)) t.text = title;
                    else if (y > 150f && y < 175f && !string.IsNullOrEmpty(gift)) t.text = gift;
                }
            }
            PolishBloodLetter(bl);
        }

        [HarmonyPatch(typeof(RogueBloodLetter), "BuildPaper")]
        public static class RogueBloodLetter_BuildPaper_Patch
        {
            public static void Postfix(RogueBloodLetter __instance)
            {
                if (!IsTr()) return;
                try { PolishBloodLetter(__instance); }
                catch (Exception ex) { WarnOnce("RogueBloodLetter.BuildPaper", ex); }
            }
        }

        [HarmonyPatch(typeof(RogueBloodLetter), "RefreshLocalizedText")]
        public static class RogueBloodLetter_RefreshLocalizedText_Patch
        {
            public static void Postfix()
            {
                if (!IsTr()) return;
                try
                {
                    foreach (var bl in Resources.FindObjectsOfTypeAll<RogueBloodLetter>())
                        if (bl != null) RefreshBloodLetterUi(bl);
                }
                catch (Exception ex) { WarnOnce("RogueBloodLetter.RefreshLocalizedText", ex); }
            }
        }

        // --- 4. BattleFlowFx: BuildRibbon, MakeRelicSlip, MakeBill, LabelTag ---

        private static readonly FieldInfo FiBfxVRib = AccessTools.Field(typeof(BattleFlowFx), "vRib");

        [HarmonyPatch(typeof(BattleFlowFx), "BuildRibbon")]
        public static class BattleFlowFx_BuildRibbon_Patch
        {
            public static void Postfix(BattleFlowFx __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    var rib = FiBfxVRib?.GetValue(__instance);
                    var rt = rib != null ? AccessTools.Field(rib.GetType(), "rt")?.GetValue(rib) as RectTransform : null;
                    if (rt == null) return;
                    var mainT = rt.Find("Text")?.GetComponent<TMP_Text>();
                    var shT = rt.Find("Sh")?.GetComponent<TMP_Text>();
                    if (mainT == null) return;
                    // Txt(..., scale: 2f) keeps fontSize=12 and sets localScale=(2,2,1),
                    // while TPos uses BattleUiSkin.TextDY * localScale.y (TextDY = -4 -> y = +4 at scale 2).
                    // White ribbon spans x=16..188 (h=31); ZAFER seal left edge is at x=170 -> exact visual center = 95.
                    float oldScale = Mathf.Max(0.1f, mainT.rectTransform.localScale.x);
                    float unscaledW = Mathf.Max(mainT.rectTransform.sizeDelta.x - 2f, mainT.GetPreferredValues(mainT.text, 999f, 64f).x);
                    const float maxScaledW = 144f;
                    float newScale = unscaledW * oldScale > maxScaledW
                        ? Mathf.Clamp(Mathf.Floor((maxScaledW / unscaledW) * 20f) / 20f, 1.0f, oldScale)
                        : oldScale;
                    float scaledW = unscaledW * newScale;
                    float x = Mathf.Round(95f - scaledW * 0.5f);
                    float vTop = 16f - 6f * newScale;
                    float y = -Mathf.Round(vTop + BattleUiSkin.TextDY * newScale);

                    mainT.rectTransform.localScale = new Vector3(newScale, newScale, 1f);
                    mainT.rectTransform.sizeDelta = new Vector2(unscaledW + 2f, 14f);
                    mainT.rectTransform.anchoredPosition = new Vector2(x, y);
                    if (shT != null)
                    {
                        shT.rectTransform.localScale = new Vector3(newScale, newScale, 1f);
                        shT.rectTransform.sizeDelta = new Vector2(unscaledW + 2f, 14f);
                        shT.rectTransform.anchoredPosition = new Vector2(x + 1f, y - 1f);
                    }
                }
                catch (Exception ex) { WarnOnce("BattleFlowFx.BuildRibbon", ex); }
            }
        }

        private static readonly MethodInfo MiBfxItemObj = AccessTools.Method(typeof(BattleFlowFx), "ItemObj", new[] { typeof(int), typeof(int) });
        private static readonly MethodInfo MiBfxFStr = AccessTools.Method(typeof(BattleFlowFx), "FStr", new[] { typeof(object), typeof(string) });
        private static readonly MethodInfo MiBfxPlain = AccessTools.Method(typeof(BattleFlowFx), "Plain", new[] { typeof(string) });

        private static void ReplaceTruncatedRelicDesc(RectTransform body, int id, float x, float y, float w, float h, TextAlignmentOptions align, float lineSpacing, bool checkRightSeal = false)
        {
            if (body == null || MiBfxItemObj == null || MiBfxFStr == null || MiBfxPlain == null) return;
            var descs = new List<TMP_Text>();
            for (int i = 0; i < body.childCount; i++)
            {
                var ch = body.GetChild(i);
                if (ch != null && ch.name == "Desc")
                {
                    var dt = ch.GetComponent<TMP_Text>();
                    if (dt != null) descs.Add(dt);
                }
            }
            if (descs.Count == 0) return;
            string last = descs[descs.Count - 1].text ?? "";
            bool truncated = last.EndsWith("…", StringComparison.Ordinal);
            // On MakeRelicSlip, AL! seal covers x>=158 on line 3 (y>=52); text starts at x=42 -> max safe width 114px.
            bool hitsSeal = checkRightSeal && descs.Count >= 3 && (descs[descs.Count - 1].rectTransform.sizeDelta.x - 2f) > 113f;
            if (!truncated && !hitsSeal) return;

            var itemObj = MiBfxItemObj.Invoke(null, new object[] { 2, id });
            if (itemObj == null) return;
            string rawDesc = MiBfxFStr.Invoke(null, new object[] { itemObj, "itemDescription" }) as string;
            string fullDesc = (MiBfxPlain.Invoke(null, new object[] { rawDesc ?? "" }) as string ?? "").Trim();
            if (string.IsNullOrEmpty(fullDesc)) return;

            var proto = descs[0];
            foreach (var dt in descs) dt.gameObject.SetActive(false);

            var go = new GameObject("FullDesc", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.layer = body.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(body, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.font = proto.font;
            tmp.fontSharedMaterial = proto.fontSharedMaterial;
            tmp.color = proto.color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.enableWordWrapping = true;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 6.0f;
            tmp.fontSizeMax = 11.5f;
            tmp.lineSpacing = lineSpacing;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.text = fullDesc;
        }

        [HarmonyPatch(typeof(BattleFlowFx), "MakeRelicSlip")]
        public static class BattleFlowFx_MakeRelicSlip_Patch
        {
            public static void Postfix(int id, object __result)
            {
                if (__result == null || !IsTr()) return;
                try
                {
                    var body = AccessTools.Field(__result.GetType(), "body")?.GetValue(__result) as RectTransform;
                    if (body == null) return;
                    var nameT = body.Find("Name")?.GetComponent<TMP_Text>();
                    var tagRt = body.Find("Tag") as RectTransform;
                    if (nameT != null)
                    {
                        float tagLeft = tagRt != null ? tagRt.anchoredPosition.x : 180f;
                        float maxW = Mathf.Max(42f, tagLeft - 42f - 4f);
                        nameT.rectTransform.sizeDelta = new Vector2(maxW, 14f);
                        nameT.enableWordWrapping = false;
                        nameT.enableAutoSizing = true;
                        nameT.fontSizeMin = 7f;
                        nameT.fontSizeMax = nameT.fontSize > 0f ? nameT.fontSize : 12f;
                        nameT.overflowMode = TextOverflowModes.Ellipsis;
                    }
                    ReplaceTruncatedRelicDesc(body, id, 42f, 22f, 114f, 42f, TextAlignmentOptions.TopLeft, -14f, checkRightSeal: true);
                }
                catch (Exception ex) { WarnOnce("BattleFlowFx.MakeRelicSlip", ex); }
            }
        }

        [HarmonyPatch(typeof(BattleFlowFx), "MakeRelicCard")]
        public static class BattleFlowFx_MakeRelicCard_Patch
        {
            public static void Postfix(int id, object __result)
            {
                if (__result == null || !IsTr()) return;
                try
                {
                    var body = AccessTools.Field(__result.GetType(), "body")?.GetValue(__result) as RectTransform;
                    if (body == null) return;
                    ReplaceTruncatedRelicDesc(body, id, 7f, 58f, 74f, 48f, TextAlignmentOptions.Top, -14f);
                }
                catch (Exception ex) { WarnOnce("BattleFlowFx.MakeRelicCard", ex); }
            }
        }

        [HarmonyPatch(typeof(BattleFlowFx), "MakeBill")]
        public static class BattleFlowFx_MakeBill_Patch
        {
            public static void Postfix(object __result)
            {
                if (__result == null || !IsTr()) return;
                try
                {
                    var rt = AccessTools.Field(__result.GetType(), "rt")?.GetValue(__result) as RectTransform;
                    if (rt == null) return;
                    var titleT = rt.Find("Title")?.GetComponent<TMP_Text>();
                    var rightT = rt.Find("Right")?.GetComponent<TMP_Text>();
                    if (titleT == null || rightT == null) return;
                    float tw = titleT.GetPreferredValues(titleT.text, 999f, 20f).x;
                    float rw = rightT.GetPreferredValues(rightT.text, 999f, 20f).x;
                    const float avail = 200f; // x=10..214 minus 4px gap
                    if (tw + rw + 6f > avail)
                    {
                        float sz = Mathf.Max(7.5f, Mathf.Floor(12f * ((avail - 6f) / (tw + rw)) * 2f) * 0.5f);
                        titleT.fontSize = sz;
                        rightT.fontSize = sz;
                        rw = rightT.GetPreferredValues(rightT.text, 999f, 20f).x;
                        rightT.rectTransform.anchoredPosition = new Vector2(214f - rw, rightT.rectTransform.anchoredPosition.y);
                    }
                }
                catch (Exception ex) { WarnOnce("BattleFlowFx.MakeBill", ex); }
            }
        }

        [HarmonyPatch(typeof(BattleFlowFx), "LabelTag")]
        public static class BattleFlowFx_LabelTag_Patch
        {
            public static void Postfix(Image __result)
            {
                if (__result == null || !IsTr()) return;
                try
                {
                    var t = __result.transform.Find("T")?.GetComponent<TMP_Text>();
                    if (t == null) return;
                    // Do not truncate full-width multi-kind row headers in non-rogue shops ("A · B · C").
                    if (!string.IsNullOrEmpty(t.text) && t.text.IndexOf(" · ", StringComparison.Ordinal) >= 0) return;
                    const float maxTagW = 82f; // shop column pitch = 86px
                    float curW = __result.rectTransform.sizeDelta.x;
                    if (curW > maxTagW)
                    {
                        float maxTextW = maxTagW - 14f;
                        t.rectTransform.sizeDelta = new Vector2(maxTextW, 13f);
                        t.enableWordWrapping = false;
                        t.enableAutoSizing = true;
                        t.fontSizeMin = 6.5f;
                        t.fontSizeMax = t.fontSize > 0f ? t.fontSize : 12f;
                        t.overflowMode = TextOverflowModes.Ellipsis;
                        __result.rectTransform.sizeDelta = new Vector2(maxTagW, __result.rectTransform.sizeDelta.y);
                    }
                }
                catch (Exception ex) { WarnOnce("BattleFlowFx.LabelTag", ex); }
            }
        }

        // --- 5. RogueSupMechFx: Aya ShieldTag dynamic crisp pixel box + BigNewsHint fit ---

        private static readonly FieldInfo FiSupTexts = AccessTools.Field(typeof(RogueSupMechFx), "texts");
        private static readonly FieldInfo FiSupRaws = AccessTools.Field(typeof(RogueSupMechFx), "raws");

        private static Texture2D BuildShieldTagTex(int w)
        {
            if (ShieldTagCache.TryGetValue(w, out var cached) && cached != null) return cached;
            const int h = 13;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            Color32 ink = new Color32(24, 26, 40, 255);
            Color32 paper = new Color32(240, 230, 214, 255);
            Color32 paperSh = new Color32(200, 188, 166, 255);
            Color32 grey = new Color32(120, 120, 130, 255);
            Color32 purL = new Color32(190, 150, 230, 255);

            void R(int x0, int y0, int x1, int y1, Color32 c)
            {
                for (int y = y0; y <= y1; y++)
                {
                    int ty = h - 1 - y;
                    if (ty < 0 || ty >= h) continue;
                    for (int x = x0; x <= x1; x++)
                        if (x >= 0 && x < w) px[ty * w + x] = c;
                }
            }
            void P(int x, int y, Color32 c) { R(x, y, x, y, c); }

            R(0, 0, w - 1, 12, ink);
            R(1, 1, w - 2, 11, paper);
            R(1, 11, w - 2, 11, paperSh);
            // Camera icon matching ShieldTag()
            R(3, 4, 11, 9, ink);
            R(4, 5, 10, 8, grey);
            R(8, 3, 10, 4, ink);
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    if (dx * dx + dy * dy <= 4) P(6 + dx, 6 + dy, ink);
            P(6, 6, purL);

            tex.SetPixels32(px);
            tex.Apply(false, true);
            ShieldTagCache[w] = tex;
            return tex;
        }

        [HarmonyPatch(typeof(RogueSupMechFx), "TickAya")]
        public static class RogueSupMechFx_TickAya_Patch
        {
            public static void Postfix(RogueSupMechFx __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    var texts = FiSupTexts?.GetValue(__instance) as Dictionary<string, TextMeshProUGUI>;
                    var raws = FiSupRaws?.GetValue(__instance) as Dictionary<string, RawImage>;
                    if (texts == null || raws == null) return;
                    if (!texts.TryGetValue("SupShieldTxt", out var txt) || txt == null || !txt.gameObject.activeSelf) return;
                    if (!raws.TryGetValue("SupShieldTag", out var tag) || tag == null || !tag.gameObject.activeSelf) return;

                    float tw = Mathf.Ceil(txt.GetPreferredValues(txt.text, 999f, 16f).x);
                    int wantW = Mathf.Max(64, (int)tw + 18);
                    if (wantW > 64)
                    {
                        float oldRight = tag.rectTransform.anchoredPosition.x + tag.rectTransform.sizeDelta.x * (1f - tag.rectTransform.pivot.x);
                        tag.texture = BuildShieldTagTex(wantW);
                        tag.rectTransform.sizeDelta = new Vector2(wantW, 13f);
                        float newLeft = oldRight - wantW;
                        tag.rectTransform.anchoredPosition = new Vector2(newLeft + wantW * tag.rectTransform.pivot.x, tag.rectTransform.anchoredPosition.y);
                        txt.rectTransform.sizeDelta = new Vector2(tw + 2f, txt.rectTransform.sizeDelta.y);
                        txt.rectTransform.anchoredPosition = new Vector2(newLeft + 14f, txt.rectTransform.anchoredPosition.y);
                    }
                }
                catch (Exception ex) { WarnOnce("RogueSupMechFx.TickAya", ex); }
            }
        }

        [HarmonyPatch(typeof(RogueSupMechFx), "TickBigNews")]
        public static class RogueSupMechFx_TickBigNews_Patch
        {
            public static void Postfix(RogueSupMechFx __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    var texts = FiSupTexts?.GetValue(__instance) as Dictionary<string, TextMeshProUGUI>;
                    var raws = FiSupRaws?.GetValue(__instance) as Dictionary<string, RawImage>;
                    if (texts == null || !texts.TryGetValue("SupNBHint", out var hint) || hint == null || !hint.gameObject.activeSelf) return;
                    float paperRight = 630f;
                    if (raws != null && raws.TryGetValue("SupNBPaper", out var paper) && paper != null)
                        paperRight = paper.rectTransform.anchoredPosition.x + paper.rectTransform.sizeDelta.x * (1f - paper.rectTransform.pivot.x) - 10f;
                    float tw = hint.GetPreferredValues(hint.text, 999f, 16f).x;
                    float curX = hint.rectTransform.anchoredPosition.x;
                    if (curX + tw > paperRight)
                    {
                        float newX = Mathf.Max(20f, paperRight - Mathf.Min(tw, 130f));
                        hint.rectTransform.anchoredPosition = new Vector2(newX, hint.rectTransform.anchoredPosition.y);
                        hint.rectTransform.sizeDelta = new Vector2(Mathf.Min(130f, paperRight - newX), 14f);
                        hint.enableAutoSizing = true;
                        hint.fontSizeMin = 7f;
                        hint.fontSizeMax = 12f;
                        hint.enableWordWrapping = false;
                    }
                }
                catch (Exception ex) { WarnOnce("RogueSupMechFx.TickBigNews", ex); }
            }
        }

        // --- 6. RogueLayerOneEnemy: eliminate hardcoded CJK "……？" and fullwidth "？" ---

        [HarmonyPatch(typeof(RogueLayerOneEnemy), "ShowEchoMiss")]
        public static class RogueLayerOneEnemy_ShowEchoMiss_Patch
        {
            public static void Postfix(RogueLayerOneEnemy __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    var gdm = Singleton<GameDataManager>.m_Instence;
                    string s = gdm != null ? gdm.GetReferenceText(1262) : null;
                    if (string.IsNullOrEmpty(s)) s = "Akis: …?";
                    if (__instance.CurrentIntent != null) __instance.CurrentIntent.Label = s;
                    if (__instance.enemyUnit != null && __instance.enemyUnit.actionEffectsText != null)
                        __instance.enemyUnit.actionEffectsText.text = s;
                }
                catch (Exception ex) { WarnOnce("RogueLayerOneEnemy.ShowEchoMiss", ex); }
            }
        }

        [HarmonyPatch(typeof(RogueLayerOneEnemy), "RenderIntent")]
        public static class RogueLayerOneEnemy_RenderIntent_Patch
        {
            public static void Postfix(RogueLayerOneEnemy __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    if (__instance.IsNightBlind && __instance.enemyUnit != null && __instance.enemyUnit.attackValueText != null &&
                        __instance.enemyUnit.attackValueText.text == "？")
                    {
                        __instance.enemyUnit.attackValueText.text = "?";
                    }
                }
                catch (Exception ex) { WarnOnce("RogueLayerOneEnemy.RenderIntent", ex); }
            }
        }

        // --- 7. BattleUiSkin: Short() for TR pile tags, LayoutTabs clamp, SkinRogue playbill 128f lift ---

        [HarmonyPatch(typeof(BattleUiSkin), "Short")]
        public static class BattleUiSkin_Short_Patch
        {
            public static bool Prefix(string s, ref string __result)
            {
                if (!IsTr() || string.IsNullOrEmpty(s)) return true;
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (gdm == null) return true;
                if (s == gdm.GetReferenceText(47)) { __result = "Çekme"; return false; }
                if (s == gdm.GetReferenceText(48)) { __result = "Atık"; return false; }
                if (s == gdm.GetReferenceText(49)) { __result = "Yanık"; return false; }
                return true;
            }
        }

        internal static void ResetBattleUiSkinFonts()
        {
            try
            {
                var board = MiBusLayerSignGetter?.Invoke(null, null) as Image;
                if (board != null)
                {
                    var title = board.transform.Find("Title")?.GetComponent<TMP_Text>();
                    var sub = board.transform.Find("Sub")?.GetComponent<TMP_Text>();
                    if (title != null) title.fontSize = 12f;
                    if (sub != null) sub.fontSize = 12f;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(BattleUiSkin), "LayoutTabs")]
        public static class BattleUiSkin_LayoutTabs_Patch
        {
            public static void Prefix(TextMeshProUGUI[] labels, TextMeshProUGUI[] nums)
            {
                if (labels == null || nums == null) return;
                for (int i = 0; i < labels.Length && i < 3; i++)
                    if (labels[i] != null) labels[i].fontSize = 12f;
                for (int i = 0; i < nums.Length && i < 3; i++)
                    if (nums[i] != null) nums[i].fontSize = 12f;
            }

            public static void Postfix(Image[] imgs, TextMeshProUGUI[] labels, TextMeshProUGUI[] nums)
            {
                if (!IsTr() || imgs == null || labels == null || nums == null || imgs.Length < 3) return;
                try
                {
                    float total = 0f;
                    for (int i = 0; i < 3; i++) total += imgs[i].rectTransform.sizeDelta.x + (i < 2 ? 2f : 0f);
                    const float maxRow = 382f;
                    if (total <= maxRow) return;

                    float scale = maxRow / total;
                    float x = -190f;
                    for (int i = 0; i < 3; i++)
                    {
                        float sz = Mathf.Max(7f, Mathf.Floor(12f * scale * 2f) * 0.5f);
                        labels[i].fontSize = sz;
                        nums[i].fontSize = sz;
                        float lw = labels[i].GetPreferredValues(labels[i].text, 999f, 20f).x;
                        float nw = nums[i].GetPreferredValues(nums[i].text, 999f, 20f).x;
                        float w = lw + nw + 16f;
                        imgs[i].rectTransform.sizeDelta = new Vector2(w, imgs[i].rectTransform.sizeDelta.y);
                        imgs[i].rectTransform.anchoredPosition = new Vector2(x, imgs[i].rectTransform.anchoredPosition.y);
                        labels[i].rectTransform.sizeDelta = new Vector2(lw + 2f, 14f);
                        nums[i].rectTransform.sizeDelta = new Vector2(nw + 2f, 14f);
                        nums[i].rectTransform.anchoredPosition = new Vector2(10f + lw, nums[i].rectTransform.anchoredPosition.y);
                        x += w + 2f;
                    }
                }
                catch (Exception ex) { WarnOnce("BattleUiSkin.LayoutTabs", ex); }
            }
        }

        private static readonly MethodInfo MiBusLayerSignGetter = AccessTools.PropertyGetter(typeof(BattleUiSkin), "LayerSign");

        [HarmonyPatch(typeof(BattleUiSkin), "LateUpdate")]
        public static class BattleUiSkin_LateUpdate_Patch
        {
            public static void Postfix()
            {
                if (!IsTr()) return;
                try
                {
                    var board = MiBusLayerSignGetter?.Invoke(null, null) as Image;
                    if (board == null || !board.gameObject.activeInHierarchy) return;
                    var bill = board.transform.parent as RectTransform;
                    var title = board.transform.Find("Title")?.GetComponent<TMP_Text>();
                    var sep = board.transform.Find("Sep") as RectTransform;
                    var sub = board.transform.Find("Sub")?.GetComponent<TMP_Text>();
                    if (bill == null || title == null || sep == null || sub == null) return;
                    if (title.gameObject.activeSelf)
                    {
                        // Keep right edge pinned at 632 (SkinRogue closure resets bill.x from stale billX every frame).
                        float wantX = (632f - (bill.sizeDelta.x - 1f)) - 320f;
                        if (Mathf.Abs(bill.anchoredPosition.x - wantX) > 0.5f)
                            bill.anchoredPosition = new Vector2(wantX, bill.anchoredPosition.y);
                        return;
                    }
                    if (string.IsNullOrEmpty(title.text)) return;

                    // Re-enable layer name & separator hidden by original 128f cap!
                    title.gameObject.SetActive(true);
                    sep.gameObject.SetActive(true);
                    title.fontSize = 12f;
                    sub.fontSize = 12f;
                    float wT = title.GetPreferredValues(title.text, 999f, 20f).x;
                    float wS = sub.GetPreferredValues(sub.text, 999f, 20f).x;
                    const float maxInner = 200f; // billW <= 240f
                    if (wT + wS > maxInner)
                    {
                        float sz = Mathf.Max(8f, Mathf.Floor(12f * (maxInner / (wT + wS)) * 2f) * 0.5f);
                        title.fontSize = sz;
                        sub.fontSize = sz;
                        wT = title.GetPreferredValues(title.text, 999f, 20f).x;
                        wS = sub.GetPreferredValues(sub.text, 999f, 20f).x;
                    }
                    float billW = wT + wS + 40f;
                    float billX = 632f - billW;
                    bill.anchoredPosition = new Vector2(billX - 320f, bill.anchoredPosition.y);
                    bill.sizeDelta = new Vector2(billW + 1f, 32f);
                    board.rectTransform.sizeDelta = new Vector2(billW + 1f, 22f);
                    var str1 = bill.Find("String1") as RectTransform;
                    var nail1 = board.transform.Find("Nail1") as RectTransform;
                    if (str1 != null) str1.anchoredPosition = new Vector2(billW - 9f, 0f);
                    if (nail1 != null) nail1.anchoredPosition = new Vector2(billW - 9f, -1f);
                    title.rectTransform.sizeDelta = new Vector2(wT + 2f, 14f);
                    title.rectTransform.anchoredPosition = new Vector2(19f, title.rectTransform.anchoredPosition.y);
                    float sx = 19f + wT + 6f;
                    sep.anchoredPosition = new Vector2(sx - 3f, -5f);
                    sub.rectTransform.sizeDelta = new Vector2(wS + 2f, 14f);
                    sub.rectTransform.anchoredPosition = new Vector2(sx + 1f, sub.rectTransform.anchoredPosition.y);
                }
                catch (Exception ex) { WarnOnce("BattleUiSkin.LateUpdate", ex); }
            }
        }

        // --- 8. RogueMysMechFx & RogueL3MechFx: searchFallbacks:true + lift 300px cap ---

        private static TMP_FontAsset PickFontWithFallbacks(string s)
        {
            var sf = BattleUiSkin.SmallFont();
            if (sf != null && !string.IsNullOrEmpty(s) && sf.HasCharacters(s, out _, searchFallbacks: true))
                return sf;
            return RogueStageFxKit.Font();
        }

        [HarmonyPatch(typeof(RogueMysMechFx), "FontFor")]
        public static class RogueMysMechFx_FontFor_Patch
        {
            public static bool Prefix(string s, ref TMP_FontAsset __result)
            {
                if (!IsTr()) return true;
                __result = PickFontWithFallbacks(s);
                return false;
            }
        }

        [HarmonyPatch(typeof(RogueL3MechFx), "FontFor")]
        public static class RogueL3MechFx_FontFor_Patch
        {
            public static bool Prefix(string s, ref TMP_FontAsset __result)
            {
                if (!IsTr()) return true;
                __result = PickFontWithFallbacks(s);
                return false;
            }
        }

        private static readonly FieldInfo FiMysStripW = AccessTools.Field(typeof(RogueMysMechFx), "fStripW");
        private static readonly MethodInfo MiMysMeasureW = AccessTools.Method(typeof(RogueMysMechFx), "MeasureW");
        private static readonly MethodInfo MiMysRowName = AccessTools.Method(typeof(RogueMysMechFx), "FistRowName");
        private static readonly MethodInfo MiMysRowEff = AccessTools.Method(typeof(RogueMysMechFx), "FistRowEff");
        private static readonly MethodInfo MiMysRuleW = AccessTools.Method(typeof(RogueMysMechFx), "RuleW");

        [HarmonyPatch(typeof(RogueMysMechFx), "SizeFStrip")]
        public static class RogueMysMechFx_SizeFStrip_Patch
        {
            public static void Postfix(RogueMysMechFx __instance, TMP_FontAsset sf)
            {
                if (__instance == null || !IsTr() || FiMysStripW == null || MiMysMeasureW == null || MiMysRowEff == null) return;
                try
                {
                    int cur = (int)FiMysStripW.GetValue(__instance);
                    if (cur < 300) return;
                    int num = 0;
                    if (!string.IsNullOrEmpty(RogueMysMechFx.FistName))
                        num = Mathf.Max(num, (int)MiMysMeasureW.Invoke(__instance, new object[] { RogueMysMechFx.FistName, sf }));
                    for (int i = 0; i < 3; i++)
                    {
                        if (MiMysRowName != null && MiMysRowName.Invoke(null, new object[] { i }) is string rnm)
                            num = Mathf.Max(num, (int)MiMysMeasureW.Invoke(__instance, new object[] { rnm, sf }));
                        string eff = MiMysRowEff.Invoke(null, new object[] { i, 99 }) as string;
                        num = Mathf.Max(num, (int)MiMysMeasureW.Invoke(__instance, new object[] { eff, sf }));
                    }
                    int ruleW = (MiMysRuleW != null && !string.IsNullOrEmpty(RogueMysMechFx.FistRule))
                        ? (int)MiMysRuleW.Invoke(__instance, new object[] { RogueMysMechFx.FistRule }) : 0;
                    int maxW = Mathf.Max(cur, Mathf.Max(24 + num + 10, ruleW + 14));
                    if (maxW > cur) FiMysStripW.SetValue(__instance, Mathf.Min(maxW, 460));
                }
                catch (Exception ex) { WarnOnce("RogueMysMechFx.SizeFStrip", ex); }
            }
        }

        private static readonly FieldInfo FiL3StripW = AccessTools.Field(typeof(RogueL3MechFx), "stripW");
        private static readonly FieldInfo FiL3Order = AccessTools.Field(typeof(RogueL3MechFx), "Order");
        private static readonly MethodInfo MiL3MeasureW = AccessTools.Method(typeof(RogueL3MechFx), "MeasureW");
        private static readonly MethodInfo MiL3NameOf = AccessTools.Method(typeof(RogueL3MechFx), "NameOf");
        private static readonly MethodInfo MiL3EffText = AccessTools.Method(typeof(RogueL3MechFx), "EffText");

        [HarmonyPatch(typeof(RogueL3MechFx), "SizeStrip")]
        public static class RogueL3MechFx_SizeStrip_Patch
        {
            public static void Postfix(RogueL3MechFx __instance, TMP_FontAsset sf)
            {
                if (__instance == null || !IsTr() || FiL3StripW == null || MiL3MeasureW == null || MiL3NameOf == null) return;
                try
                {
                    int cur = (int)FiL3StripW.GetValue(__instance);
                    if (cur < 300) return;
                    int num = 0;
                    if (FiL3Order?.GetValue(null) is int[] order)
                    {
                        foreach (int id in order)
                        {
                            string nm = MiL3NameOf.Invoke(null, new object[] { id }) as string;
                            num = Mathf.Max(num, (int)MiL3MeasureW.Invoke(__instance, new object[] { nm, sf }));
                            if (MiL3EffText != null)
                            {
                                string eff = MiL3EffText.Invoke(null, new object[] { id, 99, 99 }) as string;
                                num = Mathf.Max(num, (int)MiL3MeasureW.Invoke(__instance, new object[] { eff, sf }));
                                if (id == 182)
                                {
                                    string eff0 = MiL3EffText.Invoke(null, new object[] { 182, 99, 0 }) as string;
                                    num = Mathf.Max(num, (int)MiL3MeasureW.Invoke(__instance, new object[] { eff0, sf }));
                                }
                            }
                        }
                    }
                    int maxW = Mathf.Max(cur, 24 + num + 10);
                    if (maxW > cur) FiL3StripW.SetValue(__instance, Mathf.Min(maxW, 460));
                }
                catch (Exception ex) { WarnOnce("RogueL3MechFx.SizeStrip", ex); }
            }
        }

        // --- 9. RogueDiceTableFx: shrink title + result/tag gap + auto-size flavor line ---

        private static readonly FieldInfo FiDtTitle = AccessTools.Field(typeof(RogueDiceTableFx), "title");
        private static readonly FieldInfo FiDtRows = AccessTools.Field(typeof(RogueDiceTableFx), "rows");
        private static readonly FieldInfo FiDtResultTexts = AccessTools.Field(typeof(RogueDiceTableFx), "resultTexts");
        private static readonly FieldInfo FiDtLine = AccessTools.Field(typeof(RogueDiceTableFx), "line");
        private static readonly FieldInfo FiDtLineRt = AccessTools.Field(typeof(RogueDiceTableFx), "lineRt");

        [HarmonyPatch(typeof(RogueDiceTableFx), "BuildSheet")]
        public static class RogueDiceTableFx_BuildSheet_Patch
        {
            public static void Postfix(RogueDiceTableFx __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    if (FiDtTitle?.GetValue(__instance) is TMP_Text title && title != null)
                    {
                        while (title.fontSize > 8f && title.GetPreferredValues(title.text, 999f, 20f).x > 140f)
                            title.fontSize -= 0.5f;
                        float tw = Mathf.Ceil(title.GetPreferredValues(title.text, 999f, 20f).x);
                        title.rectTransform.sizeDelta = new Vector2(tw + 2f, title.rectTransform.sizeDelta.y);
                        title.rectTransform.anchoredPosition = new Vector2(Mathf.Round(14f + (144f - tw) * 0.5f), title.rectTransform.anchoredPosition.y);
                    }

                    var results = FiDtResultTexts?.GetValue(__instance) as List<TextMeshProUGUI>;
                    var rowsArr = FiDtRows?.GetValue(__instance) as Array;
                    if (results != null && rowsArr != null)
                    {
                        for (int j = 0; j < results.Count && j < rowsArr.Length; j++)
                        {
                            var rt = results[j];
                            var row = rowsArr.GetValue(j);
                            if (rt == null || row == null) continue;
                            string resStr = AccessTools.Field(row.GetType(), "result")?.GetValue(row) as string ?? "";
                            string tagStr = AccessTools.Field(row.GetType(), "tag")?.GetValue(row) as string ?? "";
                            // Leave 5px gap between result and right-aligned tag inside 92px column.
                            while (rt.fontSize > 7f &&
                                   rt.GetPreferredValues(resStr, 999f, 20f).x + rt.GetPreferredValues(tagStr, 999f, 20f).x > 87f)
                            {
                                rt.fontSize -= 0.5f;
                            }
                        }
                    }

                    // Ensure flavor line wraps/auto-sizes cleanly inside 172px pill.
                    if (FiDtLine?.GetValue(__instance) is TMP_Text line && line != null &&
                        FiDtLineRt?.GetValue(__instance) is RectTransform lineRt && lineRt != null)
                    {
                        var watcher = __instance.GetComponent<DiceLineWatcher>() ?? __instance.gameObject.AddComponent<DiceLineWatcher>();
                        watcher.Init(line, lineRt);
                    }
                }
                catch (Exception ex) { WarnOnce("RogueDiceTableFx.BuildSheet", ex); }
            }
        }

        private sealed class DiceLineWatcher : MonoBehaviour
        {
            private TMP_Text _line;
            private RectTransform _lineRt;
            private string _last;

            public void Init(TMP_Text l, RectTransform rt) { _line = l; _lineRt = rt; _last = null; }

            private void LateUpdate()
            {
                if (_line == null || _lineRt == null || !_line.gameObject.activeInHierarchy) return;
                string s = _line.text;
                if (string.IsNullOrEmpty(s) || s == _last) return;
                _last = s;
                float bgW = Mathf.Max(40f, _lineRt.sizeDelta.x - 8f);
                if (_line.GetPreferredValues(s, 999f, 20f).x > bgW)
                {
                    _line.rectTransform.sizeDelta = new Vector2(bgW, 18f);
                    _line.rectTransform.anchoredPosition = new Vector2(Mathf.Round((_lineRt.sizeDelta.x - bgW) * 0.5f), _line.rectTransform.anchoredPosition.y);
                    _line.enableWordWrapping = false;
                    _line.enableAutoSizing = true;
                    _line.fontSizeMin = 6.5f;
                    _line.fontSizeMax = 11f;
                }
            }
        }

        // --- 10. RogueStandeeFx: wrap noteText in 108×26 + wrap whispers inside side lanes ---

        private static readonly FieldInfo FiStNoteText = AccessTools.Field(typeof(RogueStandeeFx), "noteText");
        private static readonly FieldInfo FiStRoot = AccessTools.Field(typeof(RogueStandeeFx), "root");

        [HarmonyPatch(typeof(RogueStandeeFx), "BuildNote")]
        public static class RogueStandeeFx_BuildNote_Patch
        {
            public static void Postfix(RogueStandeeFx __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    if (FiStNoteText?.GetValue(__instance) is TMP_Text nt && nt != null)
                    {
                        nt.rectTransform.sizeDelta = new Vector2(96f, 22f);
                        nt.rectTransform.anchoredPosition = new Vector2(6f, -2f);
                        nt.alignment = TextAlignmentOptions.Center;
                        nt.enableWordWrapping = true;
                        nt.lineSpacing = -12f;
                        nt.enableAutoSizing = true;
                        nt.fontSizeMin = 6.5f;
                        nt.fontSizeMax = 11f;
                        nt.overflowMode = TextOverflowModes.Overflow;
                    }
                    if (FiStRoot?.GetValue(__instance) is RectTransform root && root != null)
                    {
                        var w = __instance.GetComponent<StandeeWhisperWatcher>() ?? __instance.gameObject.AddComponent<StandeeWhisperWatcher>();
                        w.Init(root);
                    }
                }
                catch (Exception ex) { WarnOnce("RogueStandeeFx.BuildNote", ex); }
            }
        }

        private sealed class StandeeWhisperWatcher : MonoBehaviour
        {
            private RectTransform _root;
            private readonly HashSet<int> _seen = new HashSet<int>();

            public void Init(RectTransform root) { _root = root; }

            private void LateUpdate()
            {
                if (_root == null) return;
                int cc = _root.childCount;
                for (int i = 0; i < cc; i++)
                {
                    var tr = _root.GetChild(i);
                    if (tr == null || tr.name != "Whisper") continue;
                    int id = tr.GetInstanceID();
                    if (!_seen.Add(id)) continue;
                    var tmp = tr.GetComponent<TMP_Text>();
                    if (tmp == null) continue;
                    const float maxLane = 156f;
                    if (tmp.rectTransform.sizeDelta.x > maxLane)
                    {
                        var rt = tmp.rectTransform;
                        rt.sizeDelta = new Vector2(maxLane, 30f);
                        tmp.enableWordWrapping = true;
                        tmp.lineSpacing = -10f;
                        tmp.enableAutoSizing = true;
                        tmp.fontSizeMin = 8f;
                        tmp.fontSizeMax = 12f;
                        float x = rt.anchoredPosition.x;
                        if (x < 300f) x = Mathf.Clamp(x, 56f, 214f - maxLane);
                        else x = Mathf.Clamp(x, 428f, 592f - maxLane);
                        rt.anchoredPosition = new Vector2(Mathf.Round(x), rt.anchoredPosition.y);
                    }
                }
            }
        }

        // --- 11. BagSkin: HealSkin header/tips auto-size + word-aware ChWrap ---

        private static readonly FieldInfo FiBsHs = AccessTools.Field(typeof(BagSkin), "hs");

        [HarmonyPatch(typeof(BagSkin), "BuildHeal")]
        public static class BagSkin_BuildHeal_Patch
        {
            public static void Postfix(BagSkin __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    var hs = FiBsHs?.GetValue(__instance);
                    if (hs == null) return;
                    var ht = hs.GetType();
                    if (AccessTools.Field(ht, "header")?.GetValue(hs) is TMP_Text hdr && hdr != null)
                    {
                        hdr.rectTransform.sizeDelta = new Vector2(69f, 16f); // ends before count at x=131
                        hdr.enableAutoSizing = true;
                        hdr.fontSizeMin = 7f;
                        hdr.fontSizeMax = 12f;
                        hdr.enableWordWrapping = false;
                    }
                    foreach (var fn in new[] { "tip1", "tip2" })
                    {
                        if (AccessTools.Field(ht, fn)?.GetValue(hs) is TMP_Text tip && tip != null)
                        {
                            tip.rectTransform.sizeDelta = new Vector2(148f, 16f);
                            tip.enableAutoSizing = true;
                            tip.fontSizeMin = 7f;
                            tip.fontSizeMax = 12f;
                            tip.enableWordWrapping = false;
                        }
                    }
                }
                catch (Exception ex) { WarnOnce("BagSkin.BuildHeal", ex); }
            }
        }

        [HarmonyPatch(typeof(BagSkin), "ChWrap")]
        public static class BagSkin_ChWrap_Patch
        {
            public static bool Prefix(string s, int maxW, int maxLines, ref List<string> __result)
            {
                if (!IsTr()) return true;
                var list = new List<string>();
                if (string.IsNullOrEmpty(s)) { __result = list; return false; }

                int Measure(string seg)
                {
                    int w = 0;
                    foreach (char c in seg) w += (c == ' ' ? 4 : (c < 128 ? 6 : 11));
                    return w;
                }

                var paragraphs = s.Replace("\r", "").Split('\n');
                foreach (var para in paragraphs)
                {
                    var words = para.Split(' ');
                    var sb = new StringBuilder();
                    foreach (var wd in words)
                    {
                        string cand = sb.Length == 0 ? wd : (sb.ToString() + " " + wd);
                        if (sb.Length > 0 && Measure(cand) > maxW)
                        {
                            list.Add(sb.ToString());
                            sb.Length = 0;
                            sb.Append(wd);
                        }
                        else
                        {
                            sb.Length = 0;
                            sb.Append(cand);
                        }
                    }
                    if (sb.Length > 0 || para.Length == 0) list.Add(sb.ToString());
                }

                // Keep overflow text merged into last line rather than silently dropping meaning.
                if (maxLines > 0 && list.Count > maxLines)
                {
                    var tail = string.Join(" ", list.GetRange(maxLines - 1, list.Count - maxLines + 1));
                    list.RemoveRange(maxLines - 1, list.Count - maxLines + 1);
                    list.Add(tail);
                }
                __result = list;
                return false;
            }
        }

        // --- 12. RogueEventBagTab: tabW cap, DrawNote lineSpacing & TR wrap, ShowTip active measure ---

        private static readonly FieldInfo FiEbtTabW = AccessTools.Field(typeof(RogueEventBagTab), "tabW");
        private static readonly FieldInfo FiEbtTabText = AccessTools.Field(typeof(RogueEventBagTab), "tabText");
        private static readonly FieldInfo FiEbtLabelX = AccessTools.Field(typeof(RogueEventBagTab), "labelX");
        private static readonly FieldInfo FiEbtNoteTexts = AccessTools.Field(typeof(RogueEventBagTab), "noteTexts");
        private static readonly FieldInfo FiEbtTipText = AccessTools.Field(typeof(RogueEventBagTab), "tipText");

        [HarmonyPatch(typeof(RogueEventBagTab), "DrawTab")]
        public static class RogueEventBagTab_DrawTab_Patch
        {
            public static void Postfix(RogueEventBagTab __instance)
            {
                if (__instance == null || !IsTr() || FiEbtTabText == null) return;
                try
                {
                    var tt = FiEbtTabText.GetValue(__instance) as TMP_Text;
                    if (tt == null) return;
                    int tw = FiEbtTabW != null ? (int)FiEbtTabW.GetValue(__instance) : 78;
                    float avail = Mathf.Max(28f, tw - 34f);
                    tt.rectTransform.sizeDelta = new Vector2(avail + 2f, tt.rectTransform.sizeDelta.y);
                    tt.enableWordWrapping = false;
                    tt.enableAutoSizing = true;
                    tt.fontSizeMin = 6.5f;
                    tt.fontSizeMax = 12f;
                }
                catch (Exception ex) { WarnOnce("RogueEventBagTab.DrawTab", ex); }
            }
        }

        [HarmonyPatch(typeof(RogueEventBagTab), "DrawNote")]
        public static class RogueEventBagTab_DrawNote_Patch
        {
            public static void Postfix(RogueEventBagTab __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    if (FiEbtNoteTexts?.GetValue(__instance) is TextMeshProUGUI[] nts)
                    {
                        foreach (var nt in nts)
                        {
                            if (nt == null) continue;
                            nt.lineSpacing = -12f; // fix overlapping -42f CJK spacing
                            nt.enableAutoSizing = true;
                            nt.fontSizeMin = 7f;
                            nt.fontSizeMax = 12f;
                        }
                    }
                }
                catch (Exception ex) { WarnOnce("RogueEventBagTab.DrawNote", ex); }
            }
        }

        [HarmonyPatch(typeof(RogueEventBagTab), "ShowTip")]
        public static class RogueEventBagTab_ShowTip_Patch
        {
            public static void Prefix(RogueEventBagTab __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    if (FiEbtTipText?.GetValue(__instance) is TMP_Text tt && tt != null && !tt.gameObject.activeSelf)
                        tt.gameObject.SetActive(true);
                }
                catch (Exception ex) { WarnOnce("RogueEventBagTab.ShowTip", ex); }
            }
        }

        // --- 13. RogueDifficultySelect: cap mod rows inside half-page (106px) ---

        private static readonly FieldInfo FiRdsModRows = AccessTools.Field(typeof(RogueDifficultySelect), "modRows");

        [HarmonyPatch(typeof(RogueDifficultySelect), "ShelfArrange")]
        public static class RogueDifficultySelect_ShelfArrange_Patch
        {
            public static void Postfix(RogueDifficultySelect __instance)
            {
                if (__instance == null || FiRdsModRows == null) return;
                try
                {
                    if (!(FiRdsModRows.GetValue(__instance) is IList rows)) return;
                    if (!IsTr())
                    {
                        for (int i = 0; i < rows.Count; i++)
                        {
                            var r = rows[i];
                            if (r == null) continue;
                            var text = AccessTools.Field(r.GetType(), "text")?.GetValue(r) as TMP_Text;
                            if (text != null) { text.enableAutoSizing = false; text.fontSize = 12f; }
                        }
                        return;
                    }
                    int shown = 0;
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var r = rows[i];
                        if (r != null && (bool)(AccessTools.Field(r.GetType(), "shown")?.GetValue(r) ?? false)) shown++;
                    }
                    const float maxW = 106f;
                    for (int i = 0; i < shown; i++)
                    {
                        var r = rows[i];
                        if (r == null) continue;
                        var rt = r.GetType();
                        var text = AccessTools.Field(rt, "text")?.GetValue(r) as TMP_Text;
                        var root = AccessTools.Field(rt, "root")?.GetValue(r) as RectTransform;
                        if (text == null || root == null) continue;
                        float pref = text.GetPreferredValues(text.text, 999f, 14f).x;
                        if (pref > maxW || root.sizeDelta.x > maxW + 8f)
                        {
                            text.rectTransform.sizeDelta = new Vector2(maxW, 14f);
                            text.enableWordWrapping = false;
                            text.enableAutoSizing = true;
                            text.fontSizeMin = 6.5f;
                            text.fontSizeMax = 12f;
                            text.ForceMeshUpdate(true);
                            float w = Mathf.Min(maxW + 8f, Mathf.Ceil(Mathf.Min(maxW, text.renderedWidth > 0.1f ? text.renderedWidth : maxW)) + 8f);
                            float x = (i == shown - 1 && shown % 2 == 1) ? -Mathf.Round(w * 0.5f) : (i % 2 == 0 ? -6f - w : 6f);
                            root.sizeDelta = new Vector2(w, root.sizeDelta.y);
                            root.anchoredPosition = new Vector2(x, root.anchoredPosition.y);
                        }
                    }
                }
                catch (Exception ex) { WarnOnce("RogueDifficultySelect.ShelfArrange", ex); }
            }
        }

        // --- 14. RogueSaveHome: auto-size label boxes ---

        [HarmonyPatch(typeof(RogueSaveHome), "Build")]
        public static class RogueSaveHome_Build_Patch
        {
            public static void Postfix(RogueSaveHome __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    foreach (var fn in new[] { "recTitle", "homeNote", "askText", "askNote" })
                    {
                        if (AccessTools.Field(typeof(RogueSaveHome), fn)?.GetValue(__instance) is TMP_Text t && t != null)
                        {
                            t.enableAutoSizing = true;
                            t.fontSizeMin = 7.5f;
                            t.fontSizeMax = t.fontSize > 0f ? t.fontSize : 12f;
                        }
                    }
                    if (AccessTools.Field(typeof(RogueSaveHome), "keys")?.GetValue(__instance) is TMP_Text[] keys)
                    {
                        foreach (var t in keys)
                        {
                            if (t == null) continue;
                            t.enableAutoSizing = true;
                            t.fontSizeMin = 8f;
                            t.fontSizeMax = 12f;
                        }
                    }
                }
                catch (Exception ex) { WarnOnce("RogueSaveHome.Build", ex); }
            }
        }

        // --- 15. RogueEscShelf: word-aware Turkish Break() instead of JP-only markers ---

        [HarmonyPatch(typeof(RogueEscShelf), "Break")]
        public static class RogueEscShelf_Break_Patch
        {
            public static bool Prefix(string s, int width, ref string __result)
            {
                if (!IsTr() || string.IsNullOrEmpty(s)) return true;
                int est = s.Length * 6;
                if (est <= width || !s.Contains(" ")) { __result = s; return false; }

                int bestIdx = -1;
                int bestDiff = int.MaxValue;
                int mid = s.Length / 2;
                for (int i = 0; i < s.Length; i++)
                {
                    if (s[i] != ' ') continue;
                    int diff = Math.Abs(i - mid);
                    if (diff < bestDiff) { bestDiff = diff; bestIdx = i; }
                }
                __result = bestIdx > 0 ? s.Substring(0, bestIdx) + "\n" + s.Substring(bestIdx + 1) : s;
                return false;
            }
        }

        // --- 16. RogueShelf: reserve width for 3-digit coin count without double-prefixing or colliding with pill ---

        private static readonly FieldInfo FiRsPart = AccessTools.Field(typeof(RogueShelf), "part");
        private static readonly FieldInfo FiRsPillWidth = AccessTools.Field(typeof(RogueShelf), "pillWidth");

        [HarmonyPatch(typeof(RogueShelf), "LayoutHeader")]
        public static class RogueShelf_LayoutHeader_Patch
        {
            public static void Postfix(RogueShelf __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    var part = FiRsPart?.GetValue(__instance) as RoguePart;
                    if (part == null || part.CoinIcon == null || part.coinCountText == null) return;
                    var gdm = Singleton<GameDataManager>.m_Instence;
                    // Bugfix: coinCountText.text already includes RT#376 ("İlham: "), so previously concatenating
                    // RT#376 + text produced "İlham: İlham: 7" and shifted CoinIcon straight onto the "Raf" pill!
                    string actual = part.coinCountText.text ?? "";
                    string minSample = (gdm != null ? gdm.GetReferenceText(376) : "") + "999";
                    float need = Mathf.Ceil(Mathf.Max(
                        part.coinCountText.GetPreferredValues(actual).x,
                        part.coinCountText.GetPreferredValues(minSample).x));
                    float wantX = Mathf.Round(-8f - need - 13f);
                    part.CoinIcon.anchoredPosition = new Vector2(wantX, part.CoinIcon.anchoredPosition.y);

                    if (part.storyStartEventBox != null)
                    {
                        int pw = FiRsPillWidth != null ? (int)FiRsPillWidth.GetValue(__instance) : 46;
                        float pillX = Mathf.Round(Mathf.Min(-134f, wantX - 13f - pw * 0.5f));
                        part.storyStartEventBox.rectTransform.anchoredPosition = new Vector2(pillX, part.storyStartEventBox.rectTransform.anchoredPosition.y);
                    }
                }
                catch (Exception ex) { WarnOnce("RogueShelf.LayoutHeader", ex); }
            }
        }

        // --- 17. RogueLayerPlacard: shrink "III" cleanly inside 16px red circle ---

        private static readonly FieldInfo FiRlpSeal = AccessTools.Field(typeof(RogueLayerPlacard), "sealChar");

        [HarmonyPatch(typeof(RogueLayerPlacard), "Setup")]
        public static class RogueLayerPlacard_Setup_Patch
        {
            public static void Postfix(RogueLayerPlacard __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    if (FiRlpSeal?.GetValue(__instance) is TMP_Text sc && sc != null)
                    {
                        var cardRt = sc.transform.parent as RectTransform;
                        float cw = cardRt != null ? cardRt.sizeDelta.x : 0f;
                        sc.rectTransform.sizeDelta = new Vector2(14f, 14f);
                        if (cw > 20f)
                            sc.rectTransform.anchoredPosition = new Vector2(Mathf.Round(cw - 17f - 7f), sc.rectTransform.anchoredPosition.y);
                        sc.alignment = TextAlignmentOptions.Center;
                        sc.enableWordWrapping = false;
                        sc.enableAutoSizing = true;
                        sc.fontSizeMin = 6.5f;
                        sc.fontSizeMax = 11f;
                    }
                }
                catch (Exception ex) { WarnOnce("RogueLayerPlacard.Setup", ex); }
            }
        }

        // --- 18. EnemyEXaction: polish tip00/tip01 after delayed activation + space after ':' ---

        // --- 17b. BossBoonPanelSkin: center & fit "Seç" (RT#1269) inside 23x23 red seal ring ---

        private static readonly FieldInfo FiBbpSeal = AccessTools.Field(typeof(BossBoonPanelSkin), "seal");

        [HarmonyPatch(typeof(BossBoonPanelSkin), "Build")]
        public static class BossBoonPanelSkin_Build_Patch
        {
            public static void Postfix(BossBoonPanelSkin __instance)
            {
                if (__instance == null || !IsTr()) return;
                try
                {
                    var sealRt = FiBbpSeal?.GetValue(__instance) as RectTransform;
                    var ch = sealRt != null ? sealRt.Find("Ch")?.GetComponent<TMP_Text>() : null;
                    if (ch == null) return;
                    var rt = ch.rectTransform;
                    rt.anchorMin = new Vector2(0f, 1f);
                    rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    // Seal is 23x23 (inner dotted ring ~17px); nudge +0.5y to balance ç descender.
                    rt.anchoredPosition = new Vector2(11.5f, -11.0f);
                    rt.sizeDelta = new Vector2(16f, 15f);
                    ch.margin = Vector4.zero;
                    ch.alignment = TextAlignmentOptions.Center;
                    ch.enableWordWrapping = false;
                    ch.enableAutoSizing = true;
                    ch.fontSizeMin = 6.0f;
                    ch.fontSizeMax = 8.5f;
                    ch.overflowMode = TextOverflowModes.Overflow;

                    // Replace vanilla hardcoded fullwidth CJK colon ('：' U+FF1A) in subtitle Title/T2.
                    var titleGroup = AccessTools.Field(typeof(BossBoonPanelSkin), "titleGroup")?.GetValue(__instance) as RectTransform;
                    var t2 = titleGroup != null ? titleGroup.Find("T2")?.GetComponent<TMP_Text>() : null;
                    if (t2 != null && !string.IsNullOrEmpty(t2.text) && t2.text.IndexOf('\uFF1A') >= 0)
                    {
                        t2.text = t2.text.Replace("\uFF1A", ": ");
                        float nw = t2.GetPreferredValues(t2.text, 999f, 16f).x;
                        t2.rectTransform.sizeDelta = new Vector2(nw + 2f, 14f);
                        t2.rectTransform.anchoredPosition = new Vector2(320f - Mathf.Floor(nw * 0.5f), t2.rectTransform.anchoredPosition.y);
                    }
                }
                catch (Exception ex) { WarnOnce("BossBoonPanelSkin.Build", ex); }
            }
        }

        [HarmonyPatch(typeof(EnemyEXaction), "ShowAllDetailsForController")]
        public static class EnemyEXaction_ShowAllDetails_Patch
        {
            public static void Postfix(EnemyEXaction __instance)
            {
                if (__instance == null || !IsTr() || !__instance.gameObject.activeInHierarchy) return;
                try { __instance.StartCoroutine(FixEnemyTipsAfterDelay(__instance)); }
                catch (Exception ex) { WarnOnce("EnemyEXaction.ShowAllDetails", ex); }
            }
        }

        private static IEnumerator FixEnemyTipsAfterDelay(EnemyEXaction ex)
        {
            yield return null;
            yield return null;
            yield return null;
            if (ex == null || !IsTr()) yield break;
            foreach (var tip in new[] { ex.tipText00, ex.tipText01 })
            {
                if (tip == null || !tip.gameObject.activeInHierarchy) continue;
                string txt = tip.text;
                if (!string.IsNullOrEmpty(txt))
                {
                    int ci = txt.IndexOf("</color>:", StringComparison.Ordinal);
                    if (ci >= 0 && ci + 9 < txt.Length && txt[ci + 9] != ' ')
                        tip.text = txt.Insert(ci + 9, " ");
                }
                tip.enableAutoSizing = true;
                tip.fontSizeMin = 3.5f;
                tip.fontSizeMax = 6.0f;
                tip.enableWordWrapping = true;
                tip.ForceMeshUpdate(true);
            }
        }
    }
}
