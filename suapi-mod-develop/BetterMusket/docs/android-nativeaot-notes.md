# BetterMusket SuAPI 特性 Android 2.5.10.3 / Windows 2.5.45.0 常量记录

> 依据：Windows 旧 Mod `D:\workspace\sc2mod\mods\bettermusket\src\dllmain.cpp` 与日志；Android `tools\android-prepared\libSurvivalcraft.so` 静态分析（llvm-objdump + `.hydrated` 重放数据 `BetterDispenser\logs\android_hydrated.bin`）。所有 Android 钩子入口前导字节均来自原版镜像；SuAPI Android 宿主只重定位文件段，不改变 VMA 与这些函数体。
> 用途：记录 `ItemProcessing`（bit 17）、`ItemAim`（bit 18）、`ItemDurability`（bit 19）使用的新增函数/类型/偏移与 EEType 依据，满足 SuAPI 仓库 AGENTS D4。

## 1. 共享库存/主体常量（`source/sdk/features/game_support.h`）

| 项 | Windows 2.5.45.0 | Android 2.5.10.3 | 依据 |
|---|---|---|---|
| `ComponentCreativeInventory` EEType | `0x26E4E20` | `0x41CBC38` | Windows 旧 Mod 探针实测；Android hydrated：flags 0x5104 / baseSize 0x58 / 基类 Component 0x4045D90，vtable +0x88..+0xB8 方法反汇编与 Windows 创造库存一致（List<int> +0x18、GetSlotCount 恒 9999、GetSlotProcessCapacity、ProcessSlotItems、RemoveSlotItems 读取 +0x28/+0x102） |
| `ComponentInventoryBase.GetSlotValue` | `0x17CDF0` | `0x3129380` | 旧 Mod 实测；Android 反汇编 0x3129380 读 List<Slot> +0x18、Slot+8/+0xC 并返回 count>0 的 value |
| `ComponentInventoryBase.GetSlotCount` | `0x17CE40` | `0x31293F0` | 同上，Android 读 Slot+0xC |
| `ComponentInventoryBase.AddSlotItems` | `0x17CFC0` | `0x3129600` | 旧 Mod；Android EEType 0x41CC978 vtable +0x80，方法体含记录器 + List<Slot> 容量检查 |
| `ComponentInventoryBase.RemoveSlotItems` | `0x17D200` | `0x31298C0` | 同上，vtable +0x88 |
| `ComponentInventory`（生存）GetSlotValue/Count 复用基类实现 | `0x17CDF0/0x17CE40` | `0x3129380/0x31293F0` | Windows EEType 0x26E59F8 / Android EEType 0x41CC810（baseSize 0x68，9 个 override 与 Windows 一一对应）vtable +0x80/+0x88 沿用基类 |
| `ComponentCreativeInventory.GetSlotValue` | `0x16D7D0` | `0x311A5E0` | vtable +0x88，Android 反汇编读 list<int> 数据 +0x10 |
| `ComponentCreativeInventory.GetSlotCount` | `0x16D820` | `0x311A640` | vtable +0x90，非零返回 9999 |
| `ComponentCreativeInventory.AddSlotItems` | `0x16D9D0` | `0x311A890` | vtable +0xA8，Android 末尾调用 List<T>.set_Item 0x392DC20 |
| `ComponentCreativeInventory.RemoveSlotItems` | `0x16DBA0` | `0x311AAB0` | vtable +0xB8；宿主既有 action 站点在 Windows 0x16DBF6 / Android 0x311AB2C（函数体内），入口钩子只复制 13/16 字节前导，不覆盖站点 |
| 库存列表布局 | 生存 List<Slot*> +0x18 / array+8 / data+0x10 / Slot +8 value,+0xC count；创造 List<int> +0x18 / array+8 / data+0x10 / size+0x10 / version+0x14 | 同左 | 旧 Mod / PistonBlocks 笔记 / Android 反汇编 |
| 当前槽位偏移 | 生存 +0x50；创造 +0x20；创造 OpenSlotsCount +0x28 | 同左 | 旧 Mod 探针；Android 生存 getter 0x3128650 读 +0x50、setter 0x3128670 读 +0x54 写 +0x50；创造 0x311A440 读 +0x20、0x311A460 读 +0x24/-1 写 +0x20、0x311A4B0 返回 +0x24 |
| `ComponentMiner` 库存字段 | +0x90 | +0x90 | 旧 Mod；Android ActiveBlockValue 0x312FB90 读 [miner+0x90]，`bridge_observer.c` MINER_INVENTORY=0x90 |
| `ComponentMiner.ActiveBlockValue` | `0x183970` | `0x312FB90` | 旧 Mod；Android 反汇编与 `Shadows/native/shadows_android.c:MINER_VALUE` 一致 |
| 库存动作记录器调用 | holder 全局 0x2DA2328 → +8 context → +0xCC active；函数 0x327320(context, active, inv, slot) | holder 0x3D18CD0 → +8 context → +0xCC；函数 0x32D0F10 | Windows 0x17D0C0 前导反汇编；Android 0x311A958/0x3129778 前导反汇编 |
| Blocks holder | 0x2DA2298（holder+8 → array，array+8 len，+0x10 元素） | 0x3D18C48 | 旧 Mod；Android `GameEffects/native/game_effects_android.c`、0x311AB48 反汇编 |
| Block 不可复制标志 | +0x102 | +0x102 | 旧 Mod；Android 0x311AB64 反汇编 |
| `Block.GetDamage` / `SetDamage` 虚表槽 | EEType +0xC0 / +0xC8（MusketBlock EEType 0x2700EE0 → GetDamage 0x2096B0 / SetDamage 0x2096C0） | EEType +0xC0 / +0xC8 | 运行时按已注册 contents 的实际 Block 对象读取 EEType 并同时替换两个槽；原版 BlocksManager.DamageItem 通过这两个虚调用完成耐久读写与损坏判断 |
| `InventorySlotWidget` 绑定字段（SuAPIWidgets `SlotValue`/`SlotCount` 属性） | `m_inventory` +0x1F8、`m_slotIndex` +0x210 | `m_inventory` +0x1F8、`m_slotIndex` +0x210 | Windows 2.5.45.0 `InventorySlotWidget.Update 0x4165E0` 反编译 +0x1F8/+0x210；Android 2.5.10.3 EEType 0x4207990 vtable +0x58 方法 0x33B26D0 反汇编访问同一偏移 |
| `IInventory.GetSlotValue` 接口分派单元 | `0x2DD77D0`（`lea r11,cell; call [r11]` 入口 stub `0xA82000`） | cell `0x3D88FB0`，分发 helper `0x2B1EC2C`（`ldr x12,[x0]; ldar x13,[x11]; ... br x9`） | Windows `InventorySlotWidget.Update 0x41667D..0x416684` 与 `0x416927/0x41692E` 反编译；Android `InventorySlotWidget.Draw 0x33B2308..0x33B2310` 与 `0x33B2620..0x33B2628` 调用；接口分派覆盖 ComponentClothing/家具等所有 IInventory 实现 |
| `IInventory.GetSlotCount` 接口分派单元 | `0x2DD9030` | cell `0x3D891F0`，分发 helper `0x2B1EC2C` | 同上；Windows `InventorySlotWidget.Update` 读取槽位数量后传给掉落/显示分支，Android `Draw 0x33B2234..0x33B223C` 调用 |
| RhpPInvoke / Return | `0xA82010` / `0xA82060` | `0x2B1F480` / `0x2B1F4C0` | `ProjectileHit` 已验证（`android-nativeaot-notes.md` §5） |

