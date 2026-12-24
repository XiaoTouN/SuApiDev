# PR #15 评审整改验证记录（2026-12-24）

## 1. 整改范围

- 宿主/SDK 基于 `upstream/master`（`97dac5c`/`d27e7f3`）新建分支 `feature/sdk-0.3.13-moving-blocks`，删除旧 `PistonBlocks` 方案，新增通用 `MovingBlocks`（bit 20，SDK/宿主 0.3.13）：
  - `IsBlockMovable` 共享回调（支持 `Allow`/`Deny`/`Default` 与 `isEnd`，按模块登记顺序，首个非默认生效）；
  - 原版 `MovingBlockSetAdded/Removed` 事件（稳定 Token、位置与方块快照，正确的 Added/Removed 时序）；
  - `EntityAdded/Removed`（通过替换 `SubsystemBlockEntities` EEType 虚表槽 `+0x30/+0x38`，调用原版后派发；避免 Windows 入口 RIP 相对 `lea` 无法复制到 trampoline）；
  - `BlockEntities.TryGet` 借用 `Game.IInventory` 视图（强 GC 句柄仅在事件派发作用域内有效，派发结束释放并失效）；
  - 完整 `Game.IInventory`（`SlotsCount`、`VisibleSlotsCount`、`GetSlotValue/Count/Capacity/ProcessCapacity`、`AddSlotItems`、`RemoveSlotItems`、`ProcessSlotItems`），复用原版 IInventory 接口分派单元，宿主 `GameplayOp.InventoryOperation` 与借用视图共用同一实现；
  - `Pickables.Add`（原版 `SubsystemPickables.AddPickable` 双端 ABI）。
- BetterDispenser 迁移：
  - `Mod/BetterDispenser.csproj`：`<SuAPIFeature>ProjectileHit;MovingBlocks;GameEffects;GameControl</SuAPIFeature>` + `<SuAPIHooks>true</SuAPIHooks>`，SDK 0.3.13；无 `PistonBlocks` 引用；
  - `Mod/DispenserPistonCarry.cs`：仅 contents 216 返回 `Allow`；`MovingBlockSetAdded` 按源格用 `BlockEntities.TryGet` 读取动态槽位并逐槽 `RemoveSlotItems` 暂存；`MovingBlockSetRemoved` 记录精确目标格；`EntityAdded` 按 Token + 目标格 + 组件类型令牌匹配并逐槽 `AddSlotItems` 恢复；剩余槽位经 `Pickables.Add` 在源格掉落；15 秒超时；`GameHooks.AllowSave` 否决存在未安置物品时的保存并输出原因；`ProjectLifecycle.BeforeDispose` 与 `OnUnload` 同步清理并显式报告失败；
  - 探针：删除 `probes/PistonBlocksProbe`，新增 `probes/MovingBlocksProbe`（MovingBlocks bit 20，订阅全部事件与可移动性规则）。
- 宿主 diff 通用性检查：`grep -rn "BetterDispenser\|BlockDispenser\|no_fx\|BlockSeeds\|Saltpeter\|PistonBlocks"` 在新增宿主特性/共享库存代码中无命中；`source/` 中无 `PistonBlocks` 残留。

## 2. 构建结果（最终产物在 `repos/SurvivalcraftSuAPI/build/release` 与 `dist/`）

