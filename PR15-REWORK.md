# PR #15 评审整改与重新提交方案

> 日期：2026-12-24
> 对象：`suceru/SuAPI/SurvivalcraftSuAPI` PR #15（`feature/sdk-0.3.12-piston-blocks`，提交 `0c3605a`）
> 仓库基线：`upstream/master` 已包含 #13、#14、#16（当前提交 `d27e7f3` 之上有合并提交 `97dac5c`）
> 关联 Mod：`suapi-mod-develop/BetterDispenser`（当前 F2 活塞搬运发射器规则直接依赖 PR #15 的 `PistonBlocks` 特性，必须纳入本次整改）
> 目标：按 PR #15 评审意见完成架构整改、正确性修复、BetterDispenser 迁移、双端验证，并按 CNB 流程重新提交 PR。

---

## 1. 背景与评审结论

PR #15 当前在宿主侧实现了 `PistonBlocks` 特性：通过私有钩子拦截 `DropAllItems` / `ComponentInventoryBase.Load`，在活塞移动期间暂存容器槽位，到达目标后按“世界 + 移动实例 + 组件类型 + 源格 + 几何位移”配对恢复。

评审意见（请求更改）结论：**需求有价值，但当前方案需要进一步细化和完善后再合并**。主要问题分为三类：

1. **架构归属**
   - 宿主特性不应承载具体容器搬运业务规则（哪些方块可被推拉、库存如何暂存、目标如何恢复、失败如何处理）。
   - 当前实现只识别标准 `ComponentInventoryBase`，槽位数固定上限 16，未来支持展示柜、附魔台、带电路交互方块或只改变可推动性时仍要改宿主。
   - 应优先把原版 `SubsystemPistonBlockBehavior.IsBlockMovable`、`SubsystemMovingBlocks` 事件、`Project.EntityAdded`、`SubsystemBlockEntities`、通用 `IInventory`、`SubsystemPickables.AddPickable` 等开放为通用 C# 接口。

2. **三个必须修复的正确性问题**
   - **物品可能进入另一个箱子**：允许 `move_id == 0` 的延迟加载容器参与匹配，并通过候选容器位移反推旧活塞长度，相邻同类容器或提前加载的容器可能被错误配对。
   - **移动途中保存可能丢失物品**：保存前尝试掉落剩余物品，但掉落失败时仍返回成功；未恢复物品仅存在于内存。
   - **最后一个 Mod 卸载后恢复可能不再执行**：当前依赖 `release_pending` 后的下一帧 `tick_module`，模块停止后宿主不再驱动，恢复没有机会重试。

3. **额外风险与通用性追问**
   - 活塞推动熔炉时需验证燃烧/非燃烧两个 ID（64/65）及子系统重新挂载问题；旧版本曾出现状态回退时子系统未初始化导致存档损坏。
   - 需验证相邻同类箱子同时移动、活塞中途受阻/被拆除、移动中保存重进三个场景。
   - 评审追问是否能复用 `MovingBlockSet` 保留原实体/移动参考系，避免箱子推动后的实体重建与初始化；该方向作为后续演进评估，不与本轮库存搬运修复混做。

### 1.1 可保留的现有实现

以下思路和实现可在整改后继续使用：

- 从 `ComponentBlockEntity` 延迟读取实际坐标，而不是从库存 `Load` 参数字典读取。
- 目标槽成功写入后才清除源槽位；掉落恢复时每个槽位 `AddPickable` 成功后才清除，保证每个槽位最多恢复一次。
- 双端 `SubsystemPickables.AddPickable` 绑定及失败日志。
- 从 `ActorControl` 提取通用掉落物绑定。
- 复用 `GameHooks.ProjectLifecycle` / `AllowSave` 处理保存与释放生命周期。
- 异常/失败路径显式报告，不静默吞掉。

### 1.2 现有消费方：BetterDispenser 的实现依赖

`suapi-mod-develop/BetterDispenser` 是 PR #15 `PistonBlocks` 特性的直接使用方，整改不能只改宿主而忽略该 Mod：

- `Mod/BetterDispenser.csproj` 当前启用 `<SuAPIFeature>ProjectileHit;PistonBlocks;GameEffects;GameControl</SuAPIFeature>`，引用 SDK 0.3.12。
- `Mod/BetterDispenserMod.cs` 在 `OnLoad` 调用 `PistonBlocks.RegisterContainer(BlockDispenser /* 216 */)`，在 `OnUnload` `Dispose()`；F1 播种/施肥和 FX 分别使用 `ProjectileHit` / `GameEffects`。
- `probes/PistonBlocksProbe/` 当前通过 `PistonBlocks.RegisterContainer(216)` 验证搬运；`docs/handover.md`、`docs/betterdispenser-suapi-migration-plan.md`、`docs/android-nativeaot-notes.md`、`tests/` 与 `logs/` 记录了基于 `PistonBlocks` 的实现、双端验证与 Android 常量。
- BetterDispenser 的业务语义是：**仅 contents 216（发射器）允许活塞推拉并携带其容器库存**，同时保留发射器方块值中的朝向/模式等 data；移动后的新 `ComponentDispenser` 必须在电力元件 `DispenserElectricElement` 首次模拟之前得到正确的槽位内容，避免额外发射/错误发射或物品丢失。
- 评审已明确“活塞搬运容器的具体规则、库存暂存、目标恢复及失败处理属于 Mod 业务代码”。因此 **不再保留宿主 `PistonBlocks` 特性**，由 BetterDispenser 使用整改后的通用宿主能力自行实现发射器搬运规则；无需为发射器另建第二个搬运 Mod。若未来其他 Mod 需要搬运箱子/展示柜等，由各自 Mod 实现自己的规则（或共享 Mod 侧库，而不是宿主专属特性）。

