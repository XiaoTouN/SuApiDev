# BetterMusket SuAPI 迁移（方案 B：9 发 + 原版耐久）：构建与验证记录

> 日期：2026-12-23
> 范围：SDK/宿主新增通用特性（`ItemProcessing` bit 17、`ItemAim` bit 18、`ItemDurability` bit 19 耐久编解码）与 UI 只读属性（`InventorySlotWidget.SlotValue/SlotCount`），以及 BetterMusket Mod / 探针的构建、离线单测、加载冒烟。**未执行游戏内完整玩法验收与联机验收**，详见 §5。

## 0. 方案 B 变更

- 最大装填：24 → **9**（保留 6 种弹药/火药桶、击锤、原版 0..100 耐久）。
- 物品数据布局（18 bit data）：bit2=hammer；其余 17 bit = `ammoIndex × 101 + damage`，并避开所有合法旧布局；旧原版布局迁移保留击锤与损伤，旧 Mod 24 发布局仅迁移装填数≤9 的条目。
- 耐久：`ItemDurability` 改为 `IItemDurabilityRule.GetDamage/SetDamage` 编解码；宿主替换注册方块类 EEType 的 GetDamage(+0xC0)/SetDamage(+0xC8) 虚表槽，**不再 hook/跳过 `DamageActiveTool`**，原版扣耐久、耐久条与损坏/移除路径照常工作。
- MusketWidget 提示：低 2 位不再承载原版 `LoadState`，Mod 通过 `SuAPIWidgets.RegisterWidgetPresentation` 读取 `InventorySlotWidget.SlotValue` 并在测量前修正 `InstructionsLabel` 文本。

## 1. 产物与哈希（最终构建）

| 产物 | SHA256 | 构建日志 |
|---|---|---|
| `build/release/SDK/SuAPI.SDK.0.3.9.nupkg` | `5e385bce66ff12b0e83f3a007e65a1612f774e5ec04e8985d30e65c29525fc70` | `logs/build-sdk-final.log` |
| `build/release/Windows/SuAPI.GameBridge.dll` | `bb3a85b69d94fde6ca0d210d0148abbde89316961b9c400f8f7f7724933c23be` | `logs/build-windows-final.log` |
| `build/release/Android/SuAPI.Apk` | `02a359b5fad0c2afe9018148238fa045db0fbf00e2822179dd23288a62850e19` | `logs/build-android-final.log` |
| `Mod/bin/Release/[SuAPI]BetterMusket.scmod`（副本 `dist/`） | `72f29c1b54aa91f79ddd615e4729f2719d5f858cf4eafa57e739a6d17004adfc` | `logs/build-mod-final.log` |
| `probes/ItemProcessingProbe/bin/Release/[SuAPI]ItemProcessingProbe.scmod` | `0a275583c51500b1fbf5140e44b71d95ef4da42a656f5feb21aa0c739d49473d` | `logs/build-ItemProcessingProbe.log` |
| `probes/ItemAimProbe/bin/Release/[SuAPI]ItemAimProbe.scmod` | `4d05ed1e16a82c1910dc1515f3dadf5214fd2394764b267e5ab3e4d1c81d7d15` | `logs/build-ItemAimProbe.log` |
| `probes/ItemDurabilityProbe/bin/Release/[SuAPI]ItemDurabilityProbe.scmod` | `a41eb893a0e01dee83530b5cdd0904cd3532f359053ee509beb55b11e8b5e508` | `logs/build-ItemDurabilityProbe.log` |

说明：SDK 版本按用户确认保持 **0.3.9**；重建前已删除 `~/.nuget/packages/suapi.sdk/0.3.9` 缓存并重新还原。`dist` 与 `bin/Release` 中 Mod 哈希一致。

## 2. 离线单元测试

`tests/unit`（`MusketRules.Tests.csproj`）：
- 全枚举 1,045 个 `(gp,wad,bul,kind)` × 101 损伤 × 2 击锤 = **211,090** 个状态：编码数据 18 bit 内全部唯一、不与旧可用布局冲突、往返一致、contents/light 位正确；
- 旧原版布局枚举 4×4×2×101（3,232 组）：迁移后字段与**耐久损伤**均保留；
- 旧 24 发 Mod 布局抽样（含 0、边界、24 发条目）：装填数 ≤9 且合法者迁移（损伤 0），>9 被拒绝；
- 9 发容量规则断言（空枪/9 火药/4 火药/9-9/满仓/9-5-2/9-5-0/5-5-5/非法弹种等）。

