# BetterDispenser（SuAPI 2.5 移植）

本目录是 betterdispenser（原 `D:\workspace\sc2mod\mods\betterdispenser`，Windows 2.5.45.0 原生 Hook Mod）迁移到 SuAPI 的**全部专属内容**存放处。

- 迁移分析、职责划分与开发计划：`docs\betterdispenser-suapi-migration-plan.md`（历史版本，PistonBlocks 方案已按 PR #15 评审废弃）
- 交接文档（现状、环境、RVA/字段记录与整改说明）：`docs\handover.md`
- SuAPI 宿主/SDK 改动在 `repos\SurvivalcraftSuAPI`（不属于本目录）
- 环境与输入资产说明：`D:\workspace\SuApiDev\tools\README.md`

## 目录约定

| 目录 | 用途 |
|---|---|
| `Mod\` | Mod 工程（`BetterDispenser.csproj`、`ModInfo.xml`、`icon.png`、`Content\`、入口与规则代码）。`dotnet build -t:PackMod` 在此目录执行 |
| `probes\` | 特性验证用最小探针 Mod（独立工程，不并入主 Mod）：`ProjectileHitProbe\`、`MovingBlocksProbe\`、`GameEffectsProbe\`、`SceneBuilder\`（场景搭建辅助） |
| `tests\` | 验收矩阵执行记录、测试场景与存档说明 |
| `logs\` | 构建与验收日志（诊断日志不随成品发布） |
| `scripts\` | 构建/打包/部署辅助脚本（可选） |
| `dist\` | 交付产物副本（`[SuAPI]BetterDispenser.scmod`） |
| `docs\` | 迁移计划、验收报告、Android NativeAOT 逆向笔记等文档 |

## 当前状态（2026-12-24，PR #15 评审整改）

- SuAPI 宿主/SDK 升级到 **0.3.16**，新增通用特性 `MovingBlocks`（bit 20）：`IsBlockMovable` 回调、`MovingBlockSetAdded/Removed`、`EntityAdded/Removed`（`ProjectEntity` 等价时机）、`BlockEntities.TryGet` 借用库存、`Game.IInventory` 完整操作和 `Pickables.Add`；宿主内不含任何具体 Mod/方块/容器规则。
- 旧 `PistonBlocks` 宿主特性（bit 15）已删除；`BetterDispenser` 不再引用 `PistonBlocks` API，改为启用 `<SuAPIFeature>ProjectileHit;MovingBlocks;GameEffects;GameControl</SuAPIFeature>` 与 `<SuAPIHooks>true</SuAPIHooks>`，由 `Mod\DispenserPistonCarry.cs` 实现“仅 contents 216 发射器可推动且携带库存”的业务规则：
  - `IsBlockMovable`：仅 216 返回 `Allow`（`isEnd=false`），其余返回 `Default` 保持原版；
  - `MovingBlockSetAdded`：仅权威端（`args.IsAuthority`）按源格查询发射器库存、经 `IInventory` 逐槽移除并暂存（动态读取 `SlotsCount`）；
  - `MovingBlockSetRemoved`：仅权威端按原版 `ToCell(Round(Position)) + Offset` 记录精确目标格；
  - `EntityAdded`：仅权威端按“Token + 目标格 + 库存组件类型令牌”匹配，向新发射器空槽逐槽恢复；网络客户端复制产生的事件只观察，不修改本地库存；
  - 存档/读档（2026-12-25 修复）：移动中途退出/保存时不再在 `BeforeSave` 把物品丢到地上，而是把暂存记录写入世界目录的 `BetterDispenser.carry.xml`（在 `StageSave` 写入临时文件、`FinishSave` 用保存后的 `Project.xml` SHA-256 关联提交、`FailSave` 撤销；每次保存使用独立记录队列以适配前后台异步存档）；重新进入世界后在首个 `BeforeSimulation` 用 `GameControls.WorldDirectory()` 读取附属文件、用 `MovingBlocks.GetActiveSets()` 按 `Position/TargetPosition/Blocks` 重新关联原版读档重建的移动组并恢复 Token，后续仍按原版 `Removed`/`EntityAdded` 恢复库存；
  - 超时/目标未出现/读取附属文件失败/项目释放/卸载：剩余槽位经 `Pickables.Add` 在源格掉落，逐槽成功才清除并输出明确错误；`Pickables.Add` 仅允许在权威端调用（客户端抛出 `InvalidOperationException`）；无法为待携带物品准备保存快照或无法写入世界目录时通过 `GameHooks.AllowSave` 否决保存并在错误输出说明原因。
- F1 播种/施肥与 FX（`ProjectileHit`、`GameEffects`、`No_fx.flag`）逻辑保持原样。
- 新验证记录：`tests\pr15-rework-verification.md`；旧 `PistonBlocks` 运行记录保留为历史/已废弃方案参考。
- 2026-12-25 补充：新增通用宿主 API `GameControls.WorldDirectory()`（双端）与 `MovingBlocks.GetActiveSets()`、移动组事件 `TargetX/Y/Z`，用于修复“活塞伸缩中途退出后重新进入发射器物品消失”的问题；详见 `docs\handover.md` 与 `docs\android-nativeaot-notes.md` §8。
