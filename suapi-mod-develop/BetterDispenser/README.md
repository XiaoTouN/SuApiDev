# BetterDispenser（SuAPI 2.5 移植）

本目录是 betterdispenser（原 `D:\workspace\sc2mod\mods\betterdispenser`，Windows 2.5.45.0 原生 Hook Mod）迁移到 SuAPI 的**全部专属内容**存放处。

- 迁移分析、职责划分与开发计划：`docs\betterdispenser-suapi-migration-plan.md`
- 交接文档（现状、环境、剩余任务清单、接手第一步）：`docs\handover.md`
- SuAPI 宿主/SDK 改动在 `repos\SurvivalcraftSuAPI`（不属于本目录）
- 环境与输入资产说明：`D:\workspace\SuApiDev\tools\README.md`

## 目录约定

| 目录 | 用途 |
|---|---|
| `Mod\` | Mod 工程（`BetterDispenser.csproj`、`ModInfo.xml`、`icon.png`、`Content\`、入口与规则代码）。`dotnet build -t:PackMod` 在此目录执行 |
| `probes\` | 特性验证用最小探针 Mod（独立工程，不并入主 Mod）：`ProjectileHitProbe\`、`PistonBlocksProbe\`、`GameEffectsProbe\` |
| `tests\` | 验收矩阵执行记录、测试场景与存档说明 |
| `logs\` | 构建与验收日志（诊断日志不随成品发布） |
| `scripts\` | 构建/打包/部署辅助脚本（可选） |
| `dist\` | 交付产物副本（`[SuAPI]BetterDispenser.scmod`） |
| `docs\` | 迁移计划、验收报告等文档 |

## 当前状态

- 环境与基线（Phase 0）已于 2026-12-22 完成：SDK、Windows 宿主、Android 宿主基线与工具链均通过验证。
- Phase 1（SuAPI 新特性 `ProjectileHit`，bit 14）已完成代码、目录/文档、SDK 0.3.9 打包、双端宿主构建与探针打包；Android 定位结果见 `docs\android-nativeaot-notes.md`，静态验证记录见 `tests\phase1-2-static-verification.md`。
- Phase 2（`Mod\` 内 F1 播种/施肥规则）已完成代码与 `.scmod` 打包（副本在 `dist\`）；FX 待 Phase 5。
- Phase 3（SuAPI 新特性 `PistonBlocks`，bit 15：宿主内部 action observer + 双端内联钩子/槽位携带）与 Phase 4 的 Mod 接入（`RegisterContainer(216)`）已完成代码、双端宿主/SDK 重新构建、`PistonBlocksProbe` 与 `Mod` 重新打包；记录见 `tests\phase3-4-static-verification.md`。
- 待执行/外部条件：游戏内与 Android 真机运行验收（`adb devices` 为空）；Phase 5（`GameEffects` + FX）与 Phase 6（发布）尚未开始。
