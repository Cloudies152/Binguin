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
import shutil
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
            rel = os.path.relpath(base, directory)
            def_type = rel.split(os.sep)[0]
            for node in root:
                if not isinstance(node.tag, str):
                    continue
                # ★ 按 (Def 类型, 键) 区分：不同 Def 类型可以有同名 defName（如 ThingDef 与 PawnKindDef 都叫 Binguin_Mech_Coral）
                out[(def_type, _local(node.tag))] = "".join(node.itertext())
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


def _walk_cjk_fields(node, prefix, out):
    """递归收集 def 里的中文叶子文本，路径用字段名 + 列表下标（li -> 0,1,2...）。"""
    li_index = 0
    for child in node:
        if not isinstance(child.tag, str):
            continue
        tag = _local(child.tag)
        if tag == "defName":
            continue
        if tag == "li":
            key = "%s.%d" % (prefix, li_index)
            li_index += 1
        else:
            li_index = 0
            key = (prefix + "." + tag) if prefix else tag
        if any(isinstance(c.tag, str) for c in child):
            _walk_cjk_fields(child, key, out)
        else:
            text = (child.text or "").strip()
            if text and CJK.search(text):
                out.append((key, text))


def iter_text_fields():
    """产出 (def 类型, defName, 字段路径, 中文文本)，覆盖任意深度的文本字段。"""
    for base, _, names in os.walk(DEFS):
        for name in sorted(names):
            if not name.endswith(".xml"):
                continue
            try:
                root = ET.parse(os.path.join(base, name)).getroot()
            except ET.ParseError:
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
                _walk_cjk_fields(node, "", fields)
                for path, text in fields:
                    yield _local(node.tag), def_name, path, text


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
    def_names_with_text = set()
    rulepack_missing = 0
    for def_type, def_name, path, _text in iter_text_fields():
        def_names_with_text.add((def_type, def_name))
        key = "%s.%s" % (def_name, path)
        if (def_type, key) in en_def:
            continue
        if def_type == "RulePackDef":
            # 名字生成规则（屈原诗歌名词 / 节气等专名）有意保留中文
            rulepack_missing += 1
            continue
        entry = missing_def.setdefault(def_name, [def_type, []])
        entry[1].append(path)
    def_total = len(def_names_with_text)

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
    if rulepack_missing:
        add("此外还有 **%d 条 RulePackDef 名字规则**（据点名/人名，如「昆仑要塞」「白露」）是中文专名，"
            "**有意不翻译**；翻译补丁可以自行覆盖。" % rulepack_missing)
        add()
    add("## 想帮忙？")
    add()
    add("见 [翻译任务.md](翻译任务.md)：翻译窗口、双关处理原则、术语表、提交方式都在里面。")
    return "\n".join(lines) + "\n"


# ---------------------------------------------------------------------------
# 独立翻译补丁 mod（loadAfter binguin.race，按 mod 加载顺序覆盖主模组的文案）
# ---------------------------------------------------------------------------

PATCH_ABOUT_TEMPLATE = """<?xml version="1.0" encoding="utf-8"?>
<ModMetaData>
  <name>{name}</name>
  <author>{author}</author>
  <supportedVersions>
    <li>1.7</li>
  </supportedVersions>
  <packageId>{package_id}</packageId>
  <modVersion>1.0.0</modVersion>
  <loadAfter>
    <li>binguin.race</li>
  </loadAfter>
  <description>{description}</description>
</ModMetaData>
"""

PATCH_README_TEMPLATE = """# {name}

这是给「冰鹅族 Binguin Race」（packageId: `binguin.race`）用的独立翻译补丁，必须**排在主模组之后加载**（`About/About.xml` 里已经写了 `loadAfter binguin.race`）。

- 只覆盖你想改的键：没写的键会继续用主模组里的文案（英文）或中文原文；
- 覆盖英文：`Languages/English/Keyed/*.xml` / `Languages/English/DefInjected/**/*.xml`；
- 新增语言：把 `Languages/English` 整个改名成 `Languages/<语言文件夹>`（如 `Japanese`），再逐条翻译（见主仓库 `任务/翻译任务.md`）。

## 自查

在主仓库根目录运行：

```powershell
python 任务/翻译检查.py                          # 主模组翻译状态
python 任务/翻译检查.py --patch <本补丁目录>      # 校验本补丁：未知键 / 占位符 / 重复键
```

## 重新生成翻译底稿

```powershell
python 任务/翻译检查.py --export-patch <新目录> [--lang Japanese] [--package-id your.name.translation] [--name 名字]
```

会把主模组当前的英文文案整体复制成一份可直接改的补丁骨架（自己改 `Languages/<语言>` 下的值即可）。
"""


def parse_keyed_file_with_dups(path):
    """返回 (entries, duplicates)。entries: [(key, value)]"""
    root = ET.parse(path).getroot()
    seen = set()
    entries = []
    dups = []
    for node in root:
        if not isinstance(node.tag, str):
            continue
        key = _local(node.tag)
        if key in seen:
            dups.append(key)
            continue
        seen.add(key)
        entries.append((key, "".join(node.itertext())))
    return entries, dups


