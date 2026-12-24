# PR #17 评审整改方案（MovingBlocks 通用移动方块、实体与库存访问）

> 日期：2026-12-24
> 对象：`suceru/SuAPI/SurvivalcraftSuAPI` PR #17（分支 `feature/sdk-0.3.15-moving-blocks`，当前提交 `12f2ec2`）
> 关联 Mod：`suapi-mod-develop/BetterDispenser`（消费 `MovingBlocks` 的权威端搬运逻辑）
> 目标：逐条解决评审提出的 3 项问题，并完成联机相关场景的宿主侧自查与修正；计划先落盘，再实施与构建验证。

---

## 1. 评审意见归纳

评审（`changes_requested`）提出三项必须处理的问题，并要求自查联机场景：

1. **读档时 EntityAdded 回调内按坐标查询会漏掉当前实体**：`Project` 构造期间 `GameManager.Project` 尚未赋值，宿主 `BlockEntities.TryGet` 忽略事件所属项目，改用全局项目查找，导致读档阶段回调返回 `false`；新放置实体不受影响。要求查询使用当前事件所属项目的方块实体子系统，并保证项目构造期间可查询。
2. **EntityAdded / EntityRemoved 早于原版 Project 事件**：当前双端在 `SubsystemBlockEntities.OnEntityAdded/OnEntityRemoved` 返回后立即回调 Mod，此时排在其后的其它子系统尚未收到通知；要求在全部组件与子系统完成通知、原版 `Project.EntityAdded/EntityRemoved` 触发时派发。
3. **SDK 新增方法无法按成员名绑定，目录生成版本错误**：
   - 本次新增 23 个方法记录的 `members.tsv` `name` 列写入了带参数签名的名称（如 `GetSlotValue(int)`），`[SuAPILink("Game.IInventory.GetSlotValue")]` 查找失败报 `SUAPI002`；`id` 保留签名，`name` 只写成员名。
   - `Generate.ps1` 的 `Gameplay.cs`（0.3.11.0）规则先于新增成员规则匹配，重新生成时会把新增库存成员标为 0.3.11.0；需优先精确匹配新增成员并标为 0.3.16.0。
   - `members.tsv` 中原版 `IInventory` 成员映射仍为 `pending`；`events.tsv` 缺少 `MovingBlocks` 新增事件。
4. **联机场景自查**（评审结尾要求）。

---

## 2. 根因与静态证据

### 2.1 问题 1：项目查找来源

- `moving_blocks_adapter.c:block_entity_at` 通过 `gs_current_project(image)` 读取 `GameManager` 静态项目槽，再查找 `SubsystemBlockEntities` 字典。
- Windows 2.5.45.0：`GameManager.LoadProject`（`0x14022FCA0`）先用 `Project` 类型 `0x26CB5B8` 构造项目，构造完成后才写入当前项目槽；`Project` 构造函数（`0x1400CDE20`）先创建并加载全部子系统，再创建/加载存档实体。
- Android 2.5.10.3：`Project` EEType `0x4046060`，`Dispose` `0x2C9C440`；同样先构造项目再赋给 `GameManager`。
- 因此读档期间实体加入回调已由原版子系统登记进方块实体字典，但全局项目槽为空。事件本身已经携带项目对象（见 2.2），应改用事件所属项目。

### 2.2 问题 2：实体通知时序（双端已定位）

- Windows `Project.AddEntity` `0x1400CE6D0` 在登记字典、置 `Entity.IsAddedToProject` 后尾跳到 `0x1400CF000`；`Project.RemoveEntity` `0x1400CE750` 在注销字典、清标志后调用 `0x1400CF120`。
  - `0x1400CF000`：遍历实体组件虚槽 `+0x30` → 遍历 `Project.Subsystems`（`+0x18`）虚槽 `+0x30` → 触发 `Project.EntityAdded`（`project+0x28`）→ 触发 `Entity` 事件（`entity+0x20`）。
  - `0x1400CF120`：遍历组件/子系统虚槽 `+0x38` → 触发 `Project.EntityRemoved`（`project+0x30`）→ 触发 `Entity` 事件（`entity+0x28`）。`RemoveEntity` 在此之后才执行组件释放。
  - 两者前导 16 字节相同：`41 56 57 56 55 53 48 83 EC 20 48 8B F1 48 8B DA`，不含 RIP 相对指令，可走现有 `gs_hook_install`。
