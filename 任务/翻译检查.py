# -*- coding: utf-8 -*-
"""
冰鹅族 Mod 翻译检查 / 翻译状态报告（只用 Python 3 标准库）

用法（在仓库根目录或任意目录都行）：
    python 任务/翻译检查.py            # 在终端打印报告
    python 任务/翻译检查.py --write    # 同时写入 任务/翻译状态.md
    python 任务/翻译检查.py --list     # 额外列出所有缺失条目（可能很长）

检查内容：
  1. Keyed：中英键数量、英文缺失的键、英文多余的键、{0} 占位符是否一致
  2. 英文 Keyed 里仍是中文的值（可能是漏翻，也可能是有意保留原文的双关）
  3. DefInjected：Defs 里自带的中文 label/description/title 等字段，
     在英文 DefInjected 里有没有对应条目（缺译文时英文玩家会看到中文原文）
"""
import io
import os
import re
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ZH_KEYED = os.path.join(ROOT, "Languages", "ChineseSimplified", "Keyed")
EN_KEYED = os.path.join(ROOT, "Languages", "English", "Keyed")
EN_DEFINJECTED = os.path.join(ROOT, "Languages", "English", "DefInjected")
DEFS = os.path.join(ROOT, "Defs")
STATUS_MD = os.path.join(ROOT, "任务", "翻译状态.md")

CJK = re.compile(r"[\u4e00-\u9fff]")
PLACEHOLDER = re.compile(r"\{\d+\}")

# Defs 里会显示给玩家的文本字段（只检查 def 元素下"直接写在本 def 里"的；
# 继承自父 Def 的字段由父 Def 负责翻译）
TEXT_FIELDS = (
    "label", "labelNoun", "description", "title", "titleShort", "baseDesc",
    "letterLabel", "letterText", "beginLetterText", "endLetterText",
    "deathMessage", "labelPlural",
)


def _local(tag):
    return tag.split("}")[-1]


def load_keyed(directory):
    """返回 (dict 键->值, 文件列表)"""
    out = {}
    files = []
    if not os.path.isdir(directory):
        return out, files
    for name in sorted(os.listdir(directory)):
        if not name.endswith(".xml"):
            continue
        path = os.path.join(directory, name)
        files.append(name)
        root = ET.parse(path).getroot()
        for node in root:
            if not isinstance(node.tag, str):
                continue
            out[_local(node.tag)] = "".join(node.itertext())
    return out, files


def load_definjected(directory):
    out = {}
    count = 0
    if not os.path.isdir(directory):
        return out, count
    for base, _, names in os.walk(directory):
        for name in sorted(names):
            if not name.endswith(".xml"):
                continue
            count += 1
            root = ET.parse(os.path.join(base, name)).getroot()
            for node in root:
                if not isinstance(node.tag, str):
                    continue
                out[_local(node.tag)] = "".join(node.itertext())
    return out, count


def iter_defs():
    """产出 (def 元素类型, defName, 本 def 自己写的文本字段列表)"""
    for base, _, names in os.walk(DEFS):
        for name in sorted(names):
            if not name.endswith(".xml"):
                continue
            try:
                root = ET.parse(os.path.join(base, name)).getroot()
            except ET.ParseError as exc:
                print("  [警告] XML 解析失败 %s: %s" % (name, exc))
                continue
            candidates = []
            if any(_local(c.tag) == "defName" for c in root if isinstance(c.tag, str)):
                candidates.append(root)
            candidates.extend(c for c in root if isinstance(c.tag, str))
            for node in candidates:
                def_name = None
                for child in node:
                    if isinstance(child.tag, str) and _local(child.tag) == "defName":
                        def_name = (child.text or "").strip()
                        break
                if not def_name:
                    continue
                fields = []
                for child in node:
                    if not isinstance(child.tag, str):
                        continue
                    tag = _local(child.tag)
                    if tag in TEXT_FIELDS and (child.text or "").strip():
                        fields.append(tag)
                    elif tag == "stages":
                        index = 0
                        for stage in child:
                            if not isinstance(stage.tag, str):
                                continue
                            for sub in stage:
                                if (_local(sub.tag) in ("label", "description")
                                        and (sub.text or "").strip()):
                                    fields.append("stages.%d.%s" % (index, _local(sub.tag)))
                            index += 1
                yield _local(node.tag), def_name, fields


