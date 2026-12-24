# Android 2.5.10.3 NativeAOT 静态分析笔记

> 用途：Phase 1 及后续 Phase 3/5 定位 Android 2.5.10.3（`libSurvivalcraft.so`，.NET 11 NativeAOT，ReadyToRun 头版本 26.1）的 EEType 与函数 RVA。
> 脚本：`scripts\android_rehydrate.py`（见下）。

## 1. 关键事实：EEType 在 `.hydrated`，启动时由 dehydrated 数据重放生成

- `libSurvivalcraft.so` 的 `.hydrated`（VMA `0x3e11170`，大小 `0x7f0cd8`）是 BSS，文件中没有内容。
- ReadyToRun 头位于文件偏移 `0x3d7d9e8`（VMA `0x3d859e8`），SectionType `0xcf`（207，DehydratedData）：
  - `ModuleInfoRow.Start` = `0x20af003`（原文件偏移 = VMA，位于 `.rodata`），`Length` = `0x40d9a3`。
  - 头 8 字节：`int32 relptr dest`（`0x20af003 + 0x01d6216d = 0x3e11170`），随后 `int32 length = 0x3fe5df`；命令流从 `+8` 开始到 `blob + length = 0x24ad5e2`；其后为 fixup 表（4 字节 relptr，直到 blob + `0x40d9a3`）。
- 命令格式与 dotnet/runtime `release/11.0` 的 `DehydratedDataCommand`/`StartupCodeHelpers.RehydrateData` 一致：
  - `cmd = b & 7`，`payload = b >> 3`；`payload >= 29` 时读取 `payload - 28` 个额外字节（小端）再加 28。
  - opcode：0 Copy，1 ZeroFill，2 RelPtr32Reloc（+4），3 PtrReloc（+8，绝对指针），4 InlineRelPtr32Reloc（每次流内 4 字节；目标槽 4 字节 relptr），5 InlinePtrReloc（每次流内 4 字节；目标槽 8 字节绝对指针）。
  - **注意 4/5 不可写反**（最初写反导致 hydrated 内容整体错位）。
  - `ReadFixup(addr) = addr + *(int32*)addr`。
- `scripts\android_rehydrate.py` 重放该流写出 `logs\android_hydrated.bin`（VMA 与内容一一对应，末尾 `pDest` 恰好等于 `0x4601e48`）。
- 校验： hydrated 中 `0x4229d00`（`STRING_TYPE`）头为 comp=2/flags=0xd004/baseSize=0x16；`0x4207ac0`（`LabelWidget`）baseSize=0x1f0 与 Windows 一致；`0x4204a68`（SubsystemTerrain）等均与 Windows EEType 结构匹配。
- SuAPI 的 Android 链接补丁（`link_android.py`）只移动**文件偏移** `p_offset`（在 `END_RX=0x3ce69b0` 处插入 0x4000 页），不改变任何 VMA；因此上述 RVA 对打过 SuAPI 补丁的镜像依然有效。

## 2. 已定位的 Android 2.5.10.3 常量（Phase 1）

| 项 | 值 | 依据 |
|---|---|---|
| EEType `Game.Projectile` | `0x4204380` | flags 0x5100 / baseSize 0xe8，基类 `0x4203db8`（WorldItem，flags 0x5000/baseSize 0x40），与 Windows Projectile（baseSize 0xe8 / WorldItem baseSize 0x40）一致；WorldItem 仅两个子类（`0x4203e08` baseSize 0xa8 与 `0x4204380`） |
| EEType `Game.SubsystemBlockBehavior` | `0x41f7110` | flags 0x5100 / baseSize 0x28，基类 `0x4046118`（Subsystem），vtable 槽 +0x60..+0x110 为一组 ILC 空方法 stub，53 个 derived EEType（baseSize 0x28..0xc0） |
| `SubsystemBlockBehavior.OnHitByProjectile` 基实现 | `0x3267170` | EEType `0x41f7110` vtable 槽 +0x100（与 Windows 槽位一致）；16 字节空方法 `stp x29,x30,[sp,#-0x10]!; mov x29,sp; ldp x29,x30,[sp],#0x10; ret`；53 个派生类型中 49 个继承该槽，4 个重写（`0x32706a0/0x326c040/0x326ee60/0x326b040`） |
| 调用点（SubsystemProjectiles.Update 内命中方块行为） | `0x33391d4..0x33391ec` | `x0=behavior`（行为列表元素），`x1=[x29,#0x560]`/`x2=[x29,#0x568]`（16 字节 CellFace 按值传 x1:x2），`x3=x20`（WorldItem）；`ldr x10,[x0]; ldr x10,[x10,#0x100]; blr x10` |
| WorldItem 字段偏移 | Value `+0x10`、ToRemove `+0x18`、OwnerEntity `+0x38` | 与 Windows 一致；`events.h` 已有 `+0x10`/`+0x38`，LOSS_SITES 已有 ToRemove `+0x18`（`strb` 0x18） |