---

## 2. 整改目标架构

整改后拆分为两层，宿主保持通用，Mod 承担规则。

```text
SuAPI 宿主 / SDK（通用能力）
  ├─ IsBlockMovable 共享判断回调
  ├─ MovingBlockSetAdded / Removed（必要时 BlockChanged / Stopped）事件
  ├─ Project.EntityAdded、SubsystemBlockEntities、ComponentBlockEntity 访问
  ├─ IInventory 完整通用访问
  ├─ SubsystemPickables.AddPickable 通用 API
  └─ 保存/卸载生命周期契约

独立 Mod（BetterDispenser 等，业务规则）
  ├─ 注册哪些 contents 允许被推动（BetterDispenser：仅 216 发射器）
  ├─ MovingBlockSetAdded：按源格定位容器并暂存库存
  ├─ MovingBlockSetRemoved：按原版公式记录精确目标格
  ├─ Project.EntityAdded：按精确目标格恢复库存（发射器需在电力元件模拟前就绪）
  ├─ 保存否决/持久化策略
  ├─ 失败掉落与卸载清理
  └─ 熔炉等特殊方块策略（BetterDispenser 不涉及；其他 Mod 自行负责）
```

---

## 3. 宿主 / SDK 整改方案（通用能力）

建议新增通用特性（推荐名称 `MovingBlocks`，位号追加为 bit 20；若评审要求拆分库存访问，则在编码前确定额外位号，禁止重排既有位号）。新特性应提升 SDK 与双端宿主版本到成对的新版本（如 0.3.13），并按 D1/D3 更新 `features.tsv`、`contracts.tsv`、`members.tsv`、`events.tsv`、`Generate.ps1`、README、模板版本和宿主配对版本。

### 3.1 `IsBlockMovable` 共享判断回调

目标：允许任意 Mod 在“原版直接拒绝某些方块（例如 contents 45 箱子）”之前参与可推动性判断，而宿主不硬编码具体 Mod/内容编号。

建议契约要点：

- 输入：原始方块值、方向/面、伸出高度、原版可移动结果、`isEnd` 等原版参数副本。
- 返回：接受 / 拒绝 / 不干预（或等价决策值）；**需能表达“可移动且可继续推链（isEnd=false）”**。原 `PistonBlocks` 通过把 contents 改写为 `0xE3` 代理实现发射器（216）可移动并继续推链，通用回调必须原生支持同等语义，不能再由宿主硬编码 `0xE3` 或 contents 白名单。
- 多个 Mod 按注册顺序参与，未干预时保持原版结果；同一 contents 多 Mod 冲突规则需明确并可测试。
- 只影响注册了规则的方块；其他方块保持原版行为。
- 回调在游戏线程同步执行；参数为值副本，不持有游戏裸指针。
- Mod 在 `OnLoad` 注册、`OnUnload` 释放令牌；支持多 Mod 共享与最后一个卸载时撤钩。
- 需双端定位 `SubsystemPistonBlockBehavior.IsBlockMovable` 的 RVA/调用点与 ABI，保存原始字节并在卸载时恢复；记录到 `docs/android-nativeaot-notes.md`。

### 3.2 原版移动方块事件

开放原版 `SubsystemMovingBlocks` 事件给 Mod：

- 必需：`MovingBlockSetAdded`、`MovingBlockSetRemoved`。
- 按需：`MovingBlockSetBlockChanged`、`Stopped`、`CollidedWithTerrain`（若本期不需要可不做，避免扩大范围）。
- 事件负载建议包含：
  - 本次移动实例的稳定标识（宿主分配 token，或 `Id` / `Tag` 组合；必须能在 Added/Removed 之间稳定关联同一次移动）；
  - `Position`（副本）；
  - 每个方块 `Offset` 与 `Value` 的只读快照；
  - 如需调用 `IMovingBlockSet.SetBlock/Stop`，仅在当前回调内提供借用接口，禁止跨回调保存。
- 明确时序：
  - `Added`：移动组创建成功、源格清除之前触发；
  - `Removed`：停止活塞/移动组移除时触发，`Position` 应为最终位置，目标实体尚未创建；目标格按原版 StopPiston 计算方式：
    `Terrain.ToCell(MathUtils.Round(Position)) + Offset`（逐轴计算）。
