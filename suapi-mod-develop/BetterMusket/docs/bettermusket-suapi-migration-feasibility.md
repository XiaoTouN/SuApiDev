# BetterMusket → SuAPI 迁移：需求分析、可行性与复杂性报告

> 日期：2026-12-23（分析阶段，未开始实现）
> 来源 Mod：`D:\workspace\sc2mod\mods\bettermusket`（Windows 商店版 2.5.45.0 原生 Hook 插件 `.scsp`，`src\dllmain.cpp` 695 行）
> 目标基线：`repos/SurvivalcraftSuAPI`，SDK **0.3.9**（`features.tsv` 已用 bit 0–16）；目标宿主 Windows 2.5.45.0 / Android 2.5.10.3
> 参考先例：`suapi-mod-develop\BetterDispenser`（同为 sc2mod 原生 Hook 迁移至 SuAPI，新增 `ProjectileHit`/`PistonBlocks`/`GameEffects` 三个通用特性）

---

## 0. 结论摘要

| 项 | 结论 |
|---|---|
| 仅用当前 SuAPI 0.3.9 的 Mod 层 API 能否实现 | **不能**。旧 Mod 的 9 个 Hook（装填容量/处理、瞄准开火、投射物替换、回写拦截、创造模式移除、耐久）在 SDK 0.3.9 中**全部没有对应能力**，现有 API 只能覆盖无关表面（如 `GameHooks.Interact` 只覆盖物品 Use/Edit，不是 Aim；`GameControl.GetInventory` 只读） |
| 需要的工作 | 在 SuAPI 仓库新增**通用**宿主/SDK 特性（建议 3 个独立特性，新 bit 17/18/19）：道具装填处理扩展、瞄准开火行为扩展、耐久行为覆盖；Mod 侧仅保留火枪规则与数据布局 |
| 总体可行性 | **有条件可行**：Windows 侧可行性**高**（旧 Mod 已有全部 RVA、前导字节与行为证据，且与 SuAPI 宿主既有补丁点不冲突）；Android 侧可行性**中**（旧 Mod 无 Android 逆向成果，需要为约 10 个函数/类型/布局重新定位） |
| 复杂性 | **高**，与 BetterDispenser 迁移同量级或略高（9 个 Hook 点、含跨调用的 pending 回写时序、创造模式库存特例、双端逆向） |
| 工作量估算 | SuAPI 宿主/SDK 侧约 **22–42 人日**，Mod 侧约 **5–9 人日**，合计约 **27–51 人日**（单人约 6–11 周）；Android 逆向不确定性 ±50% |
| 最大不确定项 | ① Android 2.5.10.3 常量定位；② 托管代码内钩子回调的 managed↔native 转换与写回时序；③ 真实双端联机验收（旧 Mod 也未实测） |
| 不建议的路线 | 用现有 UI/事件 API 在 Mod 层“模拟”装填与开火：无法覆盖服务端重放与创造模式、会偏离原版音效/粒子/同步路径，违反“完整实现、禁止兜底” |

---

## 1. 需求分析

### 1.1 功能需求（从旧 Mod 代码、`docs\development-plan.md`、`docs\test-report.md` 提取）

| 编号 | 需求 | 具体语义（必须保持一致） |
|---|---|---|
| **R1** | 一次装填最多 24 份 | 将火药/棉花/子弹/火药桶拖到火枪上时，一次最多装入 `min(来源数量, 剩余容量)` 份，余量留在来源槽；装填顺序沿用原版：火药 → 棉花 → 子弹/火药桶 |
| **R2** | 弹仓连射 | 弹仓记录 `(gp, wad, bul)`，各 0..24 且恒有 `gp ≥ wad ≥ bul`；每发就绪射击各消耗 1 份，子弹耗尽前可连续开火；24/24/24 可连射 24 发 |
| **R3** | 火药桶当子弹 | 小/中/大火药桶（contents 105/106/107）可装入子弹位并记录种类；开火时按原版火枪弹道发射**火药桶投射物**，命中后由原版 `ImpactExplosivesBlockBehavior` 触发与原版导火索引爆相同的爆炸（火球、碎屑、地形破坏） |
| **R4** | 击锤/空放/哑火规则 | 击锤未扳起不触发开火；未就绪时：`gp==0` 只提示“先装填火药”，`gp>0` 沿用原版“空放一枪”（`flag=true`）并消耗 1 火药（有棉花则同时消耗 1 棉花）；浸水哑火仍消耗 1 发（原版分支处理） |
| **R5** | 双模式与旧存档迁移 | 生存（`ComponentInventory`）与创造（`ComponentCreativeInventory`）均可一次装 24；旧原版布局的耐久/弹种/击锤数据首次被装填/开火读取时自动迁移为新布局，未被本 Mod 数据误判（旧布局 bit15..17 ≤ 1，新布局 `kindCode ≥ 2`） |
| **R6** | 耐久取舍 | 18 bit data 被弹仓占满，火枪**不再消耗耐久、不会损坏、耐久条恒满**（旧 Mod 明确设计取舍，需用户确认新版继续保留） |
| **R7** | 客户端/服务端同步 | 全部弹仓状态编码在火枪物品 BlockValue data 中，随原版库存同步；装填与开火在客户端预测与服务端权威两侧执行同一套确定性逻辑；联机要求房主与所有客户端安装同版本 Mod；专用/社区服务器不支持 |

