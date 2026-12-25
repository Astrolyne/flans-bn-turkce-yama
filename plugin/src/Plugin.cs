using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace FlansBN.Turkish
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "tr.flansbn.turkish";
        public const string PluginName = "Flan's BN Turkce Yama";
        public const string PluginVersion = "1.0.0";
        public const int TurkishLangIndex = 6;

        internal static bool IsTurkish(GameDataManager gdm = null)
        {
            var inst = gdm ?? Singleton<GameDataManager>.m_Instence;
            return inst != null && inst.currentLangauge == TurkishLangIndex;
        }

        internal static ManualLogSource Log;
        internal static TranslationStore Store;
        internal static string PluginDir;
        internal static string TrDir;

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            try
            {
                PluginDir = Path.GetDirectoryName(Info.Location) ?? string.Empty;
                TrDir = Path.Combine(PluginDir, "tr");

                var cfg = TranslationStore.LoadConfigOnly(TrDir, Log);
                if (!cfg.Enabled)
                {
                    Store = new TranslationStore(cfg);
                    Log.LogInfo("[TR] config.json enabled=false -> plugin passive (packs/overlays skipped).");
                    return;
                }

                Store = TranslationStore.LoadAll(TrDir, Log, cfg);
                TexturePatchManager.LoadManifest(Path.Combine(PluginDir, "overlays"));

                // Synchronous Harmony patching inside Awake() guarantees ChangeLanguageData Prefix runs before boot.
                _harmony = new Harmony(PluginGuid);
                _harmony.PatchAll(typeof(Plugin).Assembly);
                Patches_LanguageSlot.EnsureBagBookSlot6();

                SceneManager.sceneLoaded += OnSceneLoaded;

                FontFallbackManager.ApplyAllLoadedFonts("Awake");

                Log.LogInfo($"[TR] v{PluginVersion} ready | packs={Store.LoadedPackCount} rt={Store.ReferenceTexts.Count} cards={Store.Cards.Count} eact={Store.EnemyActions.Count} buffs={Store.BattleBuffs.Count} keys={Store.KeyItems.Count} cons={Store.ConsumerItems.Count} chars={Store.Characters.Count} enemies={Store.Enemies.Count} ie={Store.InteractiveEvents.Count} recl={Store.RogueEndingChoiceLabels.Count} de={Store.DeputyEvents.Count}");
            }
            catch (Exception ex)
            {
                Log.LogError("[TR] Awake failed: " + ex);
            }
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            try { _harmony?.UnpatchSelf(); } catch { }
            try { Patches_TextAndLayout.ClearCaches(); } catch { }
            try { Patches_RogueAudit.ClearCaches(); } catch { }
            try { TexturePatchManager.Dispose(); } catch { }
            try { TurkishGlyphSynthesizer.Dispose(); } catch { }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            try
            {
                Log.LogInfo($"[TR] Scene loaded: {scene.name} (index={scene.buildIndex}, mode={mode})");
                FontFallbackManager.ApplyAllLoadedFonts("scene:" + scene.name);
                Patches_Language.RefreshSceneUiIfTurkish(scene.name);
                TexturePatchManager.ApplySceneImages();
            }
            catch (Exception ex)
            {
                Log.LogWarning("[TR] OnSceneLoaded error: " + ex.Message);
            }
        }
    }
}