## 2. ItemProcessing（bit 17）

入口（Windows 复制长度 / Android 固定 16 字节，均为完整指令边界）：

| 函数 | Windows RVA（copy_len） | Android RVA | 前导字节依据 |
|---|---|---|---|
| `ComponentInventoryBase.GetSlotProcessCapacity` | `0x17CF00`（13：`41 56 57 56 55 53 48 83 ec 20 48 8b d9`） | `0x3129500`（`fd 7b bc a9 f3 d3 01 a9 f5 db 02 a9 f7 1f 00 f9`） | Android 函数体调用 0x31293F0/0x3129380 并遍历行为 vtable +0x108，与 Windows 0x17CF00 逐段对应 |
| `ComponentCreativeInventory.GetSlotProcessCapacity` | `0x16D900`（13，前导同上） | `0x311A780`（同上前导） | Android 方法体调用创造 GetSlotCount/Value 后遍历行为 +0x108，默认返回 9999/0 |
| `ComponentInventoryBase.ProcessSlotItems` | `0x17D0C0`（16） | `0x3129740`（`fd 7b ba a9 f3 53 01 a9 f5 5b 02 a9 f7 63 03 a9`） | Android 记录器 0x32D0F10 + 行为 +0x108/+0x110 + 默认 outValue=value/outCount=count，与 Windows 0x17D0C0 对应 |
| `ComponentCreativeInventory.ProcessSlotItems` | `0x16DA40`（16） | `0x311A920`（同上前导） | Android 同上且与 0x16DA40 对应 |
| `ComponentCreativeInventory.RemoveSlotItems` | `0x16DBA0`（13） | `0x311AAB0`（`fd 7b bd a9 f3 53 01 a9 f5 5b 02 a9 fd 03 00 91`） | 两端函数体均读 +0x28、List +0x18、Block +0x102 并 List.set(0) 后返回 1 |