**容量规则（`CapacityFor`）**：
- 火药（109）：仅 `wad==0 && bul==0`，容量 `24-gp`；
- 棉花（205）：仅 `bul==0 && wad<gp`，容量 `min(gp,24)-wad`；
- 子弹（214：MusketBall/Buckshot/BuckshotBall）与火药桶（105/106/107）：仅 `bul<wad`，且已有子弹时种类必须相同，容量 `min(wad,24)-bul`。

**数据布局（18 bit，`data = value >> 14`，建议原样保留以兼容旧存档）**：
| 位 | 含义 |
|---|---|
| bit 0..1 | stage：0=需装火药，1=火药已满 24（需棉花），2=需装子弹，3=就绪；保持 `MusketBlock.GetLoadState` 语义，原版 `MusketWidget` 提示无需修改 |
| bit 2 | hammer（原版击锤位） |
| bit 3..14 | 弹仓 idx 0..2924：`C(27,3)` 个 `24≥gp≥wad≥bul≥0` 三元组排名 |
| bit 15..17 | kindCode = kind+2 ∈ [2..7]：0=MusketBall，1=Buckshot，2=BuckshotBall，3/4/5=小/中/大火药桶；`≥2` 兼作格式标记 |

**方块/物品常量（旧 Mod 在 Windows 2.5.45.0 实证）**：Musket 212（0xD4）、Gunpowder 109、Cotton 205、Bullet 214、Keg 105/106/107。**Android 2.5.10.3 的 contents 索引与 UI 位语义必须在真机/探针核对**（不能直接假设与 Windows 一致）。

### 1.2 非功能需求与工程约束

| 类别 | 要求 |
|---|---|
| 平台 | Windows x64 2.5.45.0 与 Android ARM64 2.5.10.3 **同时完整实现**，禁止 Android 空桩/静默跳过（AGENTS D4） |
| 职责划分 | 通用机制进 `repos/SurvivalcraftSuAPI`，禁止出现火枪 ID、24 上限、弹仓布局等 Mod 专属常量/规则/分支（D0）；规则与数据只留在 `suapi-mod-develop/BetterMusket/` |
| Mod 编码约束 | 禁止 Mod 自行改内存/打钩子/绕过 SDK（C8）；关键逻辑标 `// Source:`；`OnLoad`/`OnUnload` 完整注册/注销；错误明确输出；无诊断日志残留（C2/C4/C6/C7） |
| 数据兼容 | 新版 Mod 应能读写旧 Mod 产生的火枪数据（建议保持同一 18 bit 布局）；旧版原版火枪数据自动迁移 |
| 打包版本 | SDK 0.3.9 与当前双端宿主成对；新增特性后 SDK 版本递增（建议 0.4.0 或按仓库惯例），宿主、SDK、Mod、探针成对重建；旧宿主必须拒绝未知特性位号 |
| 验收 | 沿用并扩展旧 `test-report.md` T1–T14 验收矩阵；新增 Android 真机、联机、卸载恢复、多 Mod 共存、存档往返测试；记录在 `tests/` 与 `logs/` |

### 1.3 待用户确认的决策点

| # | 决策点 | 建议默认 |
|---|---|---|
| Q1 | 是否沿用旧 18 bit 数据布局（兼容旧 Mod 存档/世界） | **是**；更换布局无收益且会破坏存档 |
| Q2 | 是否保留“火枪不消耗耐久”的设计取舍 | **是**；若必须保留耐久，需重新设计存储（18 bit 已满，原版无额外物品 NBT 承载位），会扩大范围，建议不改 |
| Q3 | 是否接受为迁移新增 3 个通用 SuAPI 特性并按 BetterDispenser 方式维护自建宿主/SDK | **是**（与 BetterDispenser 已确认路线一致） |
| Q4 | 特性 API 命名与拆分粒度（3 个独立特性 vs 合并） | 建议 3 个独立特性，逐项评审 |
| Q5 | 发布门槛是否要求真实双端联机验证 | 旧 Mod 未实测；建议列入验收但明确标注条件（需第二客户端/设备） |

