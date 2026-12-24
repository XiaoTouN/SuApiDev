# BetterDispenser 移植至 SuAPI：分析、职责划分与开发计划

> **2026-12-24 说明（历史方案）**：本文档记录的 `PistonBlocks` 宿主特性方案已按 PR #15 评审意见废弃，不再是最新架构。当前最终架构为宿主通用特性 **`MovingBlocks`（bit 20，SDK/宿主 0.3.13）** + BetterDispenser 侧 `DispenserPistonCarry` 业务规则；通用能力、事件时序、RVA/字段记录与验收见 `docs\handover.md`、`docs\android-nativeaot-notes.md` §8 与 `tests\pr15-rework-verification.md`。下文保留为历史分析与实现记录。

> 文档版本：修订 4（2026-12-22）
> 交接文档：`docs\handover.md`（环境、现状、剩余任务清单与接手第一步）
> 开发目录约定：本 Mod 专属内容统一放在 `suapi-mod-develop/BetterDispenser/`（工程在 `Mod/`，探针在 `probes/`，文档在 `docs/`，详见 §4.2）；SuAPI 仓库改动只在 `repos/SurvivalcraftSuAPI`
> 当前进度：Phase 0 已完成（工具链、构建输入、双端宿主与 SDK 基线构建均就绪），下一步从 Phase 1 开始
> 已确认范围：**首版包含 FX（音效/碎屑/联机特效）；Windows 与 Android 同时发布；基于自有 fork（cnb.cool/xiaotou.space/SurvivalcraftSuAPI）自建宿主与 SDK 发布，不依赖上游合并**
> 来源 Mod：`D:\workspace\sc2mod\mods\betterdispenser`（Windows 商店版 2.5.45.0，sc2mod 原生 Hook 插件）
> 目标：SuAPI 2.5 双端 Mod（`.scmod`），同时支持 Windows x64 2.5.45.0 与 Android ARM64 2.5.10.3
> 基线：`repos/SurvivalcraftSuAPI`（HEAD `a19d17b`，SDK 0.3.8，仓库为 `cnb.cool/xiaotou.space/SurvivalcraftSuAPI` fork）；官方示例 `repos/SuAPIMod`
> 路线：路线 C —— 在 SuAPI 仓库内新增少量通用特性，在 `suapi-mod-develop/BetterDispenser/Mod/` 内实现 Mod 业务规则

---

## 0. 结论摘要

| 项 | 结论 |
|---|---|
| SuAPI 内新增内容 | 当前：**`ProjectileHit`**（bit 14）、**`GameEffects`**（bit 16）、**`MovingBlocks`**（bit 20，通用活塞可移动性/移动组/实体/库存借用/AddPickable）；旧 `PistonBlocks`（bit 15）已废弃删除。均为独立特性目录，不改 `native_game_adapter.h` 核心 ABI |
| Mod 内实现内容 | betterdispenser 的全部规则：方块内容索引、种子→植物表、3×3 氮值公式、命中面/owner 过滤、消费投射物策略、注册发射器内容 216、日志/配置、验收 |
| 首版范围 | 三特性全部纳入首版：F1 播种/施肥（含 FX 音效、碎屑与联机特效广播）、F2 活塞推拉发射器并保留物品；Android 与 Windows 同版发布，双向完整实现（禁止空桩） |
| 发布形态 | 自有 fork 发布：SDK 0.3.9 nupkg + 自建 Windows/Android 宿主 + `[SuAPI]BetterDispenser.scmod`，宿主与 Mod 成对分发；不依赖上游合并 |
| 工作量 | 约 **25–46 人日**（SuAPI 侧 21–38，Mod 侧 4.2–8）；约 5–9 周（单人） |
| 最大不确定项 | Android 2.5.10.3 的函数 RVA / EEType 定位（旧 Mod 只做过 Windows 2.5.45.0 逆向）；宿主构建输入缺失（`repos/SurvivalcraftSuAPI/assets/` 仅有图标字体） |

---

## 1. 旧 Mod 功能与实现分析（betterdispenser）

源码：`src/dllmain.cpp`（631 行 C++）；设计/证据：`docs/development-plan-dispenserfarm.md`、`logs/*.out`；运行日志样例：`D:\workspace\sc2mod\runtime\logs\betterdispenser.log`。

### 1.1 功能清单与行为规则

#### F1-a 发射器播种（Shoot 模式，种子 → 耕地顶面）

| 规则 | 值/行为 |
|---|---|
| 触发对象 | 发射器以 Shoot 模式发出的**投射物**（`OwnerEntity == null`），方块内容 173（种子） |
| 命中条件 | 命中的方块行为为 `SubsystemSoilBlockBehavior`（耕地 contents **168**），且 `CellFace.Face == 4`（顶面） |
| 目标格 | `(X, Y+1, Z)` 必须为空（contents == 0），`Y+1 <= 255` |
| 种子类型 | `seedType = value >> 14`，精确 0..7（>7 不处理） |
| 种植结果 | `ChangeCell(X, Y+1, Z, plantValue)`，`plantValue` 表见 §1.1.1 |
| 投射物 | 成功时置 `Projectile.ToRemove = 1`（当帧后续照常，下一帧移除，不产生掉落物） |
| 不触发 | 侧面/底面命中、非耕地命中、目标格被占用、玩家/生物投掷（有 owner）、Dispense 掉落模式（产生 Pickable） |

#### F1-b 发射器施肥（Shoot 模式，硝石 → 耕地顶面）

| 规则 | 值/行为 |
|---|---|
| 触发对象 | 发射器投射物，方块内容 102（硝石） |
| 命中条件 | 命中耕地 contents 168，Face == 4 |
| 施肥范围 | 以命中格为中心、同层 3×3：`X-1..X+1 × Z-1..Z+1`，仅处理 contents == 168 的格子 |
| 氮值公式 | `nv = (v & 0x3FFF) | ((((v >> 14) & ~6) | 6) << 14)`（data 位 1..2 = 3）；`(nv & 0xFFFFC3FF) == (v & 0xFFFFC3FF)` 时不调用 `ChangeCell`（忽略光照位） |
| 成功判定 | 3×3 内至少一个耕地（`soilCells > 0`），即使 `changed == 0` 也算成功并消费投射物 |
| 投射物 | 成功时置 `ToRemove = 1` |
| 特效（首版包含，经 `GameEffects`） | 命中格播放 `Audio/Impacts/Dirt`（音量 0.5、minDistance 3.0、autoDelay=1、tag=3，位置 `(X,Y,Z)`）；硝石碎屑粒子（方块值=投射物值、scale 1.25、位置 `(X+0.5,Y+1.5,Z+0.5)`）；联机时经原版网络特效管线广播给未装 Mod 的客户端 |

#### F1.1.1 种子→植物值表（2.5.45.0 实证，`dllmain.cpp:166-175`）

| seedType (`value >> 14`) | 种子 | plantValue |
|---|---|---|
| 0 | 高草 TallGrass | `19 | (8 << 14)` = `0x20013` |
| 1 | 红花 RedFlower | `20 | (1 << 14)` = `0x4014` |
| 2 | 紫花 PurpleFlower | `24 | (1 << 14)` = `0x4018` |
| 3 | 白花 WhiteFlower | `25 | (1 << 14)` = `0x4019` |
| 4 | 野麦 WildRye | `174` = `0xAE` |
| 5 | 麦 Rye | `174` = `0xAE` |
| 6 | 棉花 Cotton | `204` = `0xCC` |
| 7 | 南瓜 Pumpkin | `131 | (7 << 14)` = `0x1C083` |

#### F2 活塞推拉发射器且物品随行