## 3. 已定位于 Phase 1 的其它参考

- `SubsystemTerrain` EEType `0x4204a68`（baseSize 0xc8/flags 0x5104），与 Windows `0x271d7d0` 各项一致。
- `Game.SubsystemProjectiles` 尚未定位；Phase 3/5 需定位其 EEType（可按基类/字段特征与 `SubsystemProjectiles.Update` 引用反查；Android Update 区域 `0x3337000..0x333b000`，action 站点 `0x3339250`、`0x333A56C`、`0x333A4C0`、`0x333A354` 为已知锚点）。

## 4. Phase 3（PistonBlocks）已定位常量（历史方案，已按 PR #15 评审废弃）

> 旧 `PistonBlocks` 宿主特性已删除；新通用 `MovingBlocks` 的常量见 §8。下述旧方案常量仅作历史参考，其中 `ComponentBlockEntity` / `ComponentInventoryBase` / `IsBlockMovable` 等仍被新方案复用。

| 项 | 值 / 说明 |
|---|---|
| `ComponentInventoryBase` EEType | `0x41cc978`（flags 0x5144 / baseSize 0x58，基类 `0x4045d90` Component）；vtable `+0x40` = `Load` `0x3128e00`，`+0x48` = `Save` `0x31290a0` |
| `ComponentBlockEntity` EEType | `0x41cb6b0`（flags 0x5100 / baseSize 0x30，基类 `0x4045d90`）；vtable `+0x40` = `Load` `0x310ca80`（仅读 Coordinates 到 +0x18..+0x20），`+0x48` = `Save` `0x310cad0` |
| `ComponentDispenser` EEType | `0x41cbf98`（flags 0x5104 / baseSize 0x88，基类 ComponentInventoryBase；仅覆盖 vtable `+0x40` Load `0x311c820`，内部先 `bl 0x3128e00`，再把 ComponentBlockEntity 存到组件 `+0x70`）；`Dispense` = `0x311c640` |
| `DispenserElectricElement` EEType | `0x41fd210`（flags 0x5100 / baseSize 0x48，基类 `0x41fcf40` ElectricElement）；vtable `+0x38` = `Simulate` `0x32adeb0`（与 Windows `0x2715F88` / `0x302B60` 对应）；PistonBlocks 在 Load 返回前同步回填，因此无需再挂 Simulate |
| `SubsystemPistonBlockBehavior.IsBlockMovable` | `0x328ee80`（由 MovePiston 在 `0x328dd38`、`0x328e0e4` 调用；确认与 Windows 相同的 0xD8→0 / 0xE3→1 与 contents 特判逻辑）；前导 16 字节 `fd7bbca9 f3d301a9 f5db02a9 f71f00f9` |
| `SubsystemPistonBlockBehavior.MovePiston` | `0x328d7c0`（action 站点 `0x328df54`/`0x328e3d4` 位于其内）；前导 16 字节 `ffc307d1 fd7b01a9 e827186d ea2f196d` |
| Component/Entity 布局 | 组件 `+0x08` = Entity；`ComponentBlockEntity` `+0x18..+0x20` = Coordinates；Entity `+0x18` = `DynamicArray<Component>`（对象 `+0x08` 数组、`+0x10` count、`+0x14` version；数组合法长度 `+0x08`、数据 `+0x10`）；与 Windows 相同 |
| Windows 对应常量 | `ComponentInventoryBase` EEType `0x26E5B60`、`ComponentBlockEntity` EEType `0x26E4898`、`ComponentDispenser` EEType `0x26E5180`；`IsBlockMovable` `0x2E4280`、`MovePiston` `0x2E2720`、`ComponentInventoryBase.Load` `0x17C980`；`DispenserElectricElement` EEType `0x2715F88`、`Simulate` `0x302B60` |