> **决策结果（2026-12-23，用户确认）**：Q1–Q5 全部按建议执行；**SuAPI 版本号保持 0.3.9**（新增特性 bit 17/18/19 后重建同版本 SDK 与双端宿主，清理 NuGet 0.3.9 缓存）。已完成首版实现与构建/加载冒烟，游戏内完整玩法验收待执行（见 `tests/verification.md`）。

> **耐久方案变更（2026-12-23，用户确认）**：应用户要求恢复“每次发射与原版一样消耗耐久”，在保留 18 bit 物品数据布局的前提下采用**方案 B**：最大装填由 24 降为 **9**，恢复原版 100 点耐久消耗/损坏，旧原版布局迁移保留耐久，旧 Mod 24 发布局仅迁移装填数≤9 的条目。ItemDurability 特性改为通用耐久编解码（替换方块 GetDamage/SetDamage 虚表槽），并新增 `InventorySlotWidget.SlotValue/SlotCount` 以修正 MusketWidget 提示。

---

## 2. 旧 Mod 实现梳理（9 个 Hook，全部 Windows 2.5.45.0 RVA）

| # | 功能 | 目标函数 | RVA | 旧实现作用 |
|---|---|---|---|---|
| H1 | 开火 | `SubsystemMusketBlockBehavior.OnAim` | `0x2DF540` | 仅 `Completed` 且 hammer=1 时接管：解码状态→计算 `finalValue` 与原版视角 `viewValue`（就绪：stage=3、hammer=1、bit4..7=kind+1；火药桶用 MusketBall 视图）→ 预写 `viewValue` 到槽位→登记 `pending`→尾跳原版 `OnAim` 完成音效/粒子/噪声/后坐/投射物/联机特效，再拦截回写 |
| H2 | 装填容量 | `SubsystemMusketBlockBehavior.GetProcessInventoryItemCapacity` | `0x2E0A90` | 解码槽内火枪状态，按容量规则返回 0..24（原版恒为 1） |
| H3 | 装填处理 | `SubsystemMusketBlockBehavior.ProcessInventoryItem` | `0x2E0AF0` | 计算 `n=min(processCount, cap)`，更新计数/种类并直接写槽（生存写 Slot+8，创造 `List<int>.set_Item`），输出“全部消耗” |
| H4 | 投射物替换 | `SubsystemProjectiles.FireProjectile` | `0x38CC20` | `pending.kegArmed` 时把投射物 value 从子弹值换成火药桶方块值（105/106/107），命中后由原版爆炸行为处理 |
| H5 | 回写拦截（生存） | `ComponentInventoryBase.AddSlotItems` | `0x17CFC0` | `pending` 匹配 `(inv, slot, expectedNum2)` 时把原版回写值替换为 `finalValue` |
| H6 | 回写拦截（创造） | `ComponentCreativeInventory.AddSlotItems` | `0x16D9D0` | 同 H5（创造库存实现） |
| H7 | 创造模式批量移除 | `ComponentCreativeInventory.RemoveSlotItems` | `0x16DBA0` | 创造模式原版恒返回 1，导致拖放只处理 1 份；对弹药类且 `count>1` 复刻原版副作用后返回请求值，使 `HandleDragDrop` 把真实份额交给装填处理 |
| H8 | 耐久扣减跳过 | `ComponentMiner.DamageActiveTool` | `0x1870E0` | 当前手持火枪时直接跳过，避免原版写 damage 位破坏弹仓载荷 |
| H9 | 耐久显示 | `MusketBlock.GetDamage` | `0x2096B0` | 恒返回 0，使耐久条恒满 |