| 规则 | 值/行为 |
|---|---|
| 范围 | 仅方块 contents **216**（发射器）；箱子、熔炉等其它方块保持原版不可被活塞移动 |
| 可移动判定 | 原版 `SubsystemPistonBlockBehavior.IsBlockMovable` 对 216 硬编码返回 0；旧实现把参数 contents 改写为 `0xE3`（原版对 `0xE3` 返回 1、isEnd=false，可继续推链） |
| 物品随行 | 移动开始（`MovePiston` 窗口内）旧发射器 `ComponentInventoryBase.DropAllItems` 被拦截：槽位快照进 FIFO、槽清零使原版不掉落；新位置 `ComponentInventoryBase.Load` 时捕获新组件；按 FIFO 回填槽位（`List<Slot>`：`comp+0x18` → arr `+0x10 + i*8`；`Slot.Value@+8`、`Slot.Count@+0xC`；上限 16 槽） |
| 每帧泵 | 原实现挂在 `SubsystemProjectiles.Update` 入口：tick 计数、超时清理（1200 tick）、安全清活塞窗口标志、回填待恢复项 |
| 电力时序修复 | 在 `DispenserElectricElement.Simulate` 入口先执行回填：推到通电且可连接开关旁 → 稳定发射一次；无电位置 → 不发射（之后开电正常发射） |
| 窗口边界 | `MovePiston` 入口置 `pistonMoveActive`，其末尾 `PlaySound("Audio/Piston")` 调用时清除 |
| 防丢保护 | 只有当拦截掉落 + Load 捕获 + 泵三个 Hook 全部安装成功才启用携物，否则放行原版掉落 |
| 已知边界 | 多活塞并发按 FIFO 配对；移动瞬间手动放置新发射器可能错配（极端情况） |

#### F1-c 运行期开关与日志（旧 Mod）

- `data/<mod>/no_fx.flag`：存在时关闭音效/粒子，保留核心种植/施肥。
- 日志：入口初始化 `entry: ... rc=0`、成功事件、跳过原因限流（前 6 次 + 每 100 次）、活塞配对/恢复日志；总预算 400 行。

### 1.2 原实现依赖的 9 个 Hook（全部 Windows 2.5.45.0 RVA）

| # | 功能 | 目标函数 | RVA | 作用/备注 |
|---|---|---|---|---|
| 1 | F1 | `SubsystemBlockBehavior.OnHitByProjectile` 基实现（空 `ret`） | `0x2BA040` | 核心触发；校验字节 `C3 90×15`；土壤行为未重写所以走基实现 |
| 2 | F1 FX | `SubsystemProjectiles.FireProjectile` | `0x38CC20` | 仅缓存 `SubsystemProjectiles*` 供特效取子系统 |
| 3 | F2 | `SubsystemPistonBlockBehavior.IsBlockMovable` | `0x2E4280` | 参数改写（contents→`0xE3`） |
| 4 | F2 | `SubsystemPistonBlockBehavior.MovePiston` | `0x2E2720` | 置活塞移动窗口标志 |
| 5 | F2 | `SubsystemAudio.PlaySound` | `0x2B7780` | 以参数 `image+0x2CC40D0`（`"Audio/Piston"`）清除窗口 |
| 6 | F2 | `ComponentInventoryBase.DropAllItems` | `0x17D2A0` | 拦截掉落、快照并清空槽位 |
| 7 | F2 | `ComponentInventoryBase.Load` | `0x17C980` | 捕获新组件 |
| 8 | F2 | `SubsystemProjectiles.Update` | `0x38DF20` | 每帧泵 / 超时清理 / 回填 |
| 9 | F2 | `DispenserElectricElement.Simulate` | `0x302B60` | 电路求值前回填 |

直接调用的其它地址/结构（全部 2.5.45.0）：`SubsystemTerrain.ChangeCell 0x3AB820`；`PlayRandomSound 0x2B7BE0`；`AddParticleSystem 0x37BE60`；`Block.vtable+0x108`；`Blocks holder 0x2DA2298`；字符串 `Audio/Impacts/Dirt 0x2CC3E88`、`Audio/Piston 0x2CC40D0`；联机特效广播 `0x239960 / 0x3625A0`；EEType：`Projectile 0x271D0E8`、`SubsystemSoilBlockBehavior 0x2714720`、`ComponentDispenser 0x26E5180`；对象字段：`Projectile.Value@+0x10 / ToRemove@+0x18 / OwnerEntity@+0x38`、`SubsystemBlockBehavior.SubsystemTerrain@+0x18`、`SubsystemTerrain.Terrain@+0x78`、`SubsystemProjectiles` 子系统字段 `+0x18/+0x28/+0x30/+0x48`。
读地形在旧实现里是自写 `ReadCell`（`terrain+8` 存储、`+8` 桶数组、chunk `+0x54/+0x58/+0x20`）。

### 1.3 验收矩阵（移植后必须复测）

- **播种正例**：8 种种子逐一射向耕地顶面 → 对应幼苗/小植物；投射物消失、无掉落物；映射与 §1.1.1 一致。
- **播种·氮/湿润**：氮=3/湿润耕地上正常种植，耕地 data 不被改动。
- **播种·目标占用**：正上方有作物/花草/方块 → 不种植、种子按原版弹开/落地。
- **播种/施肥·非顶面/非耕地**：不触发；原版行为不变。
- **施肥正例**：3×3 混合耕地与非耕地 → 耕地全部氮=3（贴图变化），非耕地不变；投射物消失。
- **施肥·重复**：已氮=3 区域再次命中 → 不报错、无重复变化、投射物仍被消耗。
- **来源过滤**：玩家/生物投掷、Dispense 模式不触发。
- **回归**：其它投射物命中耕地/其它方块、普通发射器 Dispense、玩家正常种植/施肥；与原版一致。
- **活塞**：推空/有物品发射器、粘性回拉、方向/模式保持、推链、受阻不掉物、箱子等仍不可推、连续推拉 20+ 次物品守恒、推到通电开关旁稳定发射一次、存档重进物品保留。
- **稳定/存档/联机/完整性**：连发 100+ 次无崩溃；保存重进作物继续生长、氮值保留；房主进程生效、原版客户端可见地形同步；帧率无明显下降。

---

## 2. SuAPI 现状与能力核对（SDK 0.3.8）

### 2.1 可复用的现有能力

