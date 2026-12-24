# Phase 3 / Phase 4 构建与静态验证记录（2026-12-23）
> **历史记录（已废弃方案）**：文中 `PistonBlocks` 特性已按 PR #15 评审删除；当前实现与验收见 `tests/pr15-rework-verification.md`。


> 仅记录已完成并实际验证的步骤。活塞运行验收（旧 §8.5 全部用例）尚未执行，对应 checklist 保持未勾选。

## 1. 本轮实现要点

### SuAPI 侧（`repos/SurvivalcraftSuAPI`）
- 新增内部 action observer 入口：`source/sdk/actions/observer.h` + `filters.h` 的 `suapi_observe_actions` / `suapi_unobserve_actions`；observer 在 Mod action filter 之前同步调用，可与 Mod 的 `SuAPI_GameActionV1` 共存，最后一方释放时清空 dispatch cell。`PistonBlocks` 借此在事件 11（`DROP_ALL`）拦截 `ComponentInventoryBase.DropAllItems`（不回挂已被宿主占用的 `0x17D2A0`）。
- 新特性 `PistonBlocks`（bit 15，`suapi_piston_adapter`）：
  - `PistonBlocks.cs`：`RegisterContainer(int contents)`（1..1023、同模块重复抛错、令牌注销、多 Mod 按 contents 引用计数）、`SuAPI_PistonBlocksQueryV1` 查询导出。
  - `native/piston_adapter.c/.h`：全局注册表引用计数；EEType 继承链检查 `ComponentInventoryBase`；Entity 组件 `DynamicArray` 扫描 `ComponentBlockEntity`；槽位列表快照/清零/回填；`piston_observe_action` 执行窗口内 DROP_ALL 拦截；`tick_module` 过期 pickup 清理与窗口安全清理。
  - `native/piston_windows.c`：内联钩子（保存前导→trampoline→`mov rax,imm64; jmp rax`，卸载恢复）钩住 `IsBlockMovable 0x2E4280`、`MovePiston 0x2E2720`、`ComponentInventoryBase.Load 0x17C980`；`IsBlockMovable` 包装器把已注册 contents 改写为 `0xE3` 代理；`MovePiston` 包装器开/关窗口；`Load` 包装器先匹配 pickup → 调原版 Load → 立即回填槽位。
  - `native/piston_android.c`：同样机制，Android 2.5.10.3 已定位 `IsBlockMovable 0x328ee80`、`MovePiston 0x328d7c0`、`ComponentInventoryBase.Load 0x3128e00`（EEType `0x41cc978`）；16 字节前导复制到 mmap trampoline，入口改写 `ldr x16,#8; br x16; addr64`，`__builtin___clear_cache` 刷新；对应 EEType `0x41cb6b0`（ComponentBlockEntity）。
- 目录/文档：`features.tsv` bit 15、`contracts.tsv`、`members.tsv`、`README.md` 活塞携带容器小节；`Generate.ps1` 的 0.3.9.0 分支已含 `PistonBlocks`。

### Mod 侧（`BetterDispenser/Mod`）
- `<SuAPIFeature>ProjectileHit;PistonBlocks</SuAPIFeature>`；`OnLoad` 订阅 `ProjectileHits.Hit` 并 `PistonBlocks.RegisterContainer(216)`；`OnUnload` 退订并 Dispose 令牌。
- 探针 `probes/PistonBlocksProbe/`（注册 216，日志入口/卸载）已打包。

## 2. 构建结果（2026-12-23）

