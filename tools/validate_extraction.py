#!/usr/bin/env python3
"""
Flan's BN Turkish Localization - Phase 1 Extraction Validator & Quality Auditor
-------------------------------------------------------------------------------
Audits extracted/story/*.json ONLY (keeps rogue_quarantine untouched except count check)
and generates:
  - docs/QUALITY_ISSUES.md   (CN vs EN mismatches, missing fields, tags, placeholders, NBSP, duplicates)
  - prints a concise summary of story-only translation scope (words/entries).
"""

from __future__ import annotations

import argparse
import json
import os
import re
import sys
from collections import Counter

TAG_RE = re.compile(r"</?[a-zA-Z]+(?:=[^>]+)?>")
PLACEHOLDER_RE = re.compile(r"\{[0-9]+\}|(?<![A-Za-z])[Vv]alue(?![A-Za-z])|%[sd]")
CARD_EFFECT_TOKEN_RE = re.compile(r"(?<![A-Za-z])(?:AllAttack|Attack|TeamDense|Defense|TeamHeal|Heal|SelfDemage|StroeEnergy|TeamDemage)(?![A-Za-z])")
NUM_RE = re.compile(r"\d+(?:\.\d+)?")
FULLWIDTH_RE = re.compile(r"[！-～，。、：；「」『』《》【】（）—]")
NBSP_RE = re.compile(r"[\u00a0\u3000\u200b\ufeff]")
CJK_RE = re.compile(r"[\u4e00-\u9fff]")