- 多 Mod 订阅时按登记顺序同步派发，单个回调异常不影响其他 Mod 和原版流程。
- 宿主可用 GC 强句柄持有移动组对象，但事件负载不暴露可跨帧缓存的裸对象指针。

### 3.3 实体与方块实体通用访问

- 开放 `Project.EntityAdded`（建议同时评估 `EntityRemoved`）：
  - 事件携带实体句柄/受控包装器，回调期间有效；
  - 提供世界/项目归属校验与存活查询；
  - 需验证 `EntityAdded` 触发时实体的 `ComponentInventoryBase` 等组件是否已完成初始化；若组件可能延后加载，宿主或 Mod 需允许下一帧/组件就绪后重试，并保持强 GC 句柄直到处理或超时。
- 开放 `SubsystemBlockEntities.GetBlockEntity(x, y, z)` 及 `ComponentBlockEntity` 坐标访问。
- 提供安全封装的实体/组件查询，覆盖任意自定义方块实体/容器组件，不限定 `ComponentInventoryBase` 槽位数。

### 3.4 `IInventory` 完整通用访问

在现有 `Game.IInventory`（当前公开 `ActiveSlotIndex`）基础上补齐原版常用操作：

- `SlotsCount` / `VisibleSlotsCount`
- `GetSlotValue`、`GetSlotCount`
- `GetSlotCapacity`、`GetSlotProcessCapacity`
- `AddSlotItems`、`RemoveSlotItems`、`ProcessSlotItems`
- 评估提供 `DropAllItems` 的受控调用或由 Mod 自行逐槽掉落

实现要求：

- 复用现有 `GameControl` / `ItemProcessing` 已建立的共享 IInventory 虚派发（`bridge_observer.c` / 共享库存辅助），覆盖全部原版库存实现。
- C# 侧校验槽位范围、参数与空引用；C 侧再次校验并返回明确状态码，失败抛异常，不静默返回错误值。
- 双端一致；Android 不得为空桩。

### 3.5 通用 `SubsystemPickables.AddPickable`

- 将 `ActorControl` 已实现的双端 `SubsystemPickables.AddPickable` 调用提取为通用 C# API（命名可保持中性，如 `WorldPickables.Add` / `Pickables.Add`，具体以 SDK 设计评审为准）。
- 输入：方块值、数量、世界坐标、速度、可选矩阵等；返回/失败状态明确。
- 宿主负责游戏运行作用域与 PInvoke 转换，失败抛出异常或返回约定失败状态并报告原因。

### 3.6 生命周期与卸载契约

- **保存**：复用现有 `GameHooks.ProjectLifecycle` / `AllowSave`。首期允许 Mod 在存在未安置物品时否决保存（`StageSave` / `AllowSave`），并应在日志中说明否决原因；确认否决后原版提示、失败回执与后续重新保存流程正常。
- **卸载**：明确并保证 Mod `OnUnload` 的执行时机与游戏作用域；推荐约定 Mod 必须在 `OnUnload` 内同步完成待处理物品清理或显式交接，不再依赖卸载后的模块 tick。若宿主存在无法保证游戏作用域的卸载路径，则提供宿主级、带 owner 令牌的待处理清理服务，在项目释放前由宿主驱动执行，卸载模块的静态字段不得保留游戏对象。
- **跨卸载资源**：观察器、动作过滤器、钩子、GC 句柄均按现有引用计数/最后一个卸载恢复机制处理；卸载失败保留记录并报告，等待重试。

### 3.7 通用能力可行性评估

| 能力 | 可行性 | 说明 |
|---|---|---|
| `IsBlockMovable` 共享回调 | 中高 | 现有宿主已有函数钩子/动作过滤模式；主要成本是双端 ABI/RVA 逆向与兼容测试 |
| MovingBlockSet 事件 | 中高 | 原版事件已存在；需双端定位事件派发点，确定稳定 token 与时序 |
| `Project.EntityAdded` / 方块实体访问 | 中高 | 现有 Project 生命周期和 GC 句柄基础；需验证组件初始化顺序 |
| 完整 `IInventory` API | 高 | 已有共享库存虚派发；主要是补公开成员、校验、双端用例 |
| `AddPickable` 通用 API | 高 | 可从 `ActorControl` 提取已验证双端绑定 |
| 保存否决 | 高 | `AllowSave`/`ProjectLifecycle` 已存在，需回归测试 |
| 卸载同步清理 | 中 | 需确认宿主卸载顺序；必要时增加宿主清理服务 |
| 持久化待恢复数据（移动中不否决保存） | 中 | 需新增通用世界/Mod 存档接口，首期可不做 |
| 保留原实体/移动参考系 | 中偏低 | 需要实体摘除/迁移、组件暂停、存档与联机支持，放第二阶段 |

---

## 4. BetterDispenser 整改实现（Mod 侧）

BetterDispenser 是现有 `PistonBlocks` 的直接消费方，本次整改在 Mod 内完成发射器搬运业务实现，不新建独立的 `PistonCarry` Mod；宿主 PR 中不得出现 BetterDispenser、contents 216、种子表、3×3 公式或 `no_fx.flag` 等专属规则。

### 4.1 工程与配置变更

