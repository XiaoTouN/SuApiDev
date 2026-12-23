# BetterMusket（SuAPI 0.3.12 迁移版）

本目录是 `D:\workspace\sc2mod\mods\bettermusket`（Windows 2.5.45.0 原生 Hook Mod）迁移到 SuAPI 的专属内容。当前发布配置为**方案 B**（用户确认）：保持 18 bit 物品数据位，一次装填上限由 24 降为 **9**，并恢复**原版 100 点耐久消耗/损坏**。

- 原 Mod 功能保留：火枪一次装填最多 9 份火药/棉花/子弹/火药桶；装满后可连续射击 9 发；小/中/大火药桶可当子弹装入并在落点按原版火药桶爆炸；生存/创造模式均支持；原版旧存档火枪数据首次操作自动迁移。
- 耐久：`GetDamage`/`SetDamage` 编解码由 Mod 提供，原版 `BlocksManager.DamageItem` 与 `ComponentMiner.DamageActiveTool` 照常执行，每次发射（含原版会消耗耐久的空放/哑火分支）扣 1 点，耐久 0..100 与原版一致，超过上限后按原版逻辑损坏移除；创造模式仍按原版不扣耐久。
- 数据布局（18 bit data = `value >> 14`）：
  - bit2：击锤位（原版 InProgress/Cancelled 只修改该位）；
  - 其余 17 bit：`payload = ammoIndex × 101 + damage`，`ammoIndex` 为 1,045 个 `(gp,wad,bul,kind)` 状态的稠密索引（`9≥gp≥wad≥bul≥0`，`bul>0` 时 6 种弹药/火药桶种类），`damage` 为 0..100；
  - 数据编码避开全部合法旧格式（旧原版布局与旧 Mod 24 发布局），确保无歧义迁移。
  - 兼容性：旧原版火枪布局迁移时保留击锤与耐久损伤；旧 Mod 24 发布局仅在装填数均 ≤9 时迁移（损伤按 0 计），>9 的数据不支持（容量已按方案 B 下调）。
- 界面提示：由于低 2 位不再承载原版 `LoadState`，Mod 通过 `SuAPIWidgets` 的 `RegisterWidgetPresentation` 读取 `InventorySlotWidget.SlotValue` 并在测量前修正 `MusketWidget` 的 `InstructionsLabel` 文本（内置 en/zh/es/ru 原版提示文本，其它语言回退英文）。

## 目录

| 目录 | 用途 |
|---|---|
| `Mod\` | Mod 工程（`BetterMusket.csproj`、`ModInfo.xml`、`icon.png`、`Content\`、`BetterMusket.cs`、`MusketMagazine.cs`）。启用 `SuAPIWidgets` 与 `SuAPIFeature=ItemProcessing;ItemAim;ItemDurability` |
| `probes\` | 新特性最小探针：`ItemProcessingProbe\`、`ItemAimProbe\`、`ItemDurabilityProbe\`（独立工程，不进入主包） |
| `tests\` | 离线单元测试工程（`unit\`）与构建/运行验证记录（`verification.md`） |
| `logs\` | 构建与运行验证日志（不随成品发布） |
| `docs\` | 可行性报告、Android 常量笔记、交接文档 |
| `dist\` | 最终交付 `.scmod` |

## 构建

先构建并部署 SuAPI 宿主/SDK（当前版本 **0.3.12**，重建后清理 `~/.nuget/packages/suapi.sdk/0.3.12`）：

```powershell
pwsh -File repos\SurvivalcraftSuAPI\source\BuildModSdk.ps1
pwsh -File repos\SurvivalcraftSuAPI\source\BuildWindows.ps1
pwsh -File repos\SurvivalcraftSuAPI\source\BuildAndroid.ps1
```

在 `Mod\` 目录构建（`vswhere.exe` 需在 PATH，Android NDK r27d）：

```powershell
dotnet build -t:PackMod -p:SuAPINdk="D:\Android\ndk\r27d"
```

输出：`Mod\bin\Release\[SuAPI]BetterMusket.scmod`（副本在 `dist\`）。

离线单元测试：

```powershell
cd tests\unit
dotnet run --project MusketRules.Tests.csproj
```

## 当前验证状态

- 已完成：SDK、Windows/Android 宿主、Mod 与三个探针双端构建通过；C# 离线单测覆盖 211,090 个 9 发×耐久状态唯一编码、旧原版布局迁移（保留损伤）、旧 24 发布局迁移边界与容量规则，`ALL UNIT TESTS PASSED`；Windows 最终宿主+最终 Mod 加载冒烟无错误；Android 真机探针/Mod 加载冒烟（较早等价构建）均 `START ... result=Loaded.`，无宿主错误/Fatal。
- 2026-12-23：修复方块值 bit 31 置位（18 bit data 的高位状态，如满弹仓）被 `ItemProcessing`/`ItemAim`/`ItemDurability` 误判为负值错误的问题；重编 SDK/双端宿主/Mod/探针并通过用户 Windows 与 Android 双端游戏内测试，记录见 `tests\block-value-fix-verification.md`。
- 历史单测与早期加载冒烟记录见 `tests\verification.md` 与 `tests\pr-fix-verification.md`；联机双端一致性仍以实际联机测试为准。

## 参考

- 可行性报告：`docs\bettermusket-suapi-migration-feasibility.md`
- Android 常量记录：`docs\android-nativeaot-notes.md`
- 验证记录：`tests\verification.md`
