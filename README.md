# Generals Nex

**Modern Quality-of-Life (QoL) Enhancements, 4GB LAA Patch, and Hybrid Mod & Online Localization Launcher for *Command & Conquer: Generals – Zero Hour***  
**《命令与征服：绝命时刻》现代 QoL 操作增强、4GB 内存补丁与通用 Mod 联网汉化启动器**

> Forked from [TheSuperHackers/GeneralsGameCode](https://github.com/TheSuperHackers/GeneralsGameCode) under [GPL-3.0](LICENSE.md). Compatible with **Vanilla Zero Hour (1.04)** and **Mods** (tested with *Zero Hour Enhanced*, *Rise of the Reds*, etc.).

---

## English Overview

### Key Features (13 Enhancements)

**Controls & Micro QoL**
1. **Dozer-Free Global Build Dispatch**: Place structures without manually selecting a Dozer/Worker — automatically dispatches the nearest idle builder.
2. **Multi-Building Selection & Smart Box-Select**: Box-select or double-click multiple buildings of the same type; mixed unit+building box selections prioritize combat units; `W` selects matching units/structures across the map (including Mod `BuildVariations` / `ObjectReskin` variants).
3. **Unit-Following Rally Points**: Right-click a friendly unit with a production building selected to make newly produced units follow it dynamically.
4. **Attack-Move (`A`) Restored**: Press `A` to enter attack-move targeting (engages any target along the path unless overridden by an active command button hotkey).
5. **Smart Transport & Garrison Hotkey (`E`)**: Press `E` with infantry/vehicles selected to distribute passengers across selected transports (or nearby friendly transports / garrisonable buildings within `650` units) by remaining slot capacity. Ignores Mod weapon-swap containers (`RiderChangeContain` on infantry) and avoids `&E` clashes unless no boarding applies.
6. **Production Queue Badges & Shift-Left Cancel**: Displays queue counts directly on production buttons (`Shift + Left-Click` on build buttons queues 5); in the right-side build queue (`+N` overflow after 9 slots), `Left-Click` cancels 1 item and `Shift + Left-Click` cancels all queued items of that same type across selected structures.
7. **Center Selected-Unit Composition Strip**: Displays stacked unit-type icons with counts above the control bar (remains visible even when the bottom HUD is collapsed); merges Mod skin/variation clones into 1 icon.
   - `Left-Click`: Keep 1 unit of this type
   - `Shift + Left-Click`: Keep all units of this type in the current selection
   - `Right-Click`: Remove 1 unit of this type
   - `Shift + Right-Click`: Remove all units of this type

**Base Support & Camera**
8. **Passive Structure Self-Repair**: Player structures slowly regenerate `1% HP/sec` continuously without requiring a Dozer.
9. **Defense Range Circles**: Shows weapon range decals while placing or selecting defensive structures.
10. **Borderless Window & Custom Zoom Height**: Supports `-borderless` / `Options.ini` `Borderless = yes` and adjustable `MaxCameraHeight`.

**Engine & Tooling**
11. **4GB `LARGEADDRESSAWARE` Patch**: `generalszh.exe` is linked with `/LARGEADDRESSAWARE` to prevent out-of-memory crashes in heavy HD Mods.
12. **Multi-Mod Loading & UTF-8 `.str` Support**: Supports stacking multiple `-mod` `.big`/`.gib` archives, prioritizing Mod `Data\Scripts\*` overrides, and decoding UTF-8 text in `Data\generals.str`.
13. **`GeneralQoLModLauncher.exe` (Mod Launcher + Hybrid Translator)**:
    - Scans `Mods\`, `GenLauncherMods\`, Documents `Mods\`, or drag-and-drop `.big`/`.gib`/Mod folders.
    - Built-in **Online Mod & Text Translator**: reads `.big`/`.gib`/`.csf`/`.str`/`.txt`, protects `&X` hotkeys & `%s`/`%d`/`\n` placeholders, supports key-free public APIs (Edge / Google / MyMemory) + custom LLM APIs (DeepSeek / OpenAI / Gemini / Ollama) with **resumable AI re-refinement**, and exports a non-destructive `!!!Z_ChinesePatch.big` override archive.

---

## 中文简介

### 核心特性（共 13 项增强）

**操作与微操 QoL**
1. **无选中智能建造**：不选推土机/工人也能直接摆放建筑，自动指派空闲或最近的建造单位前往施工。
2. **多建筑合并与全图同类选择**：支持框选/双击同类型建筑统一操作；混合框选优先单位、仅建筑时全选建筑；`W` 键全图选中同类（兼容 Mod 随机造型变体）。
3. **建筑集结点跟随单位**：出兵建筑右键友军单位设集结点后，新产单位会自动跟随目标移动。
4. **`A` 键攻击移动恢复**：未与其他快捷键冲突时，选中机动单位按 `A` 进入攻击移动模式。
5. **`E` 键智能装车 / 驻扎**：选中步兵+载具或附近有空位载具/建筑时，按 `E` 按剩余载量智能分批装载（完美兼容 Mod 中步兵自带 `RiderChangeContain` 的情况，且智能规避 `&E` 冲突）。
6. **生产队列角标与批量排产/取消**：建造按钮实时显示排队数量（`Shift + 左键`一次排 5 个）；右侧生产列支持超 9 格显示 `+N`，**左键**取消当前 1 项，**`Shift + 左键`** 取消当前点击同一种类的全部排队项（跨多选同类建筑生效）。
7. **中间编队图标条（自动堆叠）**：界面中下方展示选中兵种图标与数量（收起底栏依然可见），同一兵种的 Mod 换皮变体自动合并为 1 个图标：
   - `左键`：仅保留 1 个该单位
   - `Shift + 左键`：仅保留当前队列中的全部该类单位
   - `右键`：从编队移除 1 个该单位
   - `Shift + 右键`：彻底移除整类单位图标

**辅助与视距**
8. **建筑随时被动回血**：己方建筑不需推土机，持续缓慢恢复 `1%/秒` 生命值。
9. **防御塔攻击范围圈**：建造预览与选中防御建筑时自动显示射程圆环。
10. **无边框窗口与自由视距**：支持 `-borderless` 无边框窗口及 `MaxCameraHeight` 自由拉高滚轮视距。

**底层与配套工具**
11. **4GB 大内存补丁（`LARGEADDRESSAWARE`）**：缓解大型高清 Mod 的内存溢出闪退问题。
12. **多 Mod 叠加与 UTF-8 支持**：支持多 `-mod` 包叠加、优先覆盖 Mod 内 `Data\Scripts\*` 防 AI 卡住，以及 `Data\generals.str` UTF-8 中文解析。
13. **通用 Mod 启动器 + 联网汉化工作台（`GeneralQoLModLauncher.exe`）**：
    - 支持扫码/拖入 `.big`/`.gib`/Mod 目录与视距配置；
    - 内置联网汉化工作台：支持免 Key 公共翻译与 DeepSeek / OpenAI / Gemini 大模型混合翻译、**AI 精修重翻**与断点续翻缓存，导出不破坏原 Mod 文件的最高优先级补丁 `!!!Z_ChinesePatch.big`。

---

## Quick Start for Players / 玩家快速安装

1. Ensure you have an original copy of *Command & Conquer: Generals – Zero Hour* (Steam / EA App / Retail 1.04) installed.
   确保电脑已安装原版《命令与征服：将军 - 绝命时刻》（不包含原版或 Mod 游戏资源，需自行安装原版及想玩的 Mod 到 `Mods\` 目录）。
2. Download the archive from [Releases](https://github.com/dsapur/Generals-Nex/releases).
3. Extract `generalszh.exe` and `GeneralQoLModLauncher.exe` into your *Zero Hour* installation folder (alongside the original `generals.exe` / `.big` files).
   将压缩包内的 `generalszh.exe` 和 `GeneralQoLModLauncher.exe` 解压覆盖到《绝命时刻》游戏根目录。
4. Run `GeneralQoLModLauncher.exe` to play **Vanilla + QoL** or select any Mod in `Mods\` (such as *Zero Hour Enhanced* or *ROTR*).
   双击运行 `GeneralQoLModLauncher.exe`，即可直接启动原版增强，或勾选 `Mods\` 中的任意 Mod 游玩/一键汉化。

---

## Building from Source / 开发者源码编译

### Game Executable (`generalszh.exe`)
**Windows (MSVC / Visual Studio 2022+ Build Tools)**
```powershell
cmake --preset win32
cmake --build build/win32 --config Release --target z_generals
```

### Launcher & Online Translator (`GeneralQoLModLauncher.exe`)
Requires Windows .NET Framework 4.x (`csc.exe`, built into Windows 10/11):
```bat
Tools\GeneralQoLModLauncher\build.bat
```

---

## License & Credits

- Based on [TheSuperHackers/GeneralsGameCode](https://github.com/TheSuperHackers/GeneralsGameCode).
- Licensed under the [GNU General Public License v3.0](LICENSE.md).
- EA has not endorsed and does not support this project. All trademarks belong to their respective owners.