执行语义：宿主钩子对未注册槽位直接跳回原函数；对已注册槽位 contents 调用 Mod 回调，`ProcessSlotItems` 先调用同一库存记录器函数保留联机快照语义，成功时直接写槽（创造顺带递增 List version），输出 0/0；失败默认输出 value/count 与原版回退一致。

## 3. ItemAim（bit 18）

| 函数 | Windows RVA（copy_len） | Android RVA | 说明 |
|---|---|---|---|
| `ComponentMiner.Aim` | `0x186360`（13：`41 56 57 56 55 53 48 83 ec 50 48 8b f1`） | `0x3132140`（`fd 7b bb a9 f3 d3 02 a9 f5 db 03 a9 f7 27 00 f9`） | 参数 `(miner, Ray3*, AimState)`；仅 Completed(=2) 派发 Mod 规则；两端结构一致：ActiveBlockValue → Blocks.IsAimable(+0x10B) → CheckLevel → miner+0x58 行为表 vtable+0xA8(OnAim) |
| `ComponentInventoryBase.AddSlotItems` | `0x17CFC0`（13） | `0x3129600`（16） | 拦截原版开火回写，匹配 expectedWriteback 后替换为 finalValue |
| `ComponentCreativeInventory.AddSlotItems` | `0x16D9D0`（15） | `0x311A890`（16） | 同上（创造库存） |
| `SubsystemProjectiles.FireProjectile` | `0x38CC20`（12：8 个 push） | `0x3337D00`（`ff c3 04 d1 fd 7b 01 a9 e8 a7 0d 6d ea 77 00 fd`） | 逻辑签名 `FireProjectile(this, int value, Vector3 position, Vector3 direction, Vector3 offset, Entity owner)`。Windows ABI：rcx=this，edx=value，r8/r9=前两个 `Vector3` 的隐藏引用，栈参数 5/6=第三个 `Vector3` 引用与 owner（**无浮点参数寄存器/xmm 参数**；依据 0x38CCAB..0x38CCBB、0x38D089..0x38D0A8 及调用点 0x14016FA26、0x1402BB941）。Android ABI：x0=this，w1=value，x2=owner，s0-s2=position、s3-s5=direction（两个 HFA），第三个 HFA 因剩余 s6/s7 不足整组放栈 `[sp]`（依据 0x3337D38..0x3337D4C 与调用点 0x311CAA4、0x3268840 的 `stp ... [sp]`）。方法体分配 `Projectile`（EEType 0x4204380）后遍历行为 vtable +0xF0(OnFiredAsProjectile)，与 Windows 0x38CC20 对应 |