| 产物 | SHA256 | 说明 |
|---|---|---|
| `build/release/SDK/SuAPI.SDK.0.3.13.nupkg` | `bcb051ca8c1c591bd054af7d93dca53fc2e52b923a535dbe0b6c7763b09ffc4c` | SDK 0.3.13，`MovingBlocks` 自动启用 `SuAPIUpdates` |
| `build/release/Windows/SuAPI.GameBridge.dll` | `699cee0baab28f1f5a3b458298a6c02d55644fc630438906ef30ba8026dc3fb6` | 双端构建通过，Windows `-Wall -Wextra -Werror` |
| `build/release/Windows/SuAPI.exe` | `c10a1a54b045bd9f67d855f97704545a3a81a966c290ce42f35ce2cf255a15bf` | 最终 Windows 宿主 |
| `build/release/Android/SuAPI.Apk` | `3464cd3f7da78d94a8e3f869278b96149eb1f0d7263acd1db1d4ebcb11c1ae29` | 双端宿主构建通过，Android `--no-undefined`、16 KiB 对齐检查通过 |
| `dist/[SuAPI]BetterDispenser.scmod`（与 `Mod/bin/Release` 一致） | `c9382062694a87a97f8020bea2eaaaf42eb4e3260b97a7e2364b8ce563ab9aa6` | 含 `SuAPI_MovingBlocks*V1` 与 `SuAPI_ProjectileHitDispatchV1` 双端导出 |
| `probes/MovingBlocksProbe/bin/Release/[SuAPI]MovingBlocksProbe.scmod` | `f9d05a6e39268368430d763c8ced9ebd8b50b675b8543a8b8976be99afbe6728` | 双端导出 `SuAPI_MovingBlocks*V1` |
| `probes/SceneBuilder/bin/Release/[SuAPI]SceneBuilder.scmod` | `8da4780e1df3362fc3bc53712d650f814a0d03aab6dbfb955320c974b3612a03` | 场景辅助探针，不进入 dist |

构建哈希清单另见 `logs/pr15-rework-hashes.txt`。

## 3. 静态与包检查

- BetterDispenser / MovingBlocksProbe 的 `Lib/X64/*.dll` 与 `Lib/Arm64/*.so` 均导出：`SuAPI_ModEntryV2`、`SuAPI_EventInvokeV1`、`SuAPI_LoadingAction`、`SuAPI_GameAdapterV1`、`SuAPI_MovingBlocksInterestsV1`、`SuAPI_MovingBlocksMovableV1`、`SuAPI_MovingBlocksEventV1`、`SuAPI_MovingBlocksEntityV1`；BetterDispenser 另含 `SuAPI_ProjectileHitDispatchV1`。
- 包结构：`ModInfo.xml` 在 ZIP 根、`icon.png`、`Lib/Arm64/BetterDispenser.so`、`Lib/X64/BetterDispenser.dll`、`Content/`；`APIVersion=0.3.0.0`、`IsMergeLib=false`。
- 新宿主绑定常量与字节已记录在 `docs/android-nativeaot-notes.md` §8 与 `repos/SurvivalcraftSuAPI/source/sdk/features/MovingBlocks/README.md`；Windows 入口前导字节与 Android 16 字节指令前缀均由运行镜像提取并校验。
- `build/release` 仅保留最终 SDK / Windows / Android；已清理本轮 `build/` 中间目录与旧 `PistonBlocksProbe` 产物（清理后重新构建最终产物）。

## 4. 运行验证

### 4.1 Windows 2.5.45.0（真机进程）

- 环境：`Windows 11`，`SuAPI.exe` + `SuAPI.GameBridge.dll`；测试前备份 `%LOCALAPPDATA%\Survivalcraft\Worlds` 与 `Settings.xml`，结束后恢复。
- 场景 C2：活塞 `(-145,80,452)` 朝 +X，发射器 `(-144,80,452)`（`data=11`，direction=3/shoot=true），开关初始 OFF；通过编辑测试存档向发射器注入 `Slot0 Contents=173 Count=3`，由 `SceneBuilder`（测试用变体 `ActivateC2=true`）将开关置 ON。
- 运行输出（`logs/pr15-rework-windows-runtime-output.txt`；截图 `logs/pr15-rework-win-c2.png`）：
  - `REPORT C2 x-146=0x3400 x-145=0x274ED x-144=0x3400 x-143=0x2C0D8 x-142=0x3400 x-141=0x3400 switch=0x3400`
    - 活塞伸出，发射器从 `(-144,80,452)` 移至 `(-143,80,452)`，contents 216、data=11 保留；
  - 退出世界后解析 `World1/Project.xml`：新坐标 `(-143,80,452)` 的 Dispenser `Slot0 Contents=173 Count=2`；`Pickables` 为空；剩余 1 件在通电期间按原版发射/消耗（历史验证同样存在该 1 件消耗），`DropAllItems` 未产生额外掉落。`stdout`/`stderr` 无 BetterDispenser 错误输出。
  - 说明：本次测试世界中开关格在通电/推动后变为空气（`0x3400`），与更早历史记录不同；不改变携带结果，未在本次范围内定位该世界/电路差异。