> PistonBlocks 实现取舍（PR 修复后）：`ComponentInventoryBase.Load` 钩子先调原版 Load，再读取 `values` 字典的 `Coordinates`（Android getter `0x3BCF840(values, image+0x3E3A6F8)`，Windows getter `0x9717A0(values, out, image+0x2CD3BE0)`；来源分别为 `ComponentBlockEntity.Load 0x310CA80` 与 Windows `0x15E720`）。源容器由 `ComponentBlockEntity` `+0x18..+0x20` 坐标记录，与移动事件编号、组件 EEType 一起配对；两侧组件均用强 GC 句柄持有。单一配对在 Load 内立即回填，多容器/延迟 Load 在 MovePiston 返回或后续 tick 按一致位移矢量配对；超过 1200 tick 仍未配对时把槽位回滚写回源组件并记录错误，不静默丢弃。Mod 动作过滤器先于宿主内部观察器执行，观察器不会改变过滤器看到的原始库存（事件 11 `DROP_ALL` 仍由宿主内部观察器拦截）。`tick_module` 同时负责安全关窗、延迟配对与超时回滚。


## 5. 运行期发现：从托管代码内挂钩的回调必须做 P/Invoke 转换（2026-12-23）

- 现象：Android 真机 `ProjectileHit` 回调进入 C# 后调用 `hit.ReadCell` 触发 `Fatal signal 6 (SIGABRT)`；宿主 C 日志定位到 `read_cell_cb` 调用 `game->enter`（即 `RhpReversePInvoke` `0x2b26fc4`）时崩溃。
- 原因：`SubsystemBlockBehavior.OnHitByProjectile` 是在游戏托管代码（`SubsystemProjectiles.Update`）中直接调用的；补丁跳转到 C 时线程仍处于游戏运行时的 managed/cooperative 状态。`game->enter/leave` 对应 `RhpReversePInvoke/RhpReversePInvokeReturn`，要求线程已处于 native/preemptive 状态（宿主已有 `interactionhook.c`、`projecthook.c`、`uihooks.c` 都是在 P/Invoke wrapper 的 native 态中调用）。
- 修复：在 `projectile_android.c:hit_handler` 中直接调用游戏 NativeAOT 的 `RhpPInvoke`（`image + 0x2b1f480`）与 `RhpPInvokeReturn`（`image + 0x2b1f4c0`），向 `RhpPInvoke` 传入 0x28 字节、16 字节对齐的零初始化 transition frame，先转换到 native 态，再分发 Mod 回调并让 `ReadCell/ChangeCell/Consume` 走 `game->enter/leave`，返回前 `RhpPInvokeReturn`。真机验证读取、写入与 Consume 均正常（见 `tests/android-runtime-verification.md`）。
- Windows 对应：Windows 2.5.45.0 的 stock P/Invoke wrapper（如 `0x80E80`）在调用原生函数前调用 `RhpPInvoke` `0xa82010`、返回后调用 `RhpPInvokeReturn` `0xa82060`；`projectile_windows.c:hit_handler` 采用同样 0x28 字节 frame 做转换（待 Windows 运行验证）。


## 6. Phase 5（GameEffects）已定位常量