| 能力 | 位置 | 说明 |
|---|---|---|
| **特性框架** | `source/sdk/catalog/features.tsv`（bit 0–13 已用，新特性取 bit 14+）；`source/sdk/features/<Name>/*.cs`（Mod 侧 C#，`SuAPI.SDK.targets` 按 `SuAPIFeature` 条件编译，`BuildModSdk.ps1` 自动扫描 `UnmanagedCallersOnly(EntryPoint="SuAPI_...")` 生成必需导出）；`features/<Name>/native/*.c`（宿主侧 C，`source/sdk/features/HostSources.ps1` 按平台自动收集进 `BuildWindows.ps1`/`BuildAndroid.ps1`） | **新增特性不需要改 `native_game_adapter.h` 核心 ABI**；宿主 C 以 `start_module/stop_module/tick_module/feature_state/find_export` 与 Mod 交互 |
| 多 Mod 共享驱动 | `host.c:65` 仅对非 `start_module` 驱动设独占 owner；`world_adapter.c:306-311` 每帧调用 `tick_module` | 新特性可做成共享（多 Mod 同时启用） |
| 回调形态参考 | `features/VitalStats/native/*`（运行时改写游戏指令，win 200 行 / android 143 行）；`features/Routing/native/*`（`SuAPI_RoutingDispatchV2` 导出 + `call` 函数指针回宿主）；`features/GameControl/native/bridge_adapter.c`（共享驱动 + `simulate_module/interact_module`） | 新特性照模式实现即可 |
| 地形读写（双端） | `source/sdk/world/native/world_access.c`：Windows `GET_CELL 0x3ad3a0 / CHANGE_CELL 0x3ab820 / TERRAIN_SUBSYSTEM_TYPE 0x271d7d0`；Android `GET_CELL 0x3354300 / CHANGE_CELL 0x3352820 / TERRAIN_SUBSYSTEM_TYPE 0x4204a68`；`find_world`/`is_authority`/`query_terrain` | **双端 RVA 已维护**；Windows `CHANGE_CELL 0x3ab820` 与旧 Mod 完全一致 |
| 方块值工具 | `Game.Terrain.MakeBlockValue / ExtractContents / ExtractData` 等（Mod 侧 C#） | 移植规则时直接可用 |
| 运行时打补丁先例 | `VitalStats` 用 `VirtualProtect`/`mprotect` + 指令校验；`source/sdk/actions/*` 的 action 站点（Windows 由 `windows/patch_game.py:991` 恒量写入） | 宿主特性可在宿主侧安全装/卸自身 hook |
| 已有 action 站点 | `sdk/actions/link_actions.py` 与 `events.h`：事件 11 `DROP_ALL` 站点 = `0x17D2A0`（就是 `DropAllItems` 入口）；33/34 活塞站点在 `MovePiston` 内；31/22 投射物伤害/移除 | `DropAllItems` 入口已被宿主占用，新特性不能再在该地址装自己的入口 hook，需复用宿主 action 派发 |
| 官方示例模式 | `repos/SuAPIMod/ServerGM`（自定义适配器、`SuAPI_GameActionV1`、`GameScope`、双端 RVA 表、`feature_state` 用法）；`TemperatureImmunity`/`RainWithoutDawn`（特性/世界更新写法）；`Demo`/`Template`（最小 Mod） | 参考工程 |

### 2.2 缺口（SDK 0.3.8 没有、必须新增）

| 缺口 | 影响功能 | 说明 |
|---|---|---|
| 投射物命中方块事件 | F1 | `events.tsv`/`GameHooks` 无此类事件；`SubsystemProjectiles` 宿主包装无任何成员；`Game.Projectile` 在 `members.tsv` 中 0 条 |
| 投射物消费（`ToRemove`）与投射物过滤 | F1 | 无 `Projectile` 公开类型/字段 |
| 命中回调内的地形读写 | F1（同步判定需要） | `WorldTerrain` 仅在 `World.Updated` 或 `SubsystemTerrain` 更新扩展内可用；命中瞬间需读格来决定是否消费投射物 |
| 游戏音效 / 碎屑粒子 / 联机特效广播 | F1-c（首版包含） | `Audio` 特性仅为麦克风采集/PCM 播放 |
| 方块可被活塞移动的覆盖机制 | F2 | 无任何活塞/方块行为 API；action 33/34 只是拒绝门控 |
| 方块实体容器（库存组件）访问与迁移 | F2 | `ComponentDispenser`/`ComponentInventoryBase` 无 ready API；`GameControl.GetInventory` 仅玩家背包 |
| 电路元件求值前回调 | F2 | `Circuit` 特性仅针对 142 号按钮方块 |

### 2.3 旧 Mod 与 SuAPI 构建的兼容事实

- SuAPI Windows 宿主基于商店 2.5.45.0 原版 exe 生成**打过补丁的副本**（`windows/patch_game.py`：追加 `.suapi/.suimp` 段 + 就地改写站点）。旧 Mod 的 2.5.45.0 RVA 在补丁 exe 中除被改写站点外保持一致。
- 已被 SuAPI 改写的旧 Mod 相关地址：`DropAllItems 0x17D2A0`（action 站点 11）、`SubsystemProjectiles.Update` 内 `0x38EC21 / 0x38FF23 / 0x39023E`（旧 Mod 的泵 Hook 在入口 `0x38DF20`，未冲突）。
- 本机环境（2026-12-22 已就绪，详见 `tools/README.md`）：PowerShell 7.7.1、.NET SDK 10.0.405、Python 3.13.9、JDK 21、NDK r27d、Android SDK（API 37 / build-tools 36.0.0 / platform-tools）、MinGW-w64 GCC、MSVC + Windows SDK、Ghidra 12.2；原版 Windows 2.5.45.0 exe 与 Android 2.5.10.3 APK 哈希校验一致；`assets/android-prepared`（`libSurvivalcraft.so` + `suapi-resources.json`）与本地签名 `assets/keys/communitylab.*` 已生成并接入 `assets/` junction；SDK / Windows 宿主 / Android 宿主基线构建均已通过（产物在 `repos/SurvivalcraftSuAPI/build/release/{SDK,Windows,Android}`）。仅 Android 真机尚未连接（`adb` 已安装）。

---

## 3. 职责划分原则

1. **机制进宿主，规则进 Mod**：宿主只提供与具体物种/方块无关的通用回调与操作；betterdispenser 的数字常量、判定规则、过滤条件、开关一律留在 Mod。
2. **宿主只做必要的、通用性高的能力**：
   - 每个新增 API 都要能回答「除 betterdispenser 外还有谁会用到」；
   - 新特性参数化且支持多 Mod 共享（`start_module` + `feature_state`），不绑定 `BetterDispenser`；
   - 优先复用现有特性框架与 `world_access.c` 双端常量，不改核心 ABI（`native_game_adapter.h`、`suapi_game_services` 不变）。
3. **不在宿主暴露危险低层钩子**：不把「任意裁剪/改写原版函数」的原始内存接口开放给 Mod；复杂且易错的机制（容器随活塞迁移）由宿主用一个语义清晰的通用服务承载，避免给每个 Mod 重复 5+ 个低层 Hook 与偏移表。
4. **每个特性是独立可删的**：若评审不接受某个 API，移除对应 feature 目录与 `features.tsv` 一行即可，不影响另一特性。
5. **禁止临时方案/静默兜底**（SuAPI AGENTS.md）：功能须按设计完整实现；失败明确报错（宿主特性启动失败 → Mod 加载失败并给出原因）。

---

## 4. 严格划分清单

### 4.1 在 SuAPI 内开发的内容（宿主 + SDK）

#### S-1 新特性 `ProjectileHit`（bit 14，共享）

**职责**：把原版「投射物命中方块】这一引擎机制暴露为通用事件，并提供命中回调内可用的通用操作；**不含**任何种子/耕地/硝石规则。

| 项 | 内容 |
|---|---|
| C# API（`source/sdk/features/ProjectileHit/ProjectileHit.cs`） | `namespace SuAPI; public readonly ref struct ProjectileHit`：`Value`（投射物方块值）、`HasOwner`（bool）、`X/Y/Z/Face`（命中格与面）；方法 `ReadCell(x,y,z)`、`ChangeCell(x,y,z,value,updateModificationCounter=true)`、`Consume()`。静态入口 `ProjectileHits.Hit`：`public delegate void ProjectileHitHandler(ProjectileHit hit);` + `public static event ProjectileHitHandler? Hit;`（`ref struct` 不能作为 `Action<T>` 类型实参，参照 `WorldUpdateHandler` 的写法）。导出 `[UnmanagedCallersOnly(EntryPoint="SuAPI_ProjectileHitDispatchV1")]` |
| 宿主 C（`features/ProjectileHit/native/`） | `projectile_adapter.c/h`（驱动描述、`start_module/stop_module`、每模块状态、派发）、`projectile_windows.c`、`projectile_android.c`（运行时挂钩 + 恢复） |
| 事件语义 | 仅对 `Projectile`（不含 `Pickable`）命中方块时触发；仅当该方块行为走基类 `OnHitByProjectile`（v1 范围，见 §8 决策点）；回调在游戏线程、`SubsystemProjectiles.Update` 帧内同步执行；`Consume()` 在当前回调内写 `WorldItem.ToRemove=1`（下一帧移除、不落掉落物）；`ChangeCell` 与 `WorldTerrain.ChangeCell` 同语义（需权威世界、立即生效、通知方块行为） |
| 实现要点 | Windows：挂钩 `SubsystemBlockBehavior.OnHitByProjectile` 基实现 `0x2BA040`（校验 `C3 90×15`）；Android：定位等价基实现与可写跳转空间（或替换 vtable 槽指针）。EEType 过滤 `Projectile`（Win `0x271D0E8`，Android 待定位）。地形读写复用 `world_access.c` 的 `GET_CELL/CHANGE_CELL` 与 `find_world/is_authority`。`WorldItem` 字段偏移 `Value@+0x10 / ToRemove@+0x18 / OwnerEntity@+0x38`（两平台 64 位布局预计一致，需实测确认） |
| 目录/文档 | `features.tsv` 位 14；`contracts.tsv` 新行 `ProjectileHit`；`members.tsv` 新 API 行；`events.tsv` 文档行（如沿用现有记录方式）；`README.md` 小节；`Generate.ps1` 加 `0.3.9.0` 的 since 分支 |