- 最终 release 宿主与最终 `dist` Mod 复验（`logs/pr15-rework-final-windows-output.txt`）：`REPORT C2 x-145=0x274ED ... x-143=0x2C0D8`，退出保存后 `World1/Project.xml` 中 `(-143,80,452)` 的 Dispenser `Slot0 Contents=173 Count=2`，无错误输出；确认最终构建的携带与保存结果一致。
### 4.2 Android 2.5.10.3（真机）

- 设备：`HONOR PCT-AL10 / Android 10 / arm64-v8a`；安装新宿主 APK（构建 `android-rework2`，SHA256 `6AAD6FC8...`；最终 release APK 为同源码重新构建）；Android 真机运行使用该轮构建的 Mod（`9f3812...`，与最终 `c9382062...` 仅实体事件导出参数由值改为显式指针，最终构建已在 Windows 复验）。测试前 `adb backup` 备份应用数据，备份外部 `Mods/`；临时停用 `com.huawei.appmarket` 完成本地安装，测试后恢复。
- 新宿主加载 Sunny Cove 世界无崩溃，SceneBuilder 输出 A/B 既有结果正常。
- 场景 C2：注入 `Slot0 Contents=173 Count=3`（通过修改备份内 `World/Project.xml` 后 `adb restore`），使用 `ActivateC2=true` 的 SceneBuilder 置开关 ON：
  - logcat 输出（`logs/pr15-rework-android-logcat.txt`；截图 `logs/pr15-rework-android-c2.png`）：
    `C2 switch activated from 0x23C8D`、`REPORT C2 x-145=0x23CED x-143=0x2C0D8 ...`（活塞伸出、发射器移动到 `(-143,80,452)`，data=11 保留，无崩溃/无 SuAPI 错误日志）。
  - 退出保存后再次备份并解析 `World/Project.xml`：`(-143,80,452)` 的 Dispenser `Slot0 Contents=173 Count=2`；与 Windows 相同，剩余 1 件为通电期间原版消耗，`DropAllItems` 无额外掉落。
- 测试后已恢复测试前应用数据备份、恢复原有外部 Mods、重新启用 `com.huawei.appmarket`。

### 4.3 本轮验证覆盖的路径

`IsBlockMovable` 回调（仅 216 Allow、其余 Default）、`MovingBlockSetAdded/Removed` 事件与 Token、`BlockEntities.TryGet`（字典查找 + 库存组件查找 + 借用句柄）、借用 `IInventory` 的 `SlotsCount`/`GetSlotValue`/`GetSlotCount`/`RemoveSlotItems`/`AddSlotItems`、`EntityAdded` 目标恢复、双端平台钩子/虚表槽替换与卸载恢复路径（`stop_module` 在正常游戏退出时执行无崩溃）、`ProjectLifecycle.BeforeDispose` 空队列清理。

### 4.4 Windows 扩展 PC 测试（2026-12-24，`probes/PcReworkTest` + BetterDispenser + MovingBlocksProbe）

测试辅助探针 `probes/PcReworkTest` 在已有测试平台上搭建 4 个独立场景并注入物品数据，日志见 `logs/pr15-rework-pc-extended-output.txt` / `logs/pr15-rework-pc-reload-output.txt`，截图 `logs/pr15-rework-pc-extended.png`；测试后已恢复测试前 `Worlds`/`Settings.xml` 并移除测试 Mod。