**旧实现的直接内存访问（迁移后不得由 Mod 直接做，须由宿主特性封装）**：
- 库存布局：生存 `ComponentInventory`（EEType `0x26E59F8`，槽 List 在 `+0x18`，Slot `+8` Value/`+0xC` Count，当前槽 `+0x50`）；创造 `ComponentCreativeInventory`（EEType `0x26E4E20`，`+0x18` 为 `List<int>`，当前槽 `+0x20`，OpenSlotsCount `+0x28`）；
- 方法 RVA：`GetSlotValue` 0x17CDF0/0x16D7D0、`GetSlotCount` 0x17CE40/0x16D820、`RemoveSlotItems` 0x17D200/0x16DBA0、`List<int>.set_Item` 0x73E170、`ActiveBlockValue` 0x183970；
- 全局：Blocks holder `0x02DA2298`（用于判断创造模式物品是否不可复制）；
- `pending` 状态按线程 id 匹配，跨 `OnAim → 原版 OnAim → AddSlotItems 回写` 与 `FireProjectile` 两段调用。

**与 SuAPI 宿主既有补丁的冲突核对（静态，基于当前仓库）**：
- 上述 9 个目标入口地址均未出现在 `source/windows/patch_game.py` 与 `sdk/actions/link_actions.py` 的补丁/站点中；
- 需注意：宿主 action 站点 **14 `REMOVE_CREATIVE` 位于 `0x16DBF6`**（`ComponentCreativeInventory.RemoveSlotItems`（0x16DBA0）函数体内），旧 Mod H7 钩的是函数入口（前 13 字节），理论上共存，但实现时必须验证 SuAPI 补丁版 exe 中入口前导字节与两处改写不互相破坏；
- 宿主 hook 的 `SubsystemProjectiles.Update`（0x38DF20）与 `FireProjectile`（0x38CC20）是不同函数，`0x236780`（DragDrop）action 站点也与 H2/H3 无直接冲突。

---

## 3. SuAPI 0.3.9 现状能力核对

### 3.1 可复用能力

| 能力 | 说明 |
|---|---|
| 特性框架 | `features.tsv` bit 0–16 已用（0–13 原生、14 `ProjectileHit`、15 `PistonBlocks`、16 `GameEffects`），新特性可追加 bit 17+；`HostSources.ps1` 自动收集 `features/<Name>/native/*.c`，`BuildModSdk.ps1` 扫描 `SuAPI_*` 导出；不改 `native_game_adapter.h` 核心 ABI |
| 共享驱动 | `start_module`/`stop_module`/`feature_state` 支持多 Mod 共享（`host.c`），新特性应使用共享派生 + 引用计数 |
| 现有 GameHooks | `BeforeSimulation/AfterSimulation`、`Interact`（ComponentMiner.Use / Edit）、`WorldDrawing`、`ProjectileLifecycle`、`AllowSave` 等 |
| 世界/地形 | `World.Updated`、地形读写、`Game.Terrain.MakeBlockValue/ExtractContents/ExtractData` 等 C# 工具（可用于数据位编解码） |
| 更新扩展 | `SuAPIUpdates` 可订阅组件/子系统更新，但只能观察更新回调，不能截获 `OnAim`/库存处理虚调用 |
| 既有特效/投射物特性 | `GameEffects`（音效/碎屑）、`ProjectileHit`（投射物命中方块事件）；本迁移**暂不需要直接调用**（沿用原版开火与爆炸路径即可保留全部 FX） |
| 构建/验证资产 | Windows 原版 exe、Android APK + `libSurvivalcraft.so` + `suapi-resources.json`、双端构建脚本、`tools/README.md` 环境均已就绪（BetterDispenser 已跑通） |

### 3.2 缺口（SDK 0.3.9 没有、必须新增）

| 缺口 | 对应旧 Hook | 现状证据 |
|---|---|---|
| 库存拖放/槽位处理扩展（容量查询 + 处理写槽） | H2、H3 | `members.tsv` 中 `Game.ComponentInventoryBase.GetSlotProcessCapacity/ProcessSlotItems/AddSlotItems/GetSlotValue` 仅为 `game/`（参考，非 `api/`）；无任何 `api/` 库存写入接口；`GameControl.GetInventory` 只读快照 |
| 创造模式批量移除覆盖 | H7 | 宿主内部有 action 站点 14（0x16DBF6）但不向 Mod 开放；SDK 无库存移除 API |
| 瞄准/开火行为扩展（aim state、槽位视角值/回写值、投射物替换） | H1、H4、H5、H6 | `events.tsv`/`GameHooks` 无 Aim 事件；`ComponentMiner` 仅暴露 `AttackPower`；`SubsystemMusketBlockBehavior`/`MusketBlock` 在 `members.tsv` 中 0 条；`GameHooks.Interact` 只覆盖 Use/Edit（ComponentMiner.Use），不覆盖 Aim |
| 物品耐久行为覆盖 | H8、H9 | 无 `MusketBlock`/`GetDamage` API；`DamageActiveTool` 无入口 |
| 双端库存/行为底层常量 | 以上全部 | Android 侧旧 Mod 无逆向记录；现有 `android-nativeaot-notes.md` 仅有 `ComponentInventoryBase` EEType `0x41cc978`、槽布局 `m_slots@+0x18`/Slot `+8/+0xC`、Blocks holder `0x3d18c48`、`SubsystemProjectiles.Update 0x3338c40` 等锚点，其余待定位 |