| 项 | 值 / 依据 |
|---|---|
| `SubsystemProjectiles.Update` 入口 | `0x3338c40`；前导 16 字节 `e827b76dea2f016dec37026dee3f036d` = `stp d8,d9,[sp,#-0x90]!; stp d10,d11,[sp,#0x10]; stp d12,d13,[sp,#0x20]; stp d14,d15,[sp,#0x30]`；`x0` 为 `SubsystemProjectiles*`（函数内保存到 `x19`）。GameEffects 在入口用 16 字节分支 + mmap stub 捕获 `x0` 后执行前导 4 条指令并跳到 `0x3338c50` |
| `SubsystemProjectiles` 字段 | `+0x18` SubsystemAudio、`+0x28` SubsystemParticles、`+0x30` NetworkEffects、`+0x48` SubsystemTerrain（Update 内 `0x333a0b0` / `0x3339d84` / `0x3339bfc` / `0x3339250` 等引用确认） |
| `SubsystemAudio.PlayRandomSound` | `0x3264730`；`OnUse` 调用点 `0x32734d8`：`x0=audio, x1=String*, s0=volume, s1=pitch, s2=x, s3=y, s4=z, s5=minDistance, w2=1, w3=3`；内部 `0x3264e30` 同时本地播放并经 `audio+0x18`（NetworkEffects）调用 `0x330ee20` 广播 |
| `SubsystemParticles.AddParticleSystem` | `0x3327680`；`(x0=particles, x1=particleSystem)`（`OnUse` `0x3273674`） |
| `Block.CreateDebrisParticleSystem` | `Block` 虚表槽 `+0x108`；`OnUse` `0x327365c`：`x0=block, x1=SubsystemTerrain, w2=value, s0=x, s1=y, s2=z, s3=scale`，返回粒子系统对象 |
| Blocks 持有者 | 全局槽 `0x3d18c48` → holder；`holder+8` = Blocks 数组（len@+8，数据@+0x10，元素 8 字节） |
| 资源字符串 `Audio/Impacts/Dirt` | 托管 String 对象 VA `0x3e2d750`（EEType `0x4229d00`、len `0x12`、chars@`0x3e2d75c`）；GameEffects 通过 `services->make_string` 动态创建名字字符串 |
| 联机特效广播 | `0x330e730(ne)` 检查宿主/远程客户端；`0x31d36d0(descriptor)` 返回效果范围浮点；`0x330efe0(ne, descriptor, NULL, x, y, z, range)` 发送。碎屑 descriptor 长 `0x90`：`+0x08` int blockValue、`+0x10` float scale、`+0x18` byte 3、`+0x58..+0x60` pos（由 `SubsystemFertilizerBlockBehavior.OnUse` `0x3273544..0x3273630` 确认） |
| 对应 Windows 常量 | `SubsystemProjectiles.Update` `0x38DF20`（前导 `55 41 57 41 56 41 55 41 54 57 56 53`）、`PlayRandomSound` `0x2B7BE0`、`AddParticleSystem` `0x37BE60`、`Blocks holder` `0x2DA2298`、碎屑广播 `0x239960`；字段偏移与 Android 相同 |


## 7. PR 修复核对记录（2026-12-23）

- **GameEffects（P0-1/P0-2）**：`SpawnDebris` 的方块表查询改用 `block_value & 0x3FF`，创建碎屑与网络广播仍使用完整 `blockValue`；缓存的 `SubsystemProjectiles` 每帧刷新，且新增 `project_lifecycle` 在 `SUAPI_PROJECT_BEFORE_DISPOSE` 失效（世界退出/切档后调用返回“子系统不可用”错误）。
- **ProjectileHit（P0-7）**：派发期间通过游戏强 GC 句柄持有投射物，`Consume` 在 `game->enter/leave` 非分配作用域内经句柄重新取得对象后写 `ToRemove`（`+0x18`），不再跨托管回调保存裸 `WorldItem*`。
- **PistonBlocks（P1-1~P1-3）**：按移动事件编号 + 组件 EEType + 源/目标方块实体坐标配对；`ComponentInventoryBase.Load` 读取 `values` 坐标；待配对组件使用 GC 句柄；超时回滚并报错；动作观察器在 Mod 过滤器全部继续后才运行；`suapi_observe_actions` 在重复注册或分配失败时回滚已安装的 dispatch 槽。
- **Windows / Android ABI 核对**：`FireProjectile` 逻辑签名与 Windows（无浮点参数寄存器，Vector3 经隐藏引用 r8/r9/栈参数 5）及 Android（s0-s5 两个 HFA + 栈上第三 HFA + x2 owner）的完整寄存器布局见 `BetterMusket/docs/android-nativeaot-notes.md` §3。
- **验证状态**：`BuildModSdk.ps1`、`BuildWindows.ps1`、`BuildAndroid.ps1` 及特性 C 源双端 `-Wall -Wextra -Werror` 编译已验证；双端真机/游戏内运行验收仍需按修复清单 §4 执行并补记录。