- Android `Project.AddEntity` `0x2C9BB10` 尾跳到 `0x2C9C520`；`Project.RemoveEntity` `0x2C9BBA0` 调用 `0x2C9C6C0`。两个通知函数前导 16 字节相同：`FD 7B BB A9 F3 D3 01 A9 F5 DB 02 A9 F7 E3 03 A9`，不含 PC 相对指令，满足 Android 16 字节钩子要求。
- 当前宿主替换 `SubsystemBlockEntities` 的 EEType 虚表槽 `+0x30/+0x38`，只在单个子系统返回后触发，既早于其它子系统，又依赖类型槽替换。

### 2.3 问题 3：目录与生成器

- `members.tsv` 新增的 `BlockEntities.TryGet`、`Pickables.Add` 与 21 个 `IInventory`/`ComponentInventory`/`ComponentCreativeInventory` 方法共 23 行，`name` 列均含参数签名；`Generator/LinkGenerator.cs` 使用 `row[2] + "." + row[3]` 作为绑定名，故别名查找失败。
- `Generate.ps1` 中 `source/sdk/updates/Gameplay.cs` 的 `0.3.11.0` 分支在新增的 `MovingBlocks`/库存 0.3.16 分支之前；且现有 `ActiveSlotIndex` 属于 0.3.11.0，不能简单按类型前缀整体提前。
- 游戏端 `members.tsv` 行按生成器规则：当 API 侧存在同名成员时，应将 `windows/android` 置为 `mapped`、`related` 指向 API 全名（如 `Game.IInventory.GetSlotValue`）。`events.tsv` 没有 `SuAPI.MovingBlocks.*` 的 5 条事件说明。

### 2.4 联机自查结论

- **宿主事件在客户端也会触发**：
  - 2.5.45 的 `SubsystemMovingBlocks.Load` 按 `NetworkRole != Client(2)` 设置网络复制标志（`+0xB1`）；网络客户端收到移动组时经 `0x14033EE00 → 0x140320A90 → SubsystemMovingBlocks.AddMovingBlockSet(0x140320C40)` 应用，因此 `MovingBlockSetAdded/Removed` 钩子会在客户端触发。
  - 网络客户端生成实体时经 `0x14033DF00 → Project.AddEntity(0x1400CE6D0)` 加入项目，因此 `EntityAdded/Removed` 会在客户端触发。
  - 客户端对本地库存/世界的直接写入不是服务端权威状态，会被服务端同步覆盖；若 Mod 在客户端对已由服务端回填的库存再次执行恢复/掉落，会产生本地残留状态、错误日志或幽灵掉落物。
- **`Pickables.Add` 在客户端不安全**：原版 `SubsystemPickables.AddPickable` 在服务端经 `PickableAdded` 回调分配 NetId 并复制；客户端调用只会生成本地实体，服务端无从知晓，可能形成幽灵物品/不同步。SDK README 已声明“在权威世界生成掉落物”，但当前 C 适配器没有校验权威端。
- **读档/联机世界构建共用问题 1 路径**：网络客户端构建项目/加载实体时全局项目同样不可依赖；改用事件所属项目可同时覆盖。
- **结论**：宿主应保留与游戏一致的跨端事件（可用于观察），但必须在事件负载中提供权威标识，并对生成世界掉落物的 `Pickables.Add` 做权威端校验；业务 Mod 仅在权威端修改库存/掉落。

---

## 3. 解决方案设计

### 3.1 宿主 C 适配器（`MovingBlocks/native`）