def validate_patch(patch_dir):
    """校验一个独立翻译补丁 mod（Languages/<lang>/{Keyed,DefInjected}）。返回问题数。"""
    patch_dir = os.path.abspath(patch_dir)
    if not os.path.isdir(patch_dir):
        print("[错误] 目录不存在：%s" % patch_dir)
        return 1
    zh, _ = load_keyed(ZH_KEYED)
    base_defs = set()
    for _, def_name, _ in iter_defs():
        base_defs.add(def_name)

    print("翻译补丁校验：%s" % patch_dir)
    about = os.path.join(patch_dir, "About", "About.xml")
    if not os.path.isfile(about):
        print("  [警告] 缺少 About/About.xml（补丁作为独立 mod 发布时需要）")
    else:
        text = io.open(about, encoding="utf-8").read()
        if "binguin.race" not in text:
            print("  [警告] About.xml 里没有 loadAfter binguin.race：加载顺序若在主模组之前，覆盖不会生效")
    langs_root = os.path.join(patch_dir, "Languages")
    if not os.path.isdir(langs_root):
        print("  [错误] 缺少 Languages/ 目录")
        return 1

    problems = 0
    warnings = 0
    for lang in sorted(os.listdir(langs_root)):
        lang_dir = os.path.join(langs_root, lang)
        if not os.path.isdir(lang_dir):
            continue
        keyed_dir = os.path.join(lang_dir, "Keyed")
        key_count = 0
        if os.path.isdir(keyed_dir):
            for base, _, names in os.walk(keyed_dir):
                for name in sorted(names):
                    if not name.endswith(".xml"):
                        continue
                    path = os.path.join(base, name)
                    try:
                        entries, dups = parse_keyed_file_with_dups(path)
                    except ET.ParseError as exc:
                        print("  [错误] %s 解析失败：%s" % (os.path.relpath(path, patch_dir), exc))
                        problems += 1
                        continue
                    for key in dups:
                        print("  [错误] 同一文件内重复键：%s（%s）" % (key, name))
                        problems += 1
                    for key, value in entries:
                        key_count += 1
                        if key not in zh:
                            print("  [警告] Keyed 键在主模组里不存在：%s（%s）" % (key, name))
                            warnings += 1
                        else:
                            base_ph = sorted(PLACEHOLDER.findall(zh[key]))
                            my_ph = sorted(PLACEHOLDER.findall(value))
                            if base_ph != my_ph:
                                print("  [警告] 占位符不一致：%s 主模组 %s / 本补丁 %s" % (key, base_ph or "无", my_ph or "无"))
                                warnings += 1
        def_dir = os.path.join(lang_dir, "DefInjected")
        def_count = 0
        if os.path.isdir(def_dir):
            for base, _, names in os.walk(def_dir):
                for name in sorted(names):
                    if not name.endswith(".xml"):
                        continue
                    path = os.path.join(base, name)
                    try:
                        entries, dups = parse_keyed_file_with_dups(path)
                    except ET.ParseError as exc:
                        print("  [错误] %s 解析失败：%s" % (os.path.relpath(path, patch_dir), exc))
                        problems += 1
                        continue
                    for key in dups:
                        print("  [错误] 同一文件内重复键：%s（%s）" % (key, name))
                        problems += 1
                    for key, _value in entries:
                        def_count += 1
                        def_name = key.split(".")[0]
                        if def_name not in base_defs:
                            print("  [警告] DefInjected 的 Def 不在主模组里：%s（%s）" % (key, name))
                            warnings += 1
        print("  [%s] Keyed %d 条 / DefInjected %d 条" % (lang, key_count, def_count))
    print("  问题 %d 个，警告 %d 个" % (problems, warnings))
    return 1 if problems else 0


def export_patch(out_dir, lang, package_id, mod_name):
    out_dir = os.path.abspath(out_dir)
    if os.path.exists(out_dir):
        print("[错误] 目标目录已存在：%s（请换一个空目录）" % out_dir)
        return 1
    os.makedirs(os.path.join(out_dir, "About"))
    shutil.copytree(EN_KEYED, os.path.join(out_dir, "Languages", lang, "Keyed"))
    if os.path.isdir(EN_DEFINJECTED):
        shutil.copytree(EN_DEFINJECTED, os.path.join(out_dir, "Languages", lang, "DefInjected"))
    about = PATCH_ABOUT_TEMPLATE.format(
        name=mod_name, author="Binguin translation contributors",
        package_id=package_id,
        description="冰鹅族 Binguin Race 的独立翻译补丁（%s）。" % lang)
    io.open(os.path.join(out_dir, "About", "About.xml"), "w", encoding="utf-8", newline="\n").write(about)
    io.open(os.path.join(out_dir, "README.md"), "w", encoding="utf-8", newline="\n").write(
        PATCH_README_TEMPLATE.format(name=mod_name))
    print("已生成翻译补丁骨架：%s" % out_dir)
    print("  Languages/%s/... 已是当前英文文案，直接改里面的值即可；改完运行 --patch 校验。" % lang)
    return 0


def main():
    args = sys.argv[1:]
    show_list = "--list" in args
    if "--patch" in args:
        idx = args.index("--patch")
        if idx + 1 >= len(args):
            print("用法：python 任务/翻译检查.py --patch <补丁目录>")
            return 1
        sys.exit(validate_patch(args[idx + 1]))
    if "--export-patch" in args:
        idx = args.index("--export-patch")
        if idx + 1 >= len(args):
            print("用法：python 任务/翻译检查.py --export-patch <新目录> [--lang Japanese] [--package-id your.name.translation] [--name 名字]")
            return 1
        lang = args[args.index("--lang") + 1] if "--lang" in args else "English"
        package_id = args[args.index("--package-id") + 1] if "--package-id" in args else "yourname.binguin.translation"
        mod_name = args[args.index("--name") + 1] if "--name" in args else "Binguin translation patch"
        sys.exit(export_patch(args[idx + 1], lang, package_id, mod_name))
    report = make_report(show_list)
    out = sys.stdout
    if hasattr(out, "reconfigure"):
        try:
            out.reconfigure(encoding="utf-8")
        except Exception:
            pass
    out.write(report)
    if "--write" in args:
        with io.open(STATUS_MD, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(report)
        out.write("\n[已写入] %s\n" % STATUS_MD)
    return 0


if __name__ == "__main__":
    sys.exit(main())
