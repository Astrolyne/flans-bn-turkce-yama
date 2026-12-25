using System;
using System.Collections.Generic;
using System.Reflection;
using Flan_BN.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace FlansBN.Turkish
{
    public static class Patches_Language
    {
        private static bool _backupCaptured;
        private static bool _trApplied;

        // Backups for in-memory rollback of slot-1 buffers (temporarily populated while currentLangauge == 6).
        private static readonly Dictionary<int, string> OrigRefTextEn = new Dictionary<int, string>();
        private static readonly Dictionary<int, string> OrigGameCds = new Dictionary<int, string>();
        private static readonly Dictionary<int, string> OrigEnemiesEn = new Dictionary<int, string>();
        private static readonly List<string> OrigKeywordsEn = new List<string>();
        private static readonly List<string> OrigKeywordInfoEn = new List<string>();
        private static readonly List<string> OrigUsedCondInfoEn = new List<string>();
        private static string OrigUsedCondEn;

        // Complete slot-1 backups so switching TR -> any other language (incl. ES _Sp fallbacks & Ch03) leaves zero TR behind.
        private static readonly Dictionary<int, (string Name, string Desc, string Unlock)> OrigCardsEn = new Dictionary<int, (string, string, string)>();
        private static readonly Dictionary<int, (string Name, string Desc)> OrigEnemyActionsEn = new Dictionary<int, (string, string)>();
        private static readonly Dictionary<int, (string Name, string Desc)> OrigBattleBuffsEn = new Dictionary<int, (string, string)>();
        private static readonly Dictionary<int, (string Name, string Desc)> OrigKeyItemsEn = new Dictionary<int, (string, string)>();
        private static readonly Dictionary<int, (string Name, string Desc)> OrigConsumerItemsEn = new Dictionary<int, (string, string)>();
        private static readonly Dictionary<int, (string Name, string Desc, List<string> SkillInfor, List<string> Details)> OrigCharsEn = new Dictionary<int, (string, string, List<string>, List<string>)>();
        private sealed class OrigEventAction { public string Text, C1, C2, C3, Cf; }
        private static readonly Dictionary<int, List<OrigEventAction>> OrigIeEventsEn = new Dictionary<int, List<OrigEventAction>>();
        private static readonly List<OrigEventAction> OrigBloodRabbitEn = new List<OrigEventAction>();
        private static readonly Dictionary<int, List<string>> OrigRogueEndingLabelsEn = new Dictionary<int, List<string>>();
        private static readonly Dictionary<string, List<string>> OrigDeputyEventsEn = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private static readonly Dictionary<int, string> OrigDeputyCharsEn = new Dictionary<int, string>();
        private static readonly Dictionary<int, string> OrigSceneDeputyEn = new Dictionary<int, string>();
        private static readonly Dictionary<int, string> OrigSceneCh01En = new Dictionary<int, string>();
        private static readonly Dictionary<int, string> OrigSceneCh03En = new Dictionary<int, string>();
        private static readonly Dictionary<int, string> OrigSceneCh03Base = new Dictionary<int, string>();
        private static readonly Dictionary<int, List<string>> OrigAyaInterviewsEn = new Dictionary<int, List<string>>();
        private static readonly Dictionary<int, string> OrigAyaNewsEn = new Dictionary<int, string>();
        private static readonly Dictionary<int, string> OrigPatchCardsEn = new Dictionary<int, string>();
        private static readonly Dictionary<int, (string Name, string Desc)> OrigPatchItemsEn = new Dictionary<int, (string, string)>();
        private static readonly List<string> OrigVoiceEn = new List<string>();
        private static readonly Dictionary<int, (TMP_Text Comp, string Text)> OrigStaticTmps = new Dictionary<int, (TMP_Text, string)>();
        private static TMP_Text _creditsComp;
        private static string _origCreditsText;
        private static bool _lastWasTurkish;

        private static readonly FieldInfo FiRefTextSo = AccessTools.Field(typeof(GameDataManager), "referenceText_SO");
        private static readonly FieldInfo FiCharacterSo = AccessTools.Field(typeof(GameDataManager), "character_SO");
        private static readonly FieldInfo FiEnemySo = AccessTools.Field(typeof(GameDataManager), "enemyData_SO");
        private static readonly FieldInfo FiDeputyCharSo = AccessTools.Field(typeof(GameDataManager), "deputyCharacterData_SO");
        private static readonly FieldInfo FiDeputySourceSo = AccessTools.Field(typeof(GameDataManager), "gameDeputySource_SO");
        private static readonly FieldInfo FiVoiceSo = AccessTools.Field(typeof(GameDataManager), "voiceData_SO");
        private static readonly FieldInfo FiInteractiveEventSo = AccessTools.Field(typeof(GameDataManager), "interactiveEvent_SO");
        private static readonly FieldInfo FiDeputyEventSo = AccessTools.Field(typeof(GameDataManager), "deputyEventData_SO");
        private static readonly FieldInfo FiItemSo = AccessTools.Field(typeof(GameDataManager), "itemData_SO");
        private static readonly FieldInfo FiCardSo = AccessTools.Field(typeof(GameDataManager), "card_SO");
        private static readonly MethodInfo MiApplyEnemyNames = AccessTools.Method(typeof(GameDataManager), "ApplyEnemyNames");
        private static readonly MethodInfo MiRefreshStoryRecoveryCard = AccessTools.Method(typeof(GameDataManager), "RefreshStoryRecoveryCard");
        private static readonly MethodInfo MiRogueTextRefresh = AccessTools.Method(AccessTools.TypeByName("RogueText"), "Refresh");
        private static GameDataManager _lastGdm;

        [HarmonyPatch(typeof(GameDataManager), "ChangeLanguageData")]
        public static class GameDataManager_ChangeLanguageData_Patch
        {
            // CRITICAL: Must be Prefix because ChangeLanguageData() calls RogueText.Refresh() synchronously at L1610!
            // When currentLangauge == 6 (Turkish), populate slot-1 buffers with TR, mirror slot-1 assignments, keep currentLangauge == 6, and skip vanilla.
            // When currentLangauge != 6 (0..5), restore slot-1 EN backups cleanly so original languages stay 100% untouched.
            public static bool Prefix(GameDataManager __instance)
            {
                if (__instance == null || Plugin.Store == null) return true;
                _lastGdm = __instance;

                try
                {
                    CaptureBackupsOnce(__instance);
                    Patches_LanguageSlot.EnsureBagBookSlot6();

                    if (Plugin.IsTurkish(__instance))
                    {
                        ApplyTurkishToData(__instance, Plugin.Store);
                        _trApplied = true;
                        ApplySlot1RefsForTurkish(__instance);
                        Plugin.Log.LogInfo($"[TR] Applied Turkish data tables in ChangeLanguageData Prefix (slot {Plugin.TurkishLangIndex}).");
                        return false;
                    }
                    else if (_trApplied)
                    {
                        RestoreOriginalSingleLangData(__instance);
                        RestoreReferenceAndKeywords(__instance);
                        _trApplied = false;
                        Patches_TextAndLayout.ClearTurkishKeywordRegex();
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError("[TR] ChangeLanguageData Prefix failed: " + ex);
                    return true;
                }
                return true;
            }

            public static void Postfix(GameDataManager __instance)
            {
                if (__instance == null || Plugin.Store == null) return;
                try
                {
                    bool isTr = Plugin.IsTurkish(__instance);
                    if (isTr != _lastWasTurkish)
                    {
                        TexturePatchManager.InvalidateGameStaticTextureCaches();
                        _lastWasTurkish = isTr;
                    }

                    if (isTr)
                    {
                        // Verify enemyID->enemyName mapping for shifted slots (ID >= 71).
                        if (FiEnemySo?.GetValue(__instance) is EnemyData_SO checkSo && checkSo.enemyList != null)
                        {
                            var sb = new System.Text.StringBuilder();
                            for (int i = 0; i < checkSo.enemyList.Count; i++)
                            {
                                var en = checkSo.enemyList[i];
                                if (en != null && en.enemyID >= 71)
                                {
                                    if (sb.Length > 0) sb.Append(" | ");
                                    sb.Append($"[{i}] id={en.enemyID} '{en.enemyName}'");
                                }
                            }
                            if (sb.Length > 0)
                                Plugin.Log?.LogInfo("[TR-Enemy] Live >=71: " + sb);
                        }

                        // CRITICAL: Rebuild keyword regex in Postfix AFTER slot-1 TR keywords are copied into cardKeyWord!
                        Patches_TextAndLayout.RebuildTurkishKeywordRegex(__instance);
                        FontFallbackManager.ApplyAllLoadedFonts("ChangeLanguageData");
                        Patches_LanguageSlot.EnsureBagBookSlot6();
                        RefreshOneTimeStartCaches(__instance);
                        ApplyStaticSceneTexts(__instance);
                        Patches_RogueAudit.RefreshAllRogueUi();
                        TexturePatchManager.ApplySceneImages();
                    }
                    else
                    {
                        Patches_TextAndLayout.ClearLayoutCachesAndRestore();
                        Patches_RogueAudit.ResetBattleUiSkinFonts();
                        RefreshOneTimeStartCaches(__instance);
                        RestoreStaticSceneTexts();
                        FontFallbackManager.RestoreLegacyUiFonts();
                        FontFallbackManager.ApplyAllLoadedFonts("ChangeLanguageData");
                        TexturePatchManager.ApplySceneImages();
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning("[TR] ChangeLanguageData Postfix error: " + ex.Message);
                }
            }
        }

        private static void ApplySlot1RefsForTurkish(GameDataManager gdm)
        {
            // Exact mirror of GameDataManager.ChangeLanguageData slot-1 branch (L1447-1473) + L1610-1611, leaving currentLangauge == 6.
            gdm.cardKeyWord = new List<string>(gdm.cardKeyWord_EN);
            gdm.cardKeyWordInfo = new List<string>(gdm.cardKeyWordInfo_EN);
            gdm.CardUsedConditionInfo = new List<string>(gdm.CardUsedConditionInfo_EN);
            if (gdm.allInteractiveEvents != null && gdm.allInteractiveEvents.Count > 1)
                FiInteractiveEventSo?.SetValue(gdm, gdm.allInteractiveEvents[1]);
            if (gdm.allDeputyEvents != null && gdm.allDeputyEvents.Count > 1)
                FiDeputyEventSo?.SetValue(gdm, gdm.allDeputyEvents[1]);
            if (gdm.allItemDatas != null && gdm.allItemDatas.Count > 1)
                FiItemSo?.SetValue(gdm, gdm.allItemDatas[1]);
            if (gdm.allCardDatas != null && gdm.allCardDatas.Count > 1)
                FiCardSo?.SetValue(gdm, gdm.allCardDatas[1]);
            if (gdm.conditionlist != null && gdm.conditionlist.Count > 1)
                gdm.usedCondition = gdm.conditionlist[1];

            var voiceSo = FiVoiceSo?.GetValue(gdm) as VoiceData_SO;
            if (voiceSo != null && voiceSo.voiceTextsEN != null)
                voiceSo.voiceTexts = new List<string>(voiceSo.voiceTextsEN);

            var charSo = FiCharacterSo?.GetValue(gdm) as CharacterData_SO;
            if (charSo != null && charSo.characterDataEN != null)
                charSo.SelectLanguage(charSo.characterDataEN);

            var depCharSo = FiDeputyCharSo?.GetValue(gdm) as DeputyCharacterData_SO;
            if (depCharSo?.deputyCharacterData != null)
            {
                for (int i = 0; i < depCharSo.deputyCharacterData.Count; i++)
                    depCharSo.deputyCharacterData[i].characterName = depCharSo.deputyCharacterData[i].characterNameEN;
            }

            var gds = FiDeputySourceSo?.GetValue(gdm) as GameDeputySource_SO;
            if (gds != null)
            {
                if (gds.senceNameDatas != null)
                    for (int i = 0; i < gds.senceNameDatas.Count; i++)
                        gds.senceNameDatas[i].senceName = gds.senceNameDatas[i].senceNameEN;
                if (gds.EXADDITION_Chapter01_SenceNameDatas != null)
                    for (int i = 0; i < gds.EXADDITION_Chapter01_SenceNameDatas.Count; i++)
                        gds.EXADDITION_Chapter01_SenceNameDatas[i].senceName = gds.EXADDITION_Chapter01_SenceNameDatas[i].senceNameEN;
            }

            var enemySo = FiEnemySo?.GetValue(gdm) as EnemyData_SO;
            if (enemySo != null && MiApplyEnemyNames != null)
                MiApplyEnemyNames.Invoke(null, new object[] { enemySo, enemySo.enemyNameListEN });

            gdm.patchCardData_SO = gdm.patchCardData_SO_EN;
            gdm.patchItemData_SO = gdm.patchItemData_SO_EN;
            gdm.ayaInterview_SO = gdm.ayaInterview_SO_EN;

            MiRogueTextRefresh?.Invoke(null, null);
            MiRefreshStoryRecoveryCard?.Invoke(gdm, null);
        }

        [HarmonyPatch(typeof(OpitionCanvasHandle), "ChangeMainUILanguage")]
        public static class OpitionCanvasHandle_ChangeMainUILanguage_Patch
        {
            public static void Postfix(OpitionCanvasHandle __instance)
            {
                if (__instance == null || Plugin.Store == null) return;
                if (!Plugin.IsTurkish()) return;

                string label = Plugin.Store.Config.LanguageButtonLabel;
                if (__instance.theTextsOfNeedChange != null)
                {
                    if (__instance.theTextsOfNeedChange.Count > 14 && __instance.theTextsOfNeedChange[14] != null)
                        __instance.theTextsOfNeedChange[14].text = label;
                    if (__instance.theTextsOfNeedChange.Count > 15 && __instance.theTextsOfNeedChange[15] != null)
                        __instance.theTextsOfNeedChange[15].text = label;
                }
            }
        }

        [HarmonyPatch(typeof(NewMainMenuButton), "InitButton")]
        public static class NewMainMenuButton_InitButton_Patch
        {
            public static void Postfix(NewMainMenuButton __instance)
            {
                if (__instance == null || Plugin.Store == null) return;
                if (!Plugin.IsTurkish()) return;

                string label = Plugin.Store.Config.LanguageButtonLabel;
                if (__instance.ButtonIndex != 11 && __instance.ButtonEffectIndex != 11) return;

                if (__instance.newMainMenuButtonText != null)
                    __instance.newMainMenuButtonText.text = label;
                if (__instance.newMainMenuButtonEffectText != null)
                    __instance.newMainMenuButtonEffectText.text = label;
            }
        }

        internal static void RefreshSceneUiIfTurkish(string sceneName)
        {
            var gdm = _lastGdm ?? Singleton<GameDataManager>.m_Instence;
            if (!Plugin.IsTurkish(gdm) || Plugin.Store == null) return;

            Patches_LanguageSlot.EnsureBagBookSlot6();
            RefreshOneTimeStartCaches(gdm);
            ApplyStaticSceneTexts(gdm);
            Patches_TextAndLayout.RefreshRogueHudPocketNames(Flan_BN.Rogue.RogueStatusHud.I);
            Patches_RogueAudit.RefreshAllRogueUi();
        }

        private static void CaptureBackupsOnce(GameDataManager gdm)
        {
            if (_backupCaptured) return;
            _backupCaptured = true;

            var rtSo = FiRefTextSo?.GetValue(gdm) as ReferenceText_SO;
            if (rtSo?.referenceTexts_CN != null)
            {
                foreach (var r in rtSo.referenceTexts_CN)
                    if (r != null) OrigRefTextEn[r.id] = r.referenceTextEN;
            }

            if (gdm.gameCDs != null)
            {
                foreach (var cd in gdm.gameCDs)
                    if (cd != null) OrigGameCds[cd.CDID] = cd.cdName;
            }

            var enemySo = FiEnemySo?.GetValue(gdm) as EnemyData_SO;
            if (enemySo?.enemyNameListEN != null)
            {
                for (int i = 0; i < enemySo.enemyNameListEN.Count; i++)
                    OrigEnemiesEn[i] = enemySo.enemyNameListEN[i];
            }

            if (gdm.cardKeyWord_EN != null) OrigKeywordsEn.AddRange(gdm.cardKeyWord_EN);
            if (gdm.cardKeyWordInfo_EN != null) OrigKeywordInfoEn.AddRange(gdm.cardKeyWordInfo_EN);
            if (gdm.CardUsedConditionInfo_EN != null) OrigUsedCondInfoEn.AddRange(gdm.CardUsedConditionInfo_EN);
            if (gdm.conditionlist != null && gdm.conditionlist.Count > 1) OrigUsedCondEn = gdm.conditionlist[1];



            // Cards, enemyActionCards, battleBuffs (slot 1 = EN)
            if (gdm.allCardDatas != null && gdm.allCardDatas.Count > 1 && gdm.allCardDatas[1] != null)
            {
                var cso = gdm.allCardDatas[1];
                if (cso.cardData != null)
                    foreach (var c in cso.cardData)
                        if (c != null) OrigCardsEn[c.itemID] = (c.itemName, c.itemDescription, c.cardUnlockTip);
                if (cso.enemyActionCards != null)
                    for (int i = 0; i < cso.enemyActionCards.Count; i++)
                        if (cso.enemyActionCards[i] != null)
                            OrigEnemyActionsEn[i] = (cso.enemyActionCards[i].cardName, cso.enemyActionCards[i].description);
                if (cso.battleBuffs != null)
                    foreach (var b in cso.battleBuffs)
                        if (b != null) OrigBattleBuffsEn[b.buffID] = (b.battleName, b.battleDescription);
            }

            // Items (slot 1 = EN)
            if (gdm.allItemDatas != null && gdm.allItemDatas.Count > 1 && gdm.allItemDatas[1] != null)
            {
                var iso = gdm.allItemDatas[1];
                if (iso.keyItemsData != null)
                    foreach (var k in iso.keyItemsData)
                        if (k != null) OrigKeyItemsEn[k.itemID] = (k.itemName, k.itemDescription);
                if (iso.consumerItemsData != null)
                    foreach (var c in iso.consumerItemsData)
                        if (c != null) OrigConsumerItemsEn[c.itemID] = (c.itemName, c.itemDescription);
            }

            // Characters EN
            var charSo = FiCharacterSo?.GetValue(gdm) as CharacterData_SO;
            if (charSo?.characterDataEN != null)
            {
                foreach (var ch in charSo.characterDataEN)
                {
                    if (ch == null) continue;
                    var skills = ch.skillInfor != null ? new List<string>(ch.skillInfor) : null;
                    List<string> details = null;
                    if (ch.characterDetailsList != null)
                    {
                        details = new List<string>(ch.characterDetailsList.Count);
                        for (int i = 0; i < ch.characterDetailsList.Count; i++)
                            details.Add(ch.characterDetailsList[i]?.skillInfor);
                    }
                    OrigCharsEn[ch.itemID] = (ch.itemName, ch.itemDescription, skills, details);
                }
            }

            // InteractiveEvent_SO (slot 1 = EN)
            if (gdm.allInteractiveEvents != null && gdm.allInteractiveEvents.Count > 1 && gdm.allInteractiveEvents[1] != null)
            {
                var ieSo = gdm.allInteractiveEvents[1];
                if (ieSo.interactiveEvents != null)
                    foreach (var ev in ieSo.interactiveEvents)
                        if (ev != null) OrigIeEventsEn[ev.eventId] = SnapshotEventActions(ev);
                if (ieSo.bloodRabbitVariant != null)
                {
                    OrigBloodRabbitEn.Clear();
                    OrigBloodRabbitEn.AddRange(SnapshotEventActions(ieSo.bloodRabbitVariant));
                }
                if (ieSo.rogueEndingChoiceLabels != null)
                    foreach (var rec in ieSo.rogueEndingChoiceLabels)
                        if (rec != null && rec.choices != null)
                            OrigRogueEndingLabelsEn[rec.eventId] = new List<string>(rec.choices);
            }

            // DeputyEventData_SO (slot 1 = EN)
            if (gdm.allDeputyEvents != null && gdm.allDeputyEvents.Count > 1 && gdm.allDeputyEvents[1]?.deputyEvents != null)
            {
                foreach (var de in gdm.allDeputyEvents[1].deputyEvents)
                {
                    if (de?.dialogs == null) continue;
                    var lines = new List<string>(de.dialogs.Count);
                    for (int i = 0; i < de.dialogs.Count; i++) lines.Add(de.dialogs[i]?.text);
                    OrigDeputyEventsEn[de.eventId ?? string.Empty] = lines;
                }
            }

            // DeputyCharacterData_SO EN
            var depCharSo = FiDeputyCharSo?.GetValue(gdm) as DeputyCharacterData_SO;
            if (depCharSo?.deputyCharacterData != null)
                foreach (var dc in depCharSo.deputyCharacterData)
                    if (dc != null) OrigDeputyCharsEn[dc.characterID] = dc.characterNameEN;

            // GameDeputySource_SO scene names (incl. Ch03 senceName!)
            var gds = FiDeputySourceSo?.GetValue(gdm) as GameDeputySource_SO;
            if (gds != null)
            {
                CaptureSceneNames(gds.senceNameDatas, OrigSceneDeputyEn);
                CaptureSceneNames(gds.EXADDITION_Chapter01_SenceNameDatas, OrigSceneCh01En);
                CaptureSceneNames(gds.EXADDITION_Chapter03_SenceNameDatas, OrigSceneCh03En);
                if (gds.EXADDITION_Chapter03_SenceNameDatas != null)
                    foreach (var sc in gds.EXADDITION_Chapter03_SenceNameDatas)
                        if (sc != null) OrigSceneCh03Base[sc.senceNameID] = sc.senceName;
            }

            // AyaInterview_SO_EN
            if (gdm.ayaInterview_SO_EN != null)
            {
                if (gdm.ayaInterview_SO_EN.AyaInterviewsData != null)
                {
                    foreach (var iv in gdm.ayaInterview_SO_EN.AyaInterviewsData)
                    {
                        if (iv?.interviewContents == null) continue;
                        var lines = new List<string>(iv.interviewContents.Count);
                        for (int i = 0; i < iv.interviewContents.Count; i++) lines.Add(iv.interviewContents[i]?.content);
                        OrigAyaInterviewsEn[iv.index] = lines;
                    }
                }
                if (gdm.ayaInterview_SO_EN.theNewsLinkText != null)
                    for (int i = 0; i < gdm.ayaInterview_SO_EN.theNewsLinkText.Count; i++)
                        if (gdm.ayaInterview_SO_EN.theNewsLinkText[i] != null)
                            OrigAyaNewsEn[i] = gdm.ayaInterview_SO_EN.theNewsLinkText[i].content;
            }

            // PatchCard / PatchItem EN (used as fallback when _Sp SO is null!)
            if (gdm.patchCardData_SO_EN?.patchCardDataList != null)
                foreach (var pc in gdm.patchCardData_SO_EN.patchCardDataList)
                    if (pc != null) OrigPatchCardsEn[pc.effectIndex] = pc.cardDescription;
            if (gdm.patchItemData_SO_EN?.patchItems != null)
                foreach (var pi in gdm.patchItemData_SO_EN.patchItems)
                    if (pi != null) OrigPatchItemsEn[pi.id] = (pi.itemName, pi.description);

            // VoiceData_SO.voiceTextsEN
            var vso = FiVoiceSo?.GetValue(gdm) as VoiceData_SO;
            if (vso?.voiceTextsEN != null)
                OrigVoiceEn.AddRange(vso.voiceTextsEN);
        }

        private static List<OrigEventAction> SnapshotEventActions(InteractiveEvent ev)
        {
            var list = new List<OrigEventAction>();
            if (ev?.interactiveEventActions == null) return list;
            for (int i = 0; i < ev.interactiveEventActions.Count; i++)
            {
                var a = ev.interactiveEventActions[i];
                list.Add(a == null ? null : new OrigEventAction
                {
                    Text = a.ActionTexts,
                    C1 = a.actionJudgeAndGet?.linkActionText,
                    C2 = a.actionJudgeAndGet2?.linkActionText,
                    C3 = a.actionJudgeAndGet3?.linkActionText,
                    Cf = a.campfireReturnChoice?.linkActionText,
                });
            }
            return list;
        }

        private static void RestoreEventActions(InteractiveEvent ev, List<OrigEventAction> snap)
        {
            if (ev?.interactiveEventActions == null || snap == null) return;
            for (int i = 0; i < snap.Count && i < ev.interactiveEventActions.Count; i++)
            {
                var a = ev.interactiveEventActions[i];
                var o = snap[i];
                if (a == null || o == null) continue;
                a.ActionTexts = o.Text;
                if (a.actionJudgeAndGet != null) a.actionJudgeAndGet.linkActionText = o.C1;
                if (a.actionJudgeAndGet2 != null) a.actionJudgeAndGet2.linkActionText = o.C2;
                if (a.actionJudgeAndGet3 != null) a.actionJudgeAndGet3.linkActionText = o.C3;
                if (a.campfireReturnChoice != null) a.campfireReturnChoice.linkActionText = o.Cf;
            }
        }

        private static void CaptureSceneNames(List<SenceNameData> list, Dictionary<int, string> map)
        {
            if (list == null) return;
            foreach (var sc in list)
                if (sc != null) map[sc.senceNameID] = sc.senceNameEN;
        }



        private static void ApplyTurkishToData(GameDataManager gdm, TranslationStore s)
        {
            // 1. ReferenceText_SO (shared story + rogue)
            var rtSo = FiRefTextSo?.GetValue(gdm) as ReferenceText_SO;
            if (rtSo?.referenceTexts_CN != null && s.ReferenceTexts.Count > 0)
            {
                foreach (var r in rtSo.referenceTexts_CN)
                {
                    if (r != null && s.ReferenceTexts.TryGetValue(r.id, out string tr))
                        r.referenceTextEN = tr;
                }
            }

            // 2. Keywords & conditions (MUST Trim so Replace/Regex never leaks whitespace!)
            if (gdm.cardKeyWord_EN != null && gdm.cardKeyWordInfo_EN != null && s.Keywords.Count > 0)
            {
                foreach (var kv in s.Keywords)
                {
                    int idx = kv.Key;
                    if (!string.IsNullOrEmpty(kv.Value.Word) && idx >= 0 && idx < gdm.cardKeyWord_EN.Count)
                        gdm.cardKeyWord_EN[idx] = kv.Value.Word.Trim();
                    if (!string.IsNullOrEmpty(kv.Value.Info) && idx >= 0 && idx < gdm.cardKeyWordInfo_EN.Count)
                        gdm.cardKeyWordInfo_EN[idx] = kv.Value.Info;
                }
            }
            if (!string.IsNullOrEmpty(s.UsedCondition) && gdm.conditionlist != null && gdm.conditionlist.Count > 1)
                gdm.conditionlist[1] = s.UsedCondition.Trim();
            if (gdm.CardUsedConditionInfo_EN != null && s.UsedConditionInfo.Count > 0)
            {
                for (int i = 0; i < s.UsedConditionInfo.Count && i < gdm.CardUsedConditionInfo_EN.Count; i++)
                    if (!string.IsNullOrEmpty(s.UsedConditionInfo[i]))
                        gdm.CardUsedConditionInfo_EN[i] = s.UsedConditionInfo[i];
            }

            // 3. Card_SO (slot 1 = EN): cards, enemyActionCards, battleBuffs
            if (gdm.allCardDatas != null && gdm.allCardDatas.Count > 1 && gdm.allCardDatas[1] != null)
            {
                var cso = gdm.allCardDatas[1];
                if (cso.cardData != null && s.Cards.Count > 0)
                {
                    foreach (var c in cso.cardData)
                    {
                        if (c == null || !s.Cards.TryGetValue(c.itemID, out var ctr)) continue;
                        if (ctr.Name != null) c.itemName = ctr.Name;
                        if (ctr.Description != null) c.itemDescription = ctr.Description;
                        if (ctr.UnlockTip != null) c.cardUnlockTip = ctr.UnlockTip;
                    }
                }
                if (cso.enemyActionCards != null && s.EnemyActions.Count > 0)
                {
                    foreach (var kv in s.EnemyActions)
                    {
                        if (kv.Key >= 0 && kv.Key < cso.enemyActionCards.Count && cso.enemyActionCards[kv.Key] != null)
                        {
                            var ea = cso.enemyActionCards[kv.Key];
                            if (kv.Value.Name != null) ea.cardName = kv.Value.Name;
                            if (kv.Value.Description != null) ea.description = kv.Value.Description;
                        }
                    }
                }
                if (cso.battleBuffs != null && s.BattleBuffs.Count > 0)
                {
                    foreach (var b in cso.battleBuffs)
                    {
                        if (b == null || !s.BattleBuffs.TryGetValue(b.buffID, out var btr)) continue;
                        if (btr.Name != null) b.battleName = btr.Name;
                        if (btr.Description != null) b.battleDescription = btr.Description;
                    }
                }
            }

            // 4. ItemData_SO (slot 1 = EN)
            if (gdm.allItemDatas != null && gdm.allItemDatas.Count > 1 && gdm.allItemDatas[1] != null)
            {
                var iso = gdm.allItemDatas[1];
                if (iso.keyItemsData != null && s.KeyItems.Count > 0)
                {
                    foreach (var k in iso.keyItemsData)
                    {
                        if (k == null || !s.KeyItems.TryGetValue(k.itemID, out var ktr)) continue;
                        if (ktr.Name != null) k.itemName = ktr.Name;
                        if (ktr.Description != null) k.itemDescription = ktr.Description;
                    }
                }
                if (iso.consumerItemsData != null && s.ConsumerItems.Count > 0)
                {
                    foreach (var c in iso.consumerItemsData)
                    {
                        if (c == null || !s.ConsumerItems.TryGetValue(c.itemID, out var ctr)) continue;
                        if (ctr.Name != null) c.itemName = ctr.Name;
                        if (ctr.Description != null) c.itemDescription = ctr.Description;
                    }
                }
            }

            // 5. CharacterData_SO.characterDataEN (BEFORE ChangeLanguageData L1456 SelectLanguage!)
            var charSo = FiCharacterSo?.GetValue(gdm) as CharacterData_SO;
            if (charSo?.characterDataEN != null && s.Characters.Count > 0)
            {
                foreach (var ch in charSo.characterDataEN)
                {
                    if (ch == null || !s.Characters.TryGetValue(ch.itemID, out var ctr)) continue;
                    if (ctr.Name != null) ch.itemName = ctr.Name;
                    if (ctr.Description != null) ch.itemDescription = ctr.Description;
                    if (ch.skillInfor != null && ctr.SkillInfor.Count > 0)
                    {
                        for (int i = 0; i < ctr.SkillInfor.Count && i < ch.skillInfor.Count; i++)
                            if (!string.IsNullOrEmpty(ctr.SkillInfor[i])) ch.skillInfor[i] = ctr.SkillInfor[i];
                    }
                    if (ch.characterDetailsList != null && ctr.Details.Count > 0)
                    {
                        for (int i = 0; i < ctr.Details.Count && i < ch.characterDetailsList.Count; i++)
                            if (ch.characterDetailsList[i] != null && !string.IsNullOrEmpty(ctr.Details[i]))
                                ch.characterDetailsList[i].skillInfor = ctr.Details[i];
                    }
                }
            }

            // 6. EnemyData_SO.enemyNameListEN (BEFORE ChangeLanguageData L1466 ApplyEnemyNames!)
            //    CRITICAL: Match by enemyList[i].enemyID, NOT list index! ID 70 is absent in
            //    EnemyData_SO.enemyList, shifting IDs 71..78 down to list slots 70..77.
            var enemySo = FiEnemySo?.GetValue(gdm) as EnemyData_SO;
            if (enemySo?.enemyList != null && enemySo.enemyNameListEN != null && s.Enemies.Count > 0)
            {
                int mapped = 0;
                int count = Math.Min(enemySo.enemyList.Count, enemySo.enemyNameListEN.Count);
                for (int i = 0; i < count; i++)
                {
                    var en = enemySo.enemyList[i];
                    if (en == null) continue;
                    // Skip any uninitialized placeholder slot with default enemyID 0 after index 0.
                    if (i > 0 && en.enemyID == 0) continue;
                    if (s.Enemies.TryGetValue(en.enemyID, out string trName))
                    {
                        enemySo.enemyNameListEN[i] = trName;
                        mapped++;
                    }
                }
                Plugin.Log?.LogInfo($"[TR-Enemy] Mapped {mapped} enemy names by enemyID (enemyList={enemySo.enemyList.Count}, enemyNameListEN={enemySo.enemyNameListEN.Count}).");
            }

            // 7. InteractiveEvent_SO (slot 1 = EN): events + bloodRabbitVariant + rogueEndingChoiceLabels [126,128,132,150,166,175]
            if (gdm.allInteractiveEvents != null && gdm.allInteractiveEvents.Count > 1 && gdm.allInteractiveEvents[1] != null)
            {
                var ieSo = gdm.allInteractiveEvents[1];
                if (ieSo.interactiveEvents != null && s.InteractiveEvents.Count > 0)
                {
                    foreach (var ev in ieSo.interactiveEvents)
                    {
                        if (ev != null && s.InteractiveEvents.TryGetValue(ev.eventId, out var evTr))
                            ApplyEventTr(ev, evTr);
                    }
                }
                if (ieSo.bloodRabbitVariant != null && s.BloodRabbitVariant != null)
                {
                    ApplyEventTr(ieSo.bloodRabbitVariant, s.BloodRabbitVariant);
                }
                if (ieSo.rogueEndingChoiceLabels != null && s.RogueEndingChoiceLabels.Count > 0)
                {
                    foreach (var rec in ieSo.rogueEndingChoiceLabels)
                    {
                        if (rec == null || !s.RogueEndingChoiceLabels.TryGetValue(rec.eventId, out var labels)) continue;
                        if (rec.choices == null) continue;
                        for (int i = 0; i < labels.Count && i < rec.choices.Count; i++)
                            if (!string.IsNullOrEmpty(labels[i])) rec.choices[i] = labels[i];
                    }
                }
            }

            // 8. DeputyEventData_SO (slot 1 = EN)
            if (gdm.allDeputyEvents != null && gdm.allDeputyEvents.Count > 1 && gdm.allDeputyEvents[1]?.deputyEvents != null && s.DeputyEvents.Count > 0)
            {
                foreach (var de in gdm.allDeputyEvents[1].deputyEvents)
                {
                    if (de?.dialogs == null || !s.DeputyEvents.TryGetValue(de.eventId ?? string.Empty, out var lines)) continue;
                    foreach (var kv in lines)
                    {
                        if (kv.Key >= 0 && kv.Key < de.dialogs.Count && de.dialogs[kv.Key] != null)
                            de.dialogs[kv.Key].text = kv.Value;
                    }
                }
            }

            // 9. DeputyCharacterData_SO EN
            var depCharSo = FiDeputyCharSo?.GetValue(gdm) as DeputyCharacterData_SO;
            if (depCharSo?.deputyCharacterData != null && s.DeputyCharacters.Count > 0)
            {
                foreach (var dc in depCharSo.deputyCharacterData)
                {
                    if (dc != null && s.DeputyCharacters.TryGetValue(dc.characterID, out string tr))
                        dc.characterNameEN = tr;
                }
            }

            // 10. GameDeputySource_SO scene names EN (Ch03 is not copied by vanilla ChangeLanguageData)
            var gds = FiDeputySourceSo?.GetValue(gdm) as GameDeputySource_SO;
            if (gds != null)
            {
                ApplySceneNames(gds.senceNameDatas, s.SceneNamesDeputy);
                ApplySceneNames(gds.EXADDITION_Chapter01_SenceNameDatas, s.SceneNamesChapter01);
                if (s.SceneNamesChapter03.Count > 0)
                {
                    ApplySceneNames(gds.EXADDITION_Chapter03_SenceNameDatas, s.SceneNamesChapter03);
                    if (gds.EXADDITION_Chapter03_SenceNameDatas != null)
                    {
                        foreach (var sc in gds.EXADDITION_Chapter03_SenceNameDatas)
                            if (sc != null && s.SceneNamesChapter03.TryGetValue(sc.senceNameID, out string tr3))
                                sc.senceName = tr3;
                    }
                }
            }

            // 11. AyaInterview_SO_EN
            if (gdm.ayaInterview_SO_EN != null)
            {
                if (gdm.ayaInterview_SO_EN.AyaInterviewsData != null && s.AyaInterviews.Count > 0)
                {
                    foreach (var iv in gdm.ayaInterview_SO_EN.AyaInterviewsData)
                    {
                        if (iv?.interviewContents == null || !s.AyaInterviews.TryGetValue(iv.index, out var lines)) continue;
                        foreach (var kv in lines)
                            if (kv.Key >= 0 && kv.Key < iv.interviewContents.Count && iv.interviewContents[kv.Key] != null)
                                iv.interviewContents[kv.Key].content = kv.Value;
                    }
                }
                if (gdm.ayaInterview_SO_EN.theNewsLinkText != null && s.AyaNews.Count > 0)
                {
                    foreach (var kv in s.AyaNews)
                        if (kv.Key >= 0 && kv.Key < gdm.ayaInterview_SO_EN.theNewsLinkText.Count && gdm.ayaInterview_SO_EN.theNewsLinkText[kv.Key] != null)
                            gdm.ayaInterview_SO_EN.theNewsLinkText[kv.Key].content = kv.Value;
                }
            }

            // 12. PatchCard / PatchItem EN
            if (gdm.patchCardData_SO_EN?.patchCardDataList != null && s.PatchCards.Count > 0)
            {
                foreach (var pc in gdm.patchCardData_SO_EN.patchCardDataList)
                    if (pc != null && s.PatchCards.TryGetValue(pc.effectIndex, out string tr))
                        pc.cardDescription = tr;
            }
            if (gdm.patchItemData_SO_EN?.patchItems != null && s.PatchItems.Count > 0)
            {
                foreach (var pi in gdm.patchItemData_SO_EN.patchItems)
                {
                    if (pi == null || !s.PatchItems.TryGetValue(pi.id, out var tr)) continue;
                    if (tr.Name != null) pi.itemName = tr.Name;
                    if (tr.Description != null) pi.description = tr.Description;
                }
            }

            // 13. VoiceData_SO.voiceTextsEN
            var vso = FiVoiceSo?.GetValue(gdm) as VoiceData_SO;
            if (vso?.voiceTextsEN != null && s.VoiceLines.Count > 0)
            {
                foreach (var kv in s.VoiceLines)
                    if (kv.Key >= 0 && kv.Key < vso.voiceTextsEN.Count)
                        vso.voiceTextsEN[kv.Key] = kv.Value;
            }

            // 14. Single-language GameCDs (restored when switching away from slot 1)
            if (gdm.gameCDs != null && s.MusicCds.Count > 0)
            {
                foreach (var cd in gdm.gameCDs)
                    if (cd != null && s.MusicCds.TryGetValue(cd.CDID, out string tr))
                        cd.cdName = tr;
            }
        }

        private static void ApplyEventTr(InteractiveEvent ev, InteractiveEventTr tr)
        {
            if (ev.interactiveEventActions == null) return;
            foreach (var akv in tr.Actions)
            {
                int i = akv.Key;
                if (i < 0 || i >= ev.interactiveEventActions.Count) continue;
                var a = ev.interactiveEventActions[i];
                if (a == null) continue;
                if (akv.Value.Text != null) a.ActionTexts = akv.Value.Text;
                if (akv.Value.Choices.TryGetValue("choice1", out string c1) && a.actionJudgeAndGet != null)
                    a.actionJudgeAndGet.linkActionText = c1;
                if (akv.Value.Choices.TryGetValue("choice2", out string c2) && a.actionJudgeAndGet2 != null)
                    a.actionJudgeAndGet2.linkActionText = c2;
                if (akv.Value.Choices.TryGetValue("choice3", out string c3) && a.actionJudgeAndGet3 != null)
                    a.actionJudgeAndGet3.linkActionText = c3;
                if (akv.Value.Choices.TryGetValue("campfireReturn", out string cf) && a.campfireReturnChoice != null)
                    a.campfireReturnChoice.linkActionText = cf;
                else if (akv.Value.Choices.TryGetValue("campfire", out string cfLegacy) && a.campfireReturnChoice != null)
                    a.campfireReturnChoice.linkActionText = cfLegacy;
            }
        }

        private static void ApplySceneNames(List<SenceNameData> list, Dictionary<int, string> map)
        {
            if (list == null || map.Count == 0) return;
            foreach (var sc in list)
                if (sc != null && map.TryGetValue(sc.senceNameID, out string tr))
                    sc.senceNameEN = tr;
        }

        private static void RestoreOriginalSingleLangData(GameDataManager gdm)
        {
            if (gdm.gameCDs != null && OrigGameCds.Count > 0)
            {
                foreach (var cd in gdm.gameCDs)
                    if (cd != null && OrigGameCds.TryGetValue(cd.CDID, out string orig))
                        cd.cdName = orig;
            }
            var enemySo = FiEnemySo?.GetValue(gdm) as EnemyData_SO;
            if (enemySo?.enemyNameListEN != null && OrigEnemiesEn.Count > 0)
            {
                foreach (var kv in OrigEnemiesEn)
                    if (kv.Key >= 0 && kv.Key < enemySo.enemyNameListEN.Count)
                        enemySo.enemyNameListEN[kv.Key] = kv.Value;
            }

            // Cards, enemyActionCards, battleBuffs (slot 1 = EN)
            if (gdm.allCardDatas != null && gdm.allCardDatas.Count > 1 && gdm.allCardDatas[1] != null)
            {
                var cso = gdm.allCardDatas[1];
                if (cso.cardData != null && OrigCardsEn.Count > 0)
                    foreach (var c in cso.cardData)
                        if (c != null && OrigCardsEn.TryGetValue(c.itemID, out var o))
                        { c.itemName = o.Name; c.itemDescription = o.Desc; c.cardUnlockTip = o.Unlock; }
                if (cso.enemyActionCards != null && OrigEnemyActionsEn.Count > 0)
                    foreach (var kv in OrigEnemyActionsEn)
                        if (kv.Key >= 0 && kv.Key < cso.enemyActionCards.Count && cso.enemyActionCards[kv.Key] != null)
                        { cso.enemyActionCards[kv.Key].cardName = kv.Value.Name; cso.enemyActionCards[kv.Key].description = kv.Value.Desc; }
                if (cso.battleBuffs != null && OrigBattleBuffsEn.Count > 0)
                    foreach (var b in cso.battleBuffs)
                        if (b != null && OrigBattleBuffsEn.TryGetValue(b.buffID, out var o))
                        { b.battleName = o.Name; b.battleDescription = o.Desc; }
            }

            // Items (slot 1 = EN)
            if (gdm.allItemDatas != null && gdm.allItemDatas.Count > 1 && gdm.allItemDatas[1] != null)
            {
                var iso = gdm.allItemDatas[1];
                if (iso.keyItemsData != null && OrigKeyItemsEn.Count > 0)
                    foreach (var k in iso.keyItemsData)
                        if (k != null && OrigKeyItemsEn.TryGetValue(k.itemID, out var o))
                        { k.itemName = o.Name; k.itemDescription = o.Desc; }
                if (iso.consumerItemsData != null && OrigConsumerItemsEn.Count > 0)
                    foreach (var c in iso.consumerItemsData)
                        if (c != null && OrigConsumerItemsEn.TryGetValue(c.itemID, out var o))
                        { c.itemName = o.Name; c.itemDescription = o.Desc; }
            }

            // Characters EN
            var charSo = FiCharacterSo?.GetValue(gdm) as CharacterData_SO;
            if (charSo?.characterDataEN != null && OrigCharsEn.Count > 0)
            {
                foreach (var ch in charSo.characterDataEN)
                {
                    if (ch == null || !OrigCharsEn.TryGetValue(ch.itemID, out var o)) continue;
                    ch.itemName = o.Name;
                    ch.itemDescription = o.Desc;
                    if (ch.skillInfor != null && o.SkillInfor != null)
                        for (int i = 0; i < o.SkillInfor.Count && i < ch.skillInfor.Count; i++)
                            ch.skillInfor[i] = o.SkillInfor[i];
                    if (ch.characterDetailsList != null && o.Details != null)
                        for (int i = 0; i < o.Details.Count && i < ch.characterDetailsList.Count; i++)
                            if (ch.characterDetailsList[i] != null) ch.characterDetailsList[i].skillInfor = o.Details[i];
                }
            }

            // InteractiveEvent_SO (slot 1 = EN)
            if (gdm.allInteractiveEvents != null && gdm.allInteractiveEvents.Count > 1 && gdm.allInteractiveEvents[1] != null)
            {
                var ieSo = gdm.allInteractiveEvents[1];
                if (ieSo.interactiveEvents != null && OrigIeEventsEn.Count > 0)
                    foreach (var ev in ieSo.interactiveEvents)
                        if (ev != null && OrigIeEventsEn.TryGetValue(ev.eventId, out var snap))
                            RestoreEventActions(ev, snap);
                if (ieSo.bloodRabbitVariant != null && OrigBloodRabbitEn.Count > 0)
                    RestoreEventActions(ieSo.bloodRabbitVariant, OrigBloodRabbitEn);
                if (ieSo.rogueEndingChoiceLabels != null && OrigRogueEndingLabelsEn.Count > 0)
                    foreach (var rec in ieSo.rogueEndingChoiceLabels)
                        if (rec != null && rec.choices != null && OrigRogueEndingLabelsEn.TryGetValue(rec.eventId, out var o))
                            for (int i = 0; i < o.Count && i < rec.choices.Count; i++)
                                rec.choices[i] = o[i];
            }

            // DeputyEventData_SO (slot 1 = EN)
            if (gdm.allDeputyEvents != null && gdm.allDeputyEvents.Count > 1 && gdm.allDeputyEvents[1]?.deputyEvents != null && OrigDeputyEventsEn.Count > 0)
                foreach (var de in gdm.allDeputyEvents[1].deputyEvents)
                    if (de?.dialogs != null && OrigDeputyEventsEn.TryGetValue(de.eventId ?? string.Empty, out var o))
                        for (int i = 0; i < o.Count && i < de.dialogs.Count; i++)
                            if (de.dialogs[i] != null) de.dialogs[i].text = o[i];

            // DeputyCharacterData_SO EN
            var depCharSo = FiDeputyCharSo?.GetValue(gdm) as DeputyCharacterData_SO;
            if (depCharSo?.deputyCharacterData != null && OrigDeputyCharsEn.Count > 0)
                foreach (var dc in depCharSo.deputyCharacterData)
                    if (dc != null && OrigDeputyCharsEn.TryGetValue(dc.characterID, out string o))
                        dc.characterNameEN = o;

            // GameDeputySource_SO scene names (incl. Ch03 senceName!)
            var gds = FiDeputySourceSo?.GetValue(gdm) as GameDeputySource_SO;
            if (gds != null)
            {
                ApplySceneNames(gds.senceNameDatas, OrigSceneDeputyEn);
                ApplySceneNames(gds.EXADDITION_Chapter01_SenceNameDatas, OrigSceneCh01En);
                ApplySceneNames(gds.EXADDITION_Chapter03_SenceNameDatas, OrigSceneCh03En);
                if (gds.EXADDITION_Chapter03_SenceNameDatas != null && OrigSceneCh03Base.Count > 0)
                    foreach (var sc in gds.EXADDITION_Chapter03_SenceNameDatas)
                        if (sc != null && OrigSceneCh03Base.TryGetValue(sc.senceNameID, out string o3))
                            sc.senceName = o3;
            }

            // AyaInterview_SO_EN (prevents TR leak on missing _Sp fallback)
            if (gdm.ayaInterview_SO_EN != null)
            {
                if (gdm.ayaInterview_SO_EN.AyaInterviewsData != null && OrigAyaInterviewsEn.Count > 0)
                    foreach (var iv in gdm.ayaInterview_SO_EN.AyaInterviewsData)
                        if (iv?.interviewContents != null && OrigAyaInterviewsEn.TryGetValue(iv.index, out var o))
                            for (int i = 0; i < o.Count && i < iv.interviewContents.Count; i++)
                                if (iv.interviewContents[i] != null) iv.interviewContents[i].content = o[i];
                if (gdm.ayaInterview_SO_EN.theNewsLinkText != null && OrigAyaNewsEn.Count > 0)
                    foreach (var kv in OrigAyaNewsEn)
                        if (kv.Key >= 0 && kv.Key < gdm.ayaInterview_SO_EN.theNewsLinkText.Count && gdm.ayaInterview_SO_EN.theNewsLinkText[kv.Key] != null)
                            gdm.ayaInterview_SO_EN.theNewsLinkText[kv.Key].content = kv.Value;
            }

            // PatchCard / PatchItem EN (prevents TR leak on missing _Sp fallback)
            if (gdm.patchCardData_SO_EN?.patchCardDataList != null && OrigPatchCardsEn.Count > 0)
                foreach (var pc in gdm.patchCardData_SO_EN.patchCardDataList)
                    if (pc != null && OrigPatchCardsEn.TryGetValue(pc.effectIndex, out string o))
                        pc.cardDescription = o;
            if (gdm.patchItemData_SO_EN?.patchItems != null && OrigPatchItemsEn.Count > 0)
                foreach (var pi in gdm.patchItemData_SO_EN.patchItems)
                    if (pi != null && OrigPatchItemsEn.TryGetValue(pi.id, out var o))
                    { pi.itemName = o.Name; pi.description = o.Desc; }

            // VoiceData_SO.voiceTextsEN
            var vso = FiVoiceSo?.GetValue(gdm) as VoiceData_SO;
            if (vso?.voiceTextsEN != null && OrigVoiceEn.Count > 0)
            {
                vso.voiceTextsEN.Clear();
                vso.voiceTextsEN.AddRange(OrigVoiceEn);
            }
        }

        private static void RestoreReferenceAndKeywords(GameDataManager gdm)
        {
            var rtSo = FiRefTextSo?.GetValue(gdm) as ReferenceText_SO;
            if (rtSo?.referenceTexts_CN != null && OrigRefTextEn.Count > 0)
            {
                foreach (var r in rtSo.referenceTexts_CN)
                    if (r != null && OrigRefTextEn.TryGetValue(r.id, out string orig))
                        r.referenceTextEN = orig;
            }
            if (gdm.cardKeyWord_EN != null && OrigKeywordsEn.Count > 0)
            {
                gdm.cardKeyWord_EN.Clear();
                gdm.cardKeyWord_EN.AddRange(OrigKeywordsEn);
            }
            if (gdm.cardKeyWordInfo_EN != null && OrigKeywordInfoEn.Count > 0)
            {
                gdm.cardKeyWordInfo_EN.Clear();
                gdm.cardKeyWordInfo_EN.AddRange(OrigKeywordInfoEn);
            }
            if (gdm.CardUsedConditionInfo_EN != null && OrigUsedCondInfoEn.Count > 0)
            {
                gdm.CardUsedConditionInfo_EN.Clear();
                gdm.CardUsedConditionInfo_EN.AddRange(OrigUsedCondInfoEn);
            }
            if (gdm.conditionlist != null && gdm.conditionlist.Count > 1 && OrigUsedCondEn != null)
                gdm.conditionlist[1] = OrigUsedCondEn;
        }



        private static void RefreshOneTimeStartCaches(GameDataManager gdm)
        {
            foreach (var fb in Resources.FindObjectsOfTypeAll<ControlFastCardBag>())
            {
                if (fb == null || fb.fastBagTipText == null || gdm.bagBox_SO == null) continue;
                int id = (Singleton<Flan_BN.Controller.ControllerManager>.m_Instence != null &&
                          Singleton<Flan_BN.Controller.ControllerManager>.m_Instence.theControllerIsConnected) ? 363 : 120;
                fb.fastBagTipText.text = (gdm.GetReferenceText(id) ?? string.Empty).Replace("Value", gdm.bagBox_SO.fastBagMaxLimit.ToString());
            }
            foreach (var cs in Resources.FindObjectsOfTypeAll<ChapterSelect>())
            {
                if (cs != null && cs.tiptext != null)
                    cs.tiptext.text = gdm.GetReferenceText(130);
            }
            foreach (var sf in Resources.FindObjectsOfTypeAll<StartFinalChapterArea>())
            {
                if (sf == null) continue;
                if (sf.textTip != null) sf.textTip.text = gdm.GetReferenceText(327);
                if (sf.textTip02 != null) sf.textTip02.text = gdm.GetReferenceText(328);
            }
        }

        [HarmonyPatch(typeof(StaffAction), "InitStaff")]
        public static class StaffAction_InitStaff_Patch
        {
            public static void Prefix(StaffAction __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || __instance.theStaff == null || !Plugin.IsTurkish(gdm))
                    return;
                if (Plugin.Store != null && !string.IsNullOrEmpty(Plugin.Store.CreditsRoll))
                    __instance.theStaff.text = Plugin.Store.CreditsRoll;
            }
        }

        [HarmonyPatch(typeof(StoreUnit), "InitUnit")]
        public static class StoreUnit_InitUnit_Patch
        {
            public static void Postfix(StoreUnit __instance)
            {
                var gdm = Singleton<GameDataManager>.m_Instence;
                if (__instance == null || __instance.controllerTextTip == null || gdm == null) return;
                var tip = __instance.controllerTextTip;
                int id = tip.GetInstanceID();
                if (Plugin.IsTurkish(gdm))
                {
                    if (!OrigStaticTmps.ContainsKey(id))
                        OrigStaticTmps[id] = (tip, tip.text);
                    string tr = gdm.GetReferenceText(81);
                    if (!string.IsNullOrEmpty(tr)) tip.text = tr;
                }
                else if (OrigStaticTmps.TryGetValue(id, out var saved) && saved.Text != null)
                {
                    tip.text = saved.Text;
                }
            }
        }

        private static string GetParentChain(Transform tr, int levels)
        {
            if (tr == null) return string.Empty;
            var parts = new List<string>(levels);
            var cur = tr.parent;
            for (int i = 0; i < levels && cur != null; i++)
            {
                parts.Add(cur.name ?? string.Empty);
                cur = cur.parent;
            }
            return string.Join("/", parts);
        }

        private static bool MatchesStaticGuard(string key, TMP_Text t, string origText)
        {
            string parents = GetParentChain(t.transform, 3);
            string txt = origText ?? string.Empty;
            switch (key)
            {
                case "LackTip":
                    return txt.IndexOf("灵感不足", StringComparison.Ordinal) >= 0 ||
                           parents.IndexOf("PatchStoreAction", StringComparison.Ordinal) >= 0;
                case "NewsTip":
                    return string.Equals(txt, "NEWS!", StringComparison.Ordinal) ||
                           parents.IndexOf("News", StringComparison.Ordinal) >= 0;
                case "New":
                    return txt.StartsWith("New!", StringComparison.Ordinal) ||
                           txt.StartsWith("新", StringComparison.Ordinal) ||
                           parents.IndexOf("PatchStoreUnit", StringComparison.Ordinal) >= 0;
                case "VoidTip":
                    return string.Equals(txt, "空", StringComparison.Ordinal) ||
                           parents.IndexOf("EndAction", StringComparison.Ordinal) >= 0;
                case "NewTip":
                    return string.Equals(txt, "New!", StringComparison.Ordinal) ||
                           parents.IndexOf("UpLevel", StringComparison.Ordinal) >= 0;
                default:
                    return false;
            }
        }

        private static void RestoreStaticSceneTexts()
        {
            if (OrigStaticTmps.Count > 0)
            {
                foreach (var kv in OrigStaticTmps)
                {
                    if (kv.Value.Comp != null && kv.Value.Text != null)
                        kv.Value.Comp.text = kv.Value.Text;
                }
                OrigStaticTmps.Clear();
            }
            if (_creditsComp != null && _origCreditsText != null)
            {
                _creditsComp.text = _origCreditsText;
            }
        }

        private static void ApplyStaticSceneTexts(GameDataManager gdm)
        {
            if (Plugin.Store == null) return;
            bool hasStatic = Plugin.Store.StaticSceneTexts.Count > 0;
            bool hasCredits = !string.IsNullOrEmpty(Plugin.Store.CreditsRoll);
            string buyTr = gdm != null ? gdm.GetReferenceText(81) : null;

            var allTmp = Resources.FindObjectsOfTypeAll<TMP_Text>();
            if (allTmp == null) return;
            foreach (var t in allTmp)
            {
                if (t == null || t.gameObject == null) continue;
                int iid = t.GetInstanceID();
                string key = t.gameObject.name;

                if (hasStatic && Plugin.Store.StaticSceneTexts.TryGetValue(key, out string tr) &&
                    MatchesStaticGuard(key, t, OrigStaticTmps.TryGetValue(iid, out var existing) ? existing.Text : t.text))
                {
                    if (!OrigStaticTmps.ContainsKey(iid)) OrigStaticTmps[iid] = (t, t.text);
                    t.text = tr;
                }
                else if (!string.IsNullOrEmpty(buyTr) &&
                         string.Equals(t.text, "购买", StringComparison.Ordinal) &&
                         GetParentChain(t.transform, 2).IndexOf("ControllerTip", StringComparison.Ordinal) >= 0 &&
                         GetParentChain(t.transform, 3).IndexOf("StoreUnit", StringComparison.Ordinal) >= 0)
                {
                    if (!OrigStaticTmps.ContainsKey(iid)) OrigStaticTmps[iid] = (t, t.text);
                    t.text = buyTr;
                }
                else if (hasCredits && string.Equals(key, "staff", StringComparison.Ordinal) &&
                         t.text != null && t.text.IndexOf("Geism", StringComparison.Ordinal) >= 0)
                {
                    if (_origCreditsText == null)
                    {
                        _creditsComp = t;
                        _origCreditsText = t.text;
                    }
                    t.text = Plugin.Store.CreditsRoll;
                }
            }
        }
    }
}