在 `suapi-mod-develop/BetterDispenser/` 内执行：

- `Mod/BetterDispenser.csproj`：
  - 移除 `<SuAPIFeature>` 中的 `PistonBlocks`；
  - 按新宿主配对版本启用通用移动方块能力（例如 `MovingBlocks`，最终名称以宿主 PR 为准），保留 `ProjectileHit`、`GameEffects`、`GameControl`；
  - 升级 `SuAPI.SDK` 到整改后的配对版本（例如 0.3.13），确保本机 NuGet 源和缓存为最新包。
- `Mod/BetterDispenserMod.cs`（或新增同工程内的 `DispenserPistonCarry.cs` 辅助类）：
  - 删除 `_piston = PistonBlocks.RegisterContainer(BlockDispenser)` 及相关 `PistonBlocks` 引用；
  - 在 `OnLoad` 通过通用可移动回调声明 contents 216 允许活塞推拉，并订阅移动方块/实体/项目生命周期事件；
  - 在 `OnUnload` 解除全部订阅、释放令牌并同步完成未安置物品清理；
  - F1 播种/施肥、FX、`no_fx.flag` 逻辑保持不变。
- `Mod/ModInfo.xml`：标识 `BetterDispenser`、版本/API 版本按规范检查（若行为/接口迁移后需要可提升 Mod 版本），保持 `IsMergeLib=false`、`ContentRoot=Content`。
- 旧 `PistonBlocks` 相关源码/API 引用在 Mod 工程中必须清零（必要时全局 `grep -R PistonBlocks` 确认只剩历史文档说明）。

### 4.2 发射器搬运规则与流程

1. **可移动性规则**
   - 通过通用 `IsBlockMovable` 回调，仅对 contents 216（`BlockDispenser`）声明可移动；
   - 需要返回“可移动且允许继续推链（isEnd=false）”语义，保持原发射器方块朝向/模式 data 在移动前后不变；
   - 不使用 `0xE3` 硬编码代理参数；其他 contents 与原版一致（箱子等仍不可推，除非其他 Mod 自行声明）。

2. **移动组创建（MovingBlockSetAdded）**
   - 在源格清除前，根据移动组位置/方块偏移与 `SubsystemBlockEntities` 定位源 `ComponentDispenser` / 容器；
   - 通过通用 `IInventory` 读取真实槽位数（不固定 16 槽）与槽位值/数量；
   - 暂存库存后清空源槽位，使原版 `DropAllItems` 不会把物品洒落；
   - 记录键：项目/世界 + 本次移动实例 token + 源格 + 实体/组件类型。
   - 若源格/组件信息不完整或未就绪：保留待确认或显式失败/拒绝搬运，不做旧活塞长度几何反推，不接受 `move_id == 0` 模糊匹配。

3. **移动组停止（MovingBlockSetRemoved）**
   - 按原版 StopPiston 公式逐轴计算精确目标格：
     `Terrain.ToCell(MathUtils.Round(Position)) + Offset`；
   - 将精确目标格绑定到同一移动实例 token，进入待落地恢复状态并计时超时。

4. **落地恢复（Project.EntityAdded）**
   - 仅匹配“当前项目/世界 + 同一移动实例 token + 目标格精确一致 + 发射器/容器类型匹配”；
   - 向新实体的 `ComponentDispenser` 容器槽位恢复库存，仅填写空槽；每成功写入一个槽位就清除对应暂存槽位；
   - 需重点验证时序：**新 `ComponentDispenser` 槽位必须在 `DispenserElectricElement` 首次 `Simulate` 之前恢复**（旧实现是在 `ComponentInventoryBase.Load` 返回后立即回填，早于电力元件创建/模拟）。若 `Project.EntityAdded` 触发时机晚于电力元件初始化或同帧模拟，需在宿主通用能力中补充组件就绪时机（如通用组件加载完成通知/延迟安全恢复点）或采用可验证的下一帧前恢复策略，并在验收中证明不会额外发射/错误发射或丢物品。

5. **失败恢复与超时**
   - 超时、移动中断、活塞被拆除/受阻、目标实体未出现、项目释放或保存处理时，剩余槽位通过通用 `AddPickable` 在源格位置掉入世界；
   - 每个槽位仅在该次 `AddPickable` 成功后才清除，失败保留并报告；每个槽位最多恢复一次，保证不丢失、不重复、不进入其他容器。

6. **保存处理（解决评审问题 2）**
   - 通过 `AllowSave` / `ProjectLifecycle.StageSave`：若仍有未安置的发射器物品，否决本次保存并输出明确原因；移动完成后保存正常通过；
   - `ProjectLifecycle.BeforeDispose` 前清理剩余记录；
   - 后续如需支持移动中正常保存，再实现通用 Mod 持久化/快照，区分“恢复中的移动”和“新移动”，确保每份物品只恢复一次。

7. **卸载处理（解决评审问题 3）**
   - `OnUnload` 在仍能进入游戏作用域时同步完成剩余槽位掉落/交接，不再依赖卸载后的自身 tick；
   - 游戏运行态不可用时显式报错，并确保保存否决/宿主生命周期机制能阻止静默丢失；
   - 卸载后不持有游戏对象、裸指针或回调。