**结论**：核心功能 100% 依赖新增通用特性；纯 Mod 层不可行。必须按 BetterDispenser 的“机制进宿主、规则进 Mod”路线扩展 SuAPI。

---

## 4. 建议目标架构（通用特性 + Mod 规则）

### 4.1 新增通用特性（工作名，最终命名/接口评审确定）

| 特性（建议 bit） | 通用职责 | 对应旧 Hook | 关键设计点 |
|---|---|---|---|
| **`ItemProcessing`**（bit 17） | 允许 Mod 为**注册的方块 contents** 定义“其他物品拖入该方块物品时的容量与处理规则”；宿主钩住原版库存槽处理路径（Windows 复用 `GetProcessInventoryItemCapacity 0x2E0A90` / `ProcessInventoryItem 0x2E0AF0`；Android 定位等价虚方法或库存通用处理入口），并向回调提供槽位读写上下文（槽值/数量、输入物品值/数量/请求处理数、设置新槽值） | H2、H3、H7 | 回调只通过宿主提供的库存上下文读写，禁止 Mod 直接碰 `List<int>`/Slot 内存；写槽语义需保留原版库存操作快照记录器（联机 InventoryOp 校验）；宿主提供“创造模式批量移除”通用开关：对规则声明支持批量移除的物品 contents，在 `ComponentCreativeInventory.RemoveSlotItems` 中复刻原版副作用并返回请求数量。规则按注册 contents 分派，多 Mod 注册同一 contents 的冲突策略需在设计中明确（参考 PistonBlocks 的引用计数/重复报错） |
| **`ItemAim`**（bit 18，工作名） | 允许 Mod 为**注册的可瞄准物品 contents** 定制瞄准/开火行为：宿主向回调派发 aim 状态（InProgress/Cancelled/Completed）；Completed 时回调可给出“原版视角槽位值”“射后最终槽位值”和“本次投射物替代值”；宿主负责把原版视角值预写入槽、在线程/调用栈内维护 pending、在原版回写与 `FireProjectile` 时应用转换，其余开火/音效/粒子/噪声/后坐/联机特效全部交给原版 | H1、H4、H5、H6 | 这是最复杂特性：需正确处理 `OnAim` 在客户端预测与服务端权威两侧的重入、同一线程连续开火、原版回写 `AddSlotItems`（生存/创造两实现）、异常/提前返回时 pending 清理；回调内不分配/不阻塞；Windows 复用旧 RVA 与 `pending` 语义（`expectedNum2` 精确匹配）；不把任意内存/指令改写能力暴露给 Mod |
| **`ItemDurability`**（bit 19，工作名） | 允许 Mod 为**注册的方块 contents** 覆盖耐久行为：屏蔽 `DamageActiveTool` 对它的扣减；使 `GetDamage`（或等价的耐久查询）返回指定值 | H8、H9 | 独立小特性，便于其他 Mod 复用；Android 需定位 `DamageActiveTool`/`ActiveBlockValue`/`MusketBlock.GetDamage`（vtable 槽或短函数 trampoline，注意 ARM64 16 字节改写/指令缓存/恢复） |

> 备选：将 `ItemDurability` 并入 `ItemAim` 以减少特性数；但独立特性满足“每个特性独立可删”原则，推荐拆分。

### 4.2 职责划分

- **宿主/SDK（`repos/SurvivalcraftSuAPI`）**：仅提供上述通用机制（注册表、库存/槽位上下文、aim 状态派发与 pending 管道、耐久覆盖、双端平台钩子、错误码/错误输出、多 Mod 共享与卸载恢复、目录表/版本/文档）。**不得出现** 212/109/205/214/105–107、24、2925、弹仓位布局、火枪名称等常量或分支。
- **Mod（`suapi-mod-develop/BetterMusket/Mod/`）**：
  - 移植 `BuildTables/DecodeData/EncodeData/DeriveStage/CapacityFor/ItemKindFromValue` 等纯规则（C#）；
  - 注册 `ItemProcessing` 规则（火枪 212 装填容量与处理，弹药 contents 109/205/214/105–107）；
  - 注册 `ItemAim` 规则（就绪/未就绪/空放/哑火后的 `viewValue`/`finalValue`、火药桶投射物替换、阶段与种类计算、旧格式迁移）；
  - 注册 `ItemDurability`（火枪跳过扣减、损伤恒 0）；
  - 常量若双端一致则直接使用，否则按平台/运行时方块表校验（探针先核实）；
  - 不保留旧 `DevKit` 代码（旧 Mod 的 `-DBM_DEV_KIT` 测试注入仅开发期；新验收用独立探针或 SuAPI `GameControl` 工具，不进发布包）。