1. **改用原版项目实体通知函数派发实体事件**
   - Windows 新增钩子：`PROJECT_ENTITY_ADDED_NOTIFY_RVA = 0xCF000`、`PROJECT_ENTITY_REMOVED_NOTIFY_RVA = 0xCF120`。
   - Android 新增钩子：`0x2C9C520`、`0x2C9C6C0`。
   - 钩子函数先调用原版通知（经 trampoline），再以 `project`（`rcx/x0`）与 `entity`（`rdx/x1`）派发 `moving_blocks_on_entity`；移除在 `RemoveEntity` 释放组件之前完成。
   - 删除 `SubsystemBlockEntities` 虚表槽替换及原始函数指针保存/恢复逻辑，统一走 `gs_hook_install/uninstall`，安装失败全部回滚，卸载按引用计数恢复。
   - `image_supported` 增加新 RVA 边界检查；记录前导字节与 RVA 到 `MovingBlocks/README.md` 与 BetterDispenser Android 笔记。

2. **项目上下文与 `BlockEntities.TryGet`**
   - 增加派发期项目上下文 `dispatch_project`（支持嵌套派发保存/恢复，派发结束清零）；不再依赖 `GameManager.Project`。
   - `MovingBlockSetAdded/Removed` 从钩子传入的 `SubsystemMovingBlocks` 的 `Subsystem.Project`（`+0x08`）取得项目；实体事件直接使用通知参数 `project`。两者都回退到当前项目仅用于异常兼容。
   - `block_entity_at(image, project, x, y, z)` 显式使用传入项目查找子系统；`find_inventory` 使用 `active_project(image)`（派发上下文优先）。
   - 确认 `project_subsystem` 在项目构造期可用（`Project` 构造函数先为子系统设置 `Project` 再加入列表并加载，随后才加载实体）。

3. **权威端识别与联机保护**
   - 读取 `GameManager` 网络角色静态槽：Windows `NETWORK_ROLE = 0x2D9690C`、Android `0x4018414`，`NETWORK_CLIENT = 2`（与 `world_access.c` 已验证常量及原版 `SubsystemMovingBlocks.Load` 的判定一致）。
   - `project_is_authority(image)`：`NetworkRole != 2` 为权威端（单机/房主/无头宿主），`== 2` 为网络客户端。
   - `suapi_moving_block_set_event` 增加 `int32_t authority`（置于 `z` 后，指针仍保持 32 字节偏移）；`suapi_moving_entity_event` 复用原 `reserved` 槽改名为 `authority`，保持结构体大小与布局稳定。
   - `add_pickable`：在游戏作用域内解析当前/派发项目；非权威端报告错误并返回新增状态 `SUAPI_MOVING_BLOCKS_READ_ONLY = -7`，不调用原版 `AddPickable`；权威端保持原版调用（由游戏网络层复制）。`add_pickable` 同时改从派发项目解析 `SubsystemPickables`，使读档实体回调期间的调用可用。
   - `project_lifecycle(BeforeDispose)` 在派发深度为 0 时清零项目上下文与借用句柄。

4. **复杂场景保护**
   - 嵌套事件派发用局部保存的旧项目/深度，不污染外层回调的查询上下文。
   - 事件处理异常继续由 C# 侧逐处理器捕获报告，不阻断其它模块/原生流程。
   - 卸载 `OnUnload` 使用现有 `ReleaseMovingBlocks` 清理 C# 静态事件；宿主最后一个模块停机时恢复全部 5 个钩子（`IsBlockMovable`、移动组 Added/Removed、实体通知 Added/Removed）。

### 3.2 SDK C# API（`MovingBlocks.cs`）

- `MovingBlockSetEventArgs.IsAuthority`、`EntityEventArgs.IsAuthority`（`bool`）：说明单机/房主为 `true`，网络客户端为 `false`；客户端仍收到原版复制驱动的观察事件；修改权威库存/掉落物的业务逻辑须判断该属性。
- 原生结构体同步 `Authority` 字段并传入事件参数；`MovingBlocks.StatusReadOnly = -7` 与对应错误消息。
- `Pickables.Add` 文档与错误消息明确“仅权威端可调用，客户端调用抛出 `InvalidOperationException`”。
- XML 文档更新实体事件时机为“全部组件/子系统通知及原版项目事件后”，并更新 `MovingBlockSetAdded/Removed` 在客户端同样派发的说明。

### 3.3 目录与生成器