| 产物 | 结果 | 日志 |
|---|---|---|
| SDK 0.3.9（含 PistonBlocks.cs + `SuAPI_PistonBlocksQueryV1` 导出）SHA256 `a2b5ce8aff938b84841b80f971d3729471ed238f15929d6eb544f23e94f5024a` | 成功 | `logs\build-sdk-0.3.9-piston.log` |
| Windows 宿主 `SuAPI.GameBridge.dll` SHA256 `d715a18b40da6b95dbc6d089080250c5b89a5269476c4aa1900fd3cb4e5ae957` | 成功（`-Wall -Wextra -Werror`） | `logs\build-windows-0.3.9-piston.log` |
| Android `SuAPI.Apk` SHA256 `26373b4633711a1ca9dbfc6f552fb961c64065ba29a8d7851abb621dd411ba13` | 成功（`-Wl,--no-undefined`） | `logs\build-android-0.3.9-piston.log` |
| `probes\PistonBlocksProbe\bin\Release\[SuAPI]PistonBlocksProbe.scmod` SHA256 `15fe726707769ebf607fc59b2ffd7bffbcd9f59cbad61a3a7b21613062bb9ef2` | 成功 | `logs\build-probe-pistonblocks.log` |
| `Mod\bin\Release\[SuAPI]BetterDispenser.scmod`（副本 `dist\`）SHA256 `02948844c4e9580181669436d7d89d94b06ab7d1f6db6356fa830c2ea535ce54` | 成功 | `logs\build-mod-f2.log` |

## 3. 静态校验
- 新 Mod 与探针包双端导出均含 `SuAPI_ModEntryV2`、`SuAPI_EventInvokeV1`、`SuAPI_LoadingAction`、`SuAPI_GameAdapterV1`、`SuAPI_PistonBlocksQueryV1`；Mod 另含 `SuAPI_ProjectileHitDispatchV1`。
- 独立编译检查：`piston_adapter.c`、`piston_windows.c`（MinGW GCC `-Wall -Wextra -Werror`）、`piston_android.c`（NDK clang `-Wall -Wextra -Werror`）全部通过；Android 包装器反汇编确认 `hook_is_movable` / `hook_move_piston` 按 `x0..x3` 透传参数并调用 trampoline。
- 虚拟机字节核对：Windows 三处 RVA 前导与 `piston_windows.c` 期望数组一致；Android 三处 RVA 前导（16 字节完整指令）与 `piston_android.c` 期望数组一致。
- 设计说明：回填发生在 `ComponentInventoryBase.Load` 钩子内原版 Load 返回后，早于新实体电力元件创建与 `DispenserElectricElement.Simulate`，因此不安装 PlaySound / Simulate / 每帧回填钩子；`MovePiston` C wrapper 返回即关窗。Android 已定位 `DispenserElectricElement` EEType `0x41fd210` / Simulate `0x32adeb0` 仅作记录（见 `docs\android-nativeaot-notes.md`）。

## 4. 尚未执行（需运行时/真机）
- 旧 §8.5 全部活塞用例：空/有物品推拉、粘性回拉、方向/模式、推链、受阻不掉物、箱子等仍不可推、电力时序（推入通电开关旁稳定发射一次）、连续推拉 20+ 物品守恒、存档重进、多 Mod 共享/卸载恢复、Android 真机验证。
- 同 Phase 1/2：游戏内探针与 F1 验收矩阵、联机、压测仍待执行。
- Phase 5 `GameEffects` + FX 尚未实现。


## 5. 运行验证进展（2026-12-23 更新）

- Android 真机部分运行验证已通过，详见 `tests/android-runtime-verification.md`：`ProjectileHit` 事件/`ReadCell`/`ChangeCell`/`Consume`，F1 种子种植与盐硝 3×3 施肥，`PistonBlocks` 空容器移动与带物品携带（3 件 = 新容器 2 件 + 掉落可拾取 1 件）。
- 运行期发现并修复：从 `SubsystemBlockBehavior.OnHitByProjectile` 托管调用点直接挂钩时线程仍为 managed 状态，`ReadCell` 内调用 `game->enter` 会 SIGABRT；现于 Android/Windows `hit_handler` 先调用游戏 `RhpPInvoke` 再分发、返回前 `RhpPInvokeReturn`（Android `0x2b1f480/0x2b1f4c0`，Windows `0xa82010/0xa82060`）。Android 真机已验证；Windows 待运行验证。
- 最终宿主构建（无调试日志）：Android `SuAPI.Apk` SHA256 `cc068463bb83fa62e51301c4d64c5e21316b193d8ba24bf84f04b9c1b173dbe2`；Windows `SuAPI.GameBridge.dll` SHA256 `ab3a17182400b6971ac52b9e451764711c984fda52dcb86f34ae92e0b7410479`。

- Windows 2.5.45.0 运行验证通过（2026-12-23）：`ProjectileHit` 回调 + F1 规则（种子种植 `above=0x23413`、盐硝 3×3 氮值=3）与 `PistonBlocks` 带物品推动（`(-144,80,452)→(-143,80,452)`，槽位 `Count=3` 守恒为容器 2 + Pickable 1）均正常，验证了 Windows `RhpPInvoke/RhpPInvokeReturn`（`0xa82010/0xa82060`）转换；详见 `tests/windows-runtime-verification.md` 与 `logs/windows-runtime-output.txt`、`logs/win-*.png`。

- Phase 5 GameEffects 构建（2026-12-23）：SDK `0f1c176f…`、Windows `2746071f…`、Android `d652e1b8…`、BetterDispenser `0f5caa0c…`、GameEffectsProbe `c34bc3d4…`；详见 `tests/phase5-gameeffects-verification.md`。
