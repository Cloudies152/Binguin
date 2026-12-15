# 冰鹅族 翻译补丁模板（独立 mod）

这是给「冰鹅族 Binguin Race」（`binguin.race`）用的**独立翻译补丁 mod** 模板：
不用改主模组，单独发布一个 mod 即可覆盖或新增语言文案。

## 怎么用

1. 把整个 `翻译补丁模板` 目录复制到别处（例如 `Binguin_EnglishPatch`）；
2. 改 `About/About.xml`：`name`、`author`、`packageId`（必须全局唯一，全小写）；
   **`loadAfter` 里的 `binguin.race` 不要删**——排主模组之后加载才会覆盖；
3. 修改 `Languages/English/...`（或把 `English` 改名成 `Languages/Japanese` 等来加新语言）；
4. 在主仓库根目录校验：

   ```powershell
   python 任务/翻译检查.py --patch <你的补丁目录>
   ```

5. 把补丁目录放进 RimWorld 的 `Mods/`、在 mod 列表里把补丁排到主模组下面即可。

## 规则

- **只写要覆盖的键**：没写的键继续用主模组的英文 / 中文原文；
- Keyed 文件里同一文件内**键不能重复**（游戏会报 `duplicate keyed translation key`）；
- `{0}` 占位符保留；键名不改；
- 只改英文/补译：`Languages/English/`；新语言：按 RimWorld 语言名建目录（如 `Japanese`），
  如果该语言在游戏里还不存在，补一个 `LanguageInfo.xml`（照 `Data/Core/Languages/English/LanguageInfo.xml`）。

## 快速生成整包骨架

不想手写目录结构的话，在主仓库根目录运行：

```powershell
python 任务/翻译检查.py --export-patch <补丁目录> --lang English --package-id yourname.binguin.translation --name "Binguin English Patch"
```

它会把主模组当前英文文案整体复制成一份可直接编辑的补丁骨架（含 `About.xml` 和 `loadAfter binguin.race`）。