- `members.tsv`：
  - 修正本次新增 23 个方法行的 `name` 列为纯成员名，保留 `id` 重载签名。
  - 新增 `MovingBlockSetEventArgs.IsAuthority`、`EntityEventArgs.IsAuthority` 行，并更新 `MovingBlocks.cs` 行号。
  - 按生成器规则把 `Game.IInventory` 中现已存在 API 映射的 9 个成员，以及 `Game.ComponentInventory`、`Game.ComponentCreativeInventory` 对应新增成员的 `windows/android` 置为 `mapped`、`related` 指向 API 全名（保留 `ActiveSlotIndex` 等旧映射与 `DropAllItems`/`Project` 等仍为 `pending` 的行）。
- `Generate.ps1`：
  - 定义本次新增库存成员的精确名单（3 个类型 × 9 个成员名），在 `Gameplay.cs` 的 0.3.11.0 分支之前优先判定为 `0.3.16.0`，保持 `ActiveSlotIndex` 与其它旧成员版本不变；移除末尾宽松前缀规则。
- `events.tsv`：新增 5 条 `SuAPI.MovingBlocks.*` 事件行（`IsBlockMovable`、`MovingBlockSetAdded`、`MovingBlockSetRemoved`、`EntityAdded`、`EntityRemoved`），写明时机（项目事件后、客户端同样触发）、参数、顺序、权威语义、生命周期与来源。
- `contracts.tsv`、两份 `README.md` 同步权威校验、事件时机、钩子 RVA 与前导字节说明。

### 3.4 BetterDispenser（Mod 侧，工作区）

- `DispenserPistonCarry.cs`：`OnSetAdded/OnSetRemoved/OnEntityAdded` 首先检查 `args.IsAuthority`，非权威端不暂存、不清槽、不恢复、不掉落；`IsBlockMovable` 为纯规则保持两端一致。
- 更新探针（`MovingBlocksProbe`、`PcReworkTest`）记录/校验 `IsAuthority`（不进入发布包）；构建前按 B6 更新 SDK 0.3.16 引用、清理 NuGet 缓存并确认本地源。
- 更新 Android/交接文档中的新钩子常量、权威端说明与旧虚表方案废弃说明。

---

## 4. 复杂与联机场景矩阵

| 场景 | 处理方式 | 验证 |
|---|---|---|
| 读档加载已有发射器，`EntityAdded` 内 `BlockEntities.TryGet` | 用通知传入项目查找字典，项目构造期全局槽为空仍可命中 | 双端人工：读入已有发射器存档 + 新放置，同格查询成功且信息一致 |
| 放置/拆除容器，事件顺序 | 钩子挂在项目实体通知函数，全部组件/子系统通知后才派发；移除在组件释放前 | 双端人工比对调用顺序与登记状态 |
| 相邻同类容器、移动组多个容器、推链 | 沿用 Mod 按 Token+源格+精确目标格配对；宿主提供正确 Token/Position 与权威标识 | 人工场景回归 |
| 移动途中保存/退出重进 | Mod 侧 `AllowSave`/生命周期处理；宿主保存阶段提供项目上下文查询 | 人工回归（BetterDispenser） |
| Mod 卸载恢复 | 最后一个模块卸载恢复 5 个钩子；C# 静态事件清空；失败保留报告 | 静态检查 + 人工多 Mod 卸载 |
| 非权威客户端收到移动组/实体事件 | 事件照常派发且 `IsAuthority=false`；Mod 权威判断后不修改本地库存 | 人工双端联机 + 探针日志 |
| 非权威客户端调用 `Pickables.Add` | 返回 `StatusReadOnly` 并向 `Console.Error` 抛出 `InvalidOperationException`，不产生本地幽灵掉落物 | 探针/单机模拟权威判定 + 双端确认 |
| 权威端/单机 `Pickables.Add`（读档实体回调内） | 使用派发项目解析 `SubsystemPickables`，原版 `AddPickable` 正常复制 | 人工掉落物生成/同步 |
| 嵌套派发/查询 | `dispatch_project` 入栈恢复；借用句柄代际按派发根管理 | 代码审查 + 最小探针 |
| 客户端世界构建/网络生成实体 | 与读档共用事件项目上下文；不依赖 `GameManager.Project` | 双端加入/实体生成日志 |
| 多 Mod 共享、卸载失败重试 | 钩子引用计数、状态表按模块维护；安装/恢复失败显式报告并保留重试 | 现有机制回归 |