- **明确不需要**：`Network` 特性（沿用原版库存同步）、`GameEffects`（开火/爆炸沿用原版 FX/广播）、`SuAPIWidgets`（阶段位保持原版 `MusketWidget` 语义）、`ProjectileHit`（火药桶爆炸由原版命中处理）。

### 4.3 数据兼容与迁移

- 若保持旧 18 bit 布局：新版直接读取旧 Mod/原版数据，**无存档转换步骤**；旧原版布局（bit15..17≤1）按旧 Mod 的迁移表解码。
- 跨平台存档：请 Android 探针验证 contents 212/109/205/214/105/106/107 与 stage 位读取（`MusketBlock.GetLoadState`）在 2.5.10.3 一致；若 Android 版本方块索引不同，需将常量改为运行时解析并记录到 `docs/android-nativeaot-notes.md`。
- Android/Windows 同版本 SDK 编译的 Mod 数据布局一致（同一 C# 代码）。

---

## 5. 可行性分析（按需求）

| 需求 | Windows 2.5.45.0 | Android 2.5.10.3 | 依赖 | 说明 |
|---|---|---|---|---|
| R1 一次装 24（生存/创造） | 高 | 中 | `ItemProcessing` + 创造批量移除 | Win RVA 与行为证据完整；Android 需定位库存实现与创造库存布局；写槽需走宿主封装并保留联机快照 |
| R2 弹仓连射 | 高 | 中 | `ItemAim` | 旧 Mod 的“视角值预写 + 回写拦截”流程可 1:1 通用化；复杂点在 pending 时序与线程匹配 |
| R3 火药桶发射/爆炸 | 高 | 中 | `ItemAim` 投射物替换 | 原版 `FireProjectile` 与爆炸行为负责后续；Android 需定位 `FireProjectile` 与相关 EEType |
| R4 空放/哑火/未就绪 | 高 | 中 | `ItemAim` | 沿用原版 Completed 分支（`viewStage` 映射），旧实现已验证 |
| R5 旧存档迁移 | 高 | 中 | `ItemProcessing`/`ItemAim` + Mod 规则 | 静态规则可复用并离线单测覆盖 |
| R6 耐久取舍 | 高 | 中 | `ItemDurability` | 短函数 `GetDamage` 在 ARM64 上可能需要 vtable 槽替换；可评估 |
| R7 联机同步 | 中高（机制保留） | 中 | 特性钩子位置与原版调用路径一致 | 状态在物品 data 中；需房主+客户端同版本；旧 Mod 未实测，新版验收需条件 |

**主要可行性结论**：不扩展宿主则不可行；扩展宿主后 Windows 可行性高（与 BetterDispenser 同类问题已有成功先例，且多数 RVA 已由旧 Mod 提供），Android 属“已知可解但需投入逆向时间”的中等风险项。整体判定为**可行，复杂性与工作量高**。

---

## 6. 复杂度与工作量估算

### 6.1 阶段拆分（1 名熟悉 Survivalcraft NativeAOT + SuAPI 开发者）