流程：宿主要在 `ComponentMiner.Aim` 入口预写 ViewValue（直接写槽并调用原版记录器，保留创造库存 List version；不再执行 `RemoveSlotItems + AddSlotItems`，避免堆叠槽位触发原版 AddSlotItems 占用异常），以强游戏 GC 句柄登记 pending，再调用原函数；原版完成开火/特效/回写；AddSlotItems 拦截精确匹配的回写值；FireProjectile 仅在本次 pending 且规则给出 ProjectileValue 时替换首次投射物值；原函数返回后若未捕获回写则直接写 FinalValue 并报告错误。每次 Prepare/Finish/拦截校验线程、GC 句柄对象身份、槽位范围、当前项目与实体存活；异常/提前返回由帧末、下一次 Prepare 或项目释放丢弃并报告，不写旧库存。

## 3.1 ItemProcessing 创造模式条件依据

`ComponentCreativeInventory.RemoveSlotItems` 反汇编确认（Windows `0x16DBA0`：`0x16DC21 cmpb $0, 0x102(%rcx)` 后 `jne 0x16DC32`，否则 `cmpl $0x270F,%edi` 且 `jl 0x16DC42`；Android `0x311AAB0`：`0x311AB64 ldrb w0,[x0,#0x102]`、`cbnz 0x311AB78`、`cmp w21,9999`、`blt 0x311AB88`）清槽条件为 `NonDuplicable != 0 || count >= 9999`；实现补回原版记录器调用并仅在该条件清槽。

## 3.2 ItemDurability 真实方块解析

`ItemDurability` 的 vtable 补丁回调每次按 `value & 0x3FF` 调用 `gs_block_for_contents` 解析当前方块表中 `Block` 并确认与虚调用接收者地址一致，不跨帧保存裸 `Block` 指针（D5）；方块表解析失败或规则异常时错误写入错误输出，`GetDamage` 返回 0、`SetDamage` 原样返回输入值，不回退到会覆盖自定义数据位的原版编解码。

方块值是原版 32 位位模式（bit 14..31 为 18 bit data），bit 31 置位的负 `int` 是合法方块值：宿主 `SetDamage` 使用独立状态导出（`SuAPI_ItemDurabilitySetDamageV2(value, damage, &result)`，1 成功/0 无规则/-1 错误）携带结果，不把负值当错误；`ItemProcessing.Process` 与 `ItemAim` 的 ViewValue/ExpectedWritebackValue/FinalValue/ProjectileValue 也按原样 32 位位模式处理（不再拒绝负 `int`）。

## 4. ItemDurability（bit 19，方案 B：原版耐久编解码）

| 项 | Windows | Android | 说明 |
|---|---|---|---|
| `Block.GetDamage` | 已注册方块类 EEType +0xC0 槽（Windows MusketBlock 0x2096B0） | 已注册方块类 EEType +0xC0 槽 | 替换为宿主处理函数，经 Mod `IItemDurabilityRule.GetDamage` 从自定义 BlockValue 布局读取耐久损伤 |
| `Block.SetDamage` | 已注册方块类 EEType +0xC8 槽（Windows MusketBlock 0x2096C0） | 已注册方块类 EEType +0xC8 槽 | 替换为宿主处理函数，经 Mod `IItemDurabilityRule.SetDamage` 写回新损伤；原版 `BlocksManager.DamageItem`（Windows 0x225240）先用 `GetDurability`(Block.Durability=100) 判断，`damage+count<=100` 调 SetDamage，否则调 `GetDamageDestructionValue`(默认返回 0) → 原版 `DamageActiveTool` 移除物品 |
| `ComponentMiner.DamageActiveTool` | 无 Hook（原版执行） | 无 Hook（原版执行） | 方案 B 恢复原版耐久：不再跳过该函数，也不 hook 它；原版经 DamageItem → 被替换的 Get/SetDamage 完成扣减 |

## 5. 已知待真机操作用例

构建与加载冒烟已验证（Android 探针/BetterMusket `START result=Loaded.`、无宿主错误日志；最终方案 B 宿主的 Windows 加载冒烟通过）。以下游戏内行为仍需按 `tests\verification.md` 在双端实际操作确认：9 发装填/处理、连续射击与回写、火药桶投射物与爆炸、旧原版/旧 Mod 迁移、逐发耐久消耗/耐久条/损坏、MusketWidget 提示修正、联机双端及卸载恢复。