---

## 5. 验证与交付步骤

1. 修改宿主/适配器、SDK、目录、文档与 BetterDispenser。
2. 静态校验：
   - 核对双端新钩子前导字节与二进制一致（脚本比对）。
   - 检查 `members.tsv` 本次 23 个方法 `name` 列、新增 `IsAuthority` 行与游戏映射；检查 `events.tsv` 5 条事件行。
   - 以临时 Mod 编译验证 `[SuAPILink("Game.IInventory.GetSlotValue")]` 别名与直接调用均可编译（不进入交付产物）。
   - 检查宿主 diff 不含 Mod 专属规则/内容 ID/名称（D0）。
3. 构建验证（输出目录均预先不存在）：
   - `BuildModSdk.ps1` → SDK 0.3.16（如使用默认 `build/release/SDK`，先移走旧目录，清理 NuGet 缓存并确认本地源）。
   - `BuildWindows.ps1`、`BuildAndroid.ps1`（双端 C `-Wall -Wextra -Werror`、符号导出、Android 16 KiB 对齐）。
   - BetterDispenser 与探针 `dotnet build` / `PackMod`（更新 SDK 引用与缓存）。
4. 准备测试环境并交由人工执行双端与联机验收：读档查询、新放置、拆除、顺序核对、客户端 `IsAuthority`、`Pickables.Add` 拒绝/权威生成、移动发射器携带库存与存档重进；智能体不自行执行游戏内/真机测试，也不以静态结果宣称运行验收通过。
5. 清理临时编译工程/日志/探针产物，确认 `dist/` 仅含交付物；未经用户明确指令不执行 `git commit` / `git push`。

---

## 6. 已知限制与风险

- `Generate.ps1` 在本机缺少 `assets/SCOrigin2.5.10.0` 与基线旧 Mod 参考树，无法完整重放生成器；将按其规则手工同步并做一致性脚本核对（必要时由维护者环境复跑确认）。
- 真实双端联机行为（宿主/客户端的移动组顺序、库存状态同步时机）仍需人工在两台完整版设备上验证；静态分析只能确认钩子路径与权威判定。
- Android 新钩子地址已由 `libSurvivalcraft.so` 反汇编确认，仍需真机验收；若宿主运行版本与预期不符，钩子安装会按前导字节校验失败并显式报告。
---

## 7. 实施与验证记录（2026-12-24）

- 已按本计划完成宿主/SDK、目录、文档与 BetterDispenser 修改；未执行 `git commit` / `git push`。
- 静态验证：
  - 双端新旧钩子前导字节与 `Survivalcraft.exe` / `libSurvivalcraft.so` 逐字节比对通过（Windows 通知 `0xCF000/0xCF120`、Android `0x2C9C520/0x2C9C6C0` 及原有 3 个钩子）。
  - `members.tsv` 14 列、`events.tsv` 12 列、`contracts.tsv` 5 列结构合法；23 个新增 API 方法 `name` 已为纯成员名；27 个新增库存成员版本为 `0.3.16.0`；原版 `IInventory`/`ComponentInventory`/`ComponentCreativeInventory` 可得 API 成员映射均为 `mapped`；`events.tsv` 含 5 条 `SuAPI.MovingBlocks.*` 事件。
  - 临时 Mod 编译验证：直接调用 `inventory.GetSlotValue(0)` 与 `[SuAPILink("Game.IInventory.GetSlotValue")]` 别名均编译成功（0 警告/0 错误），且 `EntityEventArgs.IsAuthority` 可用。
  - `Generate.ps1` 语法解析 0 错误（缺少 `assets/SCOrigin2.5.10.0` 与旧 Mod 基线树，未完整重放生成器）。