8. **发射器特有回归关注点**
   - 记录并保持现有行为：F1 播种（种子投射物落耕地生成对应植物）、盐硝 3×3 施肥、`Face==4`/owner 过滤、`GameEffects` 音效/碎屑与 `no_fx.flag`；
   - 移动发射器的朝向/模式 data（例如 `data=11`）在移动后保留；
   - 通电/未通电两种状态下推动发射器：不重复发射、不因移动提前/延后错误发射；现有 Android C2 用例中“旧位置被邻接开关通电发射一次”的预期需在受控电路中重新确认并记录物品守恒；
   - 空容器/带物品容器、多方向推动、粘性回拉、推链、受阻、连续推拉多次、存档重进、多 Mod 共享与卸载恢复。

### 4.3 旧实现到新方案的映射

| 旧 `PistonBlocks` 机制 | 整改后由谁负责 | 说明 |
|---|---|---|
| 宿主 `PistonBlocks.RegisterContainer(216)` | BetterDispenser + 通用 `IsBlockMovable` | Mod 注册 contents 216 可移动及推链语义 |
| `IsBlockMovable` 改写 contents 为 `0xE3` | 宿主通用回调内部处理原版代理/决策 | 宿主不得硬编码 `0xE3` 以外的具体 contents；回调语义覆盖 isEnd |
| `MovePiston` 窗口标志 + 每帧 tick 配对 | 通用 `MovingBlockSetAdded/Removed` 事件 | 不再依赖窗口前后检查，覆盖 `StopPiston`/破坏/卸载 |
| `DropAllItems` 动作观察器快照清槽 | BetterDispenser 在 `MovingBlockSetAdded` 通过 `IInventory` 暂存清槽 | 使用真实槽位数，Mod 业务规则 |
| `ComponentInventoryBase.Load` + 坐标/几何位移配对 | `MovingBlockSetRemoved` 精确目标 + `Project.EntityAdded` | 去掉 `move_id == 0` 与旧活塞长度反推 |
| `DispenserElectricElement.Simulate` 前回填 | BetterDispenser 恢复流程 + 通用事件时机 | 必须验证恢复早于电力模拟或提供通用组件就绪点 |
| `tick_module` 超时回滚、`stop_module` 延迟释放 | Mod `OnUnload` 同步清理 + 通用生命周期 | 不再依赖停止后的模块 tick |
| `ProjectLifecycle` 保存掉落但忽略失败 | `AllowSave` 否决或持久化 | 未安置物品时禁止保存，或持久化后再允许 |

### 4.4 探针、测试与文档迁移

- `probes/PistonBlocksProbe/`：
  - 旧探针依赖 `PistonBlocks`，需替换为通用能力探针（例如 `probes/MovingBlocksProbe/` 或改造为 `DispenserPistonProbe`，仅使用新通用 API，不引用 `PistonBlocks`）；
  - 探针工程不并入主 Mod，不进入 `dist/`，旧探针构建产物清理或归档并更新 README。
- 测试记录：
  - `tests/android-runtime-verification.md`、`tests/windows-runtime-verification.md`、`tests/pr-fix-verification.md`、`tests/phase3-4-static-verification.md` 等中涉及 `PistonBlocks` 的条目需新增/改写为整改后的通用能力与 BetterDispenser 验收记录；
  - 历史结果可作为旧版本参考保留并标注“已废弃方案”，不得将旧 `PistonBlocks` 结果当作新方案验收通过依据。
- 文档：
  - 更新 `BetterDispenser/README.md`、`docs/handover.md`、`docs/betterdispenser-suapi-migration-plan.md`、`docs/android-nativeaot-notes.md`：
    - 移除“SuAPI 新增 `PistonBlocks` 特性”作为最终路线的表述；
    - 记录新通用能力 API、事件时序、Mod 侧搬运实现及旧方案废弃原因；
    - 将新通用宿主的 RVAs/字段偏移/前导字节记录到 SuAPI 仓库和 BetterDispenser 的 Android 笔记中（避免仅存在 Mod 文档而宿主无法复现）。
- 构建产物：
  - 清理旧 `[SuAPI]PistonBlocksProbe.scmod` 等非交付产物；
  - 最终 `dist/` 仅保留新版 `[SuAPI]BetterDispenser.scmod`，哈希与 `Mod/bin/Release` 一致。

### 4.5 与现有 #15 实现的关系

- 停止在当前 `PistonBlocks` 宿主机理上继续补丁式修改；
- 保留并迁移到 BetterDispenser/新通用实现：`ComponentBlockEntity` 坐标读取、逐槽恢复语义、`AddPickable` 双端调用、超时/失败日志、测试场景；
- 删除宿主内的容器业务队列、几何反推和 `move_id == 0` 匹配逻辑；删除 Mod 对 `PistonBlocks` API 的所有引用。

---

## 5. 第二阶段演进（可选，不在本期范围）

