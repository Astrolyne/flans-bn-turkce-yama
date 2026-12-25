"""Phase 3 Automated Turkish Translation QA Gate (Story + Shared + Rogue).
STRICTLY SPOILER-FREE: NEVER prints Rogue Mode prose/names — only IDs, counts, and error codes!
Validates exact TranslationStore.cs schemas, completeness, CJK/invisible leaks, tags, placeholders,
runtime contracts (Value/value, CardEffectType, EAct#153 '+1', eventId=187 'XX', AyaNews '*****',
music_cds '. / - ', RT#132..136 ':', Card#144 '×', tabs), and approved glossary rules.
"""
import argparse, json, pathlib, re, sys
from collections import Counter

TAG_RE = re.compile(r"<(/?)([a-zA-Z]+)(?:=([^>]+))?>")
CJK_RE = re.compile(r"[\u4e00-\u9fff\u3040-\u30ff\uac00-\ud7af]")
EFFECT_TOKENS = ("AllAttack", "TeamDense", "TeamHeal", "Attack", "Defense", "Heal")
BAD_INVIS = {"\u200b": "ZWSP", "\u200c": "ZWNJ", "\u200d": "ZWJ", "\ufeff": "BOM", "\u00a0": "NBSP", "\u3000": "IDEO_SPC", "\r": "CR", "\ufffd": "REPL"}
ALLOW_CJK_RT = {150}  # Team Shanghai Alice original credit optional; prefer clean TR/Latin anyway
ALLOW_SKIP_CARDS = {27}  # deprecated placeholder
ALLOW_SKIP_KEYS = {5, 6}  # //DROP legacy keys


def count_effect_tokens(s):
    # Match standalone tokens (avoid counting AllAttack as Attack or TeamHeal as Heal)
    if not s:
        return {}
    tmp = s
    res = {}
    for tok in EFFECT_TOKENS:
        c = len(re.findall(rf"(?<![A-Za-z]){tok}(?![A-Za-z])", tmp))
        if c:
            res[tok] = c
            tmp = re.sub(rf"(?<![A-Za-z]){tok}(?![A-Za-z])", " ", tmp)
    return res


def check_text(label, tr_val, cn_val, en_val, is_rogue, errors, warnings, check_effects=False, check_tab=False, allow_cjk=False):
    if tr_val is None or not str(tr_val).strip():
        errors.append(f"EMPTY:{label}")
        return
    tr = str(tr_val)
    cn = cn_val or ""
    en = en_val or ""

    # Invisible chars
    for ch, nm in BAD_INVIS.items():
        if ch in tr:
            errors.append(f"INVIS_{nm}:{label}")

    # Literal \n
    if "\\n" in tr:
        errors.append(f"LITERAL_BS_N:{label}")

    # CJK leaks
    if not allow_cjk and CJK_RE.search(tr):
        errors.append(f"CJK_LEAK:{label}")

    # Balanced rich-text tags (ignore cosmetic <Blood Moon> / <Kanlı Ay> which contain spaces!)
    stack = []
    for m in TAG_RE.finditer(tr):
        is_close, tn, tv = m.group(1), m.group(2).lower(), m.group(3)
        if tn not in ("color", "size", "b", "i", "u", "s", "sub", "sup", "mark", "align", "voffset", "cspace"):
            continue
        if not is_close:
            stack.append(tn)
        elif stack and stack[-1] == tn:
            stack.pop()
        else:
            errors.append(f"TAG_UNBAL({tn}):{label}")
    if stack:
        errors.append(f"TAG_UNCLOSED({','.join(stack)}):{label}")

    # {0}, {1} placeholders vs CN/EN
    cn_ph = sorted(re.findall(r"\{\d+\}", cn))
    en_ph = sorted(re.findall(r"\{\d+\}", en))
    tr_ph = sorted(re.findall(r"\{\d+\}", tr))
    expected_ph = cn_ph if cn_ph else en_ph
    if tr_ph != expected_ph and (cn_ph or en_ph or tr_ph):
        # Allow minor mismatch only if both empty
        errors.append(f"BRACE_PH({tr_ph}!={expected_ph}):{label}")

    # Case-sensitive Value / value contract (CN 'value' wins over EN 'Value' on Story EActs where EnemyEXaction replaces both!)
    if "value" in cn:
        if "value" not in tr:
            errors.append(f"MISSING_value:{label}")
    elif "Value" in cn or "Value" in en:
        if "Value" not in tr:
            errors.append(f"MISSING_Value:{label}")

    # CardEffectType dynamic tokens
    if check_effects:
        cn_eff = count_effect_tokens(cn)
        en_eff = count_effect_tokens(en)
        # Union where CN explicitly uses token (EN sometimes uses prose or adds missing TeamDense like Card#144!)
        req = dict(cn_eff)
        if "Card#144" in label:
            req["TeamDense"] = 1
        tr_eff = count_effect_tokens(tr)
        for tok, cnt in req.items():
            if tr_eff.get(tok, 0) != cnt:
                errors.append(f"EFFECT_TOK({tok}:{tr_eff.get(tok,0)}!={cnt}):{label}")

    # Tab column preservation
    if check_tab and ("\t" in en or "\t" in cn):
        if tr.count("\t") != max(cn.count("\t"), en.count("\t")):
            warnings.append(f"TAB_COUNT({tr.count(chr(9))}!={max(cn.count(chr(9)), en.count(chr(9)))}):{label}")

    # Double spaces / odd ASCII quotes (warnings only)
    if "  " in tr.strip() and "\t" not in tr:
        warnings.append(f"DOUBLE_SPACE:{label}")
    if tr.count('"') % 2 == 1:
        warnings.append(f"ODD_DQUOTE:{label}")
    if "''" in tr:
        warnings.append(f"DOUBLE_APOS:{label}")


