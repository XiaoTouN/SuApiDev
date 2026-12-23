# BetterMusket PR 修复验证记录（0.3.9 复审清单，2026-12-23）

> 本记录只包含已实际执行的构建/静态验证；**游戏内、联机房主/客户端与 Android 真机运行验收尚未执行，均未标为通过**。执行前请按 `AGENTS.md` E1/E2/E3 备份/恢复存档与设备 Mod。

## 1. 已修复并静态验证的代码项

- `ItemAim`（P0-3/P0-4/P0-5）：
  - 预写 ViewValue 改为直接写槽并调用原版记录器，保留创造库存 List version；堆叠槽位不同 ViewValue 不再触发原版 `AddSlotItems` 占用异常（`source/sdk/features/game_layout.h:gs_inventory_replace_slot`）。`ItemAimProbe` 增加 `SlotCount > 1` 时返回不同 ViewValue 的用例，以及 `contents 212 | (0x3FF << 14)` 哨兵值触发规则异常的用例。
  - pending 改用游戏强 GC 句柄持有库存，每次 Prepare/Finish/回写拦截/投射物拦截校验线程、句柄对象身份、槽位范围、当前项目与实体存活；帧末、下一次 Prepare 或项目释放时丢弃异常/提前返回留下的过期 pending 并输出错误。
  - `FireProjectile` 按 Windows 0x38CC20 与 Android 0x3337D00 反汇编补齐原型：逻辑参数为 `(this, value, Vector3 position, Vector3 direction, Vector3 offset, owner)`；Windows 三个 Vector3 经隐藏引用 r8/r9/栈参数 5（无 xmm 浮点参数），Android 为 s0-s2/s3-s5 两个 HFA + 栈上第三 HFA + x2 owner，详见 `docs/android-nativeaot-notes.md` §3。
- `ItemProcessing`（P0-6/P1-4）：
  - 创造模式批量移除清槽条件按原版反汇编修正为 `NonDuplicable != 0 || count >= 9999`，并补回原版库存动作记录器调用（依据见 `docs/android-nativeaot-notes.md` §3.1）。
  - 负容量/非法值/规则异常的契约明确：错误输出并拒绝转移（容量按 0、槽位保持不变），不回退原版方块行为；已更新 `sdk/README.md` 与 `contracts.tsv`；`ItemProcessingProbe` 增加 `contents 212 | (0x3FF << 14)` 哨兵值触发负容量与处理异常的负向用例。
- `ItemDurability`（P0-9/P1-5）：每次调用按 `value & 0x3FF` 通过当前方块表解析并校验实际 Block 实例，不跨帧保存裸 Block 指针；解析失败或规则失败时输出错误，`GetDamage` 返回 0、`SetDamage` 返回原值，不回退原版编解码。
- `InventorySlotWidget.SlotValue/SlotCount`（P0-8）：通过原版 IInventory 接口分派单元（Windows `0x2DD77D0/0x2DD9030`；Android cell `0x3D88FB0/0x3D891F0` + helper `0x2B1EC2C`）读取槽位，覆盖生存/创造/服装/家具库存实现。
- 生成器（P2-1）：`Generate.ps1` 已将 `Game.InventorySlotWidget.SlotValue/SlotCount` 固定为 `0.3.9.0`，不会在重新生成时改回 `0.3.3.0`。

## 2. 重新构建产物（实际执行）

| 产物 | SHA256 | 日志 |
|---|---|---|
| `build/release/SDK/SuAPI.SDK.0.3.9.nupkg` | `20d807d42dc47f0d1dc511e070c2cf57601ca45a1aa21d7f415a62b640e0d8ac` | `logs/build-sdk-prfix.log` |
| `build/release/Windows/SuAPI.GameBridge.dll` | `3b14a37f4a4bf43cd9f143e0de3c90bc7d3ea15e4854e17763cbd66815bfc9d9` | `logs/build-windows-prfix.log` |
| `build/release/Android/SuAPI.Apk` | `91676691f1c48fc963826d51e9ae84d655a88376ef8673048f02d68432d5f26e` | `logs/build-android-prfix.log` |
| `Mod/bin/Release/[SuAPI]BetterMusket.scmod`（副本 `dist/`，哈希一致） | `3e8ef0762a99126e3f83dc55a2600fcb08e8ecdb298ddcc389e4df35073ae618` | `logs/build-mod-prfix.log` |
| `probes/ItemAimProbe/bin/Release/[SuAPI]ItemAimProbe.scmod` | `a0c74dd075823e3fc52a0a417c437d748ad17a7a89fe1adc42a5b267bd59216c` | `logs/build-probe-itemaim-prfix.log` |
| `probes/ItemDurabilityProbe/bin/Release/[SuAPI]ItemDurabilityProbe.scmod` | `2838f4bf04da07f545c986021b1e7f2ce66c8f6b795ebb9a2760c7d98be391f5` | `logs/build-probe-itemdurability-prfix.log` |
| `probes/ItemProcessingProbe/bin/Release/[SuAPI]ItemProcessingProbe.scmod` | `9da026de1619e281409bcd23dacc1096787b2f5ebfe5acb059e42fe824c3dc6f` | `logs/build-probe-itemprocessing-prfix.log` |

- 构建前已清理 `~/.nuget/packages/suapi.sdk/0.3.9` 缓存；SDK/双端宿主/Mod/探针全部退出码 0。
- 特性 C 源分别以 MinGW GCC 与 NDK clang `-std=c11 -O2 -Wall -Wextra -Werror` 单文件编译通过；双端宿主由 BuildWindows.ps1/BuildAndroid.ps1（含 `-Werror`/`--no-undefined`）构建通过。
- `dist/` 仅包含最终 `.scmod`，未包含探针与测试辅助 Mod。

## 3. 尚未执行的运行验收（未通过）

- [ ] Windows 2.5.45.0 / Android 2.5.10.3 真机：ItemAim 堆叠槽位不同 ViewValue、规则异常、原版 Aim 异常/提前返回、切档后重入、FireProjectile 投射物替换。
- [ ] ItemProcessing 负容量/规则异常、创造模式可复制/不可复制/count 边界（1、>1、>=9999）与物品守恒。
- [ ] ItemDurability 切档/世界重载、规则异常不覆盖数据位、Get/SetDamage 实际耐久扣减与损坏。
- [ ] InventorySlotWidget 生存/创造/服装/家具界面 SlotValue/SlotCount 双端读取。
- [ ] 现有 `tests/verification.md` §5 的装填、连射、火药桶、耐久、旧存档、OnUnload、联机与既有示例回归。
