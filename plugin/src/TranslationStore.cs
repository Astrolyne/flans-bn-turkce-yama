using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FlansBN.Turkish
{
    public sealed class PluginConfig
    {
        [JsonProperty("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonProperty("language_button_label")]
        public string LanguageButtonLabel { get; set; } = "Türkçe";

        [JsonProperty("log_glyph_matrix")]
        public bool LogGlyphMatrix { get; set; } = true;

        [JsonProperty("normalize_atlas_materials")]
        public bool NormalizeAtlasMaterials { get; set; } = false;

        [JsonProperty("patch_legacy_numeric_ui")]
        public bool PatchLegacyNumericUi { get; set; } = false;
    }

    public sealed class CardTr
    {
        public string Name;
        public string Description;
        public string UnlockTip;
    }

    public sealed class NamedDescTr
    {
        public string Name;
        public string Description;
    }

    public sealed class CharacterTr
    {
        public string Name;
        public string Description;
        public List<string> Details = new List<string>();
        public List<string> SkillInfor = new List<string>();
    }

    public sealed class InteractiveActionTr
    {
        public string Text;
        public Dictionary<string, string> Choices = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public sealed class InteractiveEventTr
    {
        public Dictionary<int, InteractiveActionTr> Actions = new Dictionary<int, InteractiveActionTr>();
    }

    public sealed class KeywordTr
    {
        public string Word;
        public string Info;
    }

    public sealed class TranslationStore
    {
        public PluginConfig Config { get; private set; } = new PluginConfig();
        public int LoadedPackCount { get; private set; }

        public TranslationStore() { }

        public TranslationStore(PluginConfig config)
        {
            if (config != null) Config = config;
        }

        public Dictionary<int, string> ReferenceTexts { get; } = new Dictionary<int, string>();
        public Dictionary<int, CardTr> Cards { get; } = new Dictionary<int, CardTr>();
        public Dictionary<int, NamedDescTr> EnemyActions { get; } = new Dictionary<int, NamedDescTr>();
        public Dictionary<int, NamedDescTr> BattleBuffs { get; } = new Dictionary<int, NamedDescTr>();
        public Dictionary<int, NamedDescTr> KeyItems { get; } = new Dictionary<int, NamedDescTr>();
        public Dictionary<int, NamedDescTr> ConsumerItems { get; } = new Dictionary<int, NamedDescTr>();
        public Dictionary<int, CharacterTr> Characters { get; } = new Dictionary<int, CharacterTr>();
        public Dictionary<int, string> Enemies { get; } = new Dictionary<int, string>();
        public Dictionary<int, InteractiveEventTr> InteractiveEvents { get; } = new Dictionary<int, InteractiveEventTr>();
        public InteractiveEventTr BloodRabbitVariant { get; set; }
        public Dictionary<int, List<string>> RogueEndingChoiceLabels { get; } = new Dictionary<int, List<string>>();
        public Dictionary<string, Dictionary<int, string>> DeputyEvents { get; } = new Dictionary<string, Dictionary<int, string>>(StringComparer.Ordinal);
        public Dictionary<int, string> DeputyCharacters { get; } = new Dictionary<int, string>();
        public Dictionary<int, string> SceneNamesDeputy { get; } = new Dictionary<int, string>();
        public Dictionary<int, string> SceneNamesChapter01 { get; } = new Dictionary<int, string>();
        public Dictionary<int, string> SceneNamesChapter03 { get; } = new Dictionary<int, string>();
        public Dictionary<int, Dictionary<int, string>> AyaInterviews { get; } = new Dictionary<int, Dictionary<int, string>>();
        public Dictionary<int, string> AyaNews { get; } = new Dictionary<int, string>();
        public Dictionary<int, string> PatchCards { get; } = new Dictionary<int, string>();
        public Dictionary<int, NamedDescTr> PatchItems { get; } = new Dictionary<int, NamedDescTr>();
        public Dictionary<int, KeywordTr> Keywords { get; } = new Dictionary<int, KeywordTr>();
        public string UsedCondition { get; private set; }
        public List<string> UsedConditionInfo { get; } = new List<string>();
        public Dictionary<int, string> VoiceLines { get; } = new Dictionary<int, string>();
        public Dictionary<int, string> MusicCds { get; } = new Dictionary<int, string>();
        public string CreditsRoll { get; private set; }
        public Dictionary<string, string> InlineStrings { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> BagBookOrderWords { get; } = new List<string>();
        public Dictionary<string, string> StaticSceneTexts { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

        public static PluginConfig LoadConfigOnly(string trDir, ManualLogSource log)
        {
            var cfg = new PluginConfig();
            if (!Directory.Exists(trDir)) return cfg;
            string cfgPath = Path.Combine(trDir, "config.json");
            if (File.Exists(cfgPath))
            {
                try
                {
                    var loaded = JsonConvert.DeserializeObject<PluginConfig>(File.ReadAllText(cfgPath));
                    if (loaded != null) cfg = loaded;
                }
                catch (Exception ex)
                {
                    log.LogWarning("[TR] Failed to parse config.json: " + ex.Message);
                }
            }
            return cfg;
        }

        public static TranslationStore LoadAll(string trDir, ManualLogSource log, PluginConfig preloadedConfig = null)
        {
            var store = new TranslationStore(preloadedConfig ?? LoadConfigOnly(trDir, log));
            if (!Directory.Exists(trDir))
            {
                log.LogWarning($"[TR] tr/ folder not found at: {trDir} (running font fallback + button label only).");
                return store;
            }

            foreach (string file in Directory.GetFiles(trDir, "*.json", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(file);
                if (string.Equals(name, "config.json", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("_", StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    var root = JObject.Parse(File.ReadAllText(file));
                    if (store.TryIngest(name, root))
                    {
                        store.LoadedPackCount++;
                        log.LogInfo($"[TR] Loaded pack: {name}");
                    }
                }
                catch (Exception ex)
                {
                    log.LogError($"[TR] Failed to load {name}: {ex.Message}");
                }
            }

            return store;
        }

        private bool TryIngest(string fileName, JObject root)
        {
            string pack = root["meta"]?["pack"]?.ToString() ?? Path.GetFileNameWithoutExtension(fileName);

            switch (pack)
            {
                case "reference_text_story":
                case "reference_text_rogue":
                case "poc_reference_text":
                    ReadIntStringMap(root["entries"] as JObject, ReferenceTexts);
                    return true;

                case "cards_story":
                case "cards_rogue":
                    ReadCards(root["cards"] as JObject);
                    ReadNamedDescMap(root["enemyActionCards"] as JObject, EnemyActions);
                    ReadNamedDescMap(root["battleBuffs"] as JObject, BattleBuffs);
                    return true;

                case "items_story":
                case "items_rogue":
                    ReadNamedDescMap(root["keyItems"] as JObject, KeyItems);
                    ReadNamedDescMap(root["consumerItems"] as JObject, ConsumerItems);
                    return true;

                case "characters_story":
                case "characters_rogue":
                    ReadCharacters(root["entries"] as JObject);
                    return true;

                case "enemies_story":
                case "enemies_rogue":
                    ReadIntStringMap(root["entries"] as JObject, Enemies);
                    return true;

                case "interactive_events_story":
                case "interactive_events_rogue":
                    ReadInteractiveEvents(root["events"] as JObject);
                    if (root["bloodRabbitVariant"] is JObject brv)
                    {
                        BloodRabbitVariant = ParseInteractiveEvent(brv);
                    }
                    if (root["rogueEndingChoiceLabels"] is JObject recl)
                    {
                        foreach (var prop in recl.Properties())
                        {
                            if (int.TryParse(prop.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int eid) &&
                                prop.Value is JArray arr)
                            {
                                var list = new List<string>(arr.Count);
                                foreach (var tok in arr) list.Add(tok?.ToString() ?? string.Empty);
                                RogueEndingChoiceLabels[eid] = list;
                            }
                        }
                    }
                    return true;

                case "deputy_events":
                    ReadDeputyEvents(root["entries"] as JObject);
                    return true;

                case "deputy_characters":
                    ReadIntStringMap(root["entries"] as JObject, DeputyCharacters);
                    return true;

                case "scene_names":
                    ReadIntStringMap(root["deputy"] as JObject, SceneNamesDeputy);
                    ReadIntStringMap(root["chapter01"] as JObject, SceneNamesChapter01);
                    ReadIntStringMap(root["chapter03"] as JObject, SceneNamesChapter03);
                    return true;

                case "aya_interview":
                    if (root["interviews"] is JObject ivs)
                    {
                        foreach (var p in ivs.Properties())
                        {
                            if (!int.TryParse(p.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx)) continue;
                            if (!(p.Value is JObject linesObj)) continue;
                            var d = new Dictionary<int, string>();
                            ReadIntStringMap(linesObj, d);
                            AyaInterviews[idx] = d;
                        }
                    }
                    ReadIntStringMap(root["news"] as JObject, AyaNews);
                    return true;

                case "patch_card_data":
                    ReadIntStringMap(root["entries"] as JObject, PatchCards);
                    return true;

                case "patch_item_data":
                    ReadNamedDescMap(root["entries"] as JObject, PatchItems);
                    return true;

                case "card_keywords":
                    if (root["keywords"] is JObject kws)
                    {
                        foreach (var p in kws.Properties())
                        {
                            if (!int.TryParse(p.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx)) continue;
                            if (!(p.Value is JObject ko)) continue;
                            string w = ko["word"]?.ToString();
                            string info = ko["info"]?.ToString();
                            if (!string.IsNullOrEmpty(w) || !string.IsNullOrEmpty(info))
                                Keywords[idx] = new KeywordTr { Word = w, Info = info };
                        }
                    }
                    string uc = root["usedCondition"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(uc)) UsedCondition = uc.Trim();
                    if (root["usedConditionInfo"] is JArray uci)
                    {
                        UsedConditionInfo.Clear();
                        foreach (var tok in uci) UsedConditionInfo.Add(tok?.ToString() ?? string.Empty);
                    }
                    return true;

                case "voice_lines":
                    ReadIntStringMap(root["entries"] as JObject, VoiceLines);
                    return true;

                case "music_cds":
                    ReadIntStringMap(root["entries"] as JObject, MusicCds);
                    return true;

                case "credits_roll":
                    string cr = root["tr"]?.ToString();
                    if (!string.IsNullOrEmpty(cr)) CreditsRoll = cr;
                    return true;

                case "inline_csharp_strings":
                    if (root["entries"] is JObject ins)
                    {
                        foreach (var p in ins.Properties())
                        {
                            string v = p.Value?.ToString();
                            if (!string.IsNullOrEmpty(v)) InlineStrings[p.Name] = v;
                        }
                    }
                    if (root["bagBookOrderWords"] is JArray ow && ow.Count == 8)
                    {
                        BagBookOrderWords.Clear();
                        foreach (var tok in ow) BagBookOrderWords.Add(tok?.ToString() ?? string.Empty);
                    }
                    return true;

                case "static_scene_texts":
                    if (root["entries"] is JObject sst)
                    {
                        foreach (var p in sst.Properties())
                        {
                            string v = p.Value?.ToString();
                            if (!string.IsNullOrEmpty(v)) StaticSceneTexts[p.Name] = v;
                        }
                    }
                    return true;

                default:
                    // Generic fallback for unknown entry-map packs (e.g., extra PoC files)
                    if (root["entries"] is JObject gen && fileName.IndexOf("reference", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        ReadIntStringMap(gen, ReferenceTexts);
                        return true;
                    }
                    return false;
            }
        }

        private static void ReadIntStringMap(JObject obj, Dictionary<int, string> dest)
        {
            if (obj == null) return;
            foreach (var p in obj.Properties())
            {
                if (!int.TryParse(p.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) continue;
                string v = p.Value?.ToString();
                if (!string.IsNullOrEmpty(v)) dest[id] = v;
            }
        }

        private void ReadCards(JObject obj)
        {
            if (obj == null) return;
            foreach (var p in obj.Properties())
            {
                if (!int.TryParse(p.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) continue;
                if (!(p.Value is JObject co)) continue;
                Cards[id] = new CardTr
                {
                    Name = NonEmpty(co["name"]),
                    Description = NonEmpty(co["description"]),
                    UnlockTip = NonEmpty(co["unlockTip"])
                };
            }
        }

        private static void ReadNamedDescMap(JObject obj, Dictionary<int, NamedDescTr> dest)
        {
            if (obj == null) return;
            foreach (var p in obj.Properties())
            {
                if (!int.TryParse(p.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) continue;
                if (!(p.Value is JObject no)) continue;
                dest[id] = new NamedDescTr
                {
                    Name = NonEmpty(no["name"]),
                    Description = NonEmpty(no["description"])
                };
            }
        }

        private void ReadCharacters(JObject obj)
        {
            if (obj == null) return;
            foreach (var p in obj.Properties())
            {
                if (!int.TryParse(p.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) continue;
                if (!(p.Value is JObject co)) continue;
                var tr = new CharacterTr
                {
                    Name = NonEmpty(co["name"]),
                    Description = NonEmpty(co["description"])
                };
                if (co["details"] is JArray det)
                    foreach (var t in det) tr.Details.Add(t?.ToString() ?? string.Empty);
                if (co["skillInfor"] is JArray sk)
                    foreach (var t in sk) tr.SkillInfor.Add(t?.ToString() ?? string.Empty);
                Characters[id] = tr;
            }
        }

        private void ReadInteractiveEvents(JObject obj)
        {
            if (obj == null) return;
            foreach (var p in obj.Properties())
            {
                if (!int.TryParse(p.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int eid)) continue;
                if (!(p.Value is JObject eo)) continue;
                InteractiveEvents[eid] = ParseInteractiveEvent(eo);
            }
        }

        private static InteractiveEventTr ParseInteractiveEvent(JObject eo)
        {
            var ev = new InteractiveEventTr();
            foreach (var ap in eo.Properties())
            {
                if (!int.TryParse(ap.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int aidx)) continue;
                if (!(ap.Value is JObject ao)) continue;
                var act = new InteractiveActionTr { Text = NonEmpty(ao["text"]) };
                if (ao["choices"] is JObject co)
                {
                    foreach (var cp in co.Properties())
                    {
                        string cv = cp.Value?.ToString();
                        if (!string.IsNullOrEmpty(cv)) act.Choices[cp.Name] = cv;
                    }
                }
                ev.Actions[aidx] = act;
            }
            return ev;
        }

        private void ReadDeputyEvents(JObject obj)
        {
            if (obj == null) return;
            foreach (var p in obj.Properties())
            {
                if (!(p.Value is JObject eo)) continue;
                var d = new Dictionary<int, string>();
                ReadIntStringMap(eo, d);
                DeputyEvents[p.Name] = d;
            }
        }

        private static string NonEmpty(JToken tok)
        {
            if (tok == null || tok.Type == JTokenType.Null) return null;
            string s = tok.ToString();
            return string.IsNullOrEmpty(s) ? null : s;
        }
    }
}