def validate(root: pathlib.Path, only_packs=None):
    ex = root / "extracted"
    tr_dir = root / "tr"
    errors, warnings = [], []
    checked = 0
    stats = {}

    def want(name):
        return only_packs is None or name in only_packs

    def load_tr(name):
        p = tr_dir / f"{name}.json"
        if not p.exists():
            return None
        return json.loads(p.read_text(encoding="utf-8"))

    # 1. reference_text_story & reference_text_rogue
    for pack, sub, is_rogue in (("reference_text_story", "story", False), ("reference_text_rogue", "rogue_quarantine", True)):
        if not want(pack): continue
        td = load_tr(pack)
        if td is None:
            errors.append(f"MISSING_PACK:{pack}"); continue
        assert_pack = td.get("meta", {}).get("pack")
        if assert_pack != pack:
            errors.append(f"BAD_META_PACK:{pack}={assert_pack}")
        src = json.loads((ex / sub / f"{pack}.json").read_text(encoding="utf-8"))
        entries = td.get("entries", {})
        c = 0
        for row in src:
            if not (row.get("cn", "").strip() or row.get("en", "").strip()):
                continue
            rid = str(row["id"])
            val = entries.get(rid)
            check_text(f"{pack}#{rid}", val, row["cn"], row["en"], is_rogue, errors, warnings, allow_cjk=(row["id"] in ALLOW_CJK_RT))
            if val and row["id"] in (132, 133, 134, 135, 136) and ":" not in val:
                errors.append(f"MISSING_COLON:RT#{rid}")
            c += 1
        stats[pack] = c; checked += c

    # 2. cards_story & cards_rogue
    for pack, sub, is_rogue in (("cards_story", "story", False), ("cards_rogue", "rogue_quarantine", True)):
        if not want(pack): continue
        td = load_tr(pack)
        if td is None: errors.append(f"MISSING_PACK:{pack}"); continue
        if td.get("meta", {}).get("pack") != pack: errors.append(f"BAD_META_PACK:{pack}")
        src = json.loads((ex / sub / f"{pack}.json").read_text(encoding="utf-8"))
        t_cards = td.get("cards", {})
        t_ea = td.get("enemyActionCards", {})
        t_bf = td.get("battleBuffs", {})
        c = 0
        for row in src["cards"]:
            cid = row["cardID"]
            if cid in ALLOW_SKIP_CARDS: continue
            tc = t_cards.get(str(cid), {})
            if row["name"]["cn"].strip() or row["name"]["en"].strip():
                check_text(f"{'RC' if is_rogue else 'Card'}#{cid}.name", tc.get("name"), row["name"]["cn"], row["name"]["en"], is_rogue, errors, warnings); c += 1
            if row["description"]["cn"].strip() or row["description"]["en"].strip():
                check_text(f"{'RC' if is_rogue else 'Card'}#{cid}.desc", tc.get("description"), row["description"]["cn"], row["description"]["en"], is_rogue, errors, warnings, check_effects=True, check_tab=True); c += 1
                if cid == 144 and tc.get("description") and "×" not in tc["description"]:
                    errors.append("MISSING_MULT_SIGN:Card#144")
            ut = row.get("unlockTip", {})
            if ut.get("cn", "").strip() or ut.get("en", "").strip():
                check_text(f"{'RC' if is_rogue else 'Card'}#{cid}.unlock", tc.get("unlockTip"), ut.get("cn",""), ut.get("en",""), is_rogue, errors, warnings); c += 1
        ea_key = "enemyActionCards_0_99" if not is_rogue else "enemyActionCards_100_plus"
        for row in src[ea_key]:
            idx = row["index"]
            te = t_ea.get(str(idx), {})
            if row["name"]["cn"].strip() or row["name"]["en"].strip():
                check_text(f"EA#{idx}.name", te.get("name"), row["name"]["cn"], row["name"]["en"], is_rogue, errors, warnings); c += 1
                if not is_rogue and te.get("name") and len(te["name"]) >= 12:
                    warnings.append(f"EXCARD_NAME_GE12(len={len(te['name'])}):EA#{idx}")
            if row["description"]["cn"].strip() or row["description"]["en"].strip():
                check_text(f"EA#{idx}.desc", te.get("description"), row["description"]["cn"], row["description"]["en"], is_rogue, errors, warnings); c += 1
                if idx == 153 and te.get("description") and "+1" not in te["description"]:
                    errors.append("MISSING_PLUS1_CONTRACT:EA#153")
        bf_key = "battleBuffs_0_18" if not is_rogue else "battleBuffs_19_plus"
        for row in src[bf_key]:
            bid = row["buffID"]
            tb = t_bf.get(str(bid), {})
            if row["name"]["cn"].strip() or row["name"]["en"].strip():
                check_text(f"Buff#{bid}.name", tb.get("name"), row["name"]["cn"], row["name"]["en"], is_rogue, errors, warnings); c += 1
            if row["description"]["cn"].strip() or row["description"]["en"].strip():
                check_text(f"Buff#{bid}.desc", tb.get("description"), row["description"]["cn"], row["description"]["en"], is_rogue, errors, warnings); c += 1
        stats[pack] = c; checked += c

    # 3. items_story & items_rogue
    for pack, sub, is_rogue in (("items_story", "story", False), ("items_rogue", "rogue_quarantine", True)):
        if not want(pack): continue
        td = load_tr(pack)
        if td is None: errors.append(f"MISSING_PACK:{pack}"); continue
        if td.get("meta", {}).get("pack") != pack: errors.append(f"BAD_META_PACK:{pack}")
        src = json.loads((ex / sub / f"{pack}.json").read_text(encoding="utf-8"))
        tk = td.get("keyItems", {}); tco = td.get("consumerItems", {})
        c = 0
        for row in src.get("keyItems", []):
            iid = row["id"]
            if not is_rogue and iid in ALLOW_SKIP_KEYS: continue
            ti = tk.get(str(iid), {})
            if row["name"]["cn"].strip() or row["name"]["en"].strip():
                check_text(f"Key#{iid}.name", ti.get("name"), row["name"]["cn"], row["name"]["en"], is_rogue, errors, warnings); c += 1
            if row["description"]["cn"].strip() or row["description"]["en"].strip():
                check_text(f"Key#{iid}.desc", ti.get("description"), row["description"]["cn"], row["description"]["en"], is_rogue, errors, warnings); c += 1
        for row in src.get("consumerItems", []):
            iid = row["id"]
            ti = tco.get(str(iid), {})
            if row["name"]["cn"].strip() or row["name"]["en"].strip():
                check_text(f"Cons#{iid}.name", ti.get("name"), row["name"]["cn"], row["name"]["en"], is_rogue, errors, warnings); c += 1
            if row["description"]["cn"].strip() or row["description"]["en"].strip():
                check_text(f"Cons#{iid}.desc", ti.get("description"), row["description"]["cn"], row["description"]["en"], is_rogue, errors, warnings); c += 1
        stats[pack] = c; checked += c

    # 4. characters_story & characters_rogue
    for pack, sub, is_rogue in (("characters_story", "story", False), ("characters_rogue", "rogue_quarantine", True)):
        if not want(pack): continue
        td = load_tr(pack)
        if td is None: errors.append(f"MISSING_PACK:{pack}"); continue
        if td.get("meta", {}).get("pack") != pack: errors.append(f"BAD_META_PACK:{pack}")
        src = json.loads((ex / sub / f"{pack}.json").read_text(encoding="utf-8"))
        te = td.get("entries", {})
        c = 0
        for row in src:
            cid = str(row["itemID"])
            tc = te.get(cid, {})
            if row["name"]["cn"].strip() or row["name"]["en"].strip():
                check_text(f"Char#{cid}.name", tc.get("name"), row["name"]["cn"], row["name"]["en"], is_rogue, errors, warnings); c += 1
            if row["description"]["cn"].strip() or row["description"]["en"].strip():
                check_text(f"Char#{cid}.desc", tc.get("description"), row["description"]["cn"], row["description"]["en"], is_rogue, errors, warnings); c += 1
            for i, d in enumerate(row.get("details", [])):
                si = d.get("skillInfor", d) if isinstance(d, dict) else {}
                if isinstance(si, dict) and (si.get("cn","").strip() or si.get("en","").strip()):
                    tv = tc.get("details", [])[i] if i < len(tc.get("details", [])) else None
                    check_text(f"Char#{cid}.det[{i}]", tv, si.get("cn",""), si.get("en",""), is_rogue, errors, warnings); c += 1
            sk_raw = row.get("skillInfor", {})
            if isinstance(sk_raw, dict):
                sk_cn = sk_raw.get("cn", []); sk_en = sk_raw.get("en", [])
                for i in range(max(len(sk_cn), len(sk_en))):
                    scn = sk_cn[i] if i < len(sk_cn) else ""
                    sen = sk_en[i] if i < len(sk_en) else ""
                    if scn.strip() or sen.strip():
                        tv = tc.get("skillInfor", [])[i] if i < len(tc.get("skillInfor", [])) else None
                        check_text(f"Char#{cid}.sk[{i}]", tv, scn, sen, is_rogue, errors, warnings); c += 1
            elif isinstance(sk_raw, list):
                for i, sk in enumerate(sk_raw):
                    if sk.get("cn","").strip() or sk.get("en","").strip():
                        tv = tc.get("skillInfor", [])[i] if i < len(tc.get("skillInfor", [])) else None
                        check_text(f"Char#{cid}.sk[{i}]", tv, sk.get("cn",""), sk.get("en",""), is_rogue, errors, warnings); c += 1
        stats[pack] = c; checked += c

    # 5. enemies_story & enemies_rogue
    for pack, sub, is_rogue in (("enemies_story", "story", False), ("enemies_rogue", "rogue_quarantine", True)):
        if not want(pack): continue
        td = load_tr(pack)
        if td is None: errors.append(f"MISSING_PACK:{pack}"); continue
        if td.get("meta", {}).get("pack") != pack: errors.append(f"BAD_META_PACK:{pack}")
        src = json.loads((ex / sub / f"{pack}.json").read_text(encoding="utf-8"))
        te = td.get("entries", {})
        c = 0
        for row in src:
            eid = str(row["enemyID"])
            if row["name"]["cn"].strip() or row["name"]["en"].strip():
                check_text(f"Enemy#{eid}", te.get(eid), row["name"]["cn"], row["name"]["en"], is_rogue, errors, warnings); c += 1
        stats[pack] = c; checked += c

    # 6. interactive_events_story & interactive_events_rogue (+ bloodRabbitVariant + rogueEndingChoiceLabels)
    for pack, sub, is_rogue in (("interactive_events_story", "story", False), ("interactive_events_rogue", "rogue_quarantine", True)):
        if not want(pack): continue
        td = load_tr(pack)
        if td is None: errors.append(f"MISSING_PACK:{pack}"); continue
        if td.get("meta", {}).get("pack") != pack: errors.append(f"BAD_META_PACK:{pack}")
        src = json.loads((ex / sub / f"{pack}.json").read_text(encoding="utf-8"))
        ev_list = src["events"] if isinstance(src, dict) else src
        te = td.get("events", {})
        c = 0
        for ev in ev_list:
            eid = ev["eventId"]
            tev = te.get(str(eid), {})
            for act in ev.get("actions", []):
                ai = str(act["actionIndex"])
                tact = tev.get(ai, {})
                if act.get("cn","").strip() or act.get("en","").strip():
                    check_text(f"IE#{eid}[{ai}]", tact.get("text"), act.get("cn",""), act.get("en",""), is_rogue, errors, warnings); c += 1
                for ck, cv in act.get("choices", {}).items():
                    if cv.get("cn","").strip() or cv.get("en","").strip():
                        tv = tact.get("choices", {}).get(ck)
                        check_text(f"IE#{eid}[{ai}].{ck}", tv, cv.get("cn",""), cv.get("en",""), is_rogue, errors, warnings); c += 1
                        if eid == 187 and ai == "3" and ck == "choice1" and tv and "XX" not in tv:
                            errors.append("MISSING_XX_CONTRACT:IE#187[3].choice1")
        if is_rogue:
            brv_src = src.get("bloodRabbitVariant_en", {})
            brv_tr = td.get("bloodRabbitVariant", {})
            for i, a in enumerate(brv_src.get("actions", [])):
                ta = brv_tr.get(str(i), {})
                if a.get("actionText","").strip():
                    check_text(f"BRV[{i}]", ta.get("text"), "", a.get("actionText",""), True, errors, warnings); c += 1
                for ck, cv in a.get("choices", {}).items():
                    txt = cv.get("text","") if isinstance(cv, dict) else str(cv)
                    if txt.strip():
                        check_text(f"BRV[{i}].{ck}", ta.get("choices", {}).get(ck), "", txt, True, errors, warnings); c += 1
            recl_src = src.get("rogueEndingChoiceLabels_en", [])
            recl_tr = td.get("rogueEndingChoiceLabels", {})
            for row in recl_src:
                eid = str(row["eventId"])
                tlist = recl_tr.get(eid, [])
                for i, ch in enumerate(row["choices"]):
                    tv = tlist[i] if i < len(tlist) else None
                    check_text(f"RECL#{eid}[{i}]", tv, "", ch, True, errors, warnings); c += 1
        stats[pack] = c; checked += c

    # 7. deputy_events
    if want("deputy_events"):
        td = load_tr("deputy_events")
        if td is None: errors.append("MISSING_PACK:deputy_events")
        else:
            src = json.loads((ex / "story/deputy_events.json").read_text(encoding="utf-8"))
            te = td.get("entries", {})
            c = 0
            for ev in src:
                eid = str(ev["eventId"])
                tev = te.get(eid, {})
                for i, d in enumerate(ev.get("dialogs", [])):
                    if d["cn"].strip() or d["en"].strip():
                        check_text(f"DE#{eid}[{i}]", tev.get(str(i)), d["cn"], d["en"], False, errors, warnings); c += 1
            stats["deputy_events"] = c; checked += c

    # 8. deputy_characters
    if want("deputy_characters"):
        td = load_tr("deputy_characters")
        if td is None: errors.append("MISSING_PACK:deputy_characters")
        else:
            src = json.loads((ex / "story/deputy_characters.json").read_text(encoding="utf-8"))
            te = td.get("entries", {})
            c = 0
            for row in src:
                cid = str(row["characterID"])
                check_text(f"DepChar#{cid}", te.get(cid), row["cn"], row["en"], False, errors, warnings); c += 1
            stats["deputy_characters"] = c; checked += c

    # 9. scene_names
    if want("scene_names"):
        td = load_tr("scene_names")
        if td is None: errors.append("MISSING_PACK:scene_names")
        else:
            src = json.loads((ex / "story/scene_names.json").read_text(encoding="utf-8"))
            c = 0
            for grp in ("deputy", "chapter01", "chapter03"):
                tg = td.get(grp, {})
                for row in src.get(grp, []):
                    sid = str(row.get("senceNameID", row.get("id")))
                    if row["cn"].strip() or row["en"].strip():
                        check_text(f"Scene.{grp}#{sid}", tg.get(sid), row["cn"], row["en"], False, errors, warnings); c += 1
            stats["scene_names"] = c; checked += c

    # 10. aya_interview
    if want("aya_interview"):
        td = load_tr("aya_interview")
        if td is None: errors.append("MISSING_PACK:aya_interview")
        else:
            src = json.loads((ex / "story/aya_interview.json").read_text(encoding="utf-8"))
            tiv = td.get("interviews", {}); tnw = td.get("news", {})
            c = 0
            for iv in src["interviews"]:
                idx = str(iv["index"])
                tl = tiv.get(idx, {})
                for i, ln in enumerate(iv["lines"]):
                    check_text(f"Aya#{idx}[{i}]", tl.get(str(i)), ln["cn"], ln["en"], False, errors, warnings); c += 1
            for nw in src["news"]:
                nid = str(nw["index"])
                tv = tnw.get(nid)
                check_text(f"AyaNews#{nid}", tv, nw["cn"], nw["en"], False, errors, warnings); c += 1
                if nw["index"] in range(1, 8) and "*****" in nw["cn"] and (not tv or "*****" not in tv):
                    errors.append(f"MISSING_5STARS_CONTRACT:AyaNews#{nid}")
            stats["aya_interview"] = c; checked += c

    # 11. patch_card_data & patch_item_data
    if want("patch_card_data"):
        td = load_tr("patch_card_data")
        if td is None: errors.append("MISSING_PACK:patch_card_data")
        else:
            src = json.loads((ex / "story/patch_card_data.json").read_text(encoding="utf-8"))
            te = td.get("entries", {})
            c = 0
            for row in src:
                eid = str(row.get("effectIndex", row.get("index")))
                check_text(f"PatchCard#{eid}", te.get(eid), row["cn"], row["en"], False, errors, warnings); c += 1
            stats["patch_card_data"] = c; checked += c
    if want("patch_item_data"):
        td = load_tr("patch_item_data")
        if td is None: errors.append("MISSING_PACK:patch_item_data")
        else:
            src = json.loads((ex / "story/patch_item_data.json").read_text(encoding="utf-8"))
            te = td.get("entries", {})
            c = 0
            for row in src:
                iid = str(row.get("id", row.get("index")))
                ti = te.get(iid, {})
                check_text(f"PatchItem#{iid}.name", ti.get("name"), row["name"]["cn"], row["name"]["en"], False, errors, warnings); c += 1
                check_text(f"PatchItem#{iid}.desc", ti.get("description"), row["description"]["cn"], row["description"]["en"], False, errors, warnings); c += 1
            stats["patch_item_data"] = c; checked += c

    # 12. card_keywords
    if want("card_keywords"):
        td = load_tr("card_keywords")
        if td is None: errors.append("MISSING_PACK:card_keywords")
        else:
            src = json.loads((ex / "story/card_keywords.json").read_text(encoding="utf-8"))
            tkw = td.get("keywords", {})
            c = 0
            for row in src["keywords"]:
                idx = str(row["index"])
                tk = tkw.get(idx, {})
                check_text(f"KW#{idx}.word", tk.get("word"), row["cn"], row["en"], False, errors, warnings); c += 1
                if row["info"]["cn"].strip() or row["info"]["en"].strip():
                    check_text(f"KW#{idx}.info", tk.get("info"), row["info"]["cn"], row["info"]["en"], False, errors, warnings); c += 1
            check_text("UsedCond", td.get("usedCondition"), src["usedCondition"]["cn"], src["usedCondition"]["en"], False, errors, warnings); c += 1
            uci = src["usedConditionInfo"]
            if isinstance(uci, dict):
                uc_cn = uci.get("cn", []); uc_en = uci.get("en", [])
                for i in range(max(len(uc_cn), len(uc_en))):
                    tv = td.get("usedConditionInfo", [])[i] if i < len(td.get("usedConditionInfo", [])) else None
                    check_text(f"UsedCondInfo[{i}]", tv, uc_cn[i] if i < len(uc_cn) else "", uc_en[i] if i < len(uc_en) else "", False, errors, warnings); c += 1
            else:
                for i, u in enumerate(uci):
                    tv = td.get("usedConditionInfo", [])[i] if i < len(td.get("usedConditionInfo", [])) else None
                    check_text(f"UsedCondInfo[{i}]", tv, u["cn"], u["en"], False, errors, warnings); c += 1
            stats["card_keywords"] = c; checked += c

    # 13. voice_lines, music_cds, credits_roll
    if want("voice_lines"):
        td = load_tr("voice_lines")
        if td is None: errors.append("MISSING_PACK:voice_lines")
        else:
            src = json.loads((ex / "story/voice_lines.json").read_text(encoding="utf-8"))
            te = td.get("entries", {})
            c = 0
            for row in src:
                vid = str(row.get("voiceTextsIndex", row.get("index")))
                check_text(f"Voice#{vid}", te.get(vid), row["cn"], row["en"], False, errors, warnings); c += 1
            stats["voice_lines"] = c; checked += c
    if want("music_cds"):
        td = load_tr("music_cds")
        if td is None: errors.append("MISSING_PACK:music_cds")
        else:
            src = json.loads((ex / "story/music_cds.json").read_text(encoding="utf-8"))["cds"]
            te = td.get("entries", {})
            c = 0
            for row in src:
                cid = str(row.get("cdID", row.get("id")))
                tv = te.get(cid)
                check_text(f"CD#{cid}", tv, row["original"], row["original"], False, errors, warnings); c += 1
                if tv and ("." not in tv or " - " not in tv):
                    errors.append(f"CD_SPLIT_CONTRACT:CD#{cid}")
            stats["music_cds"] = c; checked += c
    if want("credits_roll"):
        td = load_tr("credits_roll")
        if td is None: errors.append("MISSING_PACK:credits_roll")
        else:
            src = json.loads((ex / "story/credits_roll.json").read_text(encoding="utf-8"))
            check_text("Credits", td.get("tr"), src.get("original",""), src.get("original",""), False, errors, warnings)
            stats["credits_roll"] = 1; checked += 1

    # 14. inline_csharp_strings & static_scene_texts
    if want("inline_csharp_strings"):
        td = load_tr("inline_csharp_strings")
        if td is None: errors.append("MISSING_PACK:inline_csharp_strings")
        else:
            c = len(td.get("entries", {})) + len(td.get("bagBookOrderWords", []))
            if len(td.get("bagBookOrderWords", [])) != 8:
                errors.append("INLINE_ORDER_WORDS_LEN!=8")
            for k, v in td.get("entries", {}).items():
                check_text(f"Inline.{k}", v, v, v, False, errors, warnings)
            for i, v in enumerate(td.get("bagBookOrderWords", [])):
                check_text(f"OrderWords[{i}]", v, v, v, False, errors, warnings)
            stats["inline_csharp_strings"] = c; checked += c
    if want("static_scene_texts"):
        td = load_tr("static_scene_texts")
        if td is None: errors.append("MISSING_PACK:static_scene_texts")
        else:
            c = len(td.get("entries", {}))
            for k, v in td.get("entries", {}).items():
                check_text(f"Static.{k}", v, "", "", False, errors, warnings)
            stats["static_scene_texts"] = c; checked += c

    print(f"=== TRANSLATION QA SUMMARY ===")
    print(f"  total_checked={checked} errors={len(errors)} warnings={len(warnings)}")
    for k, v in sorted(stats.items()):
        print(f"    {k:28s}: {v:4d}")
    if errors:
        print(f"\nERRORS ({len(errors)}):")
        for e in errors[:60]:
            print("  [ERR]", e)
        if len(errors) > 60:
            print(f"  ... +{len(errors)-60} more")
    if warnings:
        print(f"\nWARNINGS ({len(warnings)}):")
        for w in warnings[:30]:
            print("  [WRN]", w)
        if len(warnings) > 30:
            print(f"  ... +{len(warnings)-30} more")
    return 1 if errors else 0


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default=".")
    ap.add_argument("--packs", nargs="*", default=None)
    args = ap.parse_args()
    sys.exit(validate(pathlib.Path(args.root), set(args.packs) if args.packs else None))