评审第二条意见提出的“利用 `MovingBlockSet` 保留原实体/移动参考系”方案，评估如下：

- **仅把箱子加入 MovingBlockSet 不能自动保留实体/组件**：原版 `MovingBlock` 只有 `Offset` 与 `Value`，箱子本来就会进入移动组渲染和碰撞，库存/方块实体仍会经历源实体移除、落地新实体创建。
- **移动期间暂停组件、保留原实体状态（库存、熔炉燃料/热量/冶炼进度）**：服务端可行，但需要宿主扩展实体摘除/登记、组件暂停、落地坐标迁移、存档与网络同步能力，复杂度中偏高。
- **移动期间组件继续运行**（熔炉持续燃烧、发射器发射、电路交互、光照/粒子/爆炸）：需要完整的移动参考系坐标与子系统适配，复杂度和风险很高，建议延后。
- **联机注意点**：原版客户端能显示移动中的已知方块及 `SetBlock` 变化，但移动方块射线结果是 `MovingBlocksRaycastResult`，移动中打开容器、火焰粒子跟随等需额外支持；联机行为必须真机验证。

结论：作为后续独立设计事项；本期先完成“通用能力 + 事件驱动 Mod”与正确性修复。

---

## 6. 实施顺序与里程碑

### 阶段 0：基线与评审确认
- [ ] 从 `upstream/master` 拉取最新（含 #13/#14/#16），确认 PR #15 不再基于旧共享分支演进。
- [ ] 与评审确认通用特性命名、位号、是否拆分库存访问 PR，以及保存首期采用“否决保存”方案。

### 阶段 1：宿主通用能力（SuAPI PR）
- [ ] 双端逆向确认 `IsBlockMovable`、`SubsystemMovingBlocks`、`Project.EntityAdded`、`SubsystemBlockEntities`、`ComponentBlockEntity`、`IInventory`、`AddPickable` 地址/偏移/前导字节/ABI，记录到 `docs/android-nativeaot-notes.md`。
- [ ] 实现 SDK C# API、宿主 C 适配器与多 Mod 引用计数。
- [ ] 更新 `features.tsv`（追加位号）、`contracts.tsv`、`members.tsv`、`events.tsv`、`Generate.ps1`、README、模板与配对版本。
- [ ] 编写最小探针（正向、非法参数、多 Mod 共享、卸载恢复、存档重进、联机相关）。
- [ ] 双端构建 + Windows/Android 真机验证；通过 `BuildModSdk.ps1` / `BuildWindows.ps1` / `BuildAndroid.ps1`。

### 阶段 2：BetterDispenser 迁移（Mod 侧）
- [ ] 更新 `suapi-mod-develop/BetterDispenser/Mod/BetterDispenser.csproj`：移除 `PistonBlocks`，启用新通用移动方块能力，升级到配对 SDK 版本。
- [ ] 重构 `BetterDispenserMod.cs`（或拆分 `DispenserPistonCarry.cs`）：移除 `PistonBlocks.RegisterContainer(216)`；用通用 `IsBlockMovable` 声明 contents 216 可移动且可继续推链；实现事件驱动搬运、精确落点配对、逐槽恢复、保存否决、卸载同步清理、失败掉落。
- [ ] 验证发射器数据/朝向保留、电力元件模拟前库存就绪、通电/断电状态不重复或错误发射；F1 播种/施肥与 FX/`no_fx.flag` 无回归。
- [ ] 迁移探针：替换 `probes/PistonBlocksProbe/` 为基于新通用 API 的探针（不进入 `dist/`）。
- [ ] 更新 BetterDispenser 的 `README.md`、`docs/`、`tests/`，清理旧探针/旧产物引用，记录旧 `PistonBlocks` 方案淘汰说明。
- [ ] `dotnet build -t:PackMod`（在 `BetterDispenser/Mod/`）生成双端 `.scmod` 到 `dist/`，核对哈希与 `bin/Release` 一致。

### 阶段 3：验收测试（双端）
- [ ] 相邻同类容器同时被推/拉、同一次移动多个容器、不同时加载。
- [ ] 活塞中途受阻、活塞被拆除、移动组停止、区块卸载。
- [ ] 移动中保存、退出重进、恢复中不重复/不丢失。
- [ ] 普通挖掉箱子仍原版掉落；未注册 contents 行为与原版一致。
- [ ] 熔炉（普通、燃烧中）推动与保存重进不崩溃、不损坏存档。
- [ ] Mod 卸载（有待恢复物品时）不丢物品、不残留钩子/观察器。
- [ ] 多 Mod 同时注册不同/相同 contents 的行为与卸载恢复。
- [ ] 联机客户端看到移动、落地后容器内容一致；记录未验证项。
- [ ] 验收记录写入 `tests/`，截图/日志放 `logs/`，清理临时世界、探针、调试日志。