def iter_story_strings(story_dir: str):
    """Yield (source, key_id, cn, en, jp) tuples for every translatable story unit."""
    def ld(fn):
        return json.load(open(os.path.join(story_dir, fn), encoding="utf-8"))

    for e in ld("reference_text_story.json"):
        yield ("reference_text", f"RT#{e['id']}", e["cn"], e["en"], e["jp"])

    cs = ld("cards_story.json")
    for c in cs["cards"]:
        yield ("card_name", f"Card#{c['cardID']}.name", c["name"]["cn"], c["name"]["en"], c["name"]["jp"])
        yield ("card_desc", f"Card#{c['cardID']}.desc", c["description"]["cn"], c["description"]["en"], c["description"]["jp"])
        if c["unlockTip"]["cn"] or c["unlockTip"]["en"]:
            yield ("card_unlock", f"Card#{c['cardID']}.unlock", c["unlockTip"]["cn"], c["unlockTip"]["en"], c["unlockTip"]["jp"])
    for ac in cs["enemyActionCards_0_99"]:
        yield ("enemy_act_name", f"EAct#{ac['index']}.name", ac["name"]["cn"], ac["name"]["en"], ac["name"]["jp"])
        yield ("enemy_act_desc", f"EAct#{ac['index']}.desc", ac["description"]["cn"], ac["description"]["en"], ac["description"]["jp"])
    for bf in cs["battleBuffs_0_18"]:
        yield ("buff_name", f"Buff#{bf['buffID']}.name", bf["name"]["cn"], bf["name"]["en"], bf["name"]["jp"])
        yield ("buff_desc", f"Buff#{bf['buffID']}.desc", bf["description"]["cn"], bf["description"]["en"], bf["description"]["jp"])

    it = ld("items_story.json")
    for x in it["consumerItems"]:
        yield ("item_cons", f"Cons#{x['id']}.name", x["name"]["cn"], x["name"]["en"], x["name"]["jp"])
        yield ("item_cons_desc", f"Cons#{x['id']}.desc", x["description"]["cn"], x["description"]["en"], x["description"]["jp"])
    for x in it["keyItems"]:
        yield ("item_key", f"Key#{x['id']}.name", x["name"]["cn"], x["name"]["en"], x["name"]["jp"])
        yield ("item_key_desc", f"Key#{x['id']}.desc", x["description"]["cn"], x["description"]["en"], x["description"]["jp"])

    for ev in ld("deputy_events.json"):
        for d in ev["dialogs"]:
            yield ("deputy_dialog", f"DE#{ev['eventId']}[{d['index']}]", d["cn"], d["en"], d["jp"])

    for ev in ld("interactive_events_story.json"):
        for a in ev["actions"]:
            yield ("ie_action", f"IE#{ev['eventId']}[{a['actionIndex']}]", a["cn"], a["en"], a["jp"])
            for ck, cv in a["choices"].items():
                yield ("ie_choice", f"IE#{ev['eventId']}[{a['actionIndex']}].{ck}", cv["cn"], cv["en"], cv["jp"])

    ay = ld("aya_interview.json")
    for iv in ay["interviews"]:
        for ln in iv["lines"]:
            yield ("aya_interview", f"Aya#{iv['index']}[{ln['lineIndex']}]", ln["cn"], ln["en"], ln["jp"])
    for nw in ay["news"]:
        yield ("aya_news", f"AyaNews#{nw['index']}", nw["cn"], nw["en"], nw["jp"])

    for p in ld("patch_card_data.json"):
        yield ("patch_card", f"PatchCard#{p['index']}", p["cn"], p["en"], p["jp"])
    for p in ld("patch_item_data.json"):
        yield ("patch_item", f"PatchItem#{p['index']}.name", p["name"]["cn"], p["name"]["en"], p["name"]["jp"])
        yield ("patch_item_desc", f"PatchItem#{p['index']}.desc", p["description"]["cn"], p["description"]["en"], p["description"]["jp"])

    for ch in ld("characters_story.json"):
        yield ("char_name", f"Char#{ch['itemID']}.name", ch["name"]["cn"], ch["name"]["en"], ch["name"]["jp"])
        yield ("char_desc", f"Char#{ch['itemID']}.desc", ch["description"]["cn"], ch["description"]["en"], ch["description"]["jp"])
        for si, (cn_s, en_s, jp_s) in enumerate(zip(ch["skillInfor"]["cn"], ch["skillInfor"]["en"], ch["skillInfor"]["jp"])):
            yield ("char_skill", f"Char#{ch['itemID']}.skill[{si}]", cn_s, en_s, jp_s)
        for d in ch["details"]:
            yield ("char_detail_skill", f"Char#{ch['itemID']}.lv{d['level']}.skill", d["skillInfor"]["cn"], d["skillInfor"]["en"], d["skillInfor"]["jp"])

    for en in ld("enemies_story.json"):
        yield ("enemy_name", f"Enemy#{en['enemyID']}", en["name"]["cn"], en["name"]["en"], en["name"]["jp"])

    for vl in ld("voice_lines.json"):
        idx = vl.get("voiceTextsIndex", vl.get("index", 0))
        yield ("voice", f"Voice#{idx}", vl["cn"], vl["en"], vl["jp"])

    sn = ld("scene_names.json")
    for grp in ("deputy", "chapter01", "chapter03"):
        for x in sn[grp]:
            yield ("scene_name", f"Scene.{grp}#{x['senceNameID']}", x["cn"], x["en"], x["jp"])

    for dc in ld("deputy_characters.json"):
        yield ("deputy_char", f"DepChar#{dc['characterID']}", dc["cn"], dc["en"], dc["jp"])

    kw = ld("card_keywords.json")
    for k in kw["keywords"]:
        yield ("card_kw", f"KW#{k['index']}", k["cn"], k["en"], k["jp"])
        yield ("card_kw_info", f"KW#{k['index']}.info", k["info"]["cn"], k["info"]["en"], k["info"]["jp"])
    yield ("card_used_cond", "UsedCond", kw["usedCondition"]["cn"], kw["usedCondition"]["en"], kw["usedCondition"]["jp"])
    for i in range(len(kw["usedConditionInfo"]["en"])):
        yield ("card_used_cond_info", f"UsedCondInfo#{i}", kw["usedConditionInfo"]["cn"][i], kw["usedConditionInfo"]["en"][i], kw["usedConditionInfo"]["jp"][i])


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", required=True, help="Project root directory")
    args = ap.parse_args()

    story_dir = os.path.join(args.root, "extracted", "story")
    rogue_dir = os.path.join(args.root, "extracted", "rogue_quarantine")
    docs_dir = os.path.join(args.root, "docs")
    os.makedirs(docs_dir, exist_ok=True)

    issues = {
        "missing_en": [],
        "cjk_left_in_en": [],
        "tag_mismatch": [],
        "placeholder_mismatch": [],
        "number_mismatch": [],
        "nbsp_or_zero_width": [],
        "fullwidth_in_en": [],
        "newline_mismatch": [],
        "literal_backslash_n": [],
        "unbalanced_tags": [],
        "card_effect_token_mismatch": [],
    }
    tag_tok_re = re.compile(r"</?([a-zA-Z]+)(?:=[^>]*)?>")
    deputy_nonempty = 0

    total_entries = 0
    non_empty_entries = 0
    total_en_words = 0
    total_cn_chars = 0
    en_freq = Counter()
    by_source = Counter()
    en_words_by_src = Counter()

    for src, kid, cn, en, jp in iter_story_strings(story_dir):
        cn = cn or ""
        en = en or ""
        jp = jp or ""
        total_entries += 1
        by_source[src] += 1
        if cn.strip() or en.strip():
            non_empty_entries += 1
            if src == "deputy_dialog":
                deputy_nonempty += 1
            total_en_words += len(en.split())
            total_cn_chars += len(cn)
            en_words_by_src[src] += len(en.split())
            if en.strip():
                en_freq[en.strip()] += 1

        if cn.strip() and not en.strip():
            issues["missing_en"].append((kid, cn[:80]))
            continue
        if en.strip() and CJK_RE.search(en):
            issues["cjk_left_in_en"].append((kid, cn[:50], en[:50]))

        tags_cn = TAG_RE.findall(cn)
        tags_en = TAG_RE.findall(en)
        if Counter(tags_cn) != Counter(tags_en):
            issues["tag_mismatch"].append((kid, tags_cn, tags_en))

        # Case-sensitive placeholder check! ("Value" and "value" are distinct in game code!)
        ph_cn = Counter(PLACEHOLDER_RE.findall(cn))
        ph_en = Counter(PLACEHOLDER_RE.findall(en))
        if ph_cn != ph_en:
            issues["placeholder_mismatch"].append((kid, dict(ph_cn), dict(ph_en)))

        if src == "card_desc":
            et_cn = Counter(CARD_EFFECT_TOKEN_RE.findall(TAG_RE.sub("", cn)))
            et_en = Counter(CARD_EFFECT_TOKEN_RE.findall(TAG_RE.sub("", en)))
            if et_cn != et_en:
                issues["card_effect_token_mismatch"].append((kid, dict(et_cn), dict(et_en)))

        # Compare numbers ignoring inside tags
        clean_cn = TAG_RE.sub("", cn)
        clean_en = TAG_RE.sub("", en)
        if Counter(NUM_RE.findall(clean_cn)) != Counter(NUM_RE.findall(clean_en)):
            # ignore trivial numbering on choices like "1." if CN lacks/has it differently
            if src != "ie_choice":
                issues["number_mismatch"].append((kid, NUM_RE.findall(clean_cn), NUM_RE.findall(clean_en), cn[:40], en[:40]))

        if NBSP_RE.search(en) or NBSP_RE.search(cn):
            issues["nbsp_or_zero_width"].append(kid)

        if FULLWIDTH_RE.search(en):
            issues["fullwidth_in_en"].append((kid, "".join(sorted(set(FULLWIDTH_RE.findall(en))))))

        if cn.count("\n") != en.count("\n"):
            issues["newline_mismatch"].append((kid, cn.count("\n"), en.count("\n")))

        if "\\n" in en or "\\n" in cn:
            issues["literal_backslash_n"].append((kid, "EN" if "\\n" in en else "", "CN" if "\\n" in cn else ""))

        for fld_name, s in (("cn", cn), ("en", en)):
            if not s:
                continue
            stack = []
            bad = None
            for m in tag_tok_re.finditer(s):
                full = m.group(0)
                name = m.group(1).lower()
                if name in ("br", "sprite", "space", "indent", "pos", "voffset", "cspace", "line-height", "align", "page"):
                    continue
                if full.startswith("</"):
                    if not stack or stack[-1] != name:
                        bad = f"unexpected {full}"
                        break
                    stack.pop()
                elif name in ("color", "size", "b", "i", "u", "s", "link", "nobr", "mark", "sup", "sub", "alpha", "style"):
                    stack.append(name)
            if bad or stack:
                issues["unbalanced_tags"].append((kid, fld_name, bad or f"unclosed={stack}"))

    # Sanity check rogue quarantine isolation & extraction completeness regressions
    cards_s = json.load(open(os.path.join(story_dir, "cards_story.json"), encoding="utf-8"))
    assert all(c["cardID"] <= 147 for c in cards_s["cards"]), "Rogue card leaked into story!"
    assert len(cards_s["enemyActionCards_0_99"]) == 100, "Story enemyActionCards must cover 0..99 (incl. Remilia 94..99)!"
    items_s = json.load(open(os.path.join(story_dir, "items_story.json"), encoding="utf-8"))
    assert all(x["id"] <= 60 for x in items_s["keyItems"]), "Rogue key item leaked into story!"
    chars_s = json.load(open(os.path.join(story_dir, "characters_story.json"), encoding="utf-8"))
    assert all(x["itemID"] <= 12 for x in chars_s), "Rogue character leaked into story!"
    enemies_s = json.load(open(os.path.join(story_dir, "enemies_story.json"), encoding="utf-8"))
    assert all(x["enemyID"] <= 33 for x in enemies_s), "Rogue enemy leaked into story!"
    ie_s = json.load(open(os.path.join(story_dir, "interactive_events_story.json"), encoding="utf-8"))
    assert all(x["eventId"] < 143 for x in ie_s), "Rogue interactive event leaked into story!"
    assert deputy_nonempty >= 290, f"Deputy dialog extraction regression! Only {deputy_nonempty} non-empty lines."
    rt_story_ids = {x["id"] for x in json.load(open(os.path.join(story_dir, "reference_text_story.json"), encoding="utf-8"))}
    missing_bag_rt = [i for i in ([1243] + list(range(1423, 1451))) if i not in rt_story_ids]
    assert not missing_bag_rt, f"Missing BagBookText RT IDs in story: {missing_bag_rt}"
    assert os.path.isdir(rogue_dir)

    dup_saved = sum(cnt - 1 for cnt in en_freq.values() if cnt > 1)
    unique_en = len(en_freq)

    # Write docs/QUALITY_ISSUES.md
    lines = [
        "# Kalite ve Kaynak Anomali Raporu (`extracted/story/`)",
        "",
        "Bu rapor, **yalnızca ana hikâye / ortak UI** metinlerini (`rogue_quarantine` hariç) otomatik olarak denetler.",
        "Çeviriye geçmeden önce bu maddelere özellikle dikkat edilmelidir.",
        "",
        "## Özet İstatistikler",
        f"- Toplam taranan alan: **{total_entries}** (dolu: **{non_empty_entries}**)",
        f"- Benzersiz EN metin: **{unique_en}** (tekrar eden girişten kazanım: **{dup_saved}**)",
        f"- Toplam EN kelime sayısı: **{total_en_words}**",
        f"- Toplam CN karakter sayısı: **{total_cn_chars}**",
        "",
        "### Bilinen Kritik Çeviri Sapmaları (Manuel Saptama — 6. Tur Tam Liste)",
        "- **`EAct#29.desc` (`Enemy13.cs:315-318`) — KRİTİK:** EN `friendly units` yazmış (YANLIŞ!); kod `GetActiveMates().GetHeal(value)` ile **oyuncunun takımını** iyileştirir. CN/JP doğru!",
        "- **`RT#236` (`勇气`/Cesaret) — KRİTİK:** EN/SP `burst ... shut` (kapattı) yazmış (TERS ANLAM!); CN/JP/KR/RUS hepsi **AÇTI** diyor.",
        "- **`RT#237` / `RT#238` ve `RT#239` / `RT#240` (`TheStoryAction`) — KRİTİK:** **EN, SP VE JP** ters eşleşmiş! Türkçe çeviri yalnız **CN (+KR/RUS)** aslına göre yapılmalı (`237`=Kendini Bilmek, `238`=Körlük, `239`=Eleştiri, `240`=Koza Bağı).",
        "- **`RT#338` – `RT#341` (`END.02`) — KRİTİK:** **JP de ayrışan EN/SP taslağıyla eşleşiyor!** İki farklı senaryo var: **CN+KR+RUS** vs **JP+EN+SP** (`glossary_review.md` #10 güncellendi).",
        "- **`RT#12` (Deste Boyutu) — KRİTİK:** EN `more than 20 and less than 30` (21–29) yazmış; CN/JP/KR/RUS **20–30 dâhil**.",
        "- **`IE#16[3]` — KRİTİK:** EN/SP yanlışlıkla `IE#16[1]` ceset/giysi paragrafını yapıştırmış! Gerçek metin **kar yığını / gizli kese** paragrafıdır (CN/KR/RUS doğru).",
        "- **`RT#23, 24, 121, 122, 123` — KRİTİK:** EN, `Card#02` **`Heal`** (Şifa/İyileştirme) kartını `KW#22` **`Rejuvenation`** (Yenilenme buff'ı) ile karıştırmış!",
        "- **`RT#310`:** EN Kasen (`@包子仙` / `@饅頭仙人`) yerine `@Bunbun Sage` yazmış ve `vursed` hatası yapmış.",
        "- **`RT#306` / `RT#307`:** `AyaBackAction.cs:104-134` bunların alternatif `3.` başlıkları olduğunu doğrular; EN/SP yanlışlıkla `4.` / `5.` yapmış (`RT#304`: eksik nokta).",
        "- **`Card#11, 16, 36, 41, 81, 82, 95, 96, 97, 98.unlock`:** `16/41` CN+RUS `Lv2` (EN/JP/KR `Lv1` yanlış); `11/36/81/82/97/98` CN+RUS `???` (EN `Need Lv1` yanlış); `95/96` EN'de `需要 ???` kalıntısı.",
        "- **`EAct#62/64` (`空`):** `Enemy27.cs` boş aksiyon (TR: `Boş` / `Etki yok`). **`EAct#96`** (`Enemy33.cs`): yalnız **oyuncu takımındaki** Kanama'yı siler (EN doğru). **`EAct#98`**: buff başına değil **katman (`stateRound`) başına** iyileştirir (CN/JP doğru). **`EAct#87`**: kod `<= 0.3f` (EN `30% or below` doğru).",
        "- **`EAct#94..99` (Remilia `Enemy33`):** `EAct#94` (`stcks`), `EAct#97` (EN tek sayı kısaltması — `Enemy33.cs:420-421` 3+3 doğrular; TR'de `3'er` açık yaz), `EAct#98` (`all buff`), `EAct#99` (`amout`). `EAct` içindeki 47 `value`/`Value` farkı `EnemyEXaction.cs:109` nedeniyle zararsız; `IE#33[1]` ise İngilizce isim `'value'` olduğu için **yanlış pozitif**.",
        "- **`Card#139.name` (`临时毛球!`):** EN yanlışlıkla `+` eklemiş (`Little Hairball!+`, yükseltilmiş `#140` ile karışıyor). **`Card#84.desc`** ve **`EAct#75.desc`**: EN tek sayı kısaltması (CN/kod 2+2 ve 3+3+3 doğrular; TR'de açık yaz).",
        "- **Diğer önemli EN kırpma/anlam hataları:** `DE#1[0]` (açılış eksik), `DE#17[2]` (olumsuzlama ters), `DE#11[2]` (kısaltılmış + `<color=red>` düşmüş), `IE#70[2].choice1` (`1. ... ` etiket düşmüş), `Voice#10` (giriş eksik), `RT#150` (`original.` kesik), `AyaNews#5==#6` (birebir kopya), `AyaNews#8..10` (`FLan`, `Patato`, `Mytstery`). `Key#01` (kitap) vs `Key#21` (kalp) ayrıştırılmalı; `Key#35` gizli bayrak eşyasıdır (nötr bırak).",
        "- **`RT#321` & `RT#365` (düz metin `\\\\n`):** `KoishiLetterAction.cs:32` `RT#321` üzerinde `.Replace(\"\\\\n\", \"\\n\")` yapar; `UpLevelCharacterAction.cs:89` ise `RT#365` üzerinde yapmaz (gerçek satır sonu kullanılmalı).",
        "- **Dinamik `CardEffectType` placeholder'ları (KRİTİK):** `CardStackUnit.cs:133`, `HandCardSlot.cs:322`, `FindCardUnit.cs:128` ve `CardDetails.cs:337` kart açıklamalarında `effectType.ToString()` değiştirir. `Attack`, `AllAttack`, `Defense`, `TeamDense`, `Heal`, `TeamHeal` (vb.) İngilizce enum adları **çevrilmeden** bırakılmalıdır (`Card#144`: `2×TeamDense`, `CardStackUnit` regex'i yüzünden yanlış pozitif).",
        "- **`CardFaceView.cs:223` renk etiketi kuralı:** Kart açıklamalarında `<color=red>`, `<color=yellow>` ve `<color=white><link` yazımları birebir korunmalıdır (`<color=\"red\">` veya hex yapılmamalıdır). `DiceWord` (L236-249) için Faz 2'de TR kısaltmaları (`Geç. Yakma`, `Fiz. Zırh`) eklenecektir.",
        "- **`StreamingAssets/credits/*.txt`, `languages/*.json` ve `story/*.xlsx|docx`:** Kodda referans verilmeyen şablon/geliştirici dosyalarıdır (gerçek jenerik `credits_roll.json` içindedir).",
        "- **`Card#27`:** Kullanımdan kaldırılmış kart (`deprecated: true`). `Key#05/#06` (`//DROP`): kodda referansı yok.",
        "",
        "### Kategori Bazında Otomatik Bulgular",
    ]
    for k, lst in issues.items():
        lines.append(f"- `{k}`: **{len(lst)}**")

    lines.extend(["", "---", ""])
    for title, key, limit in [
        ("EN boş ama CN dolu (`missing_en`)", "missing_en", 40),
        ("EN içinde CJK kalıntısı (`cjk_left_in_en`)", "cjk_left_in_en", 40),
        ("Rich-text etiket uyuşmazlığı (`tag_mismatch`)", "tag_mismatch", 50),
        ("Placeholder uyuşmazlığı (`Value`/`{0}`)", "placeholder_mismatch", 40),
        ("Kart dinamik `CardEffectType` token farkı (`card_effect_token_mismatch`)", "card_effect_token_mismatch", 30),
        ("Sayı uyuşmazlığı (`number_mismatch`)", "number_mismatch", 50),
        ("EN içinde tam genişlikli noktalama (`fullwidth_in_en`)", "fullwidth_in_en", 30),
        ("Satır sonu farkı (`newline_mismatch`)", "newline_mismatch", 40),
        ("Düz metin `\\n` (`literal_backslash_n`)", "literal_backslash_n", 30),
        ("Dengesiz rich-text etiketi (`unbalanced_tags`)", "unbalanced_tags", 30),
        ("NBSP / sıfır genişlikli boşluk (`nbsp_or_zero_width`)", "nbsp_or_zero_width", 30),
    ]:
        lst = issues[key]
        lines.append(f"## {title} — {len(lst)} kayıt")
        if not lst:
            lines.append("*(Sorun bulunmadı.)*")
        else:
            for row in lst[:limit]:
                lines.append(f"- `{row}`")
            if len(lst) > limit:
                lines.append(f"- *(… +{len(lst) - limit} ek kayıt)*")
        lines.append("")

    lines.extend([
        "## Kaynak Bazında Dolu EN Kelime Dağılımı",
        "| Kaynak | Kayıt | EN Kelime |",
        "| --- | ---: | ---: |",
    ])
    for src, cnt in sorted(by_source.items(), key=lambda x: -en_words_by_src[x[0]]):
        lines.append(f"| `{src}` | {cnt} | {en_words_by_src[src]} |")

    out_md = os.path.join(docs_dir, "QUALITY_ISSUES.md")
    with open(out_md, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")

    print(f"OK: validated {total_entries} story entries ({non_empty_entries} non-empty, {total_en_words} EN words, {total_cn_chars} CN chars).")
    print("Rogue quarantine assertions: PASSED.")
    print("Issues:", {k: len(v) for k, v in issues.items()})
    return 0


if __name__ == "__main__":
    sys.exit(main())