#### S-2 新特性 `PistonBlocks`（bit 15，共享）

**职责**：通用「活塞移动带库存方块并保留其物品」引擎能力：参数为**方块 contents**，任何满足条件的容器方块都可注册；**不含**任何发射器专属常量（216 由 Mod 注册）。

| 项 | 内容 |
|---|---|
| C# API（`source/sdk/features/PistonBlocks/PistonBlocks.cs`） | `namespace SuAPI; public static class PistonBlocks { public static IDisposable RegisterContainer(int contents); }`（`contents` 1..1023；返回令牌用于 `OnUnload` 注销；重复注册/越界明确抛异常）。导出 `[UnmanagedCallersOnly(EntryPoint="SuAPI_PistonBlocks...")]` 回调（如需要，由宿主在启动时查询注册表） |
| 宿主 C（`features/PistonBlocks/native/`） | `piston_adapter.c/h`、`piston_windows.c`、`piston_android.c`。内部机制（均为旧 Mod 已验证语义的通用化移植）：① `IsBlockMovable` 参数改写（注册 contents → `0xE3` 代理，返回 movable、isEnd=false）；② `MovePiston` 入口开窗口，`PlaySound("Audio/Piston")` 关窗口；③ `DropAllItems` 拦截（**复用宿主 action 站点 11**，在宿主内部 action 派发中加内部监听入口，而非再加二层入口 hook）：当窗口开启且组件属于已注册内容时快照槽位并清零；④ `ComponentInventoryBase.Load` 捕获新组件，FIFO 配对；⑤ `tick_module` 每帧泵（超时清理 1200 tick、安全清窗口、回填）；⑥ `DispenserElectricElement.Simulate` 入口回填；⑦ 防丢保护：任一所需安装失败则该次不启用携物（回退原版掉落）。注销/卸载时恢复全部改写并释放状态 |
| 通用化判定 | 不写死 `ComponentDispenser` EEType：按「窗口开启 + 存在待配对 pickup 项 + 组件为 `ComponentInventoryBase`（有槽位列表）」判定；组件对应方块 contents 用注册表校验（具体取组件方块坐标/实体字段的实现方式在 Phase 3 确认）。非注册 contents 的行为与原版完全一致 |
| 平台支持 | Windows 2.5.45.0：`IsBlockMovable 0x2E4280`、`MovePiston 0x2E2720`、`PlaySound 0x2B7780`、`ComponentInventoryBase.Load 0x17C980`、`DispenserElectricElement.Simulate 0x302B60` 及字符串/代理常量可直接复用旧 Mod；`DropAllItems` 走 action 11（`0x17D2A0`）。Android 2.5.10.3：全部待逆向定位（Phase 3 首要任务） |
| 目录/文档 | `features.tsv` 位 15；`contracts.tsv` 新行 `PistonBlocks`；`members.tsv` 新 API 行；`README.md` 小节 |

#### S-3 SDK 版本、目录与文档同步

| 文件 | 修改 |
|---|---|
| `source/sdk/catalog/features.tsv` | 追加 bit 14 / 15 / 16 三行（`ProjectileHit`、`PistonBlocks`、`GameEffects`，factory 名符合 `^[A-Za-z][A-Za-z0-9]*$`） |
| `source/sdk/catalog/contracts.tsv` | 追加三个 contract 行（线程/时机/寿命/备注） |
| `source/sdk/catalog/members.tsv`、`events.tsv` | 通过 `catalog/Generate.ps1` 重新生成（需 `assets/SCOrigin2.5.10.0` 与旧 Mod 基线；若不可得则按既有格式手工补行并校验）；`Generate.ps1` 调整新特性的 `$since = 0.3.9.0` |
| `source/sdk/generator/SuAPI.Generator.csproj` | `<Version>0.3.8</Version>` → `0.3.9` |
| `source/sdk/template/ExampleMod.csproj` | `PackageReference Version` → `0.3.9` |
| `source/sdk/README.md` | 版本号、三个新特性说明与示例片段 |
| 宿主构建脚本 | 无需修改（`HostSources.ps1`/`BuildModSdk.ps1` 按 `features.tsv` 自动发现）；只需重新构建发布 |

#### S-4（首版包含，Phase 5）新特性 `GameEffects`（bit 16，共享）

通用特效 API：`PlaySound(name, x, y, z, volume, minDistance, pitch)`、`SpawnDebris(blockValue, x, y, z, scale)`，内部同时做本地播放 + 原版联机特效广播（与旧 Mod `FertilizerFx` 等价，参数语义见 §1.1 F1-b；联机广播面向未安装 Mod 的原版客户端）；不绑定硝石/耕地。Windows 端可复用旧 Mod 的 RVA（`PlayRandomSound 0x2B7BE0`、`AddParticleSystem 0x37BE60`、`vtable+0x108`、广播 `0x239960/0x3625A0`、字符串 `0x2CC3E88`）；Android 端需定位对应函数/字符串（Phase 5 任务）。

### 4.2 在 Mod 内开发的内容（`suapi-mod-develop/BetterDispenser/`）

本 Mod 专属内容统一放 `suapi-mod-develop/BetterDispenser/`，不散落到其他目录：

```
suapi-mod-develop/
└─ BetterDispenser/
   ├─ Mod/                      ← Mod 工程（`dotnet build -t:PackMod` 在此执行）
   │  ├─ BetterDispenser.csproj
   │  ├─ ModInfo.xml / icon.png / Content/
   │  └─ BetterDispenserMod.cs（及规则代码文件）
   ├─ probes/                   ← 特性验证用最小探针 Mod（独立工程，不进主包）
   │  ├─ ProjectileHitProbe/
   │  ├─ PistonBlocksProbe/
   │  └─ GameEffectsProbe/
   ├─ tests/                    ← 验收矩阵执行记录、场景/存档说明
   ├─ logs/                     ← 构建与验收日志（诊断日志不随成品发布）
   ├─ scripts/                  ← 辅助脚本（可选）
   ├─ dist/                     ← 交付产物副本（[SuAPI]BetterDispenser.scmod）
   └─ docs/                     ← 本迁移计划与验收报告
```

> 工程放在 `Mod/` 子目录，避免 `probes/`、`tests/` 下的 `.cs` 被 MSBuild 默认通配进主 Mod 工程。