### 阶段 4：交付检查
- [ ] 核对宿主 diff 无任何具体 Mod 名称、contents 规则、专属分支或硬编码配方（D0）。
- [ ] 全部日志/诊断代码清理，CRLF 统一，无临时方案/空桩/静默兜底。
- [ ] 清理构建临时目录与旧输出；重新构建后清理 `~/.nuget/packages/suapi.sdk/<版本>` 并确认 `SuAPI` 源指向最新输出（B6）。
- [ ] 未经用户明确指令不执行 `git commit` / `git push` / 创建或关闭 PR。

---

## 7. 修复完成后的 PR 提交方式

### 7.1 PR 拆分与分支

PR #15 不再继续追加提交；整改完成后建议新建 PR（旧 PR #15 引用新 PR 后关闭）。理由：
- 旧的 `PistonBlocks` 宿主特性和新架构差异大，保留历史不利于评审；
- 新基线 `upstream/master` 已包含 #13/#14/#16 及后续提交，新分支需从最新主干创建，避免旧分支依赖/冲突。

建议仓库与分支：

| 交付物 | 仓库 / 目录 | 建议分支 |
|---|---|---|
| SuAPI 通用能力 + SDK/文档 | `repos/SurvivalcraftSuAPI`（推到 `origin` 即 `xiaotou.space/SurvivalcraftSuAPI`） | `feature/sdk-0.3.13-moving-blocks` |
| BetterDispenser 迁移（Mod 侧） | `suapi-mod-develop/BetterDispenser/`（工作区 Mod 目录；若 Mod 有独立仓库则按该仓库流程） | 按 Mod 仓库约定，例如 `feature/betterdispenser-moving-blocks` |

若评审要求拆分库存能力，可再加一个基础 PR：
- 先合并库存/实体通用访问 PR（`feature/sdk-0.3.13-world-entities`），再合并移动方块 PR；后续 PR 在说明中注明依赖顺序。

### 7.2 宿主仓库准备命令

```bash
cd D:/workspace/SuApiDev/repos/SurvivalcraftSuAPI

git fetch upstream --prune
git fetch origin --prune

# 从最新 upstream/master 创建（确认已包含 #13/#14/#16 及后续提交）
git checkout -b feature/sdk-0.3.13-moving-blocks upstream/master

# 开发、构建、验证后（仅在用户明确指令后提交）
git add -A
git commit -m "新增 MovingBlocks 通用移动方块、实体与库存访问能力"

# 推送到 fork（origin = xiaotou.space/SurvivalcraftSuAPI）
git push -u origin feature/sdk-0.3.13-moving-blocks
```

注意：
- 不要推送或修改 `upstream` 仓库的引用；
- 不在旧分支 `feature/sdk-0.3.12-piston-blocks` 上继续开发；
- 提交前按 AGENTS 检查日志、临时文件、构建产物和 CRLF。

### 7.3 Mod 工程构建与打包命令

```powershell
# 清理本机 SDK 缓存，确保使用与宿主配对的新 SDK
Remove-Item -Recurse -Force "$HOME\.nuget\packages\suapi.sdk\<新版本>" -ErrorAction SilentlyContinue

# 在 BetterDispenser\Mod 工程目录执行
dotnet build -t:PackMod
# 产物：bin\Release\[SuAPI]BetterDispenser.scmod -> 复制到 BetterDispenser\dist\ 并核对 SHA256
```

按要求把迁移后的探针放在 `BetterDispenser/probes/`，测试证据放在 `BetterDispenser/tests/`、`logs/`；旧 `PistonBlocksProbe` 与调试产物不进入 `dist/`。

### 7.4 CNB 创建 PR

目标仓库：`https://cnb.cool/suceru/SuAPI/SurvivalcraftSuAPI`
- `base`：`master`
- `head_repo`：`xiaotou.space/SurvivalcraftSuAPI`
- `head`：新特性分支

#### 方式 A：浏览器已登录（当前可用）

1. 打开跨仓对比页：
   `https://cnb.cool/suceru/SuAPI/SurvivalcraftSuAPI/-/compare/master...xiaotou.space:SurvivalcraftSuAPI:feature%2Fsdk-0.3.13-moving-blocks`
2. 确认目标仓库为 `suceru/SuAPI/SurvivalcraftSuAPI`、目标分支 `master`、源仓库 `xiaotou.space/SurvivalcraftSuAPI`、源分支正确。
3. 点击“创建合并请求”，填写标题和完整描述（不要只保留默认 commit 信息；若用脚本填充需触发输入事件并确认页面显示完整正文）。
4. 提交后核对 PR 页面标题、正文、分支方向和文件数。

建议标题与正文结构：

- 标题：`新增 MovingBlocks 通用移动方块、实体与库存访问能力`
- 正文：
  - 背景：PR #15 评审要求将通用能力留在宿主、业务规则交给 Mod；
  - 改动：`IsBlockMovable` 回调、`MovingBlockSet` 事件、`Project.EntityAdded`、`SubsystemBlockEntities`、`IInventory`、`AddPickable`、SDK 版本/目录/README；
  - 契约与生命周期说明；
  - 验证：双端构建、探针结果、真机测试记录（含未验证项）；
  - 关联：替代/解决 PR #15，说明后续 Mod PR 依赖本 PR。

#### 方式 B：CNB API