- **相邻多容器 + 多槽位链式推动**（活塞 `(-157,80,447)` → 发射器 A `(-156)` → 发射器 B `(-155)`，同一次 `MovingBlockSetAdded` token=2，blocks 含两个 dispenser）：
  - A 注入 `Slot0 seeds(173) ×2`、`Slot1 saltpeter(102) ×1`；B 注入 `Slot0 seeds ×1`、`Slot1 saltpeter ×2`；
  - `EntityAdded` 实时日志与保存后的 `Project.xml` 均显示：A 落到 `(-155,80,447)` 保持 `(173×2, 102×1)`，B 落到 `(-154,80,447)` 保持 `(173×1, 102×2)`，未串格/丢件。
- **空发射器推动**（`(-156,80,448) → (-155)`）：`EntityAdded` 与保存结果均为空库存（slots=8，无物品）。
- **未注册容器（箱子 contents 45）**：活塞通电后箱子仍留在 `(-156,80,451)`，格子 `0x2D` 未变；注入的 `Slot0 seeds ×3` 保持原样；Mod 返回 `Default`，未改变原版对箱子的不可推判定。
- **`Pickables.Add`**：
  - 正向：`Pickables.Add(1, 2, -152.5, 82, 449.5, Vector3.Zero)` 成功，保存后 `Pickables` 存在 `(Value=1, Count=2, Position=-152.5,80,449.5)`，确认由平台 `SubsystemPickables.AddPickable` 实际创建并落地；
  - 非法：`Pickables.Add(0, 1, ...)` 抛出 `ArgumentOutOfRangeException`，未崩溃。
- **多 Mod 共享**：`MovingBlocksProbe` 与 `BetterDispenser` 同时加载；两者均订阅 `MovingBlocks` 事件/规则，探针持续输出 `set added/removed` 与 `entity added` 日志；携带结果正常，证明事件向多个 Mod 派发、共享决策与钩子计数无冲突。
- **粘性活塞伸出（Pulling 模式）**：`MovingBlockSetAdded` 快照含活塞头与发射器，发射器 `Slot0 seeds ×4` 正确携带至 `(-155,80,449)`；**回拉**在本次测试场景中未能由开关/线路触发（开关 `OFF` 后地形无回拉 `set added/removed`，活塞保持伸出）；属于测试电路/附着物问题还是原版行为未进一步定位，回拉携带路径仍未验证。
- **存档重进**：保存退出后重新加载同一世界，`EntityAdded` 读回 A/B 发射器与粘性发射器库存 `(173×2,102×1) / (173×1,102×2) / (173×4)`，地形格与退出前一致，无错误输出，存档无损坏。

## 5. 尚未在本次真机环境执行的项（需后续矩阵补齐）

- `Pickables.Add` 实际掉落路径（超时/目标未出现/卸载/项目释放）的真机触发与数量守恒（仅验证了正向创建与非法参数拒绝）；`AllowSave` 否决保存的 UI/回执与重试流程。
- Mod 卸载时仍有待恢复物品的同步清理、多 Mod 决策冲突（Allow/Deny 优先级）与 `OnUnload` 后钩子恢复（多 Mod 同时订阅与共同 Allow 已由 PC 扩展测试验证）。
- `EntityRemoved`、联机客户端显示与容器同步、熔炉推动/存档重进、连续 20+ 次推拉、粘性回拉/推链/受阻（相邻双发射器链式推动与普通箱子不可推已由 PC 扩展测试验证）。
- `IInventory` 的 `VisibleSlotsCount`、`GetSlotCapacity`、`GetSlotProcessCapacity`、`ProcessSlotItems` 仅完成静态绑定验证与编译，本轮业务路径未调用。