结果：`ALL UNIT TESTS PASSED`（`logs/unit-tests.log`）。

## 3. 构建与静态检查

- 新特性与 UI 改动的 C 源通过 MinGW GCC（Windows）与 NDK clang（Android）`-std=c11 -O2 -Wall -Wextra -Werror` 单文件编译。
- `BuildModSdk.ps1`、`BuildWindows.ps1`、`BuildAndroid.ps1` 均退出码 0。
- Mod 与三个探针 `PackMod` 双端打包退出码 0（SDK 导出符号含 `SuAPI_ItemDurabilityQueryV1/GetDamageV1/SetDamageV1` 等）。

## 4. 运行冒烟（仅加载/启动）

### 4.1 Windows（2.5.45.0，最终宿主）

- `ItemProcessingProbe`：参数校验与 `Probe loaded`，stderr 空（`logs/win-ItemProcessingProbe-out.log` / `-err.log`）。
- `ItemAimProbe`：参数校验与 `Probe loaded`，stderr 空（`logs/win-ItemAimProbe-out.log` / `-err.log`）。
- `ItemDurabilityProbe`（新编解码 API）：参数校验与 `Probe loaded: registered durability codec for block contents 212.`，stderr 空（`logs/win-ItemDurabilityProbe-out.log` / `-err.log`）。
- `BetterMusket`（最终宿主 + 最终 Mod，含 `SuAPIWidgets`）：进程正常进入主菜单，stdout/stderr 为空（`logs/final-win-out.log`、`logs/final-win-err.log`）。

说明：`result=Loaded` 表示 `activateGameAdapter → start_module` 已成功安装对应特性的钩子/虚表替换；否则宿主会拒绝加载并在 stderr/日志报告。

### 4.2 Android 真机（2.5.10.3，Android 10 arm64）

- 以下冒烟在**方案 B 最终代码之前**的等价加载构建上执行（构建时三特性与 Android RVA/前导字节相同，ItemDurability 当时仍含 DamageActiveTool 钩子，随后改为仅虚表槽编解码）：三个探针与 BetterMusket 均 `START ... result=Loaded.`，无宿主错误日志/Fatal；测试后已恢复设备原 Mods 与 `com.huawei.appmarket`。
- **最终 APK（`02a359b5...`）与最终探针/Mod 未再次安装到真机**；Android 上新增的虚表槽 GetDamage/SetDamage 替换与 `InventorySlotWidget.SlotValue` 属性路径（Android 偏移 +0x1F8/+0x210）尚未在真机运行验证。

## 5. 尚未执行的验收（必须补做）

1. 创造/生存模式拖放装填最多 9 份（火药→棉花→子弹/火药桶；余量保留、错序/混装拒绝）。
2. 连续射击 9 发、弹仓消耗、空仓提示、火药+棉花盲射、浸水哑火、击锤未扳起。
3. 火药桶（小/中/大）装入、发射与落点爆炸（火球/碎屑/地形破坏）。
4. **逐发耐久**：每次实际发射扣 1 点（含盲射/哑火），耐久条同步下降；达到 100 后继续使用按原版触发损坏移除；创造模式不扣耐久；切换到其他工具/物品栏显示正确。
5. MusketWidget 编辑界面四个阶段提示文本正确（在装填前后/射击后打开），中文/英文等语言显示；关闭/重开面板不报错。
6. 旧存档原版火枪数据首次操作迁移（保留耐久/击锤/弹种）；旧 Mod 24 发布局 ≤9 条目迁移、>9 数据明确行为确认。
7. OnUnload 恢复：虚表槽/钩子恢复、注册清理；不同 contents 多 Mod 共存、同 contents 冲突加载失败。
8. 联机：房主+客户端同版本装填预测/重放、开火与耐久同步。
9. Android 最终 APK 真机重新安装后重复核心用例（含 `SlotValue` 属性与 Get/SetDamage 虚表替换）。
10. 既有示例 Mod 与其他 SuAPI 特性的回归（因新增 `InventorySlotWidget` 属性与 `UiProperty` 60/61）。

建议在测试世界进行并严格按 `AGENTS.md` E1/E2/E3 备份/恢复；本文件在完成游戏内验收后补全预期/实际与截图路径。