## 8. PR #15 整改：通用 `MovingBlocks` 特性（2026-12-24，SDK/宿主 0.3.16）

新特性 `MovingBlocks`（bit 20，factory `suapi_moving_blocks_adapter`）取代旧 `PistonBlocks`。宿主只负责通用事件/访问与双端平台绑定，业务规则在 Mod（BetterDispenser 的 `Mod\DispenserPistonCarry.cs`）。

### 8.1 挂钩点（双端）

| 用途 | Android 2.5.10.3 | Windows 2.5.45.0 |
|---|---|---|
| `SubsystemPistonBlockBehavior.IsBlockMovable` 入口 | `0x328EE80`，前导 16 字节 `fd7bbca9 f3d301a9 f5db02a9 f71f00f9` | `0x2E4280`（RVA），前导 12 字节 `4156575655534883ec208bd9` |
| `SubsystemMovingBlocks.AddMovingBlockSet` 入口 | `0x32CA8E0`，前导 16 字节 `fd7bbaa9 f35303a9 f55b04a9 f76305a9`；入口参数 `x0=this, x1=blocks, x2=id, x3=tag, w4=testCollision`，浮点 HFA 在 `s0..`/栈 | `0x320C40`（RVA），前导 14 字节 `575655534883ec28f30f115c2468`；返回 `rax` 为 `MovingBlockSet*` |
| `SubsystemMovingBlocks.RemoveMovingBlockSet` 主体 | `0x32CAAC0`（入口包装 `0x32CAAA0` 检查 `[this+0xB1]` 后跳转），前导 16 字节 `fd7bbda9 f35301a9 f55b02a9 fd030091`；参数 `x0=this, x1=set` | `0x320DE0`（RVA；入口包装 `0x320DD0`），前导 14 字节 `575655534883ec28488bd9488bf2` |
| `Project` 实体加入通知主体（`AddEntity` `0x2C9BB10` 尾跳 / `0xCE6D0` 尾跳调用，全部组件与子系统 `OnEntityAdded` 后触发 `Project.EntityAdded`） | `0x2C9C520`，前导 16 字节 `fd7bbba9 f3d301a9 f5db02a9 f7e303a9`；参数 `x0=project, x1=entity` | `0xCF000`，前导 16 字节 `4156575655534883ec20488bf1488bda`；参数 `rcx=project, rdx=entity` |
| `Project` 实体移除通知主体（`RemoveEntity` `0x2C9BBA0` 调用 / `0xCE750` 调用，全部组件与子系统 `OnEntityRemoved` 后触发 `Project.EntityRemoved`，早于组件释放） | `0x2C9C6C0`，前导 16 字节 `fd7bbba9 f3d301a9 f5db02a9 f7e303a9`；参数 `x0=project, x1=entity` | `0xCF120`，前导 16 字节 `4156575655534883ec20488bf1488bda`；参数 `rcx=project, rdx=entity` |
| `MovingBlockSet` EEType / 布局 | `0x421B308`（baseSize `0xC8`）；`Id+0x08`、`Tag+0x10`、`Blocks List+0x20`、`Stop+0x50`、`Position(Vector3)+0x54`、`TargetPosition(Vector3)+0x6C`；`List<MovingBlock>` 数组 `+0x08`、长度 `+0x10`、数组长 `+0x08`、数据 `+0x10`，元素步长 **16 字节**（`OffsetX/Y/Z` +0/+4/+8、`Value` +0xC） | EEType `0x272B370`（baseSize `0xC8`），布局与 Android 相同 |
| `SubsystemBlockEntities` / 方块实体 | EEType `0x41FC9C8`；`m_blockEntities` Dictionary `+0x18`；`Dictionary<Point3,ComponentBlockEntity>.TryGetValue` `0x390B230`（`x0=dict, x1=(x|y<<32), w2=z, x3=&out`） | EEType `0x2715740`；`m_blockEntities` `+0x18`；`TryGetValue` `0x75D500`（`rcx=dict, rdx=&Point3, r8=&out`） |
| `ComponentBlockEntity` / 库存组件 | EEType `0x41CB6B0`；`Coordinates+0x18..0x20`；`Entity+0x08`。`ComponentInventoryBase` EEType `0x41CC978` | EEType `0x26E4898`；`ComponentInventoryBase` EEType `0x26E5B60`；布局相同 |
| `SubsystemPickables` / `AddPickable` | EEType `0x4203E58`；`AddPickable` `0x3329F50`（`x0=pickables, w1=value, w2=count, s0-s2=position, nullable velocity 按值在整数寄存器, x?=&stuckMatrix, x?=owner`） | EEType `0x271CBC0`；`AddPickable` `0x37EB20`（`position/velocity/stuck` 指针按 Windows x64 间接传参） |
| 项目子系统列表 | `project+0x18` → `List<Subsystem>`（`+0x08` array、`+0x10` count；array `+0x08` length、`+0x10` data）；`gs_current_project` 使用 `source/sdk/features/game_layout.h` 的共享常量 | 布局相同 |

