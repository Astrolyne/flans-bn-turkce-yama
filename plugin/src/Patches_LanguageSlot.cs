using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Flan_BN.GameSaveLoad;
using Flan_BN.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FlansBN.Turkish
{
    /// <summary>
    /// Adds Turkish as a dedicated 7th language slot (currentLangauge == 6),
    /// keeping vanilla slots 0..5 (CN, EN, JP, KR, RUS, Sp) 100% original and untouched.
    /// </summary>
    public static class Patches_LanguageSlot
    {
        private static bool _bagBookResized;
        private static bool _loggedOptionItems;
        private static bool _loggedOptionClone;

        private static readonly FieldInfo FiLangList = AccessTools.Field(typeof(OpitionCanvasHandle), "langagueList");
        private static readonly FieldInfo FiTempIdx = AccessTools.Field(typeof(OpitionCanvasHandle), "currentSelectTempleIndex");
        private static readonly FieldInfo FiCurLang = AccessTools.Field(typeof(GameDataManager), "currentLangauge");
        private static readonly FieldInfo FiBagOrderWords = AccessTools.Field(typeof(BagBookSpread2).GetNestedType("OrderHeader", BindingFlags.NonPublic), "Words");
        private static readonly FieldInfo FiSpread1ProfileLabels = AccessTools.Field(typeof(BagBookSpread1), "ProfileLabels");
        private static readonly FieldInfo FiSpread1BackLabels = AccessTools.Field(typeof(BagBookSpread1), "BackLabels");
        private static readonly FieldInfo FiSpread1LinkedLabels = AccessTools.Field(typeof(BagBookSpread1), "LinkedLabels");
        private static readonly FieldInfo FiSpread1NoCards = AccessTools.Field(typeof(BagBookSpread1), "NoCards");

        private static readonly MethodInfo MiGetMaxLangIdx = AccessTools.Method(typeof(Patches_LanguageSlot), nameof(GetMaxLanguageIndex));
        private static readonly MethodInfo MiGetLangCount = AccessTools.Method(typeof(Patches_LanguageSlot), nameof(GetLanguageCount));
        private static readonly MethodInfo MiMapSpriteIdx = AccessTools.Method(typeof(Patches_LanguageSlot), nameof(MapSpriteLangIndex));

        public static int GetLanguageCount(OpitionCanvasHandle opt)
        {
            if (opt?.langagueList != null && opt.langagueList.Count > 0)
                return opt.langagueList.Count;
            return Plugin.TurkishLangIndex + 1;
        }

        public static int GetMaxLanguageIndex(OpitionCanvasHandle opt)
        {
            int count = GetLanguageCount(opt);
            return count > 0 ? count - 1 : Plugin.TurkishLangIndex;
        }

        public static int MapSpriteLangIndex(int langIndex)
        {
            return langIndex == Plugin.TurkishLangIndex ? 1 : langIndex;
        }

        internal static void EnsureBagBookSlot6()
        {
            if (_bagBookResized || Plugin.Store == null) return;
            try
            {
                bool allOk = true;
                if (FiBagOrderWords != null)
                {
                    var arr = FiBagOrderWords.GetValue(null) as string[][];
                    if (arr != null && arr.Length <= Plugin.TurkishLangIndex)
                    {
                        var next = new string[Plugin.TurkishLangIndex + 1][];
                        for (int i = 0; i < arr.Length; i++) next[i] = arr[i];
                        // Preserve vanilla fallback behavior for slot 5 (Spanish) using EN words.
                        if (next.Length > 5 && next[5] == null && arr.Length > 1 && arr[1] != null)
                            next[5] = (string[])arr[1].Clone();
                        if (Plugin.Store.BagBookOrderWords.Count == 8)
                            next[Plugin.TurkishLangIndex] = Plugin.Store.BagBookOrderWords.ToArray();
                        else if (arr.Length > 1 && arr[1] != null)
                            next[Plugin.TurkishLangIndex] = (string[])arr[1].Clone();
                        FiBagOrderWords.SetValue(null, next);
                    }
                }
                else allOk = false;

                allOk &= ExtendSpread1Array(FiSpread1ProfileLabels, "BagBookSpread1.ProfileLabels");
                allOk &= ExtendSpread1Array(FiSpread1BackLabels, "BagBookSpread1.BackLabels");
                allOk &= ExtendSpread1Array(FiSpread1LinkedLabels, "BagBookSpread1.LinkedLabels");
                allOk &= ExtendSpread1Array(FiSpread1NoCards, "BagBookSpread1.NoCards");

                _bagBookResized = allOk;
                Plugin.Log?.LogInfo($"[TR-LangSlot] BagBook slot {Plugin.TurkishLangIndex} ready (ok={allOk}).");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError("[TR-LangSlot] EnsureBagBookSlot6 failed: " + ex);
            }
        }

        private static bool ExtendSpread1Array(FieldInfo fi, string storeKey)
        {
            if (fi == null) return false;
            var arr = fi.GetValue(null) as string[];
            if (arr == null) return false;
            if (arr.Length > Plugin.TurkishLangIndex) return true;

            var next = new string[Plugin.TurkishLangIndex + 1];
            for (int i = 0; i < arr.Length; i++) next[i] = arr[i];
            if (Plugin.Store.InlineStrings.TryGetValue(storeKey, out string tr) && !string.IsNullOrEmpty(tr))
                next[Plugin.TurkishLangIndex] = tr;
            else
                next[Plugin.TurkishLangIndex] = arr.Length > 1 ? arr[1] : string.Empty;

            fi.SetValue(null, next);
            return true;
        }

        internal static void EnsureTurkishLanguageOption(OpitionCanvasHandle opt)
        {
            if (opt == null || opt.langagueList == null || opt.langagueList.Count < 2) return;
            string label = Plugin.Store?.Config?.LanguageButtonLabel ?? "Türkçe";

            if (!_loggedOptionItems)
            {
                _loggedOptionItems = true;
                var sb = new System.Text.StringBuilder();
                sb.Append($"[TR-LangSlot] Initial langagueList Count={opt.langagueList.Count}: ");
                for (int i = 0; i < opt.langagueList.Count; i++)
                {
                    var item = opt.langagueList[i];
                    if (item == null) { sb.Append($"[{i}]=null; "); continue; }
                    var pos = item.transform.localPosition;
                    var comps = item.GetComponents<Component>();
                    var cn = new List<string>(comps.Length);
                    foreach (var c in comps) if (c != null) cn.Add(c.GetType().Name);
                    sb.Append($"[{i}] '{item.name}' text='{item.text}' active={item.gameObject.activeSelf} pos=({pos.x:0.#},{pos.y:0.#}) comps=[{string.Join(",", cn)}]; ");
                }
                Plugin.Log?.LogInfo(sb.ToString());
            }

            if (opt.langagueList.Count > Plugin.TurkishLangIndex && opt.langagueList[Plugin.TurkishLangIndex] != null)
            {
                opt.langagueList[Plugin.TurkishLangIndex].text = label;
                return;
            }

            // If a list ever had fewer than 6 entries, only append directly when count == 6 to preserve exact indices.
            if (opt.langagueList.Count != Plugin.TurkishLangIndex)
            {
                Plugin.Log?.LogWarning($"[TR-LangSlot] Unexpected langagueList.Count={opt.langagueList.Count}; expected {Plugin.TurkishLangIndex} before cloning Turkish slot.");
                return;
            }

            try
            {
                var templateTmp = opt.langagueList[1] ?? opt.langagueList[0];
                if (templateTmp == null) return;

                // Each langagueList[i] is a child 'Text (TMP)' inside a clickable row GameObject (CN/EN/JP/KR/RUS/SP) holding Image + Button.
                Transform row0 = opt.langagueList[0]?.transform.parent;
                Transform row1 = opt.langagueList[1]?.transform.parent;
                Transform templateRow = templateTmp.transform.parent;
                Transform listContainer = (opt.langagueRect != null) ? opt.langagueRect.transform : templateRow?.parent;

                bool cloneParentRow = templateRow != null && listContainer != null && templateRow.parent == listContainer && row0 != row1;
                GameObject sourceGo = cloneParentRow ? templateRow.gameObject : templateTmp.gameObject;
                Transform targetParent = cloneParentRow ? listContainer : templateTmp.transform.parent;

                var cloneGo = UnityEngine.Object.Instantiate(sourceGo, targetParent);
                cloneGo.name = cloneParentRow ? "TR" : "Turkish_LangOption_TR";
                cloneGo.SetActive(true);

                // Match vanilla vertical step (CN=0, EN=-25, JP=-50, KR=-75, RUS=-100, SP=-125 -> TR=-150; matches langagueRect.DOLocalMoveY(25 * idx)).
                Vector3 basePos = (cloneParentRow && row0 != null) ? row0.localPosition : sourceGo.transform.localPosition;
                Vector3 step = (cloneParentRow && row0 != null && row1 != null)
                    ? (row1.localPosition - row0.localPosition)
                    : new Vector3(0f, -25f, 0f);
                cloneGo.transform.localPosition = basePos + step * Plugin.TurkishLangIndex;
                cloneGo.transform.localRotation = sourceGo.transform.localRotation;
                cloneGo.transform.localScale = sourceGo.transform.localScale;
                cloneGo.transform.SetAsLastSibling();

                var tmp = cloneParentRow
                    ? cloneGo.GetComponentInChildren<TextMeshProUGUI>(true)
                    : cloneGo.GetComponent<TextMeshProUGUI>();
                if (tmp == null)
                {
                    Plugin.Log?.LogError("[TR-LangSlot] Cloned language option has no TextMeshProUGUI.");
                    UnityEngine.Object.Destroy(cloneGo);
                    return;
                }
                tmp.gameObject.SetActive(true);
                tmp.text = label;
                bool selected = Plugin.IsTurkish();
                tmp.color = selected ? new Color(1f, 1f, 1f, 1f) : new Color(0.3f, 0.3f, 0.3f, 1f);

                // Rebind click handlers on the cloned row so clicking TR selects slot 6 instead of slot 1.
                var btn = cloneGo.GetComponent<Button>();
                if (btn != null)
                {
                    int pCount = btn.onClick.GetPersistentEventCount();
                    for (int i = 0; i < pCount; i++)
                        btn.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
                    btn.onClick.RemoveAllListeners();
                    btn.interactable = true;
                    btn.onClick.AddListener(() => opt.SelectLanguage(Plugin.TurkishLangIndex));
                }

                var trigger = cloneGo.GetComponent<EventTrigger>();
                if (trigger != null)
                {
                    if (trigger.triggers == null)
                        trigger.triggers = new List<EventTrigger.Entry>();
                    trigger.triggers.RemoveAll(e => e != null && (e.eventID == EventTriggerType.PointerClick || e.eventID == EventTriggerType.Submit));
                    var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
                    entry.callback.AddListener(_ => opt.SelectLanguage(Plugin.TurkishLangIndex));
                    trigger.triggers.Add(entry);
                }

                opt.langagueList.Add(tmp);

                if (!_loggedOptionClone)
                {
                    _loggedOptionClone = true;
                    var p = cloneGo.transform.localPosition;
                    Plugin.Log?.LogInfo($"[TR-LangSlot] Cloned row={cloneParentRow} go='{cloneGo.name}' langagueList[{Plugin.TurkishLangIndex}]='{label}' pos=({p.x:0.#},{p.y:0.#}) btn={btn != null} trigger={trigger != null} newCount={opt.langagueList.Count}.");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError("[TR-LangSlot] EnsureTurkishLanguageOption failed: " + ex);
            }
        }

        // --- Ensure slot 6 exists BEFORE SaveLoadManager validates thelanguageIndex ---

        [HarmonyPatch(typeof(SaveLoadManager), "LoadGameSettings")]
        public static class SaveLoadManager_LoadGameSettings_Patch
        {
            public static void Prefix()
            {
                EnsureTurkishLanguageOption(Singleton<OpitionCanvasHandle>.m_Instence);
            }
        }

        [HarmonyPatch(typeof(OpitionCanvasHandle), "Start")]
        public static class OpitionCanvasHandle_Start_Patch
        {
            public static void Prefix(OpitionCanvasHandle __instance)
            {
                EnsureTurkishLanguageOption(__instance);
            }
        }

        [HarmonyPatch(typeof(OpitionCanvasHandle), "SelectLanguage")]
        public static class OpitionCanvasHandle_SelectLanguage_SlotPatch
        {
            public static void Prefix(OpitionCanvasHandle __instance)
            {
                EnsureTurkishLanguageOption(__instance);
            }
        }

        [HarmonyPatch(typeof(OpitionCanvasHandle), "SelectLanguageAction")]
        public static class OpitionCanvasHandle_SelectLanguageAction_SlotPatch
        {
            public static void Postfix(int languageIndex)
            {
                if (languageIndex == Plugin.TurkishLangIndex)
                    Settings.textSpeed = 16f;
            }
        }

        // --- Update hardcoded loop upper bound 6 -> langagueList.Count in ChangeMenu / UImove ---

        private static IEnumerable<CodeInstruction> TranspileLangLoopCount(IEnumerable<CodeInstruction> instructions, string methodName)
        {
            var list = new List<CodeInstruction>(instructions);
            int patched = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].opcode == OpCodes.Ldc_I4_6 && i + 1 < list.Count &&
                    (list[i + 1].opcode == OpCodes.Blt || list[i + 1].opcode == OpCodes.Blt_S))
                {
                    bool nearLangList = false;
                    int lo = Math.Max(0, i - 14);
                    int hi = Math.Min(list.Count - 1, i + 10);
                    for (int j = lo; j <= hi; j++)
                    {
                        if (list[j].operand is FieldInfo fi && fi == FiLangList)
                        {
                            nearLangList = true;
                            break;
                        }
                    }
                    if (nearLangList)
                    {
                        list[i].opcode = OpCodes.Ldarg_0;
                        list[i].operand = null;
                        list.Insert(i + 1, new CodeInstruction(OpCodes.Call, MiGetLangCount));
                        patched++;
                        i++;
                    }
                }
            }
            Plugin.Log?.LogInfo($"[TR-LangSlot] Transpiled {methodName}: loopCount={patched}");
            return list;
        }

        [HarmonyPatch(typeof(OpitionCanvasHandle), "ChangeMenu")]
        public static class OpitionCanvasHandle_ChangeMenu_Patch
        {
            public static void Prefix(OpitionCanvasHandle __instance) => EnsureTurkishLanguageOption(__instance);

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
                => TranspileLangLoopCount(instructions, "ChangeMenu");
        }

        [HarmonyPatch(typeof(OpitionCanvasHandle), "UImove")]
        public static class OpitionCanvasHandle_UImove_Patch
        {
            public static void Prefix(OpitionCanvasHandle __instance) => EnsureTurkishLanguageOption(__instance);

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
                => TranspileLangLoopCount(instructions, "UImove");
        }

        // --- Update hardcoded wrap limit 5 -> langagueList.Count - 1 for W/S and controller ---

        private static IEnumerable<CodeInstruction> TranspileLangWrapMax(IEnumerable<CodeInstruction> instructions, string methodName)
        {
            var list = new List<CodeInstruction>(instructions);
            int patched = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].opcode != OpCodes.Ldc_I4_5) continue;

                bool isAssignMax = (i + 1 < list.Count && list[i + 1].opcode == OpCodes.Stfld && list[i + 1].operand is FieldInfo fi1 && fi1 == FiTempIdx);
                bool isCompareMax = (i > 0 && list[i - 1].opcode == OpCodes.Ldfld && list[i - 1].operand is FieldInfo fi2 && fi2 == FiTempIdx &&
                                     i + 1 < list.Count && (list[i + 1].opcode == OpCodes.Ble || list[i + 1].opcode == OpCodes.Ble_S ||
                                                            list[i + 1].opcode == OpCodes.Bgt || list[i + 1].opcode == OpCodes.Bgt_S));

                if (isAssignMax || isCompareMax)
                {
                    list[i].opcode = OpCodes.Ldarg_0;
                    list[i].operand = null;
                    list.Insert(i + 1, new CodeInstruction(OpCodes.Call, MiGetMaxLangIdx));
                    patched++;
                    i++;
                }
            }
            Plugin.Log?.LogInfo($"[TR-LangSlot] Transpiled {methodName}: wrapMax={patched}");
            return list;
        }

        [HarmonyPatch(typeof(OpitionCanvasHandle), "KeyBoradLogicInMainMenu")]
        public static class OpitionCanvasHandle_KeyBoradLogicInMainMenu_Patch
        {
            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
                => TranspileLangWrapMax(instructions, "KeyBoradLogicInMainMenu");
        }

        [HarmonyPatch(typeof(OpitionCanvasHandle), "ControllerLogicInMainMenu")]
        public static class OpitionCanvasHandle_ControllerLogicInMainMenu_Patch
        {
            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
                => TranspileLangWrapMax(instructions, "ControllerLogicInMainMenu");
        }

        // --- Main menu language cycle button: 0 -> 1 -> 2 -> 3 -> 4 -> 6 -> 0 (skipping unfinished 5=Sp like vanilla) ---

        [HarmonyPatch(typeof(NewMainMenuButton), "ClickEffects")]
        public static class NewMainMenuButton_ClickEffects_Patch
        {
            public static bool Prefix(NewMainMenuButton __instance)
            {
                if (__instance == null || __instance.ButtonEffectIndex != 11) return true;
                var gdm = Singleton<GameDataManager>.m_Instence;
                var opt = __instance.optionCanvasHandle ?? Singleton<OpitionCanvasHandle>.m_Instence;
                if (gdm == null || opt == null) return true;

                int cur = gdm.currentLangauge;
                int next = cur switch
                {
                    0 => 1,
                    1 => 2,
                    2 => 3,
                    3 => 4,
                    4 => Plugin.TurkishLangIndex,
                    Plugin.TurkishLangIndex => 0,
                    _ => 0
                };
                gdm.currentLangauge = next;
                opt.SelectLanguage(next);
                opt.OnSettingChanged();
                Singleton<SaveLoadManager>.m_Instence?.SaveGameSettings();
                return false;
            }
        }

        // --- GameDataManager.GetLanguageName(6) ---

        [HarmonyPatch(typeof(GameDataManager), "GetLanguageName")]
        public static class GameDataManager_GetLanguageName_Patch
        {
            public static bool Prefix(int langIndex, ref string __result)
            {
                if (langIndex == Plugin.TurkishLangIndex)
                {
                    __result = Plugin.Store?.Config?.LanguageButtonLabel ?? "Türkçe";
                    return false;
                }
                return true;
            }
        }

        // --- RogueText & BagBookKit properties for slot 6 ---

        [HarmonyPatch]
        public static class RogueText_Translated_Patch
        {
            private static MethodBase TargetMethod()
                => AccessTools.PropertyGetter(AccessTools.TypeByName("RogueText"), "Translated");

            public static void Postfix(ref bool __result)
            {
                if (Plugin.IsTurkish()) __result = true;
            }
        }

        [HarmonyPatch]
        public static class RogueText_IsWestern_Patch
        {
            private static MethodBase TargetMethod()
                => AccessTools.PropertyGetter(AccessTools.TypeByName("RogueText"), "IsWestern");

            public static void Postfix(ref bool __result)
            {
                if (Plugin.IsTurkish()) __result = true;
            }
        }

        [HarmonyPatch]
        public static class BagBookKit_UsesWordWrap_Patch
        {
            private static MethodBase TargetMethod()
                => AccessTools.PropertyGetter(typeof(BagBookKit), "UsesWordWrap");

            public static void Postfix(ref bool __result)
            {
                if (BagBookKit.LanguageProvider() == Plugin.TurkishLangIndex) __result = true;
            }
        }

        // --- AyaBackAction & AyaInterViewAction guards for slot 6 ---

        [HarmonyPatch(typeof(AyaBackAction), "InitAction")]
        public static class AyaBackAction_InitAction_SlotPatch
        {
            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var list = new List<CodeInstruction>(instructions);
                int patched = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].opcode == OpCodes.Ldfld && list[i].operand is FieldInfo fi && fi == FiCurLang)
                    {
                        list.Insert(i + 1, new CodeInstruction(OpCodes.Call, MiMapSpriteIdx));
                        patched++;
                        i++;
                    }
                }
                Plugin.Log?.LogInfo($"[TR-LangSlot] Transpiled AyaBackAction.InitAction: spriteMap={patched}");
                return list;
            }
        }

        [HarmonyPatch(typeof(AyaInterViewAction), "UpdateText_Anima_00")]
        public static class AyaInterViewAction_UpdateText_Anima_00_SlotPatch
        {
            [HarmonyPriority(Priority.First)]
            public static void Postfix(AyaInterViewAction __instance)
            {
                if (__instance == null || !Plugin.IsTurkish()) return;
                if (__instance.enSprites == null || __instance.enSprites.Count < 3) return;
                if (__instance.image_00 != null) { __instance.image_00.sprite = __instance.enSprites[0]; TexturePatchManager.ApplyToImage(__instance.image_00); }
                if (__instance.image_01 != null) { __instance.image_01.sprite = __instance.enSprites[1]; TexturePatchManager.ApplyToImage(__instance.image_01); }
                if (__instance.image_02 != null) { __instance.image_02.sprite = __instance.enSprites[2]; TexturePatchManager.ApplyToImage(__instance.image_02); }
            }
        }
    }
}
