using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlansBN.SecretTurkish
{
    internal sealed class SecretTrData
    {
        public Dictionary<int, string> ReferenceTexts { get; } = new Dictionary<int, string>();
        public Dictionary<int, Dictionary<int, string>> Events { get; } = new Dictionary<int, Dictionary<int, string>>();
        public Dictionary<string, string> SceneStaticTexts { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public string SpecialEndText { get; set; }

        public static SecretTrData Load(string path, ManualLogSource log)
        {
            var data = new SecretTrData();
            if (!File.Exists(path))
            {
                log.LogWarning("[SecretTR] Pack not found: " + path);
                return data;
            }
            try
            {
                var root = JObject.Parse(File.ReadAllText(path));
                if (root["referenceTexts"] is JObject rts)
                {
                    foreach (var p in rts.Properties())
                    {
                        if (int.TryParse(p.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                        {
                            string v = p.Value?.ToString();
                            if (!string.IsNullOrEmpty(v)) data.ReferenceTexts[id] = v;
                        }
                    }
                }
                if (root["events"] is JObject evs)
                {
                    foreach (var ep in evs.Properties())
                    {
                        if (!int.TryParse(ep.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int eid)) continue;
                        if (!(ep.Value is JObject linesObj)) continue;
                        var lines = new Dictionary<int, string>();
                        foreach (var lp in linesObj.Properties())
                        {
                            if (int.TryParse(lp.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx))
                            {
                                string v = lp.Value?.ToString();
                                if (!string.IsNullOrEmpty(v)) lines[idx] = v;
                            }
                        }
                        data.Events[eid] = lines;
                    }
                }
                if (root["sceneStaticTexts"] is JObject sst)
                {
                    foreach (var p in sst.Properties())
                    {
                        string v = p.Value?.ToString();
                        if (!string.IsNullOrEmpty(v)) data.SceneStaticTexts[p.Name] = v;
                    }
                }
                string endTxt = root["specialEndText"]?.ToString();
                if (!string.IsNullOrEmpty(endTxt)) data.SpecialEndText = endTxt;
            }
            catch (Exception ex)
            {
                log.LogError("[SecretTR] Failed to load pack: " + ex);
            }
            return data;
        }
    }

    // Pure Unity MonoBehaviour lifecycle (NO Harmony/MonoMod) so paths containing U+2018 ('Flan‘s BN')
    // never trigger Mono's get_code_base byte-conversion ExecutionEngineException!
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "tr.flansbn.secret.turkish";
        public const string PluginName = "Flan's BN Secret Room Turkce Yama";
        public const string PluginVersion = "1.0.0";
        public const int TurkishLangIndex = 6;

        private const string GlyphProbe = "ÇçĞğİıÖöŞşÜüÂâÎîÛû“”‘’…—–«»×《》◇☆";

        internal static ManualLogSource Log;
        internal static SecretTrData Data;

        private bool _settingsReady;
        private bool _passiveNonTurkish;
        private bool _dataApplied;
        private bool _fontsVerifiedOnce;
        private bool _specialEndPatched;
        private bool _pendingSceneStaticSweep;
        private float _nextSweepTime;
        private string _lastSceneName = string.Empty;

        private void Awake()
        {
            Log = Logger;
            try
            {
                string dir = Path.GetDirectoryName(Info.Location) ?? string.Empty;
                string jsonPath = Path.Combine(dir, "tr", "secret_room.json");
                Data = SecretTrData.Load(jsonPath, Log);

                SceneManager.sceneLoaded += OnSceneLoaded;
                Log.LogInfo($"[SecretTR] v{PluginVersion} ready (no-Harmony mode) | rt={Data.ReferenceTexts.Count} ev={Data.Events.Count} static={Data.SceneStaticTexts.Count}");
            }
            catch (Exception ex)
            {
                Log.LogError("[SecretTR] Awake failed: " + ex);
            }
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            try { SecretTurkishGlyphSynthesizer.Dispose(); } catch { }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            try
            {
                _lastSceneName = scene.name ?? string.Empty;
                _pendingSceneStaticSweep = true;
                _nextSweepTime = 0f;
                Log.LogInfo($"[SecretTR] Scene loaded: {_lastSceneName} (index={scene.buildIndex}, mode={mode})");
                TryApplyAll("scene:" + _lastSceneName);
            }
            catch (Exception ex)
            {
                Log.LogWarning("[SecretTR] OnSceneLoaded error: " + ex.Message);
            }
        }

        private void Update()
        {
            // Once settings confirm non-Turkish, stay completely idle.
            if (_passiveNonTurkish) return;

            // Stop periodic FindObjectsOfTypeAll sweeps once data, fonts, special text, and current scene are all applied!
            if (_settingsReady && _dataApplied && _fontsVerifiedOnce && _specialEndPatched && !_pendingSceneStaticSweep)
                return;

            if (Time.unscaledTime < _nextSweepTime) return;
            _nextSweepTime = Time.unscaledTime + 0.2f;

            try
            {
                TryApplyAll("sweep");
            }
            catch (Exception ex)
            {
                Log.LogWarning("[SecretTR] Update sweep error: " + ex.Message);
            }
        }

        private bool _settingsChecked;
        private bool _savedLangLoaded;
        private int _savedLangIndex = -1;

        private static bool TryReadSavedLanguageIndex(out int langIndex)
        {
            langIndex = -1;
            try
            {
                var parent = Directory.GetParent(Application.persistentDataPath);
                if (parent == null) return false;
                string path = Path.Combine(parent.FullName, "Flan's BN", "FlanBN_Settings.json");
                if (!File.Exists(path)) return false;
                var jo = JObject.Parse(File.ReadAllText(path));
                var tok = jo["thelanguageIndex"];
                if (tok == null) return false;
                langIndex = tok.ToObject<int>();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void TryApplyAll(string reason)
        {
            var gdm = Singleton<GameDataManager>.m_Instence;
            if (gdm == null || Data == null) return;

            if (!_settingsChecked)
            {
                _settingsChecked = true;
                _savedLangLoaded = TryReadSavedLanguageIndex(out _savedLangIndex);
            }

            // Read FlanBN_Settings.json directly so Game_Setup never logs a false passive line
            // against Unity's pre-Start() serialized defaults (thelanguageIndex=0 / currentLanguageIndex=1).
            var slm = Singleton<SaveLoadManager>.m_Instence;
            int activeLang;
            if (_savedLangLoaded)
            {
                activeLang = _savedLangIndex;
            }
            else
            {
                if (slm == null || slm.theSettingData == null || !string.Equals(_lastSceneName, "Game_UI", StringComparison.Ordinal))
                    return;
                activeLang = gdm.currentLanguageIndex;
            }

            if (activeLang != TurkishLangIndex)
            {
                if (!_passiveNonTurkish)
                {
                    _passiveNonTurkish = true;
                    Log.LogInfo($"[SecretTR] Language index={activeLang} (not slot {TurkishLangIndex}) -> staying passive ({reason}).");
                }
                return;
            }

            if (slm == null || slm.theSettingData == null)
                return;

            _settingsReady = true;

            // Only touch font fallbacks & synth glyphs when Turkish mode is actually active.
            EnsureFontFallbacks(reason);

            if (!_dataApplied && gdm.ReferenceData != null)
            {
                int rtApplied = 0;
                foreach (var r in gdm.ReferenceData)
                {
                    if (r != null && Data.ReferenceTexts.TryGetValue(r.id, out string tr))
                    {
                        r.theEnglishText = tr;
                        rtApplied++;
                    }
                }

                int evApplied = 0;
                if (gdm.EventData != null)
                {
                    foreach (var ev in gdm.EventData)
                    {
                        if (ev?.eventData == null || !Data.Events.TryGetValue(ev.eventId, out var lines)) continue;
                        foreach (var kv in lines)
                        {
                            if (kv.Key >= 0 && kv.Key < ev.eventData.Count && ev.eventData[kv.Key] != null)
                            {
                                ev.eventData[kv.Key].Text_EN = kv.Value;
                                evApplied++;
                            }
                        }
                    }
                }

                if (rtApplied > 0)
                {
                    _dataApplied = true;
                    Log.LogInfo($"[SecretTR] Applied Turkish slot {TurkishLangIndex} ({reason}) | rt={rtApplied} evLines={evApplied}");
                }
            }

            if (!_specialEndPatched && !string.IsNullOrEmpty(Data.SpecialEndText))
            {
                var specials = Resources.FindObjectsOfTypeAll<SpecialHandle>();
                if (specials != null && specials.Length > 0)
                {
                    foreach (var sp in specials)
                    {
                        if (sp != null)
                        {
                            sp.x = Data.SpecialEndText;
                            _specialEndPatched = true;
                        }
                    }
                    if (_specialEndPatched)
                        Log.LogInfo("[SecretTR] SpecialHandle.x patched.");
                }
            }

            if (_pendingSceneStaticSweep)
            {
                int swapped = ApplyStaticSceneTexts();
                if (swapped > 0 || string.Equals(_lastSceneName, "Game_Setup", StringComparison.Ordinal))
                {
                    _pendingSceneStaticSweep = false;
                }
            }
        }

        private static int ApplyStaticSceneTexts()
        {
            if (Data == null || Data.SceneStaticTexts.Count == 0) return 0;

            var allTmp = Resources.FindObjectsOfTypeAll<TMP_Text>();
            if (allTmp == null) return 0;

            int swapped = 0;
            foreach (var t in allTmp)
            {
                if (t == null || string.IsNullOrEmpty(t.text)) continue;
                // Map exact static UI texts only; numeric lock dials ("0".."9") are never touched.
                if (Data.SceneStaticTexts.TryGetValue(t.text, out string tr))
                {
                    t.text = tr;
                    swapped++;
                }
            }
            if (swapped > 0)
            {
                Log.LogInfo($"[SecretTR] Static TMP texts translated: {swapped}");
            }
            return swapped;
        }

        // Bundled font pair + pixel-exact [TR-Synth] gives 32/32 Turkish glyph coverage with native pixel weight:
        //   fusion-pixel-12px-monospaced-zh_hans SDF -> [TR-Synth] (İıŞş) -> LiberationSans SDF - Fallback
        private void EnsureFontFallbacks(string reason)
        {
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (fonts == null || fonts.Length == 0) return;

            TMP_FontAsset libFallback = null;
            TMP_FontAsset fusion = null;

            foreach (var f in fonts)
            {
                if (f == null) continue;
                string n = f.name ?? string.Empty;
                if (n.EndsWith(" [TR-Synth]", StringComparison.Ordinal)) continue;
                if (string.Equals(n, "LiberationSans SDF - Fallback", StringComparison.Ordinal))
                    libFallback = f;
                else if (n.IndexOf("fusion-pixel", StringComparison.OrdinalIgnoreCase) >= 0)
                    fusion = f;
            }

            int added = 0;
            if (fusion != null)
            {
                if (SecretTurkishGlyphSynthesizer.EnsureSynthesizedFallback(fusion))
                    added++;

                if (libFallback != null)
                {
                    if (fusion.fallbackFontAssetTable == null)
                        fusion.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    if (!fusion.fallbackFontAssetTable.Contains(libFallback))
                    {
                        fusion.fallbackFontAssetTable.Add(libFallback);
                        added++;
                    }
                }
            }

            if (added > 0 || (fusion != null && libFallback != null && !_fontsVerifiedOnce))
            {
                int miss = 0;
                var missingChars = new List<char>();
                foreach (char c in GlyphProbe)
                {
                    if (!fusion.HasCharacter(c, true, true))
                    {
                        miss++;
                        missingChars.Add(c);
                    }
                }
                if (miss == 0) _fontsVerifiedOnce = true;

                var fbNames = new List<string>();
                if (fusion.fallbackFontAssetTable != null)
                {
                    foreach (var x in fusion.fallbackFontAssetTable)
                        if (x != null) fbNames.Add(x.name);
                }
                Log.LogInfo($"[SecretTR-Glyph] ({reason}) '{fusion.name}': {GlyphProbe.Length - miss}/{GlyphProbe.Length} missing=[{new string(missingChars.ToArray())}] addedLinks={added} fb=[{string.Join(" -> ", fbNames)}]");
            }
        }
    }
}