实体事件改为在 `Project` 实体加入/移除通知主体入口安装标准 `gs_hook_install` 钩子（先经 trampoline 调用原版通知，再派发 Mod 事件）；原版通知内部已遍历实体组件与项目全部子系统并触发项目事件，因此不再替换 `SubsystemBlockEntities` EEType 虚表槽。Windows 新钩子前导无 RIP 相对指令，Android 满足 16 字节整指令复制要求；`gs_hook_uninstall` 按原字节恢复。

权威端判定：`GameManager` 网络角色静态槽 Windows `0x2D9690C`、Android `0x4018414`，`NetworkClient = 2`（与 `world_access.c` 及原版 `SubsystemMovingBlocks.Load` 的 `NetworkRole != Client` 标志一致）。`MovingBlockSetEventArgs.IsAuthority` / `EntityEventArgs.IsAuthority` 在事件携带的 `project` 上计算；`Pickables.Add` 发现客户端时返回 `SUAPI_MOVING_BLOCKS_READ_ONLY = -7` 并抛出异常，不生成客户端本地掉落物。客户端网络复制会经同一原版入口触发移动组与实体事件，Mod 仅应在 `IsAuthority == true` 时执行权威库存修改。

### 8.2 `IInventory` 完整接口分派单元（Game.IInventory 与借用视图共用）

所有单元均为原版 `RhpInterfaceDispatch` 接口分派单元；共享实现位于 `source/sdk/features/game_layout.c`（`gs_iinv_*`），通过 `gs_inventory_dispatch_cell`（Windows）或 `x11` 单元指针 + `GS_INV_INTERFACE_DISPATCH_RVA=0x2B1EC2C`（Android）转发，未改动参数寄存器。槽位越界优先返回 0 并在 C#/原生两侧拒绝。

| 方法 | Windows RVA（cell） | Android RVA（cell） | 依据 |
|---|---|---|---|
| `SlotsCount` getter | `0x2DB6950` | `0x3D88A20` | 既有共享常量 |
| `ActiveSlotIndex` getter | `0x2DD6A60` | `0x3D88B20` | 既有共享常量 |
| `GetSlotValue(int)` | `0x2DD7530` | `0x3D88D10` | 既有共享常量（`ComponentMiner.ActiveBlockValue`） |
| `GetSlotCount(int)` | `0x2DD8E70` | `0x3D89030` | 既有共享常量 |
| `VisibleSlotsCount` getter | `0x2DD2660` | `0x3D88AB0` | `ShortInventoryWidget.MeasureOverride`（Win `0x1404239C0`，Android `0x33BE160` 虚表槽 1） |
| `VisibleSlotsCount` setter | `0x2DD5940` | `0x3D88AF0` | 同上 |
| `GetSlotCapacity(int,int)` | `0x2DD9300` | `0x3D89260` | `InventorySlotWidget.HandleDragDrop`（Android `0x31D08D0`） |
| `GetSlotProcessCapacity(int,int)` | `0x2DD9460` | `0x3D892A0` | 同上 |
| `AddSlotItems(int,int,int)` | `0x2DD9640` | `0x3D89330` | 同上交换分支 |
| `RemoveSlotItems(int,int)` | `0x2DD9950` | `0x3D894C0` | 同上 |
| `ProcessSlotItems(...)` | `0x2DD9860` | `0x3D89440` | 同上处理分支（Android `x0=inv,w1=slot,w2=value,w3=count,w4=processCount,x5=&outValue,x6=&outCount`） |