def make_report(show_list):
    lines = []

    def add(text=""):
        lines.append(text)

    zh, zh_files = load_keyed(ZH_KEYED)
    en, en_files = load_keyed(EN_KEYED)
    missing = sorted(set(zh) - set(en))
    extra = sorted(set(en) - set(zh))
    placeholder_bad = []
    for key in sorted(set(zh) & set(en)):
        if sorted(PLACEHOLDER.findall(zh[key])) != sorted(PLACEHOLDER.findall(en[key])):
            placeholder_bad.append(key)
    cjk_values = sorted(k for k, v in en.items() if CJK.search(v))
    empty_values = sorted(k for k, v in en.items() if not v.strip())

    en_def, def_file_count = load_definjected(EN_DEFINJECTED)
    missing_def = {}      # defName -> (type, missing fields)
    def_total = 0
    for def_type, def_name, fields in iter_defs():
        if not fields:
            continue
        def_total += 1
        miss_fields = [f for f in fields if "%s.%s" % (def_name, f) not in en_def]
        if miss_fields:
            missing_def[def_name] = (def_type, miss_fields)

    add("# 冰鹅族 Mod 翻译状态")
    add()
    add("> 本文件由 `任务/翻译检查.py` 自动生成；改完翻译后在仓库根目录运行：")
    add("> `python 任务/翻译检查.py --write`")
    add()
    add("## 概览")
    add()
    add("| 项目 | 中文 | 英文 | 状态 |")
    add("|---|---|---|---|")
    add("| Keyed 键 | %d（%d 个文件） | %d（%d 个文件） | %s |" % (
        len(zh), len(zh_files), len(en), len(en_files),
        "键完全对应" if not missing and not extra else "缺 %d / 多 %d" % (len(missing), len(extra))))
    add("| DefInjected 键 | — | %d（%d 个文件） | 缺失 %d 个 Def |" % (
        len(en_def), def_file_count, len(missing_def)))
    add()
    add("## Keyed")
    add()
    if missing:
        add("**英文缺少的键（%d）**：" % len(missing))
        add()
        for key in (missing if show_list else missing[:40]):
            add("- `%s` ← %s" % (key, zh[key].replace("\n", " ")))
        if not show_list and len(missing) > 40:
            add("- ……还有 %d 条（跑 `--list` 看全部）" % (len(missing) - 40))
    else:
        add("英文没有缺键。")
    add()
    if extra:
        add("**英文多余的键（%d）**（中文已删 / 改名？）**：" % len(extra))
        add()
        for key in (extra if show_list else extra[:40]):
            add("- `%s`" % key)
        add()
    if placeholder_bad:
        add("**占位符 `{0}` 不一致（%d）**：" % len(placeholder_bad))
        add()
        for key in placeholder_bad:
            add("- `%s` 中：%s ｜ 英：%s" % (key, " ".join(PLACEHOLDER.findall(zh[key])) or "无",
                                              " ".join(PLACEHOLDER.findall(en[key])) or "无"))
        add()
    if cjk_values:
        add("**英文 Keyed 值里仍含中文（%d）**（漏翻，或有意保留双关原文）：" % len(cjk_values))
        add()
        for key in cjk_values:
            add("- `%s`" % key)
        add()
    if empty_values:
        add("**英文 Keyed 值为空（%d）**：" % len(empty_values))
        add()
        for key in empty_values:
            add("- `%s`" % key)
        add()
    add("## DefInjected（Def 自带的 label / description 等）")
    add()
    add("检查到 %d 个自带文本字段的 Def，其中 **%d 个**在英文 DefInjected 里缺少至少一个字段。" % (
        def_total, len(missing_def)))
    add("（缺英文时，英文玩家在游戏里看到的是 XML 里的中文原文；这是回退行为，不是报错。）")
    add()
    if missing_def:
        by_type = {}
        for def_name, (def_type, fields) in missing_def.items():
            by_type.setdefault(def_type, []).append((def_name, fields))
        add("| Def 类型 | 缺译文的 Def 数 |")
        add("|---|---|")
        for def_type in sorted(by_type, key=lambda x: -len(by_type[x])):
            add("| %s | %d |" % (def_type, len(by_type[def_type])))
        add()
        for def_type in sorted(by_type, key=lambda x: -len(by_type[x])):
            add("**%s**" % def_type)
            add()
            for def_name, fields in sorted(by_type[def_type]):
                if show_list:
                    add("- `%s`：%s" % (def_name, "、".join(fields)))
                elif len(by_type[def_type]) <= 12:
                    add("- `%s`：%s" % (def_name, "、".join(fields)))
            if not show_list and len(by_type[def_type]) > 12:
                add("- 共 %d 个（跑 `--list` 看全部）" % len(by_type[def_type]))
            add()
    add("## 想帮忙？")
    add()
    add("见 [翻译任务.md](翻译任务.md)：翻译窗口、双关处理原则、术语表、提交方式都在里面。")
    return "\n".join(lines) + "\n"


def main():
    show_list = "--list" in sys.argv[1:]
    report = make_report(show_list)
    out = sys.stdout
    if hasattr(out, "reconfigure"):
        try:
            out.reconfigure(encoding="utf-8")
        except Exception:
            pass
    out.write(report)
    if "--write" in sys.argv[1:]:
        with io.open(STATUS_MD, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(report)
        out.write("\n[已写入] %s\n" % STATUS_MD)


if __name__ == "__main__":
    main()