- 构建结果：
  - `BuildModSdk.ps1`、`BuildWindows.ps1`、`BuildAndroid.ps1` 全部退出码 0。
  - BetterDispenser `dotnet build -t:PackMod` 退出码 0（双端 native 打包）；`MovingBlocksProbe` 等 5 个探针编译通过，探针 `PackMod` 通过。
  - 最终产物 SHA256：
    - SDK：`630E00000CEB6AD159D149E87AE398B79C1694E0F0BF850816B8BCDA8E9679AF`
    - Windows `SuAPI.WindowsHost.dll`：`C0CEAFDAEBF86C7CF21030B42122005B1E61656C9F5C25CC61EEFBD974E1DEAD`
    - Android `SuAPI.Apk`：`874283E4921541D4D136FBA96C92A1E57DD7B6735ACAEA1D4478E8CD63B043EE`
    - BetterDispenser `.scmod`：`FF851627DCC37ADB7795D4F9A39D06596309F5C6048BB0BD7FF1AD48B1FBDABA`（`dist` 与 `bin\Release` 一致）
    - MovingBlocksProbe `.scmod`：`A14D968EDD652ED7A4C44F3A833BC5F4060AEE2B7E430B35CB4B0E67F6A2B315`
- 测试环境准备：
  - 备份目录：`%TEMP%\SuApiDev-pr17-backup-20261224-2345`（含 Windows `Worlds`、`Settings.xml` 与 Android 原 `Mods`）。
  - Windows：已部署新版宿主与 `BetterDispenser`、`MovingBlocksProbe` 到 `build\release\Windows\Mods`，并已启动 `SuAPI.exe`（探针加载成功，stderr 为空）；等待人工测试。
  - Android：已备份原 Mods；因 `adb install -r` 需要设备端确认，未强行替换设备 APK/Mods，需人工确认后安装 `build\release\Android\SuAPI.Apk` 并部署产物。

---

## 8. 活塞伸缩中途退出导致发射器物品消失：分析与修复（2026-12-25）

### 8.1 根因（基于原版 2.5.45.0 行为、存档与运行日志）

1. 原版 2.5.45.0 活塞开始移动时，`MovePiston` 在 `AddMovingBlockSet` 后经 `SubsystemTerrain.ChangeCell` 清除源格，源发射器实体被 `Project.RemoveEntity` 移除；移动结束 `StopPiston` 才在目标格重新创建方块和空发射器实体（`MovingBlocksProbe` 日志：Added 后源格 `entity removed`，Removed 后目标格 `entity added`）。
2. 未完成移动只由 `SubsystemMovingBlocks.Save` 写入 `Project.xml` 的 `MovingBlockSets`（Position/TargetPosition/Speed/Blocks 等，World3/World5 存档可见），不包含方块实体库存；`SubsystemMovingBlocks.Load` 在实体构造前调用 `AddMovingBlockSet`，读档时 Added 事件的 `Position` 是存档中的中途位置，源格此时没有方块实体。
3. 旧 `DispenserPistonCarry` 把已清空的源库存仅保存在内存 `_entries`，并在 `ProjectLifecycle.BeforeSave` 调用 `RecoverAll("before save")`，经 `Pickables.Add` 把物品掉落到源格；随后 `AllowSave` 看到空记录允许保存。World5 存档证实：保存时 `Dispenser` 实体 `Slots` 为空，源格附近 `(-4.36,66,-105.51)` 多出一枚盐硝 `Pickable`（源格 `(-5,66,-106)`）；重新进入后移动组停止生成的新发射器为空，物品从发射器中消失。
4. 重进时 `SubsystemMovingBlocks.Load` 触发 `MovingBlockSetAdded`，旧 Mod 按中途 `Position` 计算源格并查询 `BlockEntities.TryGet`，得到错误坐标（日志 `(-10,66,-106)`、`(-7,66,-106)`）并报无库存；原有内存记录已随旧进程消失，无法恢复。

### 8.2 修复

