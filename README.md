# Generals Nex

**Modern Quality-of-Life (QoL) Enhancements, 4GB LAA Patch, and Hybrid Mod & Online Localization Launcher for *Command & Conquer: Generals – Zero Hour***  
**《命令与征服：绝命时刻》现代 QoL 操作增强、4GB 内存补丁与通用 Mod 联网汉化启动器**

> Forked from [TheSuperHackers/GeneralsGameCode](https://github.com/TheSuperHackers/GeneralsGameCode) under [GPL-3.0](LICENSE.md). Compatible with **Vanilla Zero Hour (1.04)** and **Mods** (tested with *Zero Hour Enhanced*, *Rise of the Reds*, etc.).

---

## English Overview

### Key Features (18 Enhancements)

**Controls & Micro QoL**

1. **Dozer-Free Global Build Dispatch**: Place structures without manually selecting a Dozer/Worker — automatically dispatches the nearest idle builder.
2. **Multi-Building Selection & Smart Box-Select**: Box-select or double-click multiple buildings of the same type; mixed unit+building box selections prioritize combat units; `W` selects matching units/structures across the map (including Mod `BuildVariations` / `ObjectReskin` variants).
3. **Combat-Only Select All (`Q`)**: Pressing `Q` (`MSG_META_SELECT_ALL`) excludes non-combat units — unarmed units (`!KINDOF_CAN_ATTACK`), Black Lotus, hackers, spies, engineers, saboteurs, technicians, medics, and workers — while keeping armed combat units and combat heroes selected.
4. **True Vehicle Reverse-Move (`R` + Click)**: Press `R` to enter reverse-move targeting mode (Right-Click / `Esc` / `R` to cancel), then **Left-Click** the destination. Ground vehicles **steer their rear toward the clicked point and reverse strictly along their own chassis axis** (no sideways drifting; turrets continue tracking & firing) at `70%` speed while keeping formation offsets. In mixed infantry+vehicle selections, infantry move normally to the clicked point together. Automatically respects existing `&R` command button hotkeys and cancels reverse immediately on any forward command.
5. **Unit-Following Rally Points**: Right-click a friendly unit with a production building selected to make newly produced units follow it dynamically.
6. **Attack-Move (`A`) Restored**: Press `A` to enter attack-move targeting (engages any target along the path unless overridden by an active command button hotkey).
7. **Smart Transport, Garrison & Auto-Capture (`E`)**:
   - With capture-capable units selected near oil derricks, tech buildings, or capturable enemy structures (within `650` units, verified by `ActionManager::canCaptureBuilding`), pressing `E` automatically dispatches capture commands — prioritizing tech buildings and spreading multiple units across distinct targets.
   - Otherwise, distributes infantry/vehicles across selected or nearby friendly transports and garrisonable buildings (`650` units) by remaining slot capacity. Ignores Mod weapon-swap containers (`RiderChangeContain` on infantry) and avoids `&E` clashes unless no action applies.
8. **Production Queue Badges & Shift-Left Cancel**: Displays queue counts directly on production buttons (`Shift + Left-Click` on build buttons queues 5); in the right-side build queue (`+N` overflow after 9 slots), `Left-Click` cancels 1 item and `Shift + Left-Click` cancels all queued items of that same type across selected structures.
9. **Center Selected-Unit Composition Strip**: Displays stacked unit-type icons with counts above the control bar (remains visible even when the bottom HUD is collapsed); merges Mod skin/variation clones into 1 icon.
   - `Left-Click`: Keep 1 unit of this type
   - `Shift + Left-Click`: Keep all units of this type in the current selection
   - `Right-Click`: Remove 1 unit of this type
   - `Shift + Right-Click`: Remove all units of this type

**Base Support & Camera**

10. **Passive Structure Self-Repair**: Player structures slowly regenerate `1% HP/sec` continuously without requiring a Dozer.
11. **War Factory Auto-Repair Aura**: Operational War Factories (`KINDOF_FS_WARFACTORY`) automatically repair nearby friendly ground vehicles (radius `260`, `max(25, 4% max HP)/sec`, excluding aircraft/structures). No INI edits required.
12. **Barracks Auto-Heal Aura**: Operational Barracks (`KINDOF_FS_BARRACKS`) automatically heal nearby friendly infantry (radius `260`, `max(15, 5% max HP)/sec`). No INI edits required.
13. **Defense Range Circles**: Shows weapon range decals while placing or selecting defensive structures.
14. **Borderless Window & Custom Zoom Height**: Supports `-borderless` / `Options.ini` `Borderless = yes` and adjustable `MaxCameraHeight`.

**Engine & Tooling**

15. **4GB `LARGEADDRESSAWARE` Patch**: `generalszh.exe` is linked with `/LARGEADDRESSAWARE` to prevent out-of-memory crashes in heavy HD Mods.
16. **Multi-Mod Loading & UTF-8 `.str` Support**: Supports stacking multiple `-mod` `.big`/`.gib` archives, prioritizing Mod `Data\Scripts\*` overrides, and decoding UTF-8 text in `Data\generals.str`.
17. **Rule-Driven Submod Merging & Standalone Export (`GeneralQoLModLauncher.exe`)**:
    - Built-in rules for `ROTR + hanpatch`, `ROTR + Pacific Alliance (EPA)`, and `ROTR + rotr atp` (smart UTF-8 / Windows-1252 Chinese text baseline merge).
    - Extensible via `Mods\submod_rules.json` (no recompile needed) supporting `replace`, `promoteGib`, and `atpTextMerge` modes.
    - **Merge to Standalone Mod (`合成为独立 Mod`)**: Export any matched base+submod pair into its own standalone folder under `Mods\` (NTFS hard-link or full-copy mode).
    - **Clear Merge Cache (`清理缓存`)**: Shows logical size and safely deletes `Mods\.GeneralQoLCache` without affecting source Mods.
18. **Hybrid Online Mod Translator (`GeneralQoLModLauncher.exe`)**:
    - Reads `.big`/`.gib`/`.csf`/`.str`/`.txt` (including loose CSF v0/v1, active registry language paths, and loose `Data\generals.str` with atomic `.orig.bak` backup & one-click restore).
    - Matches `.gib`/`.big` priority automatically and generates `maxLeadingBangs + 1` leading `!` prefixes (up to 60) so generated patches always outrank high-priority Mod archives (e.g. `ROTR + ATP` 40×`!`).
    - ID-matched LLM batch parsing, atomic cache writes, close-to-save protection, export blocking during translation, mixed-language detection, and resumable AI re-refinement.

---

## 中文简介

### 核心特性（共 18 项增强）

**操作与微操 QoL**

1. **无选中智能建造**：不选推土机/工人也能直接摆放建筑，自动指派空闲或最近的建造单位前往施工。
2. **多建筑合并与全图同类选择**：支持框选/双击同类型建筑统一操作；混合框选优先单位、仅建筑时全选建筑；`W` 键全图选中同类（兼容 Mod 随机造型变体）。
3. **`Q` 键全图选择战斗单位（排除非战斗单位）**：按 `Q` 时自动排除无攻击能力单位（`!KINDOF_CAN_ATTACK`）、黑莲花、黑客、间谍、工程师、破坏者、技师、医疗兵、工人等非战斗单位，保留有武装的战斗单位与战斗英雄。
4. **`R` 键载具真倒车（选点转向后退）**：按 `R` 进入倒车选点模式（右键 / `Esc` / 再按 `R` 取消），**左键点击目标位置**即可让选中地面载具**先把车尾转向目标方向，再严格沿车身轴线以 `70%` 速度倒退**（无横向漂移，炮塔照常追踪开火），保持编队相对偏移；混合框选步兵时，步兵正常移动到该目标点。自动避让已有 `&R` 局部按钮热键，下达其他朝前指令立即取消倒车。
5. **建筑集结点跟随单位**：出兵建筑右键友军单位设集结点后，新产单位会自动跟随目标移动。
6. **`A` 键攻击移动恢复**：未与其他快捷键冲突时，选中机动单位按 `A` 进入攻击移动模式。
7. **`E` 键智能装车 / 驻扎 / 自动占领**：
   - 选中带有占领能力且冷却就绪的单位时，按 `E` 自动扫描半径 `650` 内的可占领建筑（优先油井/科技建筑，多单位自动分散目标）；
   - 附近无占领目标时，仍按剩余载量智能分批装载到载具或可驻扎建筑（兼容 Mod `RiderChangeContain`，智能规避 `&E` 冲突）。
8. **生产队列角标与批量排产/取消**：建造按钮实时显示排队数量（`Shift + 左键`一次排 5 个）；右侧生产列支持超 9 格显示 `+N`，**左键**取消当前 1 项，**`Shift + 左键`** 取消当前点击同一种类的全部排队项（跨多选同类建筑生效）。
9. **中间编队图标条（自动堆叠）**：界面中下方展示选中兵种图标与数量（收起底栏依然可见），同一兵种的 Mod 换皮变体自动合并为 1 个图标：
   - `左键`：仅保留 1 个该单位
   - `Shift + 左键`：仅保留当前队列中的全部该类单位
   - `右键`：从编队移除 1 个该单位
   - `Shift + 右键`：彻底移除整类单位图标

**辅助与视距**

10. **建筑随时被动回血**：己方建筑不需推土机，持续缓慢恢复 `1%/秒` 生命值。
11. **车间自动修理载具**：可用状态的战车工厂（`KINDOF_FS_WARFACTORY`）每秒自动修理半径 `260` 内的友方地面载具（`max(25, 4% 最大生命值)/秒`，不含飞机/建筑），无需修改任何 INI。
12. **兵营自动治疗步兵**：可用状态的兵营（`KINDOF_FS_BARRACKS`）每秒自动治疗半径 `260` 内的友方步兵（`max(15, 5% 最大生命值)/秒`），无需修改任何 INI。
13. **防御塔攻击范围圈**：建造预览与选中防御建筑时自动显示射程圆环。
14. **无边框窗口与自由视距**：支持 `-borderless` 无边框窗口及 `MaxCameraHeight` 自由拉高滚轮视距。

**底层与配套工具**

15. **4GB 大内存补丁（`LARGEADDRESSAWARE`）**：缓解大型高清 Mod 的内存溢出闪退问题。
16. **多 Mod 叠加与 UTF-8 支持**：支持多 `-mod` 包叠加、优先覆盖 Mod 内 `Data\Scripts\*` 防 AI 卡住，以及 `Data\generals.str` UTF-8 中文解析。
17. **规则驱动子 Mod 合并与独立导出（`GeneralQoLModLauncher.exe`）**：
    - 内置 `ROTR + hanpatch`、`ROTR + Pacific Alliance (EPA)`、`ROTR + rotr atp`（智能 UTF-8 / Windows-1252 中文基准合并）规则；
    - 支持在 `Mods\submod_rules.json` 自定义规则（免重编译），支持 `replace`、`promoteGib`、`atpTextMerge` 三种模式；
    - **合成为独立 Mod**：将原 Mod + 子 Mod 导出为 `Mods\` 下的独立文件夹（可选 NTFS 硬链接或完整复制）；
    - **清理缓存**：一键查看并清理 `Mods\.GeneralQoLCache`（不影响源 Mod）。
18. **通用联网汉化工作台（`GeneralQoLModLauncher.exe`）**：
    - 支持 `.big`/`.gib`/`.csf`/`.str`/`.txt`（含旧版 CSF v0/v1、注册表语言路径适配，以及松散 `Data\generals.str` 自动备份 `.orig.bak` 与一键还原）；
    - 自动匹配 `.gib`/`.big` 优先级，并按目录内最大前导 `!` 数量自动生成 **`maxBangs + 1` 个 `!`** 的补丁（最高 60），彻底避免被高优先级存档（如 `ROTR + ATP` 的 40 个 `!`）覆盖；
    - LLM 批量译文按 `id` 严格匹配防错位、原子写缓存、翻译中禁导出/删补丁、关闭窗口等待保存、中英混合长句识别与断点续翻。

---

## Custom Submod Rules / 自定义子 Mod 规则示例

Place `submod_rules.json` inside your `Mods\` directory (optional; takes priority over built-in rules):
```json
[
  {
    "Name": "Shockwave + MySubmod",
    "BaseFolder": "Shockwave",
    "SubmodFolder": "SW_Submod",
    "Mode": "promoteGib",
    "PromotePrefix": "SW-",
    "RemoveBaseFiles": ["old_conflict.gib"]
  }
]
```

---

## Changelog / 更新日志

### v1.0.8 — Latest
- **Physics Fix**: Fixed **`R` reverse-move drifting sideways** — vehicles now smoothly steer their rear toward the clicked destination using native `rotateTowardsPosition`, modulate speed by alignment angle, and reverse strictly along their own chassis axis (`-dir`).

### v1.0.7 (`72a53e0`)
- **Hotkeys / Physics**: Upgraded **`R` reverse-move** to **click-to-reverse targeting mode** — press `R` then Left-Click any destination (Right-Click / `Esc` / `R` cancels). Vehicles lock chassis facing and reverse directly toward the clicked point at `70%` speed while preserving squad formation offsets; mixed infantry move normally to the clicked point.

### v1.0.6 (`282ca48`)
- **Hotkeys / Physics**: Added **true vehicle reverse-move (`R`)** — locks chassis facing (`TURN_NONE`) so front armor stays pointed at the enemy while reversing ~`140` units at `70%` speed (turrets continue firing normally). Mixed infantry+vehicle selections retreat infantry normally along the squad's rear vector. Respects existing `&R` command button hotkeys and cancels reverse immediately on any forward command.

### v1.0.5 (`5767030`)
- **Engine QoL**: War Factory auto-repair aura (ground vehicles, radius `260`, `max(25, 4% max HP)/s`).
- **Engine QoL**: Barracks auto-heal aura (infantry, radius `260`, `max(15, 5% max HP)/s`).
- **Hotkeys**: `E` now auto-captures nearby oil derricks / tech buildings / capturable structures (`650` radius) with capture-capable units before falling back to boarding.
- **Hotkeys**: `Q` (`MSG_META_SELECT_ALL`) now excludes unarmed units and non-combat specialists (Black Lotus, hackers, spies, engineers, saboteurs, technicians, medics, workers).

### v1.0.4 (`1d44e9a`)
- **Translator**: Automatically name generated Chinese patches with `maxLeadingBangs + 1` leading `!` (min `3`, max `60`) so patches always outrank high-bang archives (e.g. `ROTR + ATP` 40×`!`).
- **Translator**: Recognize, load existing translations from, and delete all `!+Z_ChinesePatch.(big|gib)` variants.

### v1.0.3 (`4c20ab9`)
- **Launcher**: Added **「合成为独立 Mod」** button to export matched base+submod combinations as standalone folders under `Mods\` (NTFS hard-link or full-copy mode).
- **Launcher**: Fixed bottom panel layout so **「清理缓存」** displays properly alongside **「合成为独立 Mod」**.

### v1.0.2 (`089843c`, `714c773`)
- **Launcher**: Refactored `RotrHanpatchMerge.cs` into a unified rule-driven merge builder with optional `Mods\submod_rules.json` configuration and Clear Cache helper/UI.
- **Translator**: Added atomic `.orig.bak` backup and one-click restore for loose `Data\generals.str` mods (reloading reads original English backup).

### v1.0.1 (`4236220`, `6e13c86`, `bb7080b`, `b0be276`, `7348cbf`, `49e378d`)
- **Mod Compat**: `.gib`/`.big` Chinese patch priority fix, loose CSF v0/v1 parsing, active registry language path targeting.
- **Submods**: Hard-linked merge caches for `ROTR + hanpatch`, `ROTR + Pacific Alliance (EPA)`, and `ROTR + rotr atp` automatic Chinese text merging with smart UTF-8 / Windows-1252 decoding.
- **Translator**: ID-matched LLM batch parsing, atomic cache writes with failure warnings, close-to-save handling, export blocking during translation, and improved mixed-language detection.
- **Tests**: Added unit test suite (`Tools\GeneralQoLModLauncher\tests\test.bat`).

### v1.0.0 (`fbf0343` ~ `4f322a3`)
- Initial release with Zero Hour QoL enhancements, 4GB LAA patch, left-click-only production queue cancellation, unit-following rally points, and hybrid Mod/Translator launcher.

---

## Quick Start for Players / 玩家快速安装

1. Ensure you have an original copy of *Command & Conquer: Generals – Zero Hour* (Steam / EA App / Retail 1.04) installed.
   确保电脑已安装原版《命令与征服：将军 - 绝命时刻》（不包含原版或 Mod 游戏资源，需自行安装原版及想玩的 Mod 到 `Mods\` 目录）。
2. Download the latest archive from **[Releases (v1.0.8)](https://github.com/dsapur/Generals-Nex/releases/tag/v1.0.8)** (`GeneralsNex-v1.0.8-Win32.zip`).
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
Tools\GeneralQoLModLauncher\tests\test.bat
```

---

## License & Credits

- Based on [TheSuperHackers/GeneralsGameCode](https://github.com/TheSuperHackers/GeneralsGameCode).
- Licensed under the [GNU General Public License v3.0](LICENSE.md).
- EA has not endorsed and does not support this project. All trademarks belong to their respective owners.