| 项 | 内容 |
|---|---|
| M-1 工程骨架 | `Mod/BetterDispenser.csproj`（`net10.0`，`<SuAPIFeature>ProjectileHit;PistonBlocks;GameEffects</SuAPIFeature>`，`PackageReference SuAPI.SDK 0.3.9`，可选 `<SuAPIPackageName>`）、`ModInfo.xml`（Identifier `BetterDispenser`，本地化名「更好的发射器」，Version 1.0.0，APIVersion 0.3.0.0，IsMergeLib false，ContentRoot Content）、`icon.png`、`Content/`（无内容也放空目录） |
| M-2 F1 规则 | `OnLoad` 订阅 `ProjectileHits.Hit`，`OnUnload` 退订；回调实现 §1.1 全部规则：过滤 `HasOwner`、`Face==4`、命中格 contents==168（`ReadCell`）；种子 173 分支（seedType 0..7、Y 边界、上方格空、植物值表、`ChangeCell`、`Consume`）；硝石 102 分支（3×3 扫耕地、氮值公式、`ChangeCell` 仅变化时、`soilCells>0` 才 `Consume`）；失败/跳过不消费投射物 |
| M-3 F2 接入 | `OnLoad` 调用 `PistonBlocks.RegisterContainer(216)` 并保存令牌，`OnUnload` 释放；不实现任何活塞/槽位逻辑 |
| M-4 FX（首版包含） | 硝石命中成功时调用 `GameEffects` 播放音效/碎屑（参数见 §1.1）；保留 `no_fx.flag` 语义（从 `GameSessions.DataDirectory` 或 Mod 数据目录读开关，仅影响 FX；路径/名称与旧 Mod 等价） |
| M-5 测试/交付 | 移植 §1.3 验收矩阵（双端 + 联机 + 存档 + 压测），记录放 `tests/`、`logs/`；`dotnet build -t:PackMod` 产出 `[SuAPI]BetterDispenser.scmod`，副本放 `dist/`；使用说明/变更记录 |

### 4.3 明确不做 / 不放入宿主 / 不放入 Mod 的内容

- 不把 216 / 168 / 173 / 102、种子值表、3×3 施肥公式写入 SuAPI 任何文件。
- 不提供「任意原生 Hook 注册」类通用低层 API（改用语义化特性）。
- 不修改原版发射器 Shoot/Dispense 选择逻辑、不改变其它方块活塞行为、不新增物品/配方、不改变玩家手动种植/施肥。
- 不为 Android 提供空桩/禁用回退（遵循禁止临时方案原则：若 S-1/S-2/S-4 的 Android 部分无法完成，特性不发布，而不是发布半残宿主特性）。

---

## 5. 新接口设计草案

### 5.1 `ProjectileHit`（C#，Mod 侧可见）

```csharp
namespace SuAPI;

/// 同步回调内的借用视图，仅在本次委托调用期间有效。
public readonly ref struct ProjectileHit
{
    public int Value { get; }        // 投射物方块值：contents = Value & 0x3FF, data = Value >> 14
    public bool HasOwner { get; }    // false = 发射器发射（OwnerEntity == null）
    public int X { get; }
    public int Y { get; }
    public int Z { get; }
    public int Face { get; }         // 4 = 顶面（原版 CellFace）
    public int ReadCell(int x, int y, int z);
    public void ChangeCell(int x, int y, int z, int value, bool updateModificationCounter = true);
    public void Consume();           // 标记投射物移除（不产生掉落物）
}

public delegate void ProjectileHitHandler(ProjectileHit hit);

public static class ProjectileHits
{
    public static event ProjectileHitHandler? Hit;
}
```

使用约定（写入 SDK README）：
- 仅 `Projectile`（非 `Pickable`）命中方块时触发；`WorldItem` 已被标记移除后不再派发。
- 回调在游戏线程、投射物命中判定帧内同步执行；不得保存 `ProjectileHit`、不得跨线程、不得 `async void`。
- 多个 Mod 订阅按注册顺序执行，单个回调异常由 SDK 捕获并报告，不影响其它回调。
- `ChangeCell` 需要权威世界；语义同 `WorldTerrain.ChangeCell`（立即生效、不可回滚、需要区块已生成，否则按 `WorldTerrain` 的状态规则明确报错）。
- 目标函数基实现覆盖范围：走基类 `OnHitByProjectile` 的方块行为（土壤等原版方块）；后续可升级为在 `SubsystemProjectiles.Update` 虚调用点挂钩以覆盖所有重写行为，API 不变（见 §8）。

### 5.2 `PistonBlocks`（C#，Mod 侧可见）

```csharp
namespace SuAPI;

public static class PistonBlocks
{
    /// 注册方块 contents：允许活塞推拉该方块，并在移动时保留其标准容器组件内的物品。
    /// 仅在 OnLoad 调用；返回令牌，OnUnload 时 Dispose 注销。
    public static IDisposable RegisterContainer(int contents);
}
```

语义：`contents` 必须 1..1023；对未注册 contents 零影响；重复注册同 contents 引用的多 Mod 共享（引用计数）。宿主内部按「是否登记」决定是否启用整套活塞携物机制，不识别具体方块类型。

### 5.3 Mod 侧用法示例（目标形态）

```csharp
using SuAPI;

public sealed class BetterDispenserMod : ModBase
{
    private static readonly int[] PlantValues =
    {
        19 | (8 << 14), 20 | (1 << 14), 24 | (1 << 14), 25 | (1 << 14),
        174, 174, 204, 131 | (7 << 14),
    };
    private IDisposable? _piston;

    public override void OnLoad(IModEventBus events, IModInjector injector)
    {
        ProjectileHits.Hit += OnHit;
        _piston = PistonBlocks.RegisterContainer(216);
    }

    public override void OnUnload()
    {
        ProjectileHits.Hit -= OnHit;
        _piston?.Dispose();
    }

    private static void OnHit(ProjectileHit hit)
    {
        if (hit.HasOwner || hit.Face != 4) return;
        if ((hit.ReadCell(hit.X, hit.Y, hit.Z) & 0x3FF) != 168) return;
        int contents = hit.Value & 0x3FF;
        if (contents == 173) { /* 种子规则：见 §1.1 */ }
        else if (contents == 102) { /* 硝石 3×3 规则：见 §1.1 */ }
    }
}
```

（实际实现需完整处理 Y 边界、seedType 范围、上方格占用、`soilCells > 0` 等，以 §1.1 为准。）

### 5.4 宿主内部要点（实现参考）

- `ProjectileHit` 驱动：`start_module` 保存每模块 `services->feature_state(module,"ProjectileHit")` 与从 `find_export` 取得的 `SuAPI_ProjectileHitDispatchV1`；首个模块启用时安装 hook，最后一个 `stop_module` 恢复原字节。
- 派发数据（全部标量）：`value, hasOwner, x, y, z, face` + 回调函数指针（`read_cell / change_cell / consume`，与 `Routing` 的 `call` 指针写法相同，Mod 侧函数指针只在本回调内调用）。
- `ProjectileHit` hook 内先判 `*(uintptr_t*)worldItem == image + EETYPE_PROJECTILE` 与 `ToRemove == 0`；回调返回后再执行原 `ret`。
- `PistonBlocks` 复用 `world_access.c` 的双端地形常量与 `find_world/is_authority`；不引入第三份偏移表；`DropAllItems` 拦截接入宿主 action 派发内部钩子（`sdk/actions/filters.h` 内新增宿主内部注册入口），避免与已 baked 的 action 站点冲突。
- 所有宿主 C 文件遵循现有特性写法：`WIN32_LEAN_AND_MEAN`、`report` 错误日志（Windows `OutputDebugStringA` / Android `__android_log_write`）、`VirtualProtect`/`mprotect` 页保护与恢复、内存可见性 `__builtin___clear_cache`（Android 改写指令后）。

---

## 6. 开发计划

### 6.1 阶段总览