| 阶段 | 内容 | 归属 | 估算（人日） | 依赖 |
|---|---|---|---|---|
| P0 | API 设计评审 + 基线确认（确认 9 个 Windows 钩子在 SuAPI 补丁版 exe 上的前导字节；确认 Android 锚点） | SuAPI | 1–2 | — |
| P1 | 新特性 `ItemProcessing`（C# API + Windows/Android 宿主 C + 库存上下文/创造批量移除 + 目录/文档） | SuAPI | 7–14 | P0 |
| P2 | 新特性 `ItemAim`（aim 派发、视角值/回写/pkg pending 管道、投射物替换、双端钩子与恢复） | SuAPI | 8–16 | P0 |
| P3 | 新特性 `ItemDurability`（双端） | SuAPI | 3–5 | P0 |
| P4 | SDK 目录/README/版本递增 + SDK/双端宿主构建 + 探针（3 个）构建与静态检查 | SuAPI | 3–5 | P1–P3 |
| **SuAPI 小计** | | | **22–42** | |
| M1 | `suapi-mod-develop/BetterMusket/Mod/` 骨架 + 规则移植（编解码/迁移/容量/射击/种类） + C# 离线单测 | Mod | 2–3 | API 形态确定（可与 P1–P3 并行） |
| M2 | 接入 3 个新特性（注册/注销、错误处理） | Mod | 1–2 | P1–P3 |
| M3 | Windows 游戏内验收 + Android 真机验收 + 联机/存档/回归 + 文档 + `PackMod` 与 `dist/` | Mod | 2–4 | P4、M2、设备就绪 |
| **Mod 小计** | | | **5–9** | |
| **合计** | | | **27–51（约 6–11 周单人）** | |

估算假设：Windows 侧直接复用旧 Mod 的 RVA/前导字节/行为结论（约占宿主工作 30–40%）；Android 侧需重新定位约 10 个函数/类型/偏移（约占宿主工作 50–60%）；有 Android ARM64 真机用于运行时验证。范围浮动：Windows ±30%，Android ±50%。

### 6.2 相比 BetterDispenser 的复杂度对比

- 同为“宿主新增通用特性 + Mod 规则迁移”模式，复用相同特性框架、构建链与 `android_rehydrate.py` 等工具；
- BetterDispenser 新增 3 特性（约 21–38 宿主人日，含 Android 逆向）；BetterMusket 需要覆盖 9 个原版函数与 3 类机制（库存处理、瞄准回写、耐久），宿主工作量略高；
- BetterMusket 的 Mod 规则（状态编码/容量/射击判定）为纯确定性 C# 逻辑，离线单测可复用旧测试用例（2925 状态双射、3232 组旧布局全枚举、25 组容量断言），Mod 侧风险低于宿主侧。

---

## 7. 风险与缓解

| 风险 | 等级 | 说明 | 缓解 |
|---|---|---|---|
| Android 2.5.10.3 常量定位耗时超预期 | **高** | 旧 Mod 只做过 Windows 逆向；需要定位 `SubsystemMusketBlockBehavior`（或 `ComponentMiner.Aim` 通用入口）、`SubsystemProjectiles.FireProjectile`、`ComponentInventory`/`ComponentCreativeInventory` 的 EEType/方法/槽布局、`ComponentMiner.DamageActiveTool`/`ActiveBlockValue`、`MusketBlock.GetDamage`、`FireProjectile` 等 | 先做 Android 锚点勘察（类型名字符串、EEType flags/baseSize/vtable 槽、现有 notes 的 `0x41cc978`/`0x3d18c48`/`0x3338c40` 锚点）；设时间盒；优先设计挂钩通用库存/瞄准入口减少类别耦合；Windows 与 Android 同步实现，禁止空桩 |
| 托管代码内钩子回调触发 NativeAOT 状态问题 | 高 | 旧 Mod 全部在原生 Hook 内用裸指针读写；SuAPI 回调需进入游戏作用域；ProjectileHit 已实际踩到 Android `RhpPInvoke` 转换崩溃（见 `android-nativeaot-notes.md` §5） | 所有从游戏托管函数进入 C 回调、再调用托管函数/Mod 回调的路径，按 D5 做 `RhpPInvoke/RhpPInvokeReturn` 配对转换（Win `0xa82010/0xa82060`，Android `0x2b1f480/0x2b1f4c0`）；回调内尽量不分配、不阻塞；真机复现验证 |
| `OnAim` 预写→回写拦截时序在通用化后出错 | 高 | 依赖线程内 pending 跨原版 `OnAim` → `AddSlotItems` 与 `FireProjectile`；异常路径/多把火枪/连续开火需强制清理；不能在 handler 帧引入分配或破坏库存操作快照记录器 | 保持旧 Mod 的匹配条件（inv/slot/expectedNum2）与线程校验；宿主层集中实现 pending 生命周期与回滚；Host 侧写槽走原版库存函数路径（保留记录器语义）；单机/联机/异常路径探针覆盖 |
| 创造模式 `RemoveSlotItems` 与宿主 action 站点 14 共存 | 中 | 站点 14 位于同一函数函数体 `0x16DBF6`，旧 H7 改写入口前 13 字节 | Phase 0 在 SuAPI 补丁版 exe 上核对前导与站点、做执行验证；若不兼容，改用宿主内部 action observer 监听取代入口 hook（先例：PistonBlocks 复用 action 11） |
| 方块 contents/数据位在 Android 不一致 | 中 | 旧 Mod 仅 Windows 2.5.45.0 验证；Android 为 2.5.10.3 | 探针读取运行时方块表与 `GetLoadState`/`MusketWidget` 语义；必要时由 Mod 经通用查询解析 contents；记录到 `android-nativeaot-notes.md` |
| 联机真实环境未验证 | 中 | 旧 Mod 因商店版单实例限制未实测双端；本机需两台完整版或可用房主+客户端环境 | 列为验收条件；至少做静态调用点在两端的核对（`OnAim`/库存处理在预测与权威路径都会执行）；使用 `GameControl`/自建宿主可按 BetterDispenser 计划中的联机清单复测，无法完成时在报告中明确标注 |
| ARM64 短函数入口改写/对齐问题 | 中 | `GetDamage` 等函数很短；16 字节绝对跳转需足够空间；宿主对 Android 16 KiB 对齐有打包校验 | 优先替换 EEType vtable 槽；必要时用 mmap trampoline；保留原始字节与卸载恢复；`-Werror` 双端构建；检查导出符号与对齐 |
| 多 Mod 共享/规则冲突 | 中 | 新特性为共享机制，同 contents 多 Mod 注册或同时改瞄准行为需明确语义 | 注册表按 contents 引用计数/冲突检测；`start_module` 状态隔离；设计评审确定“同 contents 冲突”行为；双 Mod 探针验证 |
| 版本/ABI/缓存 | 低 | 新 bit 只追加；旧宿主拒绝未知特性；SDK 重建后 NuGet 缓存可能旧包 | 升 SDK 版本并成对重建宿主/SDK/探针/Mod；清理 `~/.nuget/packages/suapi.sdk/<版本>`；核对 `features.tsv`/目录表/`Generate.ps1 since`/README |
| 规则移植偏差 | 低 | 19/5/2 等边界、旧布局迁移、空放消耗规则容易漏 | 直接复用旧单测与 T1–T14 验收矩阵；纯规则 C# 单元测试覆盖 2925 状态双射、3232 旧布局枚举、容量断言 |
| 诊断日志/临时文件残留 | 低 | 旧 Mod 含大量日志/DEV_KIT 代码 | 新 Mod 仅错误输出；测试证据放 `tests/`/`logs/`；发布前清点产物（F 清单） |

