# BetterDispenser PR 修复验证记录（0.3.9 复审清单，2026-12-23）
> **历史记录（已废弃方案）**：文中 `PistonBlocks` 特性已按 PR #15 评审删除；当前实现与验收见 `tests/pr15-rework-verification.md`。


> 本记录只包含已实际执行的构建/静态验证；**Windows 游戏内、联机与 Android 真机运行验收尚未执行，均未标为通过**。执行前请按 `AGENTS.md` E1/E2/E3 备份/恢复存档与设备 Mod。

## 1. 已修复并静态验证的代码项

- `GameEffects`（P0-1/P0-2）：`SpawnDebris` 用 `blockValue & 0x3FF` 查询方块，创建碎屑/联机广播仍传完整 `blockValue`；`GameEffectsProbe` 增加带 data 位（`(3 << 14)`）的碎屑用例。缓存 `SubsystemProjectiles` 每帧刷新并在项目释放前失效（`project_lifecycle`），World 卸载/切档后调用返回明确错误。
- `ProjectileHit`（P0-7）：派发期间用强 GC 句柄持有投射物，`Consume` 在 `game->enter/leave` 非分配作用域内经句柄重新取得对象并写 `ToRemove`，不保存裸 `WorldItem*`；探针保留 `ChangeCell + Consume` 用例。
- `PistonBlocks`（P1-1~P1-3）：
  - 拾取项记录移动事件编号、组件 EEType、源方块实体坐标与源组件 GC 句柄；`ComponentInventoryBase.Load` 后读取 `ValuesDictionary` 的 `Coordinates`（Windows getter `0x9717A0`/key `0x2CD3BE0`；Android getter `0x3BCF840`/key `0x3E3A6F8`），按一致位移配对，单一配对在 Load 后立即回填，多容器/延迟 Load 在 MovePiston 返回与后续 tick 配对。
  - 超时/无法配对的槽位回滚写回源组件并明确报错，不静默清队；队列/加载表满时保留原版掉落。
  - Mod 动作过滤器先于宿主内部观察器执行，过滤器看到完整原始库存；`suapi_observe_actions` 在重复注册或分配失败时回滚已安装 dispatch 槽。
- 生成器与文档（P2-1/P2-2）：`Generate.ps1` 修正 `InventorySlotWidget.SlotValue/SlotCount` 的 `since=0.3.9.0`；`README.md`、`contracts.tsv` 与 `BetterMusket/docs/android-nativeaot-notes.md`、本目录 `android-nativeaot-notes.md` 已记录新行为、ABI 与错误语义。

## 2. 重新构建产物（实际执行）

| 产物 | SHA256 | 日志 |
|---|---|---|
| `build/release/SDK/SuAPI.SDK.0.3.9.nupkg` | `20d807d42dc47f0d1dc511e070c2cf57601ca45a1aa21d7f415a62b640e0d8ac` | `logs/build-sdk-prfix.log` |
| `build/release/Windows/SuAPI.GameBridge.dll` | `3b14a37f4a4bf43cd9f143e0de3c90bc7d3ea15e4854e17763cbd66815bfc9d9` | `logs/build-windows-prfix.log` |
| `build/release/Android/SuAPI.Apk` | `91676691f1c48fc963826d51e9ae84d655a88376ef8673048f02d68432d5f26e` | `logs/build-android-prfix.log` |
| `Mod/bin/Release/[SuAPI]BetterDispenser.scmod`（副本 `dist/`，哈希一致） | `e3a3ad8a628f88c83d59c466127110deda7cdfeed3c964719165f64e986ea7d7` | `logs/build-mod-prfix.log` |
| `probes/GameEffectsProbe/bin/Release/[SuAPI]GameEffectsProbe.scmod` | `70ee278a322b7bc7cf0c868f484a4926174214097814e2f3f94d858d13bf61ed` | `logs/build-probe-gameeffects-prfix.log` |
| `probes/PistonBlocksProbe/bin/Release/[SuAPI]PistonBlocksProbe.scmod` | `4f3b3d800aa2b7d3fb03dac2f87c3a524e7d46d86c2fcb5d51fbf44313e74736` | `logs/build-probe-pistonblocks-prfix.log` |
| `probes/ProjectileHitProbe/bin/Release/[SuAPI]ProjectileHitProbe.scmod` | `aa8832019a4da29f9d9ea1dccd19669a724a644282a1051194afa9fb8ca83b45` | `logs/build-probe-projectilehit-prfix.log` |
| `probes/SceneBuilder/bin/Release/[SuAPI]SceneBuilder.scmod` | `416b8998f3d190797511085a386bfb0ec7d3ca818229302eb3570e55a96b4889` | `logs/build-probe-scenebuilder-prfix.log` |

- 构建前已清理 `~/.nuget/packages/suapi.sdk/0.3.9` 缓存；SDK/双端宿主/Mod/探针全部退出码 0。
- 特性 C 源分别以 MinGW GCC 与 NDK clang `-std=c11 -O2 -Wall -Wextra -Werror` 单文件编译通过；双端宿主构建通过（Windows `-Werror`、Android `--no-undefined`）。
- `dist/` 仅包含最终 `.scmod`，未包含探针与测试辅助 Mod。

## 3. 尚未执行的运行验收（未通过）

- [ ] Windows 2.5.45.0 / Android 2.5.10.3：GameEffects 带 data 位 SpawnDebris、世界切换后调用无崩溃并报错、联机广播。
- [ ] ProjectileHit `ChangeCell + Consume`（分配后 Consume）双端、Pickable 不触发、非权威 ChangeCell 报错、多 Mod/OnUnload。
- [ ] PistonBlocks 多容器并发/同类容器同时 Load/区块加载/切档重载/超时回滚/OnUnload 恢复/存档重进；存在其他 Mod DropAllItems 过滤器时顺序、返回值和库存状态；过滤器读取原始状态与否决。
- [ ] 现有 `tests/windows-runtime-verification.md`、`tests/android-runtime-verification.md`、`tests/phase5-gameeffects-verification.md` 中列出的其余矩阵与联机用例。