| 阶段 | 内容 | 归属 | 估算（人日） | 依赖 | 退出标准 |
|---|---|---|---|---|---|
| Phase 0 | 构建环境与宿主基线（S-0）**✅ 已完成（2026-12-22）** | SuAPI/环境 | 2–3（已用） | — | 双端宿主 + SDK 可重复构建；基线构建通过（Android 真机待连接） |
| Phase 1 | 新增 `ProjectileHit` 特性（S-1 + S-3 部分） | SuAPI | 5–8 | Phase 0 | 宿主特性编译通过；测试 Mod 可见事件与操作；SDK 0.3.9 打包成功 |
| Phase 2 | Mod 侧 F1 规则移植（M-1、M-2） | Mod | 1.5–2.5 | Phase 1 | F1 验收矩阵（Windows 先行，Android 同）通过 |
| Phase 3 | 新增 `PistonBlocks` 特性（S-2） | SuAPI | 9–18 | Phase 0（可与 Phase 1/2 并行） | 双端宿主构建通过；注册测试通过全部活塞验收用例 |
| Phase 4 | Mod 侧 F2 接入与整体验收（M-3、M-5） | Mod | 2.2–4.5 | Phase 2、Phase 3 | §1.3 全矩阵通过；`[SuAPI]BetterDispenser.scmod` 产出 |
| Phase 5（首版包含） | `GameEffects` 特性（S-4）+ Mod FX（M-4） | SuAPI + Mod | 3.5–7 | Phase 4 | FX 本地/联机与原版一致；回归通过 |
| Phase 6 | 文档、发布与维护准备（S-3 收尾） | SuAPI | 2–3 | Phase 4 | README/目录/版本齐全；宿主+SDK 产物交付 |
| **合计（首版）** | | | **约 25–46** | | |

估算假设：1 名熟悉 Survivalcraft NativeAOT 与 SuAPI 源码的开发者；有 Android 设备用于真机验证；Windows 偏移复用旧 Mod 逆向量（约占宿主必需工作 40%），Android 需重新定位（约 60%）。范围浮动：Windows 偏移/算法较确定（±30%），Android 逆向（±50%）。

### 6.2 分阶段任务清单

#### Phase 0 — 准备与基线（S-0，2–3 人日）✅ 已完成（2026-12-22）

- [x] 工具链与持久化：PowerShell 7.7.1（`D:\PowerShell\7`）、Android SDK（`D:\Android\android-sdk`：API 37 / build-tools 36.0.0 / platform-tools）、NDK r27d、JDK 21、MinGW-w64、MSVC + Windows SDK、Ghidra 12.2；用户 PATH 已补齐（`pwsh`/`adb`/`sdkmanager`/`ucrt64`）。
- [x] 构建输入与资产：原版 Windows exe / Android APK 哈希校验通过；`assets/` 下完成全部 junction（`toolchain/*`、`android-prepared`、`keys`、原版输入目录、`Survivalcraft 2_2.5.10.3.apk`）；`android-prepared/libSurvivalcraft.so` 与 `suapi-resources.json`（SHA256 与 `Package.ps1` 期望一致）已生成；本地签名 `keys/communitylab.p12` + `communitylab.dpapi` 已生成。详见 `tools/README.md`。
- [x] 基线构建：`source/BuildModSdk.ps1` → `build/release/SDK/SuAPI.SDK.0.3.8.nupkg`；`source/BuildWindows.ps1` → `build/release/Windows/`；`source/BuildAndroid.ps1` → `build/release/Android/SuAPI.Apk`（哈希 `5809BCBD…`），全部通过。**注意**：`BuildAndroid.ps1` 依赖 PowerShell 7 与 `Package.ps1` 的 .NET 5+ API；MSYS2 gcc 编译需 `D:\msys64\ucrt64\bin` 在 PATH（已加入用户 PATH）。
- [x] `catalog/Generate.ps1` 前提确认：`assets/SCOrigin2.5.10.0` 与旧 `Mod/` 基线仓库不可得 → 新特性目录表采用手工维护 `members.tsv`/`events.tsv` 的 fallback（同时更新 `Generate.ps1` 的 `since` 分支以便日后可重生成）。
- [ ] 待补外部条件：Android 真机（`adb devices` 当前为空；Phase 3/5 真机验证前需连接并安装正版游戏 2.5.10.3）。
- [ ] 待做：在 `repos/SurvivalcraftSuAPI` 建开发分支（如 `feature/betterdispenser-port`，按特性分提交）；`repos/SuAPIMod` 与旧 betterdispenser 保持只读参考。
- 交付（已达成）：`tools/README.md`、基线产物 `repos/SurvivalcraftSuAPI/build/release/{SDK,Windows,Android}`。

#### Phase 1 — SDK `ProjectileHit` 特性（S-1，5–8 人日）

- [x] 接口评审：确认 §5.1 API 与语义（命名、`event` 订阅方式、权限/错误约定）。已按 §5.1 实现（`SuAPI.ProjectileHit` / `ProjectileHits.Hit` / `SuAPI_ProjectileHitDispatchV1`）。
- [x] `features.tsv` 新行（bit 14）、`contracts.tsv` 新行。
- [x] `source/sdk/features/ProjectileHit/ProjectileHit.cs`：C# API + `SuAPI_ProjectileHitDispatchV1` 导出 + 回调异常捕获 + 无订阅者快速返回。
- [x] `native/projectile_adapter.c/h`：驱动（`start_module/stop_module`）、`feature_state`、派发、`find_export` 校验、错误日志。
- [x] `native/projectile_windows.c`：挂钩 `0x2BA040`（校验 `C3 90×15`、绝对跳转、恢复）、EEType 过滤（`0x271D0E8`）、`ReadCell`/`ChangeCell`（复用 `world_access.c` 新增的宿主内部 `suapi_world_read_cell/change_cell`）、`Consume` 写 `ToRemove`、scope/GC 过渡、错误返回码。
- [x] `native/projectile_android.c`：定位并实现——基实现 `0x3267170`（EEType `0x41f7110` 槽 +0x100）、`Projectile` EEType `0x4204380`（见 `docs/android-nativeaot-notes.md`）；16 字节空方法改写为 `ldr x16,#8; br x16; addr`，刷新指令缓存；Android 宿主构建通过。**[ ] 设备运行验证待连接 Android 真机**。
- [~] 最小探针 Mod（`suapi-mod-develop/BetterDispenser/probes/ProjectileHitProbe/`，独立工程）：工程与 `.scmod` 已构建（双端导出校验通过，见 `logs/build-probe-projectilehit.log`）；**游戏内/设备运行验证待执行**（事件触发、Pickable 不触发、`Consume` 无掉落、`ChangeCell` 生效、非权威端报错、多 Mod 订阅/卸载恢复）。
- [x] `catalog/Generate.ps1` 增加新特性 `since=0.3.9.0`；手工补齐 `members.tsv`、`events.tsv`；`README.md` 补充说明；`SuAPI.Generator.csproj` / `template` 版本 → 0.3.9。
- [x] `BuildModSdk.ps1` 产出 `SuAPI.SDK.0.3.9.nupkg`，本地源 `SuAPI` 已指向 `build\release\SDK`；`ProjectileHitProbe` 与 `BetterDispenser` 均通过 `dotnet build -t:PackMod`，双端导出含 `SuAPI_ProjectileHitDispatchV1`。
- 退出：构建与静态验证通过（`logs/build-*.log`、`tests/phase1-2-static-verification.md`）；**游戏内/真机探针运行验证待执行**。

#### Phase 2 — Mod 侧 F1 移植（M-1、M-2，1.5–2.5 人日）