- 宿主/SDK 通用新增：
  - `MovingBlocks.GetActiveSets()`：返回活动移动组的值快照（Token/Position/TargetPosition/Blocks/IsAuthority），用于读档后把 Mod 暂存记录重新绑定到原版重建的活动移动组；`MovingBlockSetEventArgs` 新增 `TargetX/TargetY/TargetZ`（`MovingBlockSet.TargetPosition` +0x6C）。
  - `GameControls.WorldDirectory()`：双端返回当前世界目录（`Project.xml` 所在目录）的绝对系统路径；`BRIDGE_WORLD_DIRECTORY` 追加在枚举末尾，经 `SubsystemGameInfo.DirectoryName` + 原版 `Storage.GetSystemPath` 解析。
- BetterDispenser：
  - 删除 `BeforeSave` 丢弃到源格的逻辑；改为世界目录附属文件 `BetterDispenser.carry.xml` 持久化暂存库存，`StageSave` 写临时文件、`FinishSave` 绑定保存后的 `Project.xml` SHA-256 提交、`FailSave` 撤销；使用队列区分前后台异步存档快照。
  - 重新进入世界后首个 `BeforeSimulation` 在实体与移动组存在时读取附属文件，校验 `Project.xml` 哈希，用 `GetActiveSets()` 按 `Position/TargetPosition/Blocks` 哈希匹配原版读档重建的活动移动组并恢复 Token；仍按原版 `Removed` → `EntityAdded` 顺序恢复目标发射器库存。
  - 读档期间 `MovingBlockSetAdded` 不再按中途 `Position` 查询源格；仅在真实游戏运行期事件中按源格携带库存。匹配失败、超时、哈希不匹配、附属文件写入失败均明确错误输出并在可行时经 `Pickables.Add` 回退到源格；无法准备/暂存持久化数据时继续通过 `AllowSave` 否决保存。
- 文档/目录：更新 SDK/MovingBlocks README、contracts/events/members、Generate.ps1 版本规则，以及 BetterDispenser README、handover、Android NativeAOT 笔记 §8。

### 8.3 构建与产物（2026-12-25）

- `BuildModSdk.ps1`、`BuildWindows.ps1`、`BuildAndroid.ps1` 均退出码 0；BetterDispenser 与 5 个探针 `PackMod` 均退出码 0（0 警告 / 0 错误）。
- SHA256：
  - SDK `SuAPI.SDK.0.3.16.nupkg`：`36BD52D9C60ECB70DFF53E7AE0A677F112FE6D157484E1BEE76343A321D23828`
  - Windows `SuAPI.exe`：`DD5F9985AB145F8CB3F3DB10C3E9FC10FC4272498FA164B586FBE649FE178F09`
  - Windows `SuAPI.WindowsHost.dll`：`C5B9DACEE701B1BB74351AD133C31E17F38DD06EF58E61E806BA622EE3AF4437`
  - Windows `SuAPI.GameBridge.dll`：`FAFDB6DD69C58F7574554FCF8E03813D029D8572C00FADEB6684C3A2F6F68CBE`
  - Android `SuAPI.Apk`：`98349DE69604DC3DE1CDECB535548446EEEE5005AF1D663791191A8AE0568DA3`
  - BetterDispenser `.scmod`：`B0D11C996A4C523EAFBC93D8F2B8996028E305F52AE28960A06838B56B8B6093`（`dist` 与 `bin\Release` 一致）
  - MovingBlocksProbe `.scmod`：`7D94A4BB5601BA39D84D07DA3288196EDF3E841D651746514789EF7D6A8A3F3A`
- 测试环境：
  - Windows 新备份：`%TEMP%\SuApiDev-carry-backup-20261225`（`Worlds`、`Settings.xml`）；已部署新宿主与 `BetterDispenser`、`MovingBlocksProbe` 到 `build\release\Windows\Mods`，已启动 `SuAPI.exe`，日志重定向至 `%TEMP%\SuApiDev-carry-20261225\win-out.log` / `win-err.log`，等待人工按“发射器放入物品 → 活塞伸缩中途 Quit → 重新进入”步骤验收。
  - Android：已备份设备外部 `Mods` 到 `%TEMP%\SuApiDev-android-carry-backup-20261225-002039\Mods`；新 APK 安装仍在设备端确认阶段，未替换设备 APK/Mods，需人工确认后安装并部署产物。

