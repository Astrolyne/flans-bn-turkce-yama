#!/usr/bin/env python3
"""
Flan's BN Turkish Localization - Phase 1 Reproducible Text Extractor
--------------------------------------------------------------------
Reads Unity serialized files directly from a local Flan's BN installation
(READ-ONLY; never modifies game files or saves) and outputs clean,
ID-keyed CN + EN + JP reference JSON files separated into:
  - extracted/story/             (Main Story, UI, Mansion, Cards <= 147, etc.)
  - extracted/rogue_quarantine/  (Rogue Mode content, separated for spoiler safety)

Usage:
  python tools/extract_all_texts.py --game-dir "D:\\SteamLibrary\\steamapps\\common\\Flan‘s BN" --out "."
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import struct
import sys
from collections import Counter
from typing import Any

import UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator


# ---------------------------------------------------------------------------
# Low-level Unity binary reader (exact C# Serializable layout parsers)
# ---------------------------------------------------------------------------

class Reader:
    def __init__(self, data: bytes, pos: int = 0):
        self.d = data
        self.p = pos

    def align4(self) -> None:
        r = self.p & 3
        if r:
            self.p += 4 - r

    def i32(self) -> int:
        v = struct.unpack_from("<i", self.d, self.p)[0]
        self.p += 4
        return v

    def f32(self) -> float:
        v = struct.unpack_from("<f", self.d, self.p)[0]
        self.p += 4
        return v

    def b_aligned(self) -> bool:
        v = self.d[self.p] != 0
        self.p += 1
        self.align4()
        return v

    def b_raw(self) -> bool:
        v = self.d[self.p] != 0
        self.p += 1
        return v

    def pptr(self) -> tuple[int, int]:
        fid = self.i32()
        pid = struct.unpack_from("<q", self.d, self.p)[0]
        self.p += 8
        return (fid, pid)

    def s(self) -> str:
        n = self.i32()
        if n < 0 or self.p + n > len(self.d):
            raise ValueError(f"Bad str len {n} at {self.p - 4}/{len(self.d)}")
        v = self.d[self.p : self.p + n].decode("utf-8", errors="replace")
        self.p += n
        self.align4()
        return v

    def list_i32(self) -> list[int]:
        n = self.i32()
        if n < 0 or self.p + n * 4 > len(self.d):
            raise ValueError(f"Bad list_i32 len {n} at {self.p - 4}")
        vals = list(struct.unpack_from(f"<{n}i", self.d, self.p))
        self.p += n * 4
        return vals

    def list_s(self) -> list[str]:
        n = self.i32()
        if n < 0 or n > 10000:
            raise ValueError(f"Bad list_s len {n} at {self.p - 4}")
        return [self.s() for _ in range(n)]

    def list_had_card(self) -> list[dict]:
        n = self.i32()
        if n < 0 or n > 5000:
            raise ValueError(f"Bad had_card len {n} at {self.p - 4}")
        return [{"cardID": self.i32(), "cardCount": self.i32()} for _ in range(n)]


def read_mb_header(r: Reader) -> str:
    r.pptr()  # m_GameObject
    r.i32()   # m_Enabled
    r.pptr()  # m_Script
    return r.s()


def parse_interactive_event_so(raw: bytes) -> dict:
    r = Reader(raw)
    name = read_mb_header(r)

    def read_choice() -> dict:
        is_end = r.b_aligned()
        is_ret = r.b_aligned()
        link_text = r.s()
        link_idx = r.i32()
        play_voices = r.i32()
        for _ in range(4):
            r.f32()  # bkcolor RGBA
        need_cond = r.b_aligned()
        need_cons = r.b_aligned()
        r.list_had_card()  # ConsumedItems
        r.list_had_card()  # needCards
        need_key = r.i32()
        need_char = r.i32()
        r.b_aligned()  # canGetItems
        r.list_had_card()  # getCharacter
        r.list_had_card()  # getItems
        r.list_had_card()  # getKeyItems
        r.list_had_card()  # getCard
        r.b_aligned()  # hadLinkGetCard
        r.i32()  # linkGetCardID
        return {
            "text": link_text,
            "linkActionIndex": link_idx,
            "isEndAction": is_end,
            "isReturnAction": is_ret,
            "playVoices": play_voices,
            "needCondition": need_cond,
            "needConsume": need_cons,
            "needKeyItemID": need_key,
            "needCharacterID": need_char,
        }

    def read_action() -> dict:
        r.b_aligned()  # changeBK
        r.pptr()       # bkSprite
        action_text = r.s()
        choices = {
            "choice1": read_choice(),
            "choice2": read_choice(),
            "choice3": read_choice(),
            "campfireReturn": read_choice(),
        }
        return {"actionText": action_text, "choices": choices}

    n = r.i32()
    events = []
    for _ in range(n):
        eid = r.i32()
        init_v = r.i32()
        end_a = r.i32()
        na = r.i32()
        actions = [read_action() for _ in range(na)]
        events.append({
            "eventId": eid,
            "initVoiceId": init_v,
            "endActionID": end_a,
            "actions": actions,
        })

    # bloodRabbitVariant
    bv_eid = r.i32()
    bv_iv = r.i32()
    bv_ea = r.i32()
    bv_na = r.i32()
    bv_actions = [read_action() for _ in range(bv_na)]

    # rogueEndingChoiceLabels
    nl = r.i32()
    labels = []
    for _ in range(nl):
        labels.append({"eventId": r.i32(), "choices": r.list_s()})

    assert r.p == len(raw), f"{name}: parsed {r.p}/{len(raw)} bytes!"
    return {
        "name": name,
        "events": events,
        "bloodRabbitVariant": {"eventId": bv_eid, "initVoiceId": bv_iv, "endActionID": bv_ea, "actions": bv_actions},
        "rogueEndingChoiceLabels": labels,
    }


def parse_character_data_so(raw: bytes) -> dict:
    r = Reader(raw)
    name = read_mb_header(r)

    def read_char() -> dict:
        cname = r.s()
        cid = r.i32()
        cdesc = r.s()
        r.pptr(); r.pptr(); r.pptr()
        itype = r.i32()
        lv = r.i32(); hp = r.i32()
        stats = [r.i32() for _ in range(6)]
        r.pptr(); r.pptr()
        is_buff = r.b_aligned()
        links = r.list_i32()
        skills = r.list_s()
        nd = r.i32()
        details = []
        for _ in range(nd):
            dlv = r.i32(); dhp = r.i32()
            dstats = [r.i32() for _ in range(6)]
            dskill = r.s()
            details.append({"level": dlv, "hp": dhp, "skillInfor": dskill})
        return {
            "itemID": cid,
            "name": cname,
            "description": cdesc,
            "skillInfor": skills,
            "details": details,
        }

    langs = {}
    for ln in ("cur", "CN", "EN", "JP", "KR", "RUS", "Sp"):
        cnt = r.i32()
        langs[ln] = [read_char() for _ in range(cnt)]
    r.pptr()  # rogueCompanionProfile
    assert r.p == len(raw), f"{name}: parsed {r.p}/{len(raw)} bytes!"
    return langs


def parse_enemy_data_so(raw: bytes) -> dict:
    r = Reader(raw)
    name = read_mb_header(r)
    ne = r.i32()
    enemies = []
    for _ in range(ne):
        eid = r.i32()
        enm = r.s()
        mhp = r.i32()
        r.list_i32()
        r.pptr()
        r.list_i32()
        r.list_had_card()
        r.list_had_card()
        enemies.append({"enemyID": eid, "defaultName": enm, "maxHP": mhp})
    langs = {ln: r.list_s() for ln in ("CN", "EN", "JP", "KR", "RUS", "Sp")}
    assert r.p == len(raw), f"{name}: parsed {r.p}/{len(raw)} bytes!"
    return {"enemies": enemies, "names": langs}


def parse_voice_data_so(raw: bytes) -> dict:
    r = Reader(raw)
    name = read_mb_header(r)
    nt = r.i32()
    for _ in range(nt):
        r.pptr()
    r.b_aligned(); r.b_aligned(); r.b_aligned()

    def read_vd():
        k = r.i32()
        out = []
        for _ in range(k):
            vid = r.i32()
            r.pptr()
            out.append(vid)
        return out

    cn_vd = read_vd()
    jp_vd = read_vd()
    vd = read_vd()
    langs = {ln: r.list_s() for ln in ("cur", "CN", "EN", "JP", "KR", "RUS", "Sp")}
    assert r.p == len(raw), f"{name}: parsed {r.p}/{len(raw)} bytes!"
    return {"voiceIDs": vd, "texts": langs}


def parse_gdm_keywords(raw: bytes) -> dict:
    # Locate cardKeyWord_CN deterministically by searching for aligned count=36 + "生命"
    anchor = "护盾".encode("utf-8")
    hit = raw.find(anchor)
    if hit < 0:
        raise RuntimeError("Could not locate cardKeyWord_CN anchor in GameDataManager raw bytes.")
    start = None
    for off in range(max(0, (hit - 400) & ~3), hit, 4):
        try:
            r = Reader(raw, off)
            n = r.i32()
            if n == 36:
                lst = [r.s() for _ in range(n)]
                if any("护盾" in x for x in lst):
                    start = off
                    break
        except Exception:
            continue
    if start is None:
        raise RuntimeError("Failed to find start of cardKeyWord_CN list.")

    r = Reader(raw, start)
    out = {}
    for ln in ("CN", "EN", "JP", "KR", "RUS", "Sp"):
        out[f"cardKeyWord_{ln}"] = r.list_s()
        out[f"cardKeyWordInfo_{ln}"] = r.list_s()
    out["usedCondition_default"] = r.s()
    out["conditionlist"] = r.list_s()
    # GameDataManager has CardUsedConditionInfo (runtime) + CN/EN/JP/KR/RUS/Sp (7 lists total)
    for ln in ("cur", "CN", "EN", "JP", "KR", "RUS", "Sp"):
        out[f"CardUsedConditionInfo_{ln}"] = r.list_s()
    return out


# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

def sha256_file(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def write_json(path: str, data: Any) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)


def find_gdm_raw(assets_dir: str) -> bytes:
    lvl0 = os.path.join(assets_dir, "level0")
    env = UnityPy.load(lvl0)
    for o in env.objects:
        if o.type.name == "MonoBehaviour":
            raw = o.get_raw_data()
            if "护盾".encode("utf-8") in raw and b"Shield" in raw and b"Health" in raw:
                return raw
    raise RuntimeError("GameDataManager MonoBehaviour not found in level0!")


def find_so_by_name(s0_file, target_names: set[str]) -> dict[str, Any]:
    found = {}
    for pid, obj in s0_file.objects.items():
        if obj.type.name == "MonoBehaviour":
            raw = obj.get_raw_data()
            if len(raw) >= 32:
                try:
                    n = struct.unpack_from("<i", raw, 28)[0]
                    if 0 <= n < 128 and 32 + n <= len(raw):
                        nm = raw[32 : 32 + n].decode("utf-8", errors="ignore")
                        if nm in target_names:
                            found[nm] = obj
                except Exception:
                    continue
    return found


def scan_rt_usage(decomp_dir: str | None) -> tuple[set[int], set[int]]:
    if not decomp_dir or not os.path.isdir(decomp_dir):
        return set(), set()
    story_ids: set[int] = set()
    rogue_ids: set[int] = set()
    for root, _, files in os.walk(decomp_dir):
        for fn in files:
            if not fn.endswith(".cs"):
                continue
            is_rogue = ("Rogue" in root) or fn.startswith("Rogue") or fn in ("LinkEventBoxs.cs", "EventBoxUnit.cs")
            txt = open(os.path.join(root, fn), encoding="utf-8", errors="ignore").read()
            for pat in (r"GetReferenceText\((\d+)\)", r"RogueText\.Get\((\d+)", r"\b(?:Ref|GetRef|Rt|RT|RefText)\s*\(\s*(\d+)\b"):
                for m in re.finditer(pat, txt):
                    (rogue_ids if is_rogue else story_ids).add(int(m.group(1)))
            if fn == "BagBookText.cs":
                # BagBookText.IdOf maps UI keys -> ReferenceText IDs (e.g. { "bag.team.title", 1423 })
                for m in re.finditer(r'\{\s*"bag\.[^"]+"\s*,\s*(\d+)\s*\}', txt):
                    story_ids.add(int(m.group(1)))
    return story_ids, rogue_ids


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--assets-dir", required=True, help="Directory containing level0..7 and sharedassets0.assets")
    ap.add_argument("--managed-dir", required=True, help="Directory containing Managed DLLs (read-only)")
    ap.add_argument("--streaming-dir", default=None, help="Optional StreamingAssets directory")
    ap.add_argument("--decomp-dir", default=None, help="Optional decompiled C# directory for Story/Rogue usage tagging")
    ap.add_argument("--out", required=True, help="Project root directory (e.g. D:\\installs\\ai\\Flan's BN TR Yama)")
    args = ap.parse_args()

    out_story = os.path.join(args.out, "extracted", "story")
    out_rogue = os.path.join(args.out, "extracted", "rogue_quarantine")
    os.makedirs(out_story, exist_ok=True)
    os.makedirs(out_rogue, exist_ok=True)

    gen = TypeTreeGenerator("2022.3.62f3")
    gen.load_local_dll_folder(args.managed_dir)

    s0_path = os.path.join(args.assets_dir, "sharedassets0.assets")
    env0 = UnityPy.load(s0_path)
    env0.typetree_generator = gen
    s0 = list(env0.files.values())[0]

    target_sos = {
        "ReferenceText_SO",
        "Card_SO", "Card_SO_EN", "Card_SO_JP",
        "ItemData_SO", "ItemData_SO_EN", "ItemData_SO_JP",
        "DeputyEventData_SO", "DeputyEventData_SO_EN", "DeputyEventData_SO_JP",
        "AyaInterview_SO_CN", "AyaInterview_SO_EN", "AyaInterview_SO_JP",
        "PatchCardData_SO_CN", "PatchCardData_SO_EN", "PatchCardData_SO_JP",
        "PatchItemData_SO_CN", "PatchItemData_SO_EN", "PatchItemData_SO_JP",
        "InteractiveEvent_SO", "InteractiveEvent_SO_EN", "InteractiveEvent_SO_JP",
        "CharacterData_SO", "EnemyData_SO", "VoiceData_SO",
        "GameDeputySource_SO", "DeputyCharacterData_SO",
    }
    sos = find_so_by_name(s0, target_sos)
    missing = sorted(target_sos - set(sos.keys()))
    if missing:
        raise RuntimeError(f"Missing SOs in sharedassets0.assets: {missing}")

    story_rt_ids, rogue_rt_ids = scan_rt_usage(args.decomp_dir)

    # 1. ReferenceText_SO (split cleanly by Story/Shared vs Rogue-exclusive)
    rt_tt = sos["ReferenceText_SO"].read_typetree()["referenceTexts_CN"]
    rt_story = []
    rt_rogue = []
    for e in rt_tt:
        rid = int(e["id"])
        rec = {
            "id": rid,
            "cn": e.get("referenceText", ""),
            "en": e.get("referenceTextEN", ""),
            "jp": e.get("referenceTextJP", ""),
            "shared_with_rogue": rid in rogue_rt_ids and rid in story_rt_ids,
            "tr": "",
        }
        # Any ID <= 373 belongs to main story/shared UI (except nothing exclusive);
        # >= 374 goes to story ONLY if explicitly referenced by non-Rogue code.
        is_story = (rid in story_rt_ids) or (rid <= 373 and rid not in (rogue_rt_ids - story_rt_ids))
        if is_story:
            rec["scope"] = "shared" if rid in rogue_rt_ids else "story"
            rt_story.append(rec)
        else:
            rec["scope"] = "rogue_quarantine"
            rt_rogue.append(rec)
    write_json(os.path.join(out_story, "reference_text_story.json"), rt_story)
    write_json(os.path.join(out_rogue, "reference_text_rogue.json"), rt_rogue)

    # 2. Card_SO (CN / EN / JP) — cardID <= 147 story, >= 148 rogue
    c_cn = sos["Card_SO"].read_typetree()
    c_en = sos["Card_SO_EN"].read_typetree()
    c_jp = sos["Card_SO_JP"].read_typetree()

    def idx_by(lst, key):
        return {x[key]: x for x in lst}

    ccn_m = idx_by(c_cn["cardData"], "itemID")
    cen_m = idx_by(c_en["cardData"], "itemID")
    cjp_m = idx_by(c_jp["cardData"], "itemID")
    cards_story, cards_rogue = [], []
    for cid in sorted(cen_m.keys()):
        cn_e, en_e, jp_e = ccn_m.get(cid, {}), cen_m[cid], cjp_m.get(cid, {})
        rec = {
            "cardID": cid,
            "cardType": en_e.get("cardType"),
            "cost": en_e.get("cardCost"),
            "deprecated": (cid == 27),
            "name": {"cn": cn_e.get("itemName", ""), "en": en_e.get("itemName", ""), "jp": jp_e.get("itemName", ""), "tr": ""},
            "description": {"cn": cn_e.get("itemDescription", ""), "en": en_e.get("itemDescription", ""), "jp": jp_e.get("itemDescription", ""), "tr": ""},
            "unlockTip": {"cn": cn_e.get("cardUnlockTip", ""), "en": en_e.get("cardUnlockTip", ""), "jp": jp_e.get("cardUnlockTip", ""), "tr": ""},
        }
        if cid <= 147:
            cards_story.append(rec)
        else:
            cards_rogue.append(rec)

    # Enemy action cards — split via index: 0..99 are story (Enemy33 Remilia uses 92..99!); >=100 rogue/extra
    eac_cn, eac_en, eac_jp = c_cn["enemyActionCards"], c_en["enemyActionCards"], c_jp["enemyActionCards"]
    eac_story, eac_rogue = [], []
    for i in range(len(eac_en)):
        cn_e = eac_cn[i] if i < len(eac_cn) else {}
        en_e = eac_en[i]
        jp_e = eac_jp[i] if i < len(eac_jp) else {}
        rec = {
            "index": i,
            "name": {"cn": cn_e.get("cardName", ""), "en": en_e.get("cardName", ""), "jp": jp_e.get("cardName", ""), "tr": ""},
            "description": {"cn": cn_e.get("description", ""), "en": en_e.get("description", ""), "jp": jp_e.get("description", ""), "tr": ""},
        }
        if i <= 99:
            eac_story.append(rec)
        else:
            eac_rogue.append(rec)

    # Battle buffs (0..18 are story incl. Remilia 16,17,18; >= 19 Rogue/extra)
    buffs_story, buffs_rogue = [], []
    for i in range(len(c_en["battleBuffs"])):
        cn_e = c_cn["battleBuffs"][i]
        en_e = c_en["battleBuffs"][i]
        jp_e = c_jp["battleBuffs"][i]
        rec = {
            "buffID": en_e.get("buffID", i),
            "name": {"cn": cn_e.get("battleName", ""), "en": en_e.get("battleName", ""), "jp": jp_e.get("battleName", ""), "tr": ""},
            "description": {"cn": cn_e.get("battleDescription", ""), "en": en_e.get("battleDescription", ""), "jp": jp_e.get("battleDescription", ""), "tr": ""},
        }
        if rec["buffID"] <= 18:
            buffs_story.append(rec)
        else:
            buffs_rogue.append(rec)

    write_json(os.path.join(out_story, "cards_story.json"), {
        "cards": cards_story,
        "enemyActionCards_0_99": eac_story,
        "battleBuffs_0_18": buffs_story,
        "cardSorts_count": len(c_en["cardSorts"]),
    })
    write_json(os.path.join(out_rogue, "cards_rogue.json"), {
        "cards": cards_rogue,
        "enemyActionCards_100_plus": eac_rogue,
        "battleBuffs_19_plus": buffs_rogue,
    })

    # 3. ItemData_SO
    i_cn = sos["ItemData_SO"].read_typetree()
    i_en = sos["ItemData_SO_EN"].read_typetree()
    i_jp = sos["ItemData_SO_JP"].read_typetree()

    def merge_items(cn_l, en_l, jp_l, id_key, split_max):
        mc = {x[id_key]: x for x in cn_l}
        mj = {x[id_key]: x for x in jp_l}
        st, rg = [], []
        for e in en_l:
            iid = e[id_key]
            c, j = mc.get(iid, {}), mj.get(iid, {})
            rec = {
                "id": iid,
                "name": {"cn": c.get("itemName", ""), "en": e.get("itemName", ""), "jp": j.get("itemName", ""), "tr": ""},
                "description": {"cn": c.get("itemDescription", ""), "en": e.get("itemDescription", ""), "jp": j.get("itemDescription", ""), "tr": ""},
            }
            (st if iid <= split_max else rg).append(rec)
        return st, rg

    cons_s, cons_r = merge_items(i_cn["consumerItemsData"], i_en["consumerItemsData"], i_jp["consumerItemsData"], "itemID", 999)
    keys_s, keys_r = merge_items(i_cn["keyItemsData"], i_en["keyItemsData"], i_jp["keyItemsData"], "itemID", 60)
    packs_s, packs_r = [], []
    p_cn_m = {x["keyItemID"]: x for x in i_cn["cardBoxData"]}
    p_jp_m = {x["keyItemID"]: x for x in i_jp["cardBoxData"]}
    for e in i_en["cardBoxData"]:
        kid = e["keyItemID"]
        c, j = p_cn_m.get(kid, {}), p_jp_m.get(kid, {})
        rec = {
            "keyItemID": kid,
            "name_source": "keyItems[keyItemID]",
            "cardCount": len(e.get("linkCards", [])),
        }
        (packs_s if kid <= 60 else packs_r).append(rec)

    write_json(os.path.join(out_story, "items_story.json"), {
        "consumerItems": cons_s,
        "keyItems": keys_s,
        "cardPacks": packs_s,
    })
    write_json(os.path.join(out_rogue, "items_rogue.json"), {
        "keyItems": keys_r,
        "cardPacks": packs_r,
    })

    # 4. DeputyEventData_SO (91 mansion events, all story)
    de_cn = sos["DeputyEventData_SO"].read_typetree()["deputyEvents"]
    de_en = sos["DeputyEventData_SO_EN"].read_typetree()["deputyEvents"]
    de_jp = sos["DeputyEventData_SO_JP"].read_typetree()["deputyEvents"]
    de_out = []
    for i in range(len(de_en)):
        c = de_cn[i] if i < len(de_cn) else {}
        e = de_en[i]
        j = de_jp[i] if i < len(de_jp) else {}
        cd, ed, jd = c.get("dialogs", []), e.get("dialogs", []), j.get("dialogs", [])
        dialogs = []
        for k in range(max(len(cd), len(ed), len(jd))):
            dialogs.append({
                "index": k,
                "characterId": (ed[k] if k < len(ed) else cd[k]).get("CharacterId"),
                "cn": cd[k].get("text", "") if k < len(cd) else "",
                "en": ed[k].get("text", "") if k < len(ed) else "",
                "jp": jd[k].get("text", "") if k < len(jd) else "",
                "tr": "",
            })
        de_out.append({"eventId": e.get("eventId", str(i)), "dialogs": dialogs})
    write_json(os.path.join(out_story, "deputy_events.json"), de_out)

    # 5. InteractiveEvent_SO (exact raw parser; 0..142 story vs 143..224 rogue_quarantine)
    ie_cn = parse_interactive_event_so(sos["InteractiveEvent_SO"].get_raw_data())
    ie_en = parse_interactive_event_so(sos["InteractiveEvent_SO_EN"].get_raw_data())
    ie_jp = parse_interactive_event_so(sos["InteractiveEvent_SO_JP"].get_raw_data())
    ie_story, ie_rogue = [], []
    for i in range(len(ie_en["events"])):
        ce = ie_cn["events"][i]
        ee = ie_en["events"][i]
        je = ie_jp["events"][i]
        eid = ee["eventId"]
        acts = []
        for k in range(max(len(ce["actions"]), len(ee["actions"]), len(je["actions"]))):
            ca = ce["actions"][k] if k < len(ce["actions"]) else {"actionText": "", "choices": {}}
            ea = ee["actions"][k] if k < len(ee["actions"]) else {"actionText": "", "choices": {}}
            ja = je["actions"][k] if k < len(je["actions"]) else {"actionText": "", "choices": {}}
            choices = {}
            for ck in ("choice1", "choice2", "choice3", "campfireReturn"):
                ct = ca["choices"].get(ck, {}).get("text", "")
                et = ea["choices"].get(ck, {}).get("text", "")
                jt = ja["choices"].get(ck, {}).get("text", "")
                if ct or et or jt:
                    choices[ck] = {"cn": ct, "en": et, "jp": jt, "tr": ""}
            acts.append({
                "actionIndex": k,
                "cn": ca["actionText"],
                "en": ea["actionText"],
                "jp": ja["actionText"],
                "tr": "",
                "choices": choices,
            })
        rec = {"eventId": eid, "initVoiceId": ee["InitVoiceId"] if "InitVoiceId" in ee else ee["initVoiceId"], "actions": acts}
        if eid < 143:
            ie_story.append(rec)
        else:
            ie_rogue.append(rec)
    write_json(os.path.join(out_story, "interactive_events_story.json"), ie_story)
    write_json(os.path.join(out_rogue, "interactive_events_rogue.json"), {
        "events": ie_rogue,
        "bloodRabbitVariant_en": ie_en["bloodRabbitVariant"],
        "rogueEndingChoiceLabels_en": ie_en["rogueEndingChoiceLabels"],
    })

    # 6. AyaInterview_SO (clean text fields only, no PPtr noise)
    ay_cn = sos["AyaInterview_SO_CN"].read_typetree()
    ay_en = sos["AyaInterview_SO_EN"].read_typetree()
    ay_jp = sos["AyaInterview_SO_JP"].read_typetree()
    write_json(os.path.join(out_story, "aya_interview.json"), {
        "interviews": [
            {
                "index": i,
                "characterID": ay_en["AyaInterviewsData"][i].get("theCharacterID"),
                "lines": [
                    {
                        "lineIndex": k,
                        "linkIndex": ay_en["AyaInterviewsData"][i]["interviewContents"][k].get("linkIndex"),
                        "cn": ay_cn["AyaInterviewsData"][i]["interviewContents"][k].get("content", "") if k < len(ay_cn["AyaInterviewsData"][i]["interviewContents"]) else "",
                        "en": ay_en["AyaInterviewsData"][i]["interviewContents"][k].get("content", ""),
                        "jp": ay_jp["AyaInterviewsData"][i]["interviewContents"][k].get("content", "") if k < len(ay_jp["AyaInterviewsData"][i]["interviewContents"]) else "",
                        "tr": "",
                    }
                    for k in range(len(ay_en["AyaInterviewsData"][i]["interviewContents"]))
                ],
            }
            for i in range(len(ay_en["AyaInterviewsData"]))
        ],
        "news": [
            {
                "index": i,
                "linkIndex": ay_en["theNewsLinkText"][i].get("linkIndex"),
                "cn": ay_cn["theNewsLinkText"][i].get("content", ""),
                "en": ay_en["theNewsLinkText"][i].get("content", ""),
                "jp": ay_jp["theNewsLinkText"][i].get("content", ""),
                "tr": "",
            }
            for i in range(len(ay_en["theNewsLinkText"]))
        ],
    })

    # 7. PatchCardData_SO & PatchItemData_SO
    pc_cn = sos["PatchCardData_SO_CN"].read_typetree()["patchCardDataList"]
    pc_en = sos["PatchCardData_SO_EN"].read_typetree()["patchCardDataList"]
    pc_jp = sos["PatchCardData_SO_JP"].read_typetree()["patchCardDataList"]
    write_json(os.path.join(out_story, "patch_card_data.json"), [
        {
            "index": i,
            "cn": pc_cn[i].get("cardDescription", ""),
            "en": pc_en[i].get("cardDescription", ""),
            "jp": pc_jp[i].get("cardDescription", ""),
            "tr": "",
        }
        for i in range(len(pc_en))
    ])

    pi_cn = sos["PatchItemData_SO_CN"].read_typetree()["patchItems"]
    pi_en = sos["PatchItemData_SO_EN"].read_typetree()["patchItems"]
    pi_jp = sos["PatchItemData_SO_JP"].read_typetree()["patchItems"]
    write_json(os.path.join(out_story, "patch_item_data.json"), [
        {
            "index": i,
            "cost": pi_en[i].get("cost"),
            "name": {"cn": pi_cn[i].get("itemName", ""), "en": pi_en[i].get("itemName", ""), "jp": pi_jp[i].get("itemName", ""), "tr": ""},
            "description": {"cn": pi_cn[i].get("description", ""), "en": pi_en[i].get("description", ""), "jp": pi_jp[i].get("description", ""), "tr": ""},
        }
        for i in range(len(pi_en))
    ])

    # 8. CharacterData_SO (0..12 story/summons, 13..17 rogue)
    chars = parse_character_data_so(sos["CharacterData_SO"].get_raw_data())
    ch_story, ch_rogue = [], []
    for i in range(len(chars["EN"])):
        c, e, j = chars["CN"][i], chars["EN"][i], chars["JP"][i]
        rec = {
            "itemID": e["itemID"],
            "is_summon": 7 <= e["itemID"] <= 12,
            "name": {"cn": c["name"], "en": e["name"], "jp": j["name"], "tr": ""},
            "description": {"cn": c["description"], "en": e["description"], "jp": j["description"], "tr": ""},
            "skillInfor": {"cn": c["skillInfor"], "en": e["skillInfor"], "jp": j["skillInfor"], "tr": []},
            "details": [
                {
                    "level": d_e["level"],
                    "hp": d_e["hp"],
                    "skillInfor": {
                        "cn": c["details"][k]["skillInfor"] if k < len(c["details"]) else "",
                        "en": d_e["skillInfor"],
                        "jp": j["details"][k]["skillInfor"] if k < len(j["details"]) else "",
                        "tr": "",
                    },
                }
                for k, d_e in enumerate(e["details"])
            ],
        }
        (ch_story if e["itemID"] <= 12 else ch_rogue).append(rec)
    write_json(os.path.join(out_story, "characters_story.json"), ch_story)
    write_json(os.path.join(out_rogue, "characters_rogue.json"), ch_rogue)

    # 9. EnemyData_SO (0..33 story, >= 34 rogue)
    en_data = parse_enemy_data_so(sos["EnemyData_SO"].get_raw_data())
    en_story, en_rogue = [], []
    for i, meta in enumerate(en_data["enemies"]):
        rec = {
            "enemyID": meta["enemyID"],
            "maxHP": meta["maxHP"],
            "name": {
                "cn": en_data["names"]["CN"][i],
                "en": en_data["names"]["EN"][i],
                "jp": en_data["names"]["JP"][i],
                "tr": "",
            },
        }
        (en_story if meta["enemyID"] <= 33 else en_rogue).append(rec)
    write_json(os.path.join(out_story, "enemies_story.json"), en_story)
    write_json(os.path.join(out_rogue, "enemies_rogue.json"), en_rogue)

    # 10. VoiceData_SO (24 entries; annotate MainVoiceHandle.cs:35 mapping!)
    vd = parse_voice_data_so(sos["VoiceData_SO"].get_raw_data())
    vt_to_events: dict[int, list[int]] = {}
    for ev_id in range(120, 127):
        vt_to_events.setdefault(ev_id - 120 + 2, []).append(ev_id)
    for ev_id in range(128, 140):
        vt_to_events.setdefault(ev_id - 128 + 9, []).append(ev_id)
    write_json(os.path.join(out_story, "voice_lines.json"), [
        {
            "voiceTextsIndex": i,
            "mappedVoiceEventIDs": vt_to_events.get(i, []),
            "cn": vd["texts"]["CN"][i],
            "en": vd["texts"]["EN"][i],
            "jp": vd["texts"]["JP"][i],
            "tr": "",
        }
        for i in range(len(vd["texts"]["EN"]))
    ])

    # 11. GameDeputySource_SO (scene names) & DeputyCharacterData_SO
    gds = sos["GameDeputySource_SO"].read_typetree()
    def clean_scenes(lst):
        return [
            {
                "senceNameID": x.get("senceNameID"),
                "cn": x.get("senceNameCN", x.get("senceName", "")),
                "en": x.get("senceNameEN", ""),
                "jp": x.get("senceNameJP", ""),
                "tr": "",
            }
            for x in lst
        ]
    write_json(os.path.join(out_story, "scene_names.json"), {
        "deputy": clean_scenes(gds.get("senceNameDatas", [])),
        "chapter01": clean_scenes(gds.get("EXADDITION_Chapter01_SenceNameDatas", [])),
        "chapter03": clean_scenes(gds.get("EXADDITION_Chapter03_SenceNameDatas", [])),
    })
    dc = sos["DeputyCharacterData_SO"].read_typetree()["deputyCharacterData"]
    write_json(os.path.join(out_story, "deputy_characters.json"), [
        {
            "index": i,
            "characterID": x.get("characterID", i),
            "cn": x.get("characterNameCN", x.get("characterName", "")),
            "en": x.get("characterNameEN", ""),
            "jp": x.get("characterNameJP", ""),
            "tr": "",
        }
        for i, x in enumerate(dc)
    ])

    # 12. GameDataManager keywords (level0)
    gdm_raw = find_gdm_raw(args.assets_dir)
    kws = parse_gdm_keywords(gdm_raw)
    write_json(os.path.join(out_story, "card_keywords.json"), {
        "keywords": [
            {
                "index": i,
                "cn": kws["cardKeyWord_CN"][i],
                "en": kws["cardKeyWord_EN"][i],
                "jp": kws["cardKeyWord_JP"][i],
                "info": {
                    "cn": kws["cardKeyWordInfo_CN"][i],
                    "en": kws["cardKeyWordInfo_EN"][i],
                    "jp": kws["cardKeyWordInfo_JP"][i],
                    "tr": "",
                },
                "tr": "",
            }
            for i in range(len(kws["cardKeyWord_EN"]))
        ],
        "usedCondition": {
            "cn": kws["conditionlist"][0],
            "en": kws["conditionlist"][1],
            "jp": kws["conditionlist"][2],
            "tr": "",
        },
        "usedConditionInfo": {
            "cn": kws["CardUsedConditionInfo_CN"],
            "en": kws["CardUsedConditionInfo_EN"],
            "jp": kws["CardUsedConditionInfo_JP"],
            "tr": [],
        },
    })

    # 13. Real credits roll baked inside level1 ('staff -1050 - 1050')
    credits_text = ""
    lvl1_path = os.path.join(args.assets_dir, "level1")
    if os.path.exists(lvl1_path):
        env1 = UnityPy.load(lvl1_path)
        env1.typetree_generator = gen
        af1 = list(env1.files.values())[0]
        for pid, obj in af1.objects.items():
            if obj.type.name == "MonoBehaviour":
                try:
                    tt = obj.read_typetree()
                    if "m_text" in tt:
                        go = af1.objects.get(tt.get("m_GameObject", {}).get("m_PathID", 0))
                        if go and go.read_typetree().get("m_Name") == "staff -1050 - 1050":
                            credits_text = tt["m_text"]
                            break
                except Exception:
                    continue
    write_json(os.path.join(out_story, "credits_roll.json"), {
        "source": "level1 / GameObject 'staff -1050 - 1050' (StaffAction.theStaff)",
        "original": credits_text,
        "tr": "",
        "note": "StreamingAssets/credits/*.txt dosyaları kullanılmayan şablondur; gerçek jenerik burasıdır.",
    })

    # 14. Hardcoded C# UI string candidates (non-Rogue only!)
    hc_candidates = []
    skip_hc_files = {
        "Benchmark01_UGUI.cs", "AnimationTestPanel.cs", "DropdownSample.cs",
        "BagLayoutDoc.cs", "BagBookKit.cs", "BagBookView.cs", "BagBookScroll.cs",
        "BagBookHost.cs", "BagBookSfx.cs", "BagLayoutState.cs", "BagLayoutNode.cs",
    }
    if args.decomp_dir and os.path.isdir(args.decomp_dir):
        str_pat = re.compile(
            r'(?:RogueText\.Get\(\d+,\s*"([^"]+)"\)'
            r'|PouchGuide\.Text\(\s*(?:\$?"([^"]+)"\s*,\s*\$?"([^"]+)")'
            r'|\.text\s*=\s*"([^"]{2,})"'
            r'|ShowTextTip\("([^"]{2,})"\)'
            r'|SetText\("([^"]{2,})"\))'
        )
        for root, _, files in os.walk(args.decomp_dir):
            for fn in files:
                if not fn.endswith(".cs"):
                    continue
                if "Rogue" in root or fn.startswith("Rogue") or fn in skip_hc_files:
                    continue
                if not any(k in fn for k in ("Skin", "Book", "UI", "Menu", "Battle", "Action", "Handle", "Tip", "Door", "Deputy", "Chapter", "Pouch", "FastCardBag", "GameDataManager")):
                    continue
                txt = open(os.path.join(root, fn), encoding="utf-8", errors="ignore").read()
                for ln, line in enumerate(txt.splitlines(), 1):
                    if "Debug.Log" in line or "[Header(" in line or "[Tooltip(" in line:
                        continue
                    for m in str_pat.finditer(line):
                        val = next((x for x in m.groups() if x), "")
                        if val and len(val) >= 2 and any(ch.isalpha() or ("\u4e00" <= ch <= "\u9fff") for ch in val):
                            if not re.match(r"^[a-z0-9_./:-]+$", val):
                                hc_candidates.append({"file": fn, "line": ln, "literal": val})
    write_json(os.path.join(out_story, "hardcoded_candidates.json"), hc_candidates)

    # 15. Inline C# UI localization modules & localized sprite inventory (Pass 3 catch)
    inline_ui_modules = []
    inline_targets = [
        ("Flan_BN.UI/BagBookText.cs", "inline_cjk_en_ui", "Çanta/kart kitabı tüm etiketleri C# içinde; ReferenceText_SO dışı."),
        ("Flan_BN.UI/BagBookSpread1.cs", "inline_multilang_ui", "Kitap 1. yayılım etiketleri ve EN sabitleri (Back / No linked cards / Card preview)."),
        ("Flan_BN.UI/BagBookSpread2.cs", "inline_multilang_ui", "Kitap 2. yayılım etiketleri, PouchGuide.Text ve L329 EN filtre/sıralama dizisi (All/Attack/Defense/Heal/Skill/Time/Cost/Type)."),
        ("Flan_BN.UI/BagBookUpgradePage.cs", "inline_cjk_en_ui", "Kart yükseltme sayfası etiketleri."),
        ("Flan_BN.UI/BagBookItemRules.cs", "inline_cjk_en_ui", "Eşya kategori başlıkları."),
        ("Flan_BN.UI/BagSkin.cs", "inline_cjk_en_ui", "Yükseltme/çanta ipucu metinleri ve currentLangauge == 0."),
        ("Flan_BN.UI/PouchGuide.cs", "inline_multilang_ui", "Hızlı Kese rehberi (5 dilli Text helper)."),
        ("Flan_BN.Battle/FastCardBag.cs", "inline_multilang_ui", "Savaş içi Hızlı Kese ipuçları."),
        ("Flan_BN.Battle/FindCardAddAction.cs", "inline_multilang_ui", "Hızlı Kese seçim limiti metni (interpolated PouchGuide.Text)."),
        ("Flan_BN.Battle/BattleTurnTip.cs", "fallback_cjk", "ReferenceText boşsa CN tur bildirimi yedeği (L499)."),
        ("Flan_BN.Battle/BattleUiSkin.cs", "inline_cjk_en_ui_mixed", "Kat adları + EndsWith('堆') + currentLangauge == 0 (Rogue/ortak ayrıştırılacak)."),
        ("Flan_BN.Battle/BattleFlowFx.cs", "inline_mixed_shared_rogue", "Ortak ve Rogue dizgelerini bir arada tutar; Faz 2'de spoiler sızdırmadan ayrıştırılacak."),
        ("Flan_BN.UI/PackOpenSkin.cs", "lang_branch", "currentLangauge == 0 kontrolü."),
        ("Flan_BN.UI/SaveBookUI.cs", "inline_cjk_en_ui", "Kayıt kitabı UI L(zh, en) yardımcısı."),
        ("Flan_BN.UI/NewMainMenuButton.cs", "lang_dropdown", "Dil seçici etiketleri (EN yuvasına 'Türkçe')."),
        ("Flan_BN.UI/OpitionCanvasHandle.cs", "lang_dropdown", "Ayarlar dil seçici etiketleri."),
        ("Flan_BN.UI/SpecialVFXHandle.cs", "lang_fontsize_and_layout", "EN/RU theTimeText.fontSize = 18f (CN/JP/KR: 24f); EN dayRect.localPosition = (-214,0,0) sabit (RU dinamik GetPreferredValues kullanır!)."),
        ("Flan_BN.UI/AyaInterViewAction.cs", "lang_fontsize_and_sprites", "EN/RU newsInfor.fontSize = 6.5f (CN: 8f, JP/KR: 7f) + enSprites[0..2] (AyaNewsList01EN)."),
        ("Flan_BN.UI/AyaBackAction.cs", "localized_sprite", "titleImage.sprite = localSpriteList[currentLangauge] (BunBunNews görseli)."),
        ("Flan_BN.UI/LocalizedTutorialImage.cs", "localized_sprite", "level1'de 3 öğretici görseli dile göre değiştirir."),
        ("Flan_BN.Battle/TurnEnd.cs", "lang_refresh", "Dil değişince tur bitir etiketini yeniler."),
        ("DeputyEvent_016.cs", "lang_char_index_fx", "L49-51: currentLangauge == 0 için SetWaveAnim(9, 11). TR'de zararsız."),
        ("Flan_BN.UI/EscMenuSkin.cs", "inline_mixed_and_ref", "Ref(1405..1408) ortak ESC menüsü ipuçları + EN sabit yedekleri (Quick Load / Load / Run Paused)."),
        ("Flan_BN.UI/CardFaceView.cs", "tag_replace_and_dice_abbr", "L90 diceSpec regex, L152 PlainTrait StartsWith, L223 <color=red>/<color=yellow>/<color=white><link tam eşleşmesi, L236-249 DiceWord TR kısaltmaları."),
        ("Flan_BN.UI/BagBookKit.cs", "layout_json_textkeys", "resources.assets:1490 (BagBook/layout JSON) 36 textKeys içerir; Faz 2'de tümünün BagBookText ile ezildiği doğrulanmalı."),
        ("Flan_BN.UI/OpitionCanvasHandle.cs", "lang_dropdown_and_textspeed", "Dil etiketleri (EN yuvasına 'Türkçe') + L1806 textSpeed=16f (EN) vs 8f/12f."),
        ("GameDataManager.cs", "hardcoded_buff_fallback", "L591: StateBuff.Frozen için sabit CN yedeği (RogueText 1260)."),
    ]
    if args.decomp_dir and os.path.isdir(args.decomp_dir):
        for rel, kind, note in inline_targets:
            fp = os.path.join(args.decomp_dir, rel.replace("/", os.sep))
            cjk_lines = 0
            if os.path.exists(fp):
                for line in open(fp, encoding="utf-8", errors="ignore"):
                    code = re.sub(r"//.*", "", line)
                    if any(s in code for s in ("Debug.Log", "LogWarning", "LogError", "[Header(", "[Tooltip(")):
                        continue
                    if re.search(r'"[^"]*[\u4e00-\u9fff]', code):
                        cjk_lines += 1
            inline_ui_modules.append({"file": rel, "kind": kind, "cjk_code_lines": cjk_lines, "note": note})
    write_json(os.path.join(out_story, "hardcoded_ui_modules.json"), {
        "modules": inline_ui_modules,
        "localized_textures": [
            {"asset": "sharedassets1.assets", "names": ["AyaNewsList01", "AyaNewsList01EN", "AyaNewsList01JP", "AyaNewsList01KR", "AyaNewsList01RUS"], "note": "AyaInterViewAction enSprites[0..2] (784x352)."},
            {"asset": "level1", "note": "3 LocalizedTutorialImage: TIP01 (heal_zh/en/ja/ko/ru, 544x240), Image (pouch_zh/en/ja/ko/ru, 800x224), TIP00 (burn_zh/en/ja/ko/ru, 880x584); AyaBackAction (AyaNewsBack_5=CN, _1=EN/Sp, _2=JP, _3=KR, _4=RUS, 160x50)."},
            {"asset": "resources.assets", "names": ["endturn_up", "endturn_down", "endturn_dim", "sb_cover", "heal_board", "koa_stamp", "koa_stamp_mark", "stamp_ink", "stamp_ring", "stamp_digits"], "note": "Faz 4 opsiyonel görsel yerelleştirme adayı (erase_rule_* ve fb_rule_* 1px ayraç çizgisidir, metin değildir!)."},
            {"asset": "sharedassets1.assets", "names": ["Game_UI_StartLoad", "Game_UI_Loading", "AyaNewsList00", "Game_UI_Themanu", "Game_UI_StoreBk", "Game_UI_KoishiLetter", "NewMainmenu_SettingBK"], "note": "Faz 4 görsel inceleme adayı."},
            {"asset": "level1_legacy_ui_text", "note": "KRİTİK: 2 canlı UnityEngine.UI.Text (pid=27003 TextTip, pid=25794 TurnEnd) Chusung-210529 kullanıyor (11/12 TR harfi eksik; TMP fallback çalışmaz, .font değişmeli!)."},
            {"asset": "level1_maintex_mismatch", "note": "60 TMP bileşeninde fontAsset.m_AtlasTextures[0] != sharedMaterial._MainTex; Faz 2 canlı testinde kontrol edilip gerekirse sharedMaterial normalize edilmeli."},
        ],
        "other_dev_artifacts": [
            {"path": "StreamingAssets/story/", "files": ["day1.xlsx", "录入表0408.xlsx", "补充说明.docx"], "note": "Kodda referans yok; geliştirici kaynak tabloları."},
            {"path": "Secret/TheSecretRoom.exe", "note": "Ana oyundan bağımsız ayrı Unity derlemesi."},
        ],
    })

    # 16. GameCD track titles (level0 GameDataManager.gameCDs — 10 CDs, no built-in i18n)
    music_cds = []
    cd_anchor = b"5. ERROR CD"
    cd_hit = gdm_raw.find(cd_anchor)
    if cd_hit > 0:
        # Walk backwards to find count=10 + CDID=0 + "0." string
        start_cd = None
        zero_hit = gdm_raw.rfind(b"0.", max(0, cd_hit - 500), cd_hit)
        if zero_hit >= 12:
            cand = zero_hit - 12
            if struct.unpack_from("<iii", gdm_raw, cand)[0] == 10 and struct.unpack_from("<i", gdm_raw, cand + 4)[0] == 0:
                start_cd = cand
        if start_cd is not None:
            r_cd = Reader(gdm_raw, start_cd)
            ncd = r_cd.i32()
            for _ in range(ncd):
                cid = r_cd.i32()
                cname = r_cd.s()
                r_cd.b_aligned()  # hadLock
                r_cd.pptr()       # cdClip
                music_cds.append({"cdID": cid, "original": cname, "tr": ""})
    write_json(os.path.join(out_story, "music_cds.json"), {
        "note": "GameDataManager.gameCDs içinde tek dilli (yerelleştirme tablosu yok); sanatçı adları korunmalıdır.",
        "cds": music_cds,
    })

    # 16b. Inline C#-only UI tables not stored in ReferenceText_SO (Pass 6 Subagent 1)
    inline_strings = {
        "BagBookSpread1": [
            {"id": "ProfileLabels", "cn": "介绍与卡牌", "en": "Bio & Cards", "jp": "紹介とカード", "tr": ""},
            {"id": "BackLabels", "cn": "返回", "en": "Back", "jp": "戻る", "tr": ""},
            {"id": "LinkedLabels", "cn": "关联卡牌", "en": "Linked cards", "jp": "関連カード", "tr": ""},
            {"id": "NoCards", "cn": "暂无关联卡牌", "en": "No linked cards", "jp": "関連カードなし", "tr": ""},
        ],
        "BagBookSpread2_OrderHeader": [
            {"index": 0, "cn": "全部", "en": "All", "jp": "すべて", "tr": ""},
            {"index": 1, "cn": "攻击", "en": "Attack", "jp": "攻撃", "tr": ""},
            {"index": 2, "cn": "防御", "en": "Defense", "jp": "防御", "tr": ""},
            {"index": 3, "cn": "治疗", "en": "Heal", "jp": "回復", "tr": ""},
            {"index": 4, "cn": "技能", "en": "Skill", "jp": "スキル", "tr": ""},
            {"index": 5, "cn": "时间", "en": "Time", "jp": "時間", "tr": ""},
            {"index": 6, "cn": "费用", "en": "Cost", "jp": "コスト", "tr": ""},
            {"index": 7, "cn": "类型", "en": "Type", "jp": "種類", "tr": ""},
        ],
        "BagBookSpread2_PouchDenial": [
            {"id": "FastLocked", "cn": "快捷小包尚未解锁", "en": "Quick Pouch locked", "jp": "ポーチは未解放です", "tr": ""},
            {"id": "FastFull", "cn": "小包已满", "en": "Pouch full", "jp": "ポーチがいっぱいです", "tr": ""},
            {"id": "Locked", "cn": "这张牌已锁定", "en": "This card is locked", "jp": "ロック中のカードです", "tr": ""},
            {"id": "Invalid", "cn": "这张牌无法放入小包", "en": "Cannot put this card in the pouch", "jp": "このカードは入れられません", "tr": ""},
        ],
        "PouchGuide": [
            {"line": 193, "cn": "在自己的回合，{0}打开小包。选好牌再确认，就能把它们加入手牌。取牌不消耗能量。", "en": "On your turn, {0} to open the pouch. Pick cards and confirm to add them to your hand for free.", "jp": "自分のターンに{0}ポーチを開きます。カードを選んで決定すると、エネルギーを使わずに手札に加えられます。", "tr": ""},
            {"line": 194, "id": "pad", "cn": "按 RB ", "en": "press RB", "jp": "RB で", "tr": ""},
            {"line": 194, "id": "mouse", "cn": "点击这里", "en": "click here", "jp": "ここを押して", "tr": ""},
            {"line": 199, "cn": "想把卡组里的牌放进小包？\n先<color=red>点击这张牌</color>，\n把它退回右页的卡牌库。\n记得给卡组补足 {0} 张。", "en": "<color=red>Click this card</color> to move it from your deck to the Collection on the right. Keep at least {0} cards in your deck.", "jp": "デッキのカードを<color=red>クリック</color>して\n右のコレクションに戻します。\nデッキには{0}枚以上必要です。", "tr": ""},
            {"line": 204, "cn": "在右页卡牌库里选择一张带有\n<color=red>烧毁</color>或<color=red>临时烧毁</color>的牌，\n用{0}放进快捷小包。", "en": "In your Collection, use\n{0} on a <color=red>Burn</color> or\n<color=red>Temporary Burn</color> card to put it\nin the Quick Pouch.", "jp": "右のコレクションで<color=red>焼却</color>か\n<color=red>一時焼却</color>のカードを選び、\n{0}で\nポーチに入れます。", "tr": ""},
            {"line": 205, "cn": "Ctrl + 左键", "en": "Ctrl + left-click", "jp": "Ctrl + 左クリック", "tr": ""},
            {"line": 210, "cn": "{0}可退回卡牌库。\n轮到你时，打开战斗画面右下角的\n小包取牌。点 <color=red>?</color> 可重看教学。", "en": "{0} to return it to your Collection. On your turn, open the pouch at the bottom right to take cards. Select <color=red>?</color> for help.", "jp": "{0}とカードを一覧に戻せます。戦闘中は自分のターンに右下のポーチから取り出せます。<color=red>?</color> で説明を再表示します。", "tr": ""},
            {"line": 211, "id": "pad", "cn": "选中小包里的牌按 X", "en": "Select a pouch card and press X", "jp": "ポーチのカードを選び X を押す", "tr": ""},
            {"line": 211, "id": "mouse", "cn": "点击小包里的牌", "en": "Click a card in the pouch", "jp": "ポーチのカードを押す", "tr": ""},
        ],
        "FastCardBag": [
            {"line": 98, "cn": "小包为空\n请从卡牌库装入烧毁牌", "en": "Pouch empty.\nAdd Burn cards in Collection.", "jp": "ポーチは空です\nコレクションから追加", "tr": ""},
            {"line": 102, "cn": "手牌已满\n请先腾出空位", "en": "Hand full.\nMake room first.", "jp": "手札がいっぱいです\n先に空きを作ってください", "tr": ""},
            {"line": 104, "cn": "在自己的回合\n从小包取牌加入手牌", "en": "On your turn, add cards\nfrom the pouch to your hand.", "jp": "自分のターンにポーチから\n手札に加えられます", "tr": ""},
        ],
        "FindCardAddAction": [
            {"line": 236, "cn": "最多取 {0} 张", "en": "Take up to {0}", "jp": "最大 {0} 枚選択", "tr": ""},
        ],
        "BagBookUpgradePage": [
            {"line": 232, "cn": "Lv. 0", "en": "Lv. 0", "jp": "Lv. 0", "tr": ""},
        ],
        "LanguageDropdownSlot1": [
            {"files": ["NewMainMenuButton.cs:122", "OpitionCanvasHandle.cs:1862"], "en": "English", "tr": "Türkçe"},
        ],
    }
    write_json(os.path.join(out_story, "inline_csharp_strings.json"), inline_strings)

    # 16c. Confirmed live static unlocalized scene TMPs & legacy UI.Text (Pass 6 Subagent 2)
    write_json(os.path.join(out_story, "static_scene_texts.json"), {
        "live_tmp": [
            {"scene": "level1", "pid": 23256, "path": "ActionPartCanvas/PatchStoreAction/LackTip", "original": "灵感不足", "tr": ""},
            {"scene": "level1", "pid": "23095,23120,23240", "path": "ActionPartCanvas/AyaBackAction/TheMain/BackInfors/Infor0{0,1,2}/Anwers/Image/Text (TMP)", "original": "按下<color=green> A </color>查看评论!", "tr": ""},
            {"scene": "level1", "pid": 23308, "path": "ActionPartCanvas/AyaInterViewAction/Center/Text (TMP)", "original": "文文\n新闻", "tr": ""},
            {"scene": "level1", "pid": 23385, "path": "ActionPartCanvas/AyaInterViewAction/News02 PosY:-350->0/NewsTip", "original": "NEWS!", "tr": ""},
            {"scene": "level1", "pid": "23982x16", "path": "ActionPartCanvas/PatchStoreAction/StorePanel/ItemUnitList/PatchStoreUnit*/New", "original": "New!\n", "tr": ""},
            {"scene": "level1", "pid": "24057x12", "path": "ActionPartCanvas/StoreAction/TheStoreList/StoreUnit*/ControllerTip/Text (TMP)", "original": "购买", "tr": ""},
            {"scene": "level1", "pid": 23392, "path": "BattlePartCanvas/EndAction DROP/VoidTip", "original": "空", "tr": ""},
            {"scene": "level1", "pid": 23521, "path": "ActionPartCanvas/UpLevelCharacterAction/UpLevelPanel/Mate/NewTip", "original": "New!", "tr": ""},
        ],
        "verify_in_game_tmp": [
            {"scene": "level3", "pid": 10166, "path": "Game_Predemo_AnimaContorl/MapTexts/TabKeyTip", "original": "按下Tab\n打开背包与卡组", "note": "StartShowMapTextTips şu an çağrılmıyor."},
            {"scene": "level1", "pid": "23033,23136", "path": "SpecialVFXCanvas/TheStoryReady/Text (TMP) (1)/(2)", "original": "开始 / 等等", "note": "Aktif kullanılıp kullanılmadığı canlı testte doğrulanacak."},
            {"scene": "level1", "pid": "23564,23441", "path": "ActionPartCanvas/UpdataCardAction/ControllerTip/Text (TMP)", "original": "关闭升级 / 查看升级", "note": "Gamepad UI."},
            {"scene": "level1", "pid": "23525,23405", "path": "BattlePartCanvas/FailAction/Image/...", "original": "失败! / 读取存档", "note": "BattleFlowFx eski katmanı mı kontrol edilecek."},
            {"scene": "sharedassets0:4538", "pid": 4538, "path": "CharacterInter_SO", "original": "你好呀", "note": "MainCharacterTalkAction stub kaydı."},
        ],
        "live_legacy_ui_text_font_swap": [
            {"scene": "level1", "pid": 27003, "path": "BattlePartCanvas/Buttons/TextTip/Text (Legacy)", "font": "Chusung-210529", "rt": "54/55/56", "action": "Çalışma zamanında .font = LanaPixel / Silver / ChillBitmap_7px"},
            {"scene": "level1", "pid": 25794, "path": "BattlePartCanvas/Buttons/TurnEnd/Text (Legacy)", "font": "Chusung-210529", "rt": "179", "action": "Çalışma zamanında .font = LanaPixel / Silver / ChillBitmap_7px"},
        ],
    })

    # 17. Master index & source SHA-256 (for reproducibility without shipping game assets)
    summary = {
        "unity_version": "2022.3.62f3",
        "source_hashes": {
            "sharedassets0.assets": sha256_file(s0_path),
            "level0": sha256_file(os.path.join(args.assets_dir, "level0")),
        },
        "counts": {
            "story": {
                "reference_text": len(rt_story),
                "cards": len(cards_story),
                "enemy_action_cards_0_99": len(eac_story),
                "battle_buffs_0_18": len(buffs_story),
                "consumer_items": len(cons_s),
                "key_items": len(keys_s),
                "card_packs": len(packs_s),
                "deputy_events": len(de_out),
                "deputy_dialogs": sum(len(x["dialogs"]) for x in de_out),
                "interactive_events": len(ie_story),
                "interactive_actions": sum(len(x["actions"]) for x in ie_story),
                "aya_interviews": len(ay_en["AyaInterviewsData"]),
                "aya_news": len(ay_en["theNewsLinkText"]),
                "patch_card_effects": len(pc_en),
                "patch_shop_items": len(pi_en),
                "characters_and_summons": len(ch_story),
                "enemies": len(en_story),
                "voice_lines": len(vd["texts"]["EN"]),
                "scene_names_deputy": len(gds.get("senceNameDatas", [])),
                "scene_names_ch01": len(gds.get("EXADDITION_Chapter01_SenceNameDatas", [])),
                "scene_names_ch03": len(gds.get("EXADDITION_Chapter03_SenceNameDatas", [])),
                "deputy_characters": len(dc),
                "card_keywords": len(kws["cardKeyWord_EN"]),
                "music_cds": len(music_cds),
                "hardcoded_candidates": len(hc_candidates),
            },
            "rogue_quarantine": {
                "reference_text": len(rt_rogue),
                "cards": len(cards_rogue),
                "enemy_action_cards_100_plus": len(eac_rogue),
                "battle_buffs_19_plus": len(buffs_rogue),
                "key_items": len(keys_r),
                "card_packs": len(packs_r),
                "interactive_events": len(ie_rogue),
                "characters": len(ch_rogue),
                "enemies": len(en_rogue),
            },
        },
        "note": "StreamingAssets/credits/*.txt and languages/*.json are unused Unity template placeholders.",
    }
    write_json(os.path.join(args.out, "extracted", "raw_index.json"), summary)
    print(json.dumps(summary["counts"], ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())