- [x] 在 `suapi-mod-develop/BetterDispenser/Mod/` 建工程骨架（csproj/ModInfo.xml/icon/Content/入口类）。
- [x] 实现播种与施肥规则（§1.1 / §5.3）：owner、face、contents、边界、氮值 bit 运算、仅变化时 `ChangeCell`、`soilCells>0` 消费、失败不消费；逐条对照 `dllmain.cpp`。FX 待 Phase 5。
- [x] 错误处理：`ReadCell/ChangeCell` 失败或权限不足时抛出带状态说明的异常，SDK 捕获并输出到错误输出，不吞错。
- [x] `dotnet build -t:PackMod` 产出 `.scmod`（副本在 `dist\`）；**[ ] 在自制宿主上执行 §1.3 F1 全部用例待进行**（需要交互式游戏运行/Android 真机）。
- 退出：F1 验收矩阵全绿；无残留诊断日志。

#### Phase 3 — SDK `PistonBlocks` 特性（S-2，9–18 人日）

- [x] **Android 偏移定位**：`IsBlockMovable 0x328ee80`、`MovePiston 0x328d7c0`、`ComponentInventoryBase`（EEType `0x41cc978`，`Load 0x3128e00`，`m_slots@+0x18`、Slot `+8/+0xC`）、`ComponentBlockEntity`（EEType `0x41cb6b0`）、`ComponentDispenser`（EEType `0x41cbf98`，Load `0x311c820`，blockEntity `@+0x70`）已定位并记录（`docs/android-nativeaot-notes.md`）；`DispenserElectricElement` EEType `0x41fd210`/Simulate `0x32adeb0` 也已定位但本实现无需钩子（见下）。Windows 侧复用 §4.4 RVA 并核对前导字节。
- [x] 宿主内部 action 派发增加内部监听入口（新增 `sdk/actions/observer.h`，`filters.h` 实现 `suapi_observe_actions/suapi_unobserve_actions`），供 `PistonBlocks` 拦截事件 11（`DROP_ALL`）；回调内只做无分配、无重入的槽位快照/清零。
- [x] `features.tsv` 新行（bit 15）、`contracts.tsv` 新行、`members.tsv`/`README.md` 新行；`PistonBlocks.cs` 注册 API（参数校验、令牌注销、多 Mod 按内容引用计数）与 `SuAPI_PistonBlocksQueryV1` 查询导出。
- [x] `native/piston_adapter.c/h` + `piston_windows.c` + `piston_android.c`：参数改写式 hook（`IsBlockMovable` 改 `rcx`/`x0` 为 0xE3 代理）、`MovePiston` 窗口（wrapper 返回即关窗，无需 PlaySound 钩子）、action 11 拦截快照清零、`ComponentInventoryBase.Load` 内同步配对并按 EEType 匹配 + 立即回填（早于电力元件创建/Simulate，故无需 Simulate 钩子与每帧回填）、`tick_module` 超时清理、防丢保护、双端卸载恢复。
- [x] 多 Mod 共享与清理：模块级 contents 快照 + 全局 `content_refs[1024]` 引用计数，最后一个模块停止时卸载全部钩子并注销 action observer。
- [~] 最小探针 Mod（`probes/PistonBlocksProbe/`，注册 216）已建立并打包；**旧 §8.5 全部活塞用例（Windows + Android 真机）待运行验证**。
- [x] 目录/文档（`README.md`、`members.tsv`、`contracts.tsv`、`features.tsv`）与 SDK 0.3.9 重新打包；双端宿主构建通过。
- 退出：双端宿主构建通过；**全部活塞用例运行验证待执行**。

#### Phase 4 — Mod 侧 F2 接入与整体验收（M-3、M-5，2.2–4.5 人日）

- [x] `OnLoad` 注册 `PistonBlocks.RegisterContainer(216)`，`OnUnload` 释放；`BetterDispenser.csproj` 启用 `ProjectileHit;PistonBlocks`。
- [ ] 执行 §1.3 完整验收矩阵（Windows + Android + 联机 + 存档 + 压测 + 回归），记录到 `tests/`、`logs/`。**（运行环境未执行，待验证）**
- [x] 打包 `[SuAPI]BetterDispenser.scmod` 并复制到 `dist/`；`ModInfo.xml` 扁平字段通过 `PackMod/package.py` 校验。使用说明待最终阶段完善。
- 退出：整套验收通过，成品可交付。

#### Phase 5（首版包含）— 通用特效 API 与 FX 复刻（S-4 + M-4，3.5–7 人日）

- [ ] 按已确认范围实施：首版必须包含 FX（本地音效 + 硝石碎屑粒子 + 联机特效广播）。
- [ ] 新特性 `GameEffects`（bit 16）：`PlaySound` / `SpawnDebris`，本地 + 原版网络特效广播；Windows 复用旧 RVA（`PlayRandomSound 0x2B7BE0`、`AddParticleSystem 0x37BE60`、`vtable+0x108`、广播 `0x239960/0x3625A0`、字符串 `0x2CC3E88`）；Android 定位 `PlayRandomSound`/`CreateDebrisParticleSystem`/`AddParticleSystem`/联网广播包装与字符串 `Audio/Impacts/Dirt` 对应地址；核对 `SubsystemProjectiles` 子系统字段（`+0x18/+0x28/+0x30`）在 Android 2.5.10.3 布局。
- [ ] 最小验证 Mod 验证本地特效与联机广播（联机双方：房主装 Mod、客机未装 Mod 也能看到特效）。
- [ ] 最小探针 Mod `suapi-mod-develop/BetterDispenser/probes/GameEffectsProbe/` 验证本地与联机广播。
- [ ] Mod 侧在硝石成功分支调用；保留 `no_fx.flag` 语义；回归测试本地与联机客户端表现。

#### Phase 6 — 发布与维护准备（S-3 收尾，2–3 人日）

- [ ] SDK 0.3.9 nupkg 与双端宿主打包/归档（按仓库 `build/release` 约定，验证导出符号、ZIP 结构与 Android 16 KiB 对齐）。
- [ ] 兼容性说明：新特性位号 14/15/16 在旧宿主上会明确拒绝加载（`Unsupported SDK feature set`）；旧 Mod 不受影响；Mod 需声明宿主最低版本。
- [ ] **自用 fork 发布**（已确认不依赖上游合并）：在 `cnb.cool/xiaotou.space/SurvivalcraftSuAPI` 打发布 tag（SDK 0.3.9 + Windows 宿主 + Android 宿主），记录 upstream 基线 commit 与 rebase 说明；`suapi-mod-develop/BetterDispenser` 与配套宿主成对分发。
- [ ] 更新 `repos/SurvivalcraftSuAPI` 文档（README/特性说明/目录表/兼容性说明）。

### 6.3 工作量汇总表（精确到职责）

| 编号 | 内容 | 归属 | 人日 |
|---|---|---|---|
| S-0 | 宿主构建环境与基线 | SuAPI/环境 | 2–3 |
| S-1 | `ProjectileHit` 特性（C# + 双端宿主 C + 目录/文档） | SuAPI | 5–8 |
| S-2 | `PistonBlocks` 特性（含 Android 偏移逆向 3–6） | SuAPI | 9–18 |
| S-3 | 双端宿主集成验证与发布（含旧 Mod 兼容回归） | SuAPI | 2–3 |
| S-4 | `GameEffects` 通用特效特性（首版包含） | SuAPI | 3–6 |
| **SuAPI 小计** | | | **21–38** |
| M-0 | Mod 工程骨架 | Mod | 0.5 |
| M-1 | F1 规则实现 | Mod | 1–2 |
| M-2 | F2 接入 | Mod | 0.2–0.5 |
| M-3 | 测试、验收、打包与说明 | Mod | 2–4 |
| M-4 | Mod FX 调用与 `no_fx` 开关（首版包含） | Mod | 0.5–1 |
| **Mod 小计** | | | **4.2–8** |
| **总计（首版）** | | | **约 25–46 人日** |

### 6.4 测试与验证策略

1. **宿主特性级验证**：每个新特性先配一个最小探针 Mod（只订阅/注册并记录结果），分别验证：启用/未启用行为差异、多 Mod 共享、重复注册、非法参数、`OnUnload` 后游戏行为恢复原版、宿主日志错误路径。
2. **Mod 验收**：§1.3 全矩阵；每个用例记录宿主平台/版本、输入场景、预期/实际。
3. **联机**：房主启用 Mod（或 Mod 启用但无成员时）与未装 Mod 客户端组合；验证地形同步、物品守恒、特效（本地与联机客户端）。
4. **存档**：写入后保存退出重进，验证作物/氮值/发射器位置与物品。
5. **兼容回归**：在带新特性的自编宿主上运行 `repos/SuAPIMod` 的既有示例（`Demo`、`TemperatureImmunity`、`RainWithoutDawn`、`ServerGM`、`SuMiniMap` 等）确认无回归；旧版 SDK 0.3.8 构建的 Mod 仍可加载。
6. **稳定性/性能**：连发 100+ 次播种/施肥；箭雨/高频命中场景帧率对比；连续推拉 20+ 次；无崩溃/dump。
7. **日志纪律**：开发期诊断日志仅用宿主 `OutputDebugString`/logcat 或 Mod `Console.Error`，验证后全部移除（禁止提交残留诊断日志）。

### 6.5 风险与缓解

| 风险 | 等级 | 说明 | 缓解 |
|---|---|---|---|
| Android 2.5.10.3 偏移定位耗时超预期 | 高 | 7+ 个函数/类型/字符串均需新逆向；旧 Mod 仅 Windows | Phase 3 先行定位并设时间盒；复用 `world_access.c` 的 Android 常量与 `ServerGM`/`features` 中已有 Android RVA 锚点；必要时调整 `PistonBlocks` 的通用范围（仍禁止空桩发布，Windows/Android 同版交付） |
| 宿主构建输入缺失 | 中 | `assets/` 为空，Windows exe/Android APK/JDK/SDK/MinGW 未就位 | Phase 0 前置；脚本参数化指向本机工具；先 Windows 后 Android |
| hook 回调内进入游戏托管函数导致 GC/线程问题 | 中 | 宿主 C 在游戏托管帧内被调用，`ChangeCell` 可能分配 | 复用 `services->enter/leave` GameScope（`allocating` 按操作设置）与现有特性写法；回调内不持久化借用对象；压测验证 |
| 与 SuAPI 已 baked 的代码补丁冲突 | 中 | `DropAllItems 0x17D2A0` 已是 action 站点 11；`SubsystemProjectiles.Update` 内已有 3 处站点 | `PistonBlocks` 通过宿主内部 action 监听取 `DropAllItems`；不使用已占用地址；`ProjectileHit` 用已核对的 `0x2BA040` |
| Android 目标函数入口可写长度不足（`ret` 短函数） | 中 | ARM64 绝对跳转需 16 字节 | 先验证目标函数布局；必要时改为替换 EEType vtable 槽指针（写只读数据页）而非改函数体 |
| 特性位号/ABI 约束 | 低 | `features.tsv` 位号是 SDK-host ABI；`FEATURE_COUNT < 32` 有静态断言 | 只追加 bit 14/15/16，永不重排；新 SDK 与宿主成对发布 |
| 新旧宿主版本不匹配 | 低 | 旧宿主拒绝新 Mod（明确报错），不会静默异常 | 发布说明标明宿主最低版本；Mod `ModInfo.xml` 版本/文档注明 |
| 自有 fork 的发行与维护 | 中 | 不依赖上游合并；自用 fork 需自行发布双端宿主 + SDK + Mod，并跟随上游 rebase | 改动集中在新增目录 + `features.tsv`/`contracts.tsv`/目录表，冲突面小；在 fork 上维护发布 tag 与变更记录；宿主与 Mod 成对分发（旧宿主明确拒绝新特性） |
| 多 Mod 同时使用新特性 | 中 | 共享驱动需正确引用计数与状态隔离 | 使用 `start_module`/`feature_state`，按模块保存订阅；测试双 Mod 同开场景 |
| 规则移植出现行为偏差 | 低 | 旧规则有大量边界（bit 运算、Face、owner、`soilCells>0`） | 按 §1.1 逐条对照移植，直接沿用旧 Mod 验收矩阵；黄金对照（同一存档在旧 Mod 与新 Mod 上结果一致） |

### 6.6 待确认事项 / 决策点

| # | 事项 | 建议默认 | 需确认方 |
|---|---|---|---|
| Q1 | FX（音效/碎屑/联机广播）是否在首版实现 | **已确认：首版包含**（新特性 `GameEffects`，Phase 5） | 已定 |
| Q2 | Android 是否必须与 Windows 同版发布 | **已确认：同时发布**（双端完整实现，不允许空桩） | 已定 |
| Q3 | 是否要求上游合并（官方 SuAPI）还是自用 fork | **已确认：自用 fork**（不依赖上游合并；自有 fork 发布宿主 + SDK + Mod） | 已定 |
| Q4 | `ProjectileHit` v1 挂钩范围 | 先挂基实现（土壤等走基类的方块）；虚调用点升级列为后续改进 | 评审 |
| Q5 | 新 API 命名与订阅风格（`event` vs `Subscribe` 令牌） | 按 `World.Updated`（event）+ 令牌返回并用的现有惯例定稿 | 评审 |
| Q6 | `PistonBlocks` 是否接受「一个注册调用 = 可移动 + 携物」的语义 | 是；若需拆分可加 `AllowMovable`/`CarryInventory` 两个方法（不建议首版增加复杂度） | 评审 |
| Q7 | 是否保留 `no_fx.flag` 与运行日志文件 | 保留 `no_fx.flag` 开关（与旧 Mod 行为等价，首版包含 FX）；运行日志仅错误输出，不建旧式日志文件 | 评审 |

---

## 7. 参考索引

- 旧 Mod 源码与文档：`D:\workspace\sc2mod\mods\betterdispenser\src\dllmain.cpp`（§72-112 RVA 表、§166-175 种子表、§257-313 FX、§315-354 种植/施肥、§361-421 命中处理、§424-575 活塞携物、§595-625 入口）；`docs/development-plan-dispenserfarm.md`（§1.3 边界、§2 逆向证据、§3.5 常量表、§5 验收矩阵、§8 活塞追加需求与 §8.5 验收）。
- SuAPI 仓库（`repos/SurvivalcraftSuAPI`）：
  - `source/sdk/README.md`（SDK 总说明/特性/事件/钩子）
  - `source/sdk/catalog/features.tsv`、`contracts.tsv`、`members.tsv`、`events.tsv`、`Generate.ps1`
  - `source/sdk/features/host.c`、`HostSources.ps1`；`source/sdk/features/VitalStats/native/*`、`Routing/native/*`、`GameControl/native/*`
  - `source/sdk/build/SuAPI.SDK.targets`、`source/BuildModSdk.ps1`
  - `source/native_game_adapter.h`、`source/sdk/world/native/world_access.c`
  - `source/sdk/actions/events.h`、`link_actions.py`；`source/windows/patch_game.py`
  - `source/windows/game_adapter_host.c`、`source/windows/game_widgets.c`；`source/BuildWindows.ps1`、`source/BuildAndroid.ps1`
  - `source/sdk/generator/SuAPI.Generator.csproj`、`source/sdk/template/ExampleMod.csproj`
- 官方示例（`repos/SuAPIMod`）：`ServerGM/Integration/*`（原生内存访问/动作过滤/双端 RVA 模式）、`TemperatureImmunity`、`RainWithoutDawn`、`Demo` 与 `ConsoleMod` 等特性示例。
- 工作区文档：`AGENTS.md`（工作区规范）、`suapi-mod-develop/BetterDispenser/`（本 Mod 专属目录，见 §4.2）、`tools/README.md`（环境与输入资产）。
- 环境事实：`D:\workspace\sc2mod\suapi\README.md`（本地 SDK 0.3.8、宿主 0.3.0.3 与工具链状态）。