`GameplayOp.InventoryOperation`（native `gameplay.c:apply_inventory`）复用同一组分派单元，让 `Game.ComponentInventory` / `Game.ComponentCreativeInventory` 包装器完整实现 `Game.IInventory`。借用库存句柄由 `MovingBlocks` 特性在事件派发期间以游戏强 GC 句柄持有（`game->hold`/`get`/`drop`），派发结束即释放并使令牌失效。

### 8.3 事件与时序

- `MovingBlockSetAdded`：在 `AddMovingBlockSet` 原版返回后、`MovePiston` 清除源格前派发；宿主复制位置与方块列表（`List<MovingBlock>` 16 字节步长）避免 Mod 持有游戏裸对象。
- `MovingBlockSetRemoved`：在 `RemoveMovingBlockSet` 主体返回后、`StopPiston` 写目标格前派发；`Position` 为最终位置，目标格由 Mod/调用方按 `Terrain.ToCell(MathF.Round(Position)) + Offset` 计算（`Terrain.ToCell = MathF.Floor`）。
- `EntityAdded/Removed`：在 `Project` 实体加入/移除通知主体完成全部组件与子系统通知及原版项目事件后派发（移除早于组件释放）；事件载荷包含 `ComponentBlockEntity` 坐标、库存组件 EEType 相对 RVA 令牌、借用库存句柄和权威端/客户端标识 `IsAuthority`。`BlockEntities.TryGet` 按事件所属 `project` 查找，读档项目构造期间（`GameManager.Project` 尚未赋值）也有效。
- 项目 `BEFORE_DISPOSE` 清理跟踪表、借用句柄与派发项目上下文；`stop_module` 在最后模块卸载时恢复全部 5 个入口钩子（IsBlockMovable、移动组 Added/Removed、项目实体 Added/Removed），失败保留记录等待重试。

### 8.4 存档重进修复新增通用 API（2026-12-25）

- `MovingBlockSetEventArgs.TargetX/Y/Z`：读取 `MovingBlockSet.TargetPosition`（`+0x6C/+0x70/+0x74`，双端相同；Android 在 `AddMovingBlockSet` 中 `s3/s4/s5` 写入 `+0x6C..+0x74`，Windows 同一布局）。
- `MovingBlocks.GetActiveSets()`：宿主遍历 `tracked_sets` 强 GC 句柄，返回活动移动组的 `Token/Position/TargetPosition/Blocks/IsAuthority` 值快照；不暴露游戏对象，Token 与当前宿主会话事件一致。`SubsystemMovingBlocks.Load` 会经 `AddMovingBlockSet` 注册读档重建的活动组，故首次 `BeforeSimulation` 可立即取得该快照。
- `GameControls.WorldDirectory()`：新增 `BRIDGE_WORLD_DIRECTORY`（枚举末尾追加，不改旧编号）；宿主 `bridge_adapter.c` 从当前项目 `Subsystems(+0x18)` 按 `SubsystemGameInfo` EEType（Windows `0x2717E30`、Android `0x41FF0B8`，owner `+0x08`）找到子系统，读取 `DirectoryName` 字符串（`+0x28`），再调用原版 `Storage.GetSystemPath`（Windows `0x78890`，Android `0x2C3BA10` 包装 `0x2C3BA40`，参数 `(string, 0, 0)`（`failIfApp=false`，不拒绝 `app:` 根））复制绝对路径到返回缓冲。读档/保存期间当前项目已由 `GameManager` 静态槽赋值；仅在游戏线程调用。
- BetterDispenser 附属文件：`<world>/BetterDispenser.carry.xml`（已提交，含 `projectSha256`）与 `<world>/BetterDispenser.carry.pending.xml`（StageSave 暂存）；读档校验 `Project.xml` SHA-256，失败时明确报错并忽略不匹配的附属文件，避免把旧状态应用到新存档。