仅当本机凭据包含 `repo-pr:rw` 权限时使用；当前 git credential 中的 token 只有推送权限，曾返回 HTTP 403 / `Missing required scopes: repo-pr:rw`。更新凭据后可用：

```bash
TOKEN=$(printf 'protocol=https\nhost=cnb.cool\npath=xiaotou.space/SurvivalcraftSuAPI.git\n\n' \
  | git credential fill 2>/dev/null | sed -n 's/^password=//p')
```

`POST https://api.cnb.cool/suceru/SuAPI/SurvivalcraftSuAPI/-/pulls`
- Header：`Authorization: Bearer $TOKEN`、`Content-Type: application/json`
- Body 字段：
  - `title`
  - `body`
  - `head`: 特性分支名
  - `head_repo`: `xiaotou.space/SurvivalcraftSuAPI`
  - `base`: `master`

注意：不要把 token 打印或写入文件；若仍返回 `repo-pr:rw` 权限错误，改用方式 A 或请用户更新凭据。

### 7.5 旧 PR #15 处理

在新 PR 创建并确认链接后：
1. 在新 PR 描述中注明“替代 PR #15，整改自评审意见”；
2. 在 PR #15 评论说明新 PR 链接、整改范围与关闭原因；
3. 关闭 PR #15（不合并旧提交）；
4. 后续所有评审修改提交到新 PR 分支，不在 #15 继续追加。

若用户明确要求沿用 #15 分支而不新建 PR：需从最新 `upstream/master` 重建分支并强制推送（或 `git push --force-with-lease`），并在 PR 中说明历史重写；默认推荐新建 PR。

---

## 8. 验收清单（对应评审意见）

- [ ] **问题 1 已解决**：目标配对仅使用移动实例 + 精确落点（`Terrain.ToCell(Round(Position)) + Offset`），无 `move_id == 0` 模糊匹配、无旧活塞长度反推；相邻同类箱子测试通过。
- [ ] **问题 2 已解决**：移动中保存不丢物品；采用 `AllowSave`/StageSave 否决或持久化方案，并有保存/重进测试记录。
- [ ] **问题 3 已解决**：Mod 卸载时同步恢复/交接，不再依赖卸载后的自身 tick；有多 Mod 卸载测试记录。
- [ ] **通用性**：宿主 diff 不含具体 Mod/contents/配方/业务规则；新容器类型可通过 Mod 规则接入而无需改宿主（提供探针或说明）。
- [ ] **原版流程**：利用 `IsBlockMovable` 与原版移动方块/实体事件；普通挖掘箱子仍按原版掉落；未注册方块行为不变。
- [ ] **BetterDispenser 迁移完成**：`Mod/` 中不再引用 `PistonBlocks` API/特性；csproj 移除 `PistonBlocks`；改用新通用能力实现 contents 216 可移动与库存携带；F1/FX 无回归；探针/文档/测试记录已同步。
- [ ] **发射器时序**：移动后的 `ComponentDispenser` 在 `DispenserElectricElement` 首次模拟前恢复库存；通电/未通电运行测试无额外发射、无物品丢失/重复；朝向/模式 data 保留。
- [ ] **旧产物清理**：旧 `PistonBlocksProbe`/旧 `dist` 非交付文件/旧调试日志清理或标注历史；`dist` 仅保留最终 `[SuAPI]BetterDispenser.scmod`。
- [ ] **熔炉验证**：普通/燃烧熔炉活塞推动与保存重进测试通过；BetterDispenser 规则不涉及熔炉，其他方块保持原版。
- [ ] **双端**：Windows + Android 构建通过，真机正向/反向/卸载/保存恢复用例通过；Android 无空桩。
- [ ] **证据与清理**：`tests/`/`logs/` 有验收记录，临时探针/日志/构建目录已清理，文档与版本一致。

---

## 9. 风险与待确认事项

1. `IsBlockMovable` 及移动方块事件在 Windows/Android 的 RVA、字段偏移、调用约定需重新逆向并双端验证；不得凭记忆硬编码。
2. `Project.EntityAdded` 时目标容器组件是否已初始化需实测；若顺序不稳定，需宿主事件时机或 Mod 延迟重试策略。
3. 保存否决对玩家体验和原版 UI/回执的影响需 Windows/Android 实测；若不可接受，再推动持久化接口。
4. 宿主卸载时机与项目释放顺序需确认，决定采用“同步清理”还是宿主清理服务。
5. 联机容器移动的同步、交互限制（移动方块射线）与客户端显示需真机验证，未验证项需在 PR/测试记录中明确标注。
6. 新特性版本/位号分配需与维护者确认，避免与并行分支冲突。
7. BetterDispenser 新事件路径的 `Project.EntityAdded` 若晚于 `DispenserElectricElement` 创建/模拟，会出现发射器时序问题；需在宿主通用能力中明确组件就绪契约或补充通用钩子，并用通电/断电双端用例验证。
8. BetterDispenser 现有探针、文档和验收记录大量引用已废弃的 `PistonBlocks`；必须同步迁移，避免新 SDK 下探针无法编译或验收证据错配。