---

## 8. 建议推进顺序

1. **确认 §1.3 决策点**（Q1–Q5），特别是保持数据布局与耐久取舍。
2. **Phase 0 设计评审与勘察**：确定三个通用特性的 C# API 草案与双端挂钩点；在 SuAPI 补丁版 Windows exe 上复核 9 个旧 RVA 前导字节；在 Android `libSurvivalcraft.so`（重放 `.hydrated` 后）定位关键 EEType/vtable/字符串锚点。
3. **按特性实现并配探针**：`ItemProcessing` → `ItemAim` → `ItemDurability`，每个特性需通过 Windows/Android 构建与探针验证（正例、非法参数、多 Mod 共享、卸载恢复、与联机重放相关用例）。
4. **Mod 侧并行开发**：先完成纯规则 C# 移植与离线单测；特性就绪后接入并打包。
5. **验收与交付**：按旧 T1–T14 + Android + 联机 + 回归矩阵执行，记录 `tests/`/`logs/`，生成 `[SuAPI]BetterMusket.scmod` 并复制到 `dist/`（需用户明确指令后才进入提交环节）。

---

## 9. 参考索引

- 旧 Mod：`D:\workspace\sc2mod\mods\bettermusket\src\dllmain.cpp`、`docs\development-plan.md`、`docs\test-report.md`、`README.md`、`使用说明.txt`
- SuAPI：`repos\SurvivalcraftSuAPI\source\sdk\README.md`、`catalog\features.tsv`、`catalog\events.tsv`、`catalog\members.tsv`、`catalog\contracts.tsv`、`features\ProjectileHit\*`、`features\PistonBlocks\*`、`features\host.c`、`features\HostSources.ps1`、`source\windows\patch_game.py`、`source\sdk\actions\link_actions.py`、`sdk\actions\events.h`
- 迁移先例：`suapi-mod-develop\BetterDispenser\docs\betterdispenser-suapi-migration-plan.md`、`docs\handover.md`、`docs\android-nativeaot-notes.md`
- 工具与环境：`D:\workspace\SuApiDev\tools\README.md`
