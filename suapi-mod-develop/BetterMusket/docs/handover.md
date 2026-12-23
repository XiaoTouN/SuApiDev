# BetterMusket SuAPI 迁移交接（方案 B）

> 日期：2026-12-23
> 原则：合并主仓库后当前 SuAPI 版本为 **0.3.12**；最大装填按 **方案 B** 由 24 降为 **9** 并恢复原版 100 点耐久。新增通用特性 bit 17 `ItemProcessing`、bit 18 `ItemAim`、bit 19 `ItemDurability`（耐久编解码），并新增 `SuAPIWidgets` 的 `InventorySlotWidget.SlotValue/SlotCount` 只读属性。SDK、Windows/Android 宿主、Mod、探针已按 0.3.12 重建配对（重建后须清理 `~/.nuget/packages/suapi.sdk/0.3.12`）。

## 实现要点

- 规则（`Mod\MusketMagazine.cs`）：`MaxAmmo=9`，18 bit 布局 bit2=hammer，其余 17 bit = `ammoIndex×101+damage`，启动时构建 1,045 个弹药状态与 131,072 项 payload→state 映射（跳过全部合法旧布局，避免歧义）；旧原版迁移保留损伤/击锤，旧 24 发布局仅支持装填数≤9（损伤 0）。
- 规则（`Mod\BetterMusket.cs`）：`ProcessingRule`（容量/处理，每次 ≤9）、`AimRule`（Completed 视角值/回写/最终值/火药桶投射物替换）、`DurabilityRule`（GetDamage/SetDamage 编解码）、`PrepareWidget`（在标签测量前用 `InventorySlotWidget.SlotValue` 修正 `MusketWidget/InstructionsLabel` 文本，内置 en/zh/es/ru 原版提示文本，其余语言回退英文）。
- 宿主：
  - `features/game_support.h`、`features/hook_common.h`：双端共享库存/主体/记录器/PInvoke 转换与 inline hook；
  - `ItemProcessing`：容量/处理/创造批量移除钩子，保留库存记录器快照；
  - `ItemAim`：ComponentMiner.Aim 入口 + AddSlotItems 回写 + FireProjectile 投射物替换；
  - `ItemDurability`：不再 hook `DamageActiveTool`；按已注册 contents 替换方块类 EEType 的 GetDamage(+0xC0)/SetDamage(+0xC8) 虚表槽，调 Mod 编解码，卸载恢复；原版耐久扣减/损坏路径生效；
  - UI：`UiProperty` 新增 60/61，`widget_tree.c` 读取 `InventorySlotWidget` +0x1F8/+0x210 并通过库存函数读取槽位值/数量。
- 目录文档：`catalog\features.tsv`、`contracts.tsv`、`members.tsv`、`Generate.ps1`、`README.md`、`ModEntryRuntime.cs` 已同步；当前版本 0.3.12。

## 产物与验证

详见 `tests\verification.md`：最终哈希、离线单测 `ALL UNIT TESTS PASSED`、Windows 最终宿主+Mod+三探针加载冒烟通过、Android 较早等价构建加载冒烟通过（最终 APK 未复装）。

## 未完成 / 接手第一步

1. 在 Windows 与 Android 真机按 `tests\verification.md` §5 逐项做游戏内验收（重点：逐发耐久与损坏、MusketWidget 提示、火药桶爆炸、旧存档迁移、卸载恢复、多 Mod 共存、联机）。
2. Android 上需重新安装最终 APK 并验证新虚表替换与 `SlotValue` 属性在真机工作（Android 偏移依据见 `docs\android-nativeaot-notes.md`）。
3. 若出现问题，先看 `OutputDebugString`/logcat 中 `SuAPI-ItemProcessing` / `SuAPI-ItemAim` / `SuAPI-ItemDurability` / `SuAPI-Mods` 日志。
4. 提交/推送等待用户明确指令。
