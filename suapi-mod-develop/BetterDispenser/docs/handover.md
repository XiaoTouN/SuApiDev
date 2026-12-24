# BetterDispenser → SuAPI 迁移：交接文档

> **2026-12-25 更新（活塞中途退出物品消失修复，v8）**：根因是原版 2.5.45 活塞移动期间源方块实体在移动开始时即被移除、目标实体在停止时新建，而未完成移动只随 `MovingBlockSet` 写入 `Project.xml`；`DispenserPistonCarry` 旧实现把暂存物品仅放内存，并在 `ProjectLifecycle.BeforeSave` 调用 `RecoverAll` 经 `Pickables.Add` 丢到源格，导致重新进入后新发射器为空。现改为世界目录附属文件 `BetterDispenser.carry.xml` 持久化暂存记录（`StageSave` 暂存、`FinishSave` 绑定 `Project.xml` SHA-256 提交、`FailSave` 撤销），并在重新读档后的首个 `BeforeSimulation` 用 `GameControls.WorldDirectory()` + `MovingBlocks.GetActiveSets()` 重新关联读档重建的活动移动组；`SubsystemMovingBlocks.Load` 在读档实体创建前触发的 Added 事件不再按中途位置查询源格。宿主新增通用 API `GameControls.WorldDirectory()`、`MovingBlocks.GetActiveSets()` 及 `MovingBlockSetEventArgs.TargetX/Y/Z`（SDK/宿主仍为 0.3.16，需使用本次重建产物）。
>
> **2026-12-24 更新（PR #15 评审整改，v7）**：宿主 `PistonBlocks` 特性（bit 15）已按评审意见删除；通用宿主能力改为 `MovingBlocks`（bit 20，SDK/宿主 **0.3.16**）：`IsBlockMovable` 回调、`MovingBlockSetAdded/Removed`、`EntityAdded/Removed`、`BlockEntities.TryGet`、完整 `Game.IInventory`、`Pickables.Add`。BetterDispenser 在 `Mod\DispenserPistonCarry.cs` 中自行实现“仅 contents 216 可推拉并携带库存”的业务规则，csproj 使用 `ProjectileHit;MovingBlocks;GameEffects;GameControl` + `SuAPIHooks`，不再引用 `PistonBlocks`。新 RVA/字段/前导字节见 `docs\android-nativeaot-notes.md` §8；验收记录见 `tests\pr15-rework-verification.md`。本文件下文涉及 `PistonBlocks` 的内容均为历史方案记录，已废弃。

> 版本：v6（2026-12-23，Phase 5 GameEffects + Mod FX 已实现并通过双端单机运行验证；联机广播与完整矩阵待执行）
> 适用对象：接手本迁移开发的开发者 / 智能体
> 配套文档：
> - 开发计划与分析：`docs\betterdispenser-suapi-migration-plan.md`（修订 3）
> - 工具与环境资产：`D:\workspace\SuApiDev\tools\README.md`
> - 工作区规范：`D:\workspace\SuApiDev\AGENTS.md`
>
> 一句话状态：**Phase 1–4 完成且双端核心运行验证通过；Phase 5 `GameEffects`（bit 16）+ Mod FX（音效/碎屑 + `no_fx.flag`）已实现，双端单机运行验证通过（`tests/phase5-gameeffects-verification.md`）。下一步：联机广播实测与双端完整验收矩阵，随后 Phase 6 发布收尾。**

---

## 1. 交接摘要（TL;DR）

| 项 | 内容 |
|---|---|
| 项目 | 把原 `D:\workspace\sc2mod\mods\betterdispenser`（Windows 商店版 2.5.45.0，C++ Hook 插件）迁移为 SuAPI 2.5 双端 Mod（Windows x64 2.5.45.0 + Android ARM64 2.5.10.3 的 `.scmod`） |
| 路线 | **路线 C（0.3.16 整改后）**：通用 `SuAPIFeature` 为 `ProjectileHit`（bit 14）、`GameEffects`（bit 16）、`MovingBlocks`（bit 20，替代已废弃的 `PistonBlocks` bit 15）；游戏规则全部写在 Mod 侧（`suapi-mod-develop/BetterDispenser/Mod/`） |
| 已确认决策 | 首版包含 FX（音效/碎屑/联机特效广播）；Windows 与 Android 同时发布（双端完整实现，禁止空桩）；自用 fork 自建宿主与 SDK 发布，不依赖上游合并 |
| 当前进度 | Phase 0 ✅；Phase 1/2/5 ✅；**2026-12-24 PR #15 评审整改完成**：删除 `PistonBlocks`，新增宿主 `MovingBlocks`（SDK/宿主 0.3.16）、BetterDispenser 迁移到事件驱动携物（`DispenserPistonCarry.cs`）、探针迁移 `MovingBlocksProbe`、双端构建完成；Windows 真机 C2 推动携物复验通过（`tests\pr15-rework-verification.md`）；Android 构建完成并执行真机冒烟/验收（见新验收记录）；剩余旧方案矩阵（联机/压测等）保留为后续工作。 |
| 剩余工作 | 2026-12-25 活塞中途退出/重进修复待双端人工复验；联机广播实测与双端剩余矩阵（Pickable/非权威/多 Mod/卸载、活塞完整用例、8 种子全矩阵、联机/压测）、Android `no_fx.flag` 文件测试、Phase 6（发布） |
| 最大不确定项 | 联机广播与剩余活塞矩阵（粘性/推链/受阻/连续 20+ 次/存档/多 Mod）/压测尚未执行；Phase 6 发布流程未开始 |
| 专属目录 | 本 Mod 全部专属内容在 `suapi-mod-develop\BetterDispenser\`；SuAPI 仓库改动只在 `repos\SurvivalcraftSuAPI` |

---

## 2. 工作区与目录

```
D:\workspace\SuApiDev\
├─ AGENTS.md / CLAUDE.md               工作区智能体规范（CLAUDE.md 导入 AGENTS.md）
├─ repos\
│  ├─ SurvivalcraftSuAPI\                SuAPI 宿主 / SDK 源码（自有 fork，SDK 0.3.8，HEAD a19d17b）
│  │  ├─ assets\                        gitignored；已用 junction 接入工具链与输入（见 §3.3）
│  │  └─ build\release\                 基线构建产物（SDK / Windows / Android）
│  └─ SuAPIMod\                          官方 Mod 示例（只读参考）
├─ tools\                               Mod 开发专用输入资产与说明（见 tools\README.md）
│  ├─ inputs\20961...\Survivalcraft.exe 原版 Windows 2.5.45.0 exe
│  ├─ Survivalcraft 2_2.5.10.3.APK      原版 Android 2.5.10.3 APK
│  ├─ android-prepared\                 libSurvivalcraft.so + suapi-resources.json
│  ├─ keys\                             communitylab.p12 + communitylab.dpapi（自签名）
│  ├─ build-windows-smoke.log / build-android-smoke.log / README.md
└─ suapi-mod-develop\                   自有 git 仓库（尚无提交）
   └─ BetterDispenser\                  ★ 本 Mod 全部专属内容
      ├─ README.md
      ├─ docs\betterdispenser-suapi-migration-plan.md   开发计划与分析（修订 3）
      ├─ docs\handover.md                                本文件
      ├─ Mod\                           Mod 工程（目前为空，Phase 2 建骨架）
      ├─ probes\                        探针 Mod（目前为空，Phase 1/3/5 建）
      ├─ tests\ logs\ scripts\ dist\    验收记录 / 日志 / 辅助脚本 / 成品副本（目前为空）
```

约定：**Mod 专属的一切（工程、探针、测试、文档、日志、脚本、成品副本）都放 `BetterDispenser\`**；不要放进 `suapi-mod-develop` 根下其他地方。工程放 `Mod\` 子目录，避免 `probes\`/`tests\` 下的 `.cs` 被默认通配进主 Mod 编译。

---

## 3. 环境与工具（已就绪）

### 3.1 工具位置与版本

| 工具 | 路径 | 版本 / 备注 |
|---|---|---|
| PowerShell 7 | `D:\PowerShell\7\pwsh.exe` | 7.7.1（官方 MSIX x64 解出）；**构建 Android 与目录生成必须用它** |
| .NET SDK | `D:\dotnet\dotnet.exe` | 10.0.405 |
| Python | `D:\Python313\python.exe` | 3.13.9 |
| JDK | `D:\jdk-21` | 21.0.12.1；`JAVA_HOME` 已设 |
| Android NDK | `D:\Android\ndk\r27d` | r27d；用户环境变量 `ANDROID_NDK_ROOT` 已设 |
| Android SDK | `D:\Android\android-sdk` | `cmdline-tools\latest`、`platforms\android-37.0`、`build-tools\36.0.0`、`platform-tools`（adb 37.0.3） |
| MinGW-w64 GCC | `D:\msys64\ucrt64\bin\gcc.exe` | MSYS2 GCC 16.2.0（`x86_64-w64-mingw32`） |
| MSVC | `D:\VS\BuildTools\VC\Tools\MSVC\14.44.35207` | 14.44.35207（`link.exe` 在 `bin\Hostx64\x64`） |
| Windows SDK | `C:\Program Files (x86)\Windows Kits\10` | 10.0.26100.0 |
| Ghidra | `D:\ghidra\ghidra_12.2_PUBLIC` | 12.2（Android 偏移逆向用） |

用户 PATH 已追加：`D:\PowerShell\7`、`D:\Android\android-sdk`、`D:\Android\android-sdk\platform-tools`、`D:\Android\android-sdk\cmdline-tools\latest\bin`、`D:\msys64\ucrt64\bin`。**旧终端需重开**才能生效；直接跑构建脚本时若用旧终端，先 `export PATH="/d/msys64/ucrt64/bin:$PATH"`（否则 gcc 编译子进程会静默失败，见 §8）。

NuGet 源（`dotnet nuget list source`）：`SuAPI build assets` → `repos\SurvivalcraftSuAPI\assets\toolchain`；`nuget.org`；`SuAPI` → `D:\workspace\sc2mod\suapi\sdk\[SuAPI]SDK`（0.3.8，**新 SDK 构建后需改指向 `build\release\SDK` 或重新注册**）。网络可达 nuget.org 与 CNB feed（`https://nuget.cnb.cool/suceru.cb/SuAPICore/-/packages/v3/index.json`，Windows 宿主 Pk2Content 依赖 `Engine 0.2.1.2`）。

### 3.2 `repos\SurvivalcraftSuAPI\assets\` 的 junction（均 gitignored）

| assets 路径 | 指向 |
|---|---|
| `toolchain\ndk` | `D:\Android\ndk\r27d\toolchains\llvm\prebuilt\windows-x86_64` |
| `toolchain\python` | `D:\Python313`（`Package.ps1` 硬编码需要） |
| `toolchain\jdk21` | `D:\jdk-21` |
| `toolchain\mingw64` | `D:\msys64\ucrt64` |
| `toolchain\android-sdk` | `D:\Android\android-sdk` |
| `toolchain\dotnet10` | `D:\dotnet` |
| `toolchain\msvc\bin` | `D:\VS\BuildTools\VC\Tools\MSVC\14.44.35207\bin\Hostx64\x64` |
| `toolchain\msvc\lib\x64` | `...\14.44.35207\lib\x64` |
| `toolchain\windows-sdk\um\x64` / `ucrt\x64` | `C:\Program Files (x86)\Windows Kits\10\Lib\10.0.26100.0\{um,ucrt}\x64` |
| `toolchain\nuget-cache` | `D:\nuget\packages`（`NuGet.Config` 指向此，包缓存共用） |
| `toolchain\native-pack-10.0.16` | `D:\nuget\packages\microsoft.netcore.app.runtime.nativeaot.android-arm64\10.0.16`（`SuAPI.AndroidHost.csproj` 的 `RuntimeRoot` 要求） |
| `toolchain\runtime.win-x64.microsoft.dotnet.ilcompiler.10.0.16` | `D:\nuget\packages\runtime.win-x64.microsoft.dotnet.ilcompiler\10.0.16`（`IlcToolsPath` 要求） |
| `android-prepared` | `D:\workspace\SuApiDev\tools\android-prepared` |
| `keys` | `D:\workspace\SuApiDev\tools\keys` |
| `20961CandyRufusGames.Survivalcraft2_2.5.45.0_x64__c7jxg4av36ap6` | `tools\inputs\20961...` |
| `Survivalcraft 2_2.5.10.3.apk`（文件副本） | `tools\Survivalcraft 2_2.5.10.3.APK` |

校验值：`Survivalcraft.exe` SHA256 `6F7B425585AD579A3995B04C34E88444FF70C6AA5194D99CF1F5A8EE34896332`；APK SHA256 `0A24D761157BFFC21143AB88A864DA131BE3F3CA5977827FBD7B629DA1319D22`；`suapi-resources.json` SHA256 `845D14D3BE49C64D6B3D3CA8E70D40F44078C347DC9D16B56572CFA12C631A2C`（均为脚本期望值，已核对一致）。签名材料为本地自签名 PKCS12（alias `communitylab`，非官方密钥，自用 fork 适用），口令保存在 `communitylab.dpapi`（DPAPI CurrentUser）。

### 3.3 构建命令与基线产物（验证通过）

```powershell
$repo = 'D:\workspace\SuApiDev\repos\SurvivalcraftSuAPI'
pwsh -NoProfile -ExecutionPolicy Bypass -File "$repo\source\BuildModSdk.ps1"    # → build\release\SDK
pwsh -NoProfile -ExecutionPolicy Bypass -File "$repo\source\BuildWindows.ps1"   # → build\release\Windows
pwsh -NoProfile -ExecutionPolicy Bypass -File "$repo\source\BuildAndroid.ps1"   # → build\release\Android
```

已生成的基线产物（当前 HEAD `a19d17b` / SDK 0.3.8）：

| 产物 | 大小 | SHA256 |
|---|---|---|
| `build\release\SDK\SuAPI.SDK.0.3.8.nupkg` | 522130 | `c76d9643b6088f388f013659a1535c4d743ceeb8502ead23d68fd07dd461d4c5` |
| `build\release\Windows\SuAPI.exe` | 2417664 | `86bfeac36e892bf74638296da670238ef876e807bdbf58c864b6b90208f017e6` |
| `build\release\Windows\SuAPI.WindowsHost.dll` | 20200960 | `4d507a73db04137df85812568f82d504a8360bf8ea6cdd8c177134364e31eeed` |
| `build\release\Windows\SuAPI.GameBridge.dll` | 510220 | `916b64a0a0ba5f82712d093cb324ba5e05dbc50fcfef762cd0445808f5d82ee9` |
| `build\release\Android\SuAPI.Apk` | 12424166 | `5809bcbd819b615a5a18fe542a672f2404133bd53e8e7af8d7d0997a59006949` |

冒烟日志在 `tools\build-windows-smoke.log`、`tools\build-android-smoke.log`。`build\` 下除 `release\`、`tool\` 外的中间目录可直接删除（本次已清理）。

### 3.4 仍需外部条件

- **Android 真机**：已连接 HONOR PCT-AL10（Android 10 / arm64-v8a）并完成部分运行验证（见 `tests/android-runtime-verification.md`）；后续真机验证需重新连接设备并安装最终 SuAPI APK。
- **Windows**：本机已安装 Store 版 2.5.45.0，可直接 `SuAPI.exe` 启动验证；测试前备份 `%LOCALAPPDATA%\Survivalcraft\Worlds` 与 `Settings.xml`，验证后已恢复（详见 `tests/windows-runtime-verification.md`）。
- **可选**：`assets\SCOrigin2.5.10.0` 与旧 `Mod\` 基线仓库仍缺失，仅影响 `catalog\Generate.ps1` 自动重生成目录表；按计划走手工维护 `members.tsv`/`events.tsv` 的 fallback（修改 `Generate.ps1` 的 `since` 分支以备后用）。不阻塞开发。

### 3.5 构建/环境常见坑

- **MSYS2 gcc 从 PowerShell 直接调用会静默返回 1**：编译子进程需要 `D:\msys64\ucrt64\bin` 在 PATH（已加入用户 PATH；旧终端手动补）。
- **Windows PowerShell 5.1 无法跑 `Package.ps1`**（`[Convert]::ToHexString`、`SHA256.HashData`、`File.Move(...,true)` 等 .NET 5+ API）→ 必须用 `pwsh` 7。
- **`SuAPI.AndroidHost.csproj` 的 `PrivateSdkAssemblies` 报错**：缺 `toolchain\native-pack-10.0.16` 或 `toolchain\runtime.win-x64.microsoft.dotnet.ilcompiler.10.0.16` junction（已补）。
- Git Bash 下若遇 `vswhere.exe 不是内部或外部命令`：`unset NoDefaultCurrentDirectoryInExePath`。
- 本仓库 `NuGet.Config` 指定 `globalPackagesFolder = assets/toolchain/nuget-cache`（已 junction 到 `D:\nuget\packages`）。

---

## 4. 设计决策与关键技术事实

### 4.1 职责划分（严格）

| 归属 | 内容 |
|---|---|
| **SuAPI（`repos\SurvivalcraftSuAPI`）** | 通用 `SuAPIFeature`：`ProjectileHit`（bit 14）、`GameEffects`（bit 16）、`MovingBlocks`（bit 20：通用活塞可移动性回调、移动组 Added/Removed、实体 Added/Removed、借用库存与 `Game.IInventory` 完整操作、`Pickables.Add`）；宿主不含任何 Mod/方块/容器业务规则。旧 `PistonBlocks`（bit 15）已删除。**不改 `native_game_adapter.h` 核心 ABI** |
| **Mod（`BetterDispenser\Mod`）** | 全部 betterdispenser 规则：contents 168/173/102/216、`Face==4`、owner 过滤、8 种种子→植物值表、3×3 氮值公式、仅变化时 `ChangeCell`、`soilCells>0` 才 `Consume`、失败不消费、`MovingBlocks` 事件订阅 + `DispenserPistonCarry`（仅 contents 216 可移动并携带库存）、`no_fx.flag`、错误输出、验收 |
| **不进宿主** | 种子表、方块索引、3×3 公式、发射器专属 FIFO/时序语义、`no_fx.flag` |
| **不做** | 不改原版发射器 Shoot/Dispense 逻辑；不改其它方块活塞行为；不新增物品/配方；不提供 Android 空桩/禁用回退 |

### 4.2 目标 API 草案（实现时可微调，需同步目录表）

```csharp
namespace SuAPI;

public readonly ref struct ProjectileHit
{
    public int Value { get; }        // 投射物方块值：contents = Value & 0x3FF, data = Value >> 14
    public bool HasOwner { get; }    // false = 发射器发射（OwnerEntity == null）
    public int X { get; } public int Y { get; } public int Z { get; } public int Face { get; }
    public int ReadCell(int x, int y, int z);
    public void ChangeCell(int x, int y, int z, int value, bool updateModificationCounter = true);
    public void Consume();           // 写 Projectile.ToRemove = 1（下一帧移除、不落掉落物）
}
public delegate void ProjectileHitHandler(ProjectileHit hit);
public static class ProjectileHits { public static event ProjectileHitHandler? Hit; }

public static class PistonBlocks
{
    public static IDisposable RegisterContainer(int contents);  // 1..1023；OnLoad 注册，OnUnload 释放
}

// GameEffects（Phase 5）：PlaySound(name, x,y,z, volume, minDistance, pitch)、SpawnDebris(blockValue, x,y,z, scale)
```

宿主 C 导出回调约定：`[UnmanagedCallersOnly(EntryPoint="SuAPI_ProjectileHitDispatchV1")]` 等；参照 `features/Routing/native/router_adapter.c` 的 dispatch + 函数指针回宿主模式。Mod 侧回调必须同步完成，不得保存 `ref struct`、不得 `async void`，异常由 SDK 捕获。

### 4.3 原 Mod 功能规则速查（详见计划文档 §1）

- **F1 播种**：`Shoot` 模式发射器投射物（owner==null），contents 173，`Face==4`，命中格 contents 168，目标格 `(X,Y+1,Z)` 空且 `Y+1<=255`；`seedType = value>>14`（0..7）→ plantValue：`0x20013, 0x4014, 0x4018, 0x4019, 0xAE, 0xAE, 0xCC, 0x1C083`；成功 `ChangeCell` 并 `Consume`。
- **F1 施肥**：contents 102，`Face==4`，命中格 168；同层 3×3 内 168 的格：`nv=(v&0x3FFF)|(((((v>>14)&~6)|6))<<14)`；`(nv&0xFFFFC3FF)!=(v&0xFFFFC3FF)` 才 `ChangeCell`；`soilCells>0` 即成功并 `Consume`（即使 changed==0）。
- **F1 FX**：命中格播放 `Audio/Impacts/Dirt`（vol 0.5、minDistance 3.0、pitch 0、autoDelay 1、tag 3），碎屑粒子（value=投射物值、scale 1.25、位置 `(X+0.5,Y+1.5,Z+0.5)`），联机经原版特效广播给未装 Mod 客户端。
- **F2**：仅 contents 216 可被活塞推拉（`IsBlockMovable` 参数改写成 `0xE3` 代理，isEnd=false）；移动窗口内拦截 `DropAllItems` 快照并清槽、`ComponentInventoryBase.Load` 捕获新组件、FIFO 回填（槽位 `comp+0x18`→`+0x10+i*8`，`Slot.Value@+8/Count@+0xC`，最多 16 槽）；`tick_module` 每帧泵（1200 tick 超时）；`DispenserElectricElement.Simulate` 入口前回填；缺任一 Hook 不启用携物（回退原版掉落）；`no_fx.flag` 关 FX。

### 4.4 挂钩点与地址（Windows 2.5.45.0 已实证；Android 2.5.10.3 待定位）

| 用途 | 函数 / 地址 | 备注 |
|---|---|---|
| `ProjectileHit` 触发 | `SubsystemBlockBehavior.OnHitByProjectile` 基实现 `0x2BA040` | 校验字节 `C3 90×15`；EEType `Projectile = 0x271D0E8`；字段 `Value@+0x10 / ToRemove@+0x18 / Owner@+0x38`；`SubsystemBlockBehavior.SubsystemTerrain@+0x18`（旧证据；优先复用宿主 `world_access.c` 的子系统解析） |
| 地形读写 | `world_access.c` 已有双端常量：Win `GET_CELL 0x3ad3a0 / CHANGE_CELL 0x3ab820 / TERRAIN_SUBSYSTEM_TYPE 0x271d7d0`；Android `GET_CELL 0x3354300 / CHANGE_CELL 0x3352820 / TERRAIN_SUBSYSTEM_TYPE 0x4204a68` | 复用 `find_world/is_authority/query_terrain` 逻辑；Windows ChangeCell 与旧 Mod 一致 |
| `MovingBlocks`（替代旧 PistonBlocks） | Win：`IsBlockMovable 0x2E4280`、`AddMovingBlockSet 0x320C40`、`RemoveMovingBlockSet 0x320DE0`、Project 实体加入/移除通知 `0xCF000/0xCF120`、`MovingBlockSet EEType 0x272B370`、`ComponentBlockEntity 0x26E4898`、`ComponentInventoryBase 0x26E5B60`、`Dictionary.TryGetValue 0x75D500`、`AddPickable 0x37EB20`、`NetworkRole 0x2D9690C`；Android 对应常量、新钩子前导字节与 IInventory 接口派发单元见 `docs\android-nativeaot-notes.md` §8 | 旧 `PistonBlocks` 的 `MovePiston`/`DropAllItems`/`Load` 钩子已删除；实体事件改挂 Project 通知函数（不再替换子系统虚表槽）；Mod 仅在 `args.IsAuthority` 权威端搬运/掉落 |
| `DropAllItems` 拦截 | 入口 `0x17D2A0` **已被 SuAPI action 站点 11（DROP_ALL）占用**（`windows/patch_game.py:991` 恒应用 `link_actions`） | 不要再在入口装 hook；用宿主内部 action 监听入口（在 `sdk/actions/filters.h` 或其宿主封装中加），回调里只做无分配、无重入的槽位快照/清零 |
| 其它 SuAPI 已改写站点 | `SubsystemProjectiles.Update` 内 `0x38EC21 / 0x38FF23 / 0x39023E`（旧 Mod 泵 hook 在入口 `0x38DF20`，未冲突） | 安装前逐条核对校验字节 |
| FX（Win 旧 RVA） | `PlayRandomSound 0x2B7BE0`、`AddParticleSystem 0x37BE60`、`Block.vtable+0x108`、广播 `0x239960 / 0x3625A0`、字符串 `0x2CC3E88`、Blocks holder `0x2DA2298` | Android 待定位 |

功能位号：`features.tsv` 已用 bit 0–13，新特性按 14/15/16 追加，**永不重排**（`FEATURE_COUNT < 32` 静态断言）。新特性位号在旧宿主上会被拒绝加载（`Unsupported SDK feature set`，显式失败）。

### 4.5 SuAPI 特性框架接入清单（新增特性要改哪些文件）

1. `source/sdk/catalog/features.tsv`：追加 `bit  name  factory`（如 `14  ProjectileHit  suapi_projectilehit_adapter`）。
2. `source/sdk/catalog/contracts.tsv`：追加同名 contract 行（线程/时机/寿命/备注）。
3. `source/sdk/catalog/members.tsv`、`events.tsv`：按现有格式手工补 API 行（`origin=api`、`windows=ready`、`android=ready`、`contract=<特性名>`、`since=0.3.9.0`、source 指到新文件行号）；同步更新 `catalog/Generate.ps1` 的 `since` 分支（将来自动重生成时用）。
4. `source/sdk/features/<Name>/*.cs`：Mod 侧 API；其中 `[UnmanagedCallersOnly(EntryPoint="SuAPI_...")]` 会被 `BuildModSdk.ps1` 自动扫入 `SuAPIExport`（打包校验必需导出）。
5. `source/sdk/features/<Name>/native/*.c`（及 `_windows.c` / `_android.c`）：宿主侧 C；`HostSources.ps1` 自动收集进双端宿主；`features/<Name>/native` 每个平台至少要有 C 源，否则宿主构建报错。
6. SDK 版本：`source/sdk/generator/SuAPI.Generator.csproj` Version 0.3.8→0.3.9；`source/sdk/template/ExampleMod.csproj` 包引用→0.3.9；`source/sdk/README.md`。
7. 重新 `BuildModSdk.ps1`、`BuildWindows.ps1`、`BuildAndroid.ps1`。**宿主构建脚本无需改**（按 `features.tsv` 自动发现）。
8. 参考实现：`features/VitalStats/native/*`（运行时改指令）、`features/Routing/native/*`（dispatch+函数指针）、`features/GameControl/native/*`（共享驱动）、`sdk/features/host.c`（特性绑定/独占判定 `start_module`）、`sdk/world/native/world_adapter.c`（驱动调度、`tick_module`）。

---

## 5. 参考索引（接手必看）

- 旧 Mod 源码：`D:\workspace\sc2mod\mods\betterdispenser\src\dllmain.cpp`（RVA 表 72-112、种子表 166-175、FX 257-313、种植/施肥 315-354、命中处理 361-421、活塞 424-575、入口 595-625）。
- 本轮新增：`tests\phase1-2-static-verification.md`（构建/静态验证结果）、`docs\android-nativeaot-notes.md` 与 `scripts\android_rehydrate.py`（Android dehydrated 数据重放与已定位 EEType/RVA）。
- 旧 Mod 文档/证据：`D:\workspace\sc2mod\mods\betterdispenser\docs\development-plan-dispenserfarm.md`（§1.3 边界、§2 逆向证据、§3.5 常量表、§5 验收矩阵、§8 活塞与 §8.5 验收）；`logs\dc_*.out`、`disasm_*.txt`；运行日志 `D:\workspace\sc2mod\runtime\logs\betterdispenser.log`。
- 逆向工具资料：`D:\workspace\sc2mod\analysis\2.5.45.0\Survivalcraft.exe`（哈希与 `patch_game.py` 一致）、`dis_2.5.45.0.txt`、`addr_map_44_45.tsv`、`diff_44_45.tsv`；Ghidra 工程 `ghidra_project_45`；Android 待分析 `tools\android-prepared\libSurvivalcraft.so`（内嵌 PK2 位于偏移 `0x5c6303`）。
- SuAPI 仓库：`source/sdk/README.md`、`source/sdk/catalog/*.tsv`、`source/native_game_adapter.h`、`source/sdk/features/host.c`、`source/sdk/world/native/world_access.c`、`source/sdk/actions/events.h`、`source/sdk/actions/link_actions.py`、`source/windows/patch_game.py`、`source/Build{ModSdk,Windows,Android}.ps1`、`source/Package.ps1`。
- 官方示例（`repos\SuAPIMod`）：`ServerGM\Integration\*`（GameScope、`SuAPI_GameActionV1`、双端 RVA 表写法）、`TemperatureImmunity`、`RainWithoutDawn`、`Demo`、`CmdBridgeMod`。
- 本任务文档：`docs\betterdispenser-suapi-migration-plan.md`（完整分析/划分/计划）、`D:\workspace\SuApiDev\tools\README.md`（环境资产）。

---

## 6. 剩余工作清单（按序执行）

> 详细任务/验收与估算见计划文档 §6；以下为接手视角的可执行清单。每完成一项在计划文档对应 checklist 打勾，并在 `logs\` 留验证记录（交付前清理诊断日志）。

### Phase 1 — SuAPI 新特性 `ProjectileHit`（估算 5–8 人日）
- [ ] 在 `repos\SurvivalcraftSuAPI` 建分支（建议 `feature/betterdispenser-port`，按特性分提交）。**（未建分支/未提交；需用户明确指令）**
- [x] `features.tsv` 加 bit 14 行；`contracts.tsv` 加 `ProjectileHit` 行；手工补 `members.tsv`/`events.tsv` 行；`Generate.ps1` 加 `since=0.3.9.0` 分支。
- [x] 新增 `source\sdk\features\ProjectileHit\ProjectileHit.cs`（API + `SuAPI_ProjectileHitDispatchV1` 导出）；`ModEntryRuntime` 卸载清理钩子；新增 `world_access.c/h` 宿主内部 `suapi_world_read_cell/change_cell`。
- [x] 新增 `native\projectile_adapter.c/.h`、`projectile_windows.c`、`projectile_android.c`（Win：挂 `0x2BA040` + 校验字节 + 绝对跳转 + 恢复；EEType `0x271D0E8` 过滤 Projectile、跳过 ToRemove!=0；`ReadCell/ChangeCell` 走 `world_access` 权限/状态判断；`Consume` 写 `ToRemove`；Android：静态定位基实现 `0x3267170`（EEType `0x41f7110` 槽 +0x100）与 `Projectile` EEType `0x4204380`，16 字节分支 stub + 指令缓存刷新，见 `docs\android-nativeaot-notes.md`）。
- [x] SDK/模板版本改 0.3.9；`README.md` 补说明；运行 `BuildModSdk.ps1`（产出 `build\release\SDK\SuAPI.SDK.0.3.9.nupkg`），本地 NuGet 源 `SuAPI` 指到 `build\release\SDK`；双端宿主构建通过。
- [x] 建 `BetterDispenser\probes\ProjectileHitProbe\` 探针工程（声明 `<SuAPIFeature>ProjectileHit</SuAPIFeature>`）并打包（双端导出校验通过）。**[~] Android 真机已验证事件触发、`ReadCell`、`ChangeCell`（`0x38A8`→`0x20013` 读回一致）、`Consume`（ToRemove=1）；Pickable 不触发、非权威端写失败报错、多 Mod 订阅、OnUnload 恢复待验证；Windows 已验证事件/ReadCell/ChangeCell/Consume。**
- 退出：SDK 0.3.9 nupkg 产出、双端宿主/探针构建通过；**Android 真机核心链路已验证，其余与 Windows 待执行**。

### Phase 2 — Mod 工程骨架 + F1 规则（估算 1.5–2.5 人日）
- [x] 在 `BetterDispenser\Mod\` 建工程：`BetterDispenser.csproj`（`net10.0`、当前仅启用已实现的 `<SuAPIFeature>ProjectileHit</SuAPIFeature>`，待 Phase 3/5 加入 `PistonBlocks;GameEffects`、`SuAPI.SDK 0.3.9`）、`ModInfo.xml`（Identifier `BetterDispenser`、本地化名、Version 1.0.0、APIVersion 0.3.0.0、IsMergeLib false、ContentRoot Content）、`icon.png`、`Content\`、入口类。
- [x] 订阅 `ProjectileHits.Hit`（无成功诊断日志；规则与 `dllmain.cpp` 逐条对齐）；实现 §4.3 F1 播种/施肥全部规则与边界。FX 待 Phase 5。
- [x] 在 `Mod\` 执行 `dotnet build -t:PackMod`；产物 `[SuAPI]BetterDispenser.scmod` 已复制到 `BetterDispenser\dist\`。
- [~] 在基线宿主按计划 §1.3 执行 F1 验收矩阵（8 种子、目标占用、非顶面/非耕地、重复施肥、来源过滤、回归、存档、联机）：**Android 真机与 Windows 均已验证种子种植（耕地→TallGrass `0x20013`）与盐硝 3×3 耕地氮值=3（`data=6`），记录见 `tests\android-runtime-verification.md`、`tests\windows-runtime-verification.md`；其余矩阵待运行验证**。
- 退出：F1 验收全绿（Android 基本分支通过，其余待运行验证）。

### Phase 3 — SuAPI 新特性 `PistonBlocks`（估算 9–18 人日）
- [x] 先做 Android 2.5.10.3 偏移定位（通过 `.hydrated` 重放 + 反汇编）：`IsBlockMovable 0x328ee80`、`MovePiston 0x328d7c0`、`ComponentInventoryBase.Load 0x3128e00`（EEType `0x41cc978`）、`ComponentBlockEntity` EEType `0x41cb6b0`、`ComponentDispenser` EEType `0x41cbf98`；`DispenserElectricElement` EEType `0x41fd210`/Simulate `0x32adeb0` 也已定位（本实现无需钩子）。Windows 复用 §4.4 RVA 并核对前导字节。
- [x] 宿主内部 action 派发加内部监听入口（`actions/observer.h` + `filters.h`）供 `PistonBlocks` 处理事件 11（`DROP_ALL`），回调内只做无分配/无重入的槽位快照与清零。
- [x] `features.tsv` 加 bit 15、`contracts.tsv` 行；`PistonBlocks.cs`、`native/piston_adapter.c/.h`、`piston_windows.c`、`piston_android.c`（参数改写 hook、MovePiston wrapper 开/关窗口、DROP_ALL observer 拦截、Load 内 EEType 匹配 FIFO + 立即回填（早于 Simulate，无需 PlaySound/Simulate/每帧回填钩子）、`tick_module` 超时清理、防丢保护、双端卸载恢复、多 Mod 引用计数）。
- [~] 建 `BetterDispenser\probes\PistonBlocksProbe\`（注册 216）并打包；**Android 真机与 Windows 均已验证空/带物品推动携带（推 216 时 `Slot0 Contents=173 Count=3` 拆分为新容器 `Count=2` + 原地掉落 `Pickables Count=1`，物品守恒，位置/朝向保留）；其余旧 §8.5 活塞用例待验证**。
- [x] 目录/文档与 SDK 0.3.9 重新打包；双端宿主构建通过。
- 退出：双端宿主构建通过、**双端核心活塞用例通过，其余待执行**。

### Phase 4 — Mod F2 接入与整体验收（估算 2.2–4.5 人日）
- [x] `Mod\` OnLoad 注册 `MovingBlocks` 事件订阅 + `DispenserPistonCarry`（仅 contents 216 可移动并携带库存）、OnUnload 释放；csproj 启用 `ProjectileHit;PistonBlocks`。
- [~] `.scmod` 已重新打包并复制到 `dist\`；**计划 §1.3 全部矩阵（双端 + 联机 + 存档 + 压测 + 回归）与使用说明/变更记录待完成/执行**。
- 退出：整套验收通过（双端核心用例通过，其余待验证）。

### Phase 5 — SuAPI 新特性 `GameEffects`（bit 16）+ Mod FX（估算 3.5–7 人日）
- [x] 宿主/SDK 实现 `PlaySound` / `SpawnDebris`（本地播放 + 原版联机特效广播；Windows 复用 §4.4 FX RVA；Android 定位 `SubsystemProjectiles.Update 0x3338c40`、`PlayRandomSound 0x3264730`、`AddParticleSystem 0x3327680`、Blocks `0x3d18c48`、广播 `0x330e730/0x31d36d0/0x330efe0`，见 `docs\android-nativeaot-notes.md` §6）。
- [~] `probes\GameEffectsProbe\` 已验证本地音效/碎屑（Windows + Android 真机各 `fx #1..#6 ok`，非法参数被拒绝）；Mod 硝石成功分支已调用；`no_fx.flag` 已在 Windows 验证（路径 `<StorageRoot>/data/BetterDispenser/no_fx.flag`）；**联机广播（房主装 Mod、原版客机可见）尚未实测，Android 文件开关未实测**。
- 退出：FX 本地已验证/联机与原版一致待测，回归通过待补。

### Phase 6 — 发布与收尾（估算 2–3 人日）
- [ ] 最终 `BuildModSdk.ps1` / `BuildWindows.ps1` / `BuildAndroid.ps1`，归档 `build\release\`；`Package.ps1` 校验通过。
- [ ] 自用 fork 发布：在 `cnb.cool/xiaotou.space/SurvivalcraftSuAPI` 打 tag，记录 upstream 基线 `a19d17b` 与 rebase 说明。
- [ ] 兼容性说明（旧宿主拒绝 14/15/16 位号；旧 Mod 不受影响）；文档/目录/版本齐全；最终 `[SuAPI]BetterDispenser.scmod` 副本在 `dist\`，验收报告在 `docs\`。

---

## 7. 开发纪律（来自工作区/仓库规范）

- **改动范围**：Mod 专属只改 `suapi-mod-develop\BetterDispenser\`；宿主/SDK 只改 `repos\SurvivalcraftSuAPI`（`repos\SuAPIMod` 只读参考）。**提交/推送需用户明确指令**（`repos\SurvivalcraftSuAPI\AGENTS.md` 规则）。
- **禁止临时方案/静默兜底**：功能完整实现；失败显式报错；不允许 Android 空桩/降级；不允许「失败就当成功」。
- **诊断与日志**：开发期诊断仅用宿主 `OutputDebugString`/logcat 或 Mod `Console.Error`，验证后移除；不提交残留诊断日志；旧式日志文件不建。
- **行尾**：文本文件 CRLF（`AGENTS.md`）；注意 Git Bash 下 PowerShell 工具写文件后的行尾。
- **私有信息**：不把设备/凭据/私钥写入任何被跟踪文件；`tools\keys`、`assets\` 均已 gitignore。
- **打包规则**：`ModInfo.xml` 扁平字段、`IsMergeLib=false`、`ModInfo.xml` 在 ZIP 根、条目正斜杠、双端库目录 `Lib/Arm64/<Id>.so` + `Lib/X64/<Id>.dll`；由 `PackMod` 生成，不手工重打、禁用 `Compress-Archive`。
- **特性位号**：只追加（14/15/16），永不重排/复用；新 SDK 与宿主成对发布。
- **目录**：探针 Mod 各自独立工程放 `probes\`，不并入 `Mod\`；成品副本放 `dist\`；验收记录放 `tests\`/`logs\`。

---

## 8. 风险与排查提示

| 风险/坑 | 说明 / 应对 |
|---|---|
| Android 偏移定位 | 最大不确定项；先做 Phase 3 定位并设时间盒；复用 `world_access.c` Android 常量、`ServerGM`/features 中的 Android RVA 锚点；Android 目标函数入口可写长度不足时考虑改 EEType vtable 槽指针 |
| Android 真机未连接 | `adb devices` 为空；连接并确认授权后再做真机验证；不能在无设备时宣称 Android 验收通过 |
| `DropAllItems` 入口已被 SuAPI 占用 | `0x17D2A0` 恒被 `patch_game.py`/`link_actions` 改写为 action 11 站点；不要二次挂入口 hook，用宿主内部 action 监听 |
| GC/线程与重入 | hook 回调内调用游戏托管函数（`ChangeCell` 可能分配）走 `services->enter/leave` GameScope（按现有特性写法），不持久化借用对象，压测验证 |
| 与宿主补丁冲突 | 安装自身 hook 前后核对目标前导校验字节（SuAPI patched exe 已有改动站点见 §4.4） |
| 宿主版本配对 | 新特性位号要求新宿主；旧宿主明确拒绝加载新 Mod；Mod 与宿主成对分发 |
| fork 维护 | 不依赖上游合并；改动集中在新目录 + `features.tsv`/`contracts.tsv`/目录表，便于 rebase；维护发布 tag 与变更记录 |
| 规则移植偏差 | 按计划 §1.1 逐条对照；沿用旧验收矩阵；黄金对照（同场景旧 Mod 与新 Mod 结果一致） |
| gcc 静默失败（RC=1 无输出） | `D:\msys64\ucrt64\bin` 必须在 PATH（编译子进程需要其 DLL） |
| PS 5.1 跑不了 `Package.ps1` | 用 `pwsh`（`D:\PowerShell\7\pwsh.exe`） |
| `android-sdk` 等 junction 损坏/丢失 | 按 `tools\README.md` §3 表重建（`New-Item -ItemType Junction`） |

---

## 9. 接手第一步

1. 阅读顺序：本文件 → `docs\betterdispenser-suapi-migration-plan.md` → `tools\README.md` → 旧 Mod `src\dllmain.cpp` 与 `docs\development-plan-dispenserfarm.md` → `repos\SurvivalcraftSuAPI\source\sdk\README.md` 与 `source\sdk\features\Routing|VitalStats|host.c`。
2. 确认环境：新开 pwsh 终端，验证 `pwsh --version`、`adb devices`、`$repo\build\release` 基线产物存在；需要真机验证时先连接 Android 设备。
3. 在 `repos\SurvivalcraftSuAPI` 建分支并开始 **Phase 1**（按 §6 清单）：先做 `features.tsv`/`contracts.tsv`/目录表 → `ProjectileHit.cs` → 宿主 C（先 Windows，可复用 `0x2BA040`）→ SDK 0.3.9 打包 → `ProjectileHitProbe` 验证 → 再做 Android 定位与实现。
4. 每完成一步更新计划文档 checklist，并在 `BetterDispenser\logs\` 记录验证日志；有阻塞/新决策写回 `docs\`。

> 交接状态：环境与基线可复现；Phase 1/2/3 代码与双端构建、Phase 4 Mod 接入与打包已完成；Android 真机与 Windows 核心运行验证通过，Phase 5 `GameEffects` + Mod FX 已实现并通过双端单机运行验证（`tests\phase5-gameeffects-verification.md`）；`repos\SurvivalcraftSuAPI` HEAD `a19d17b`，工作区含未提交改动（`features/ProjectileHit/`、`features/PistonBlocks/`、`actions/observer.h`+`filters.h`、目录表、版本、README、`world_access` 辅助、`ModEntryRuntime`）；`suapi-mod-develop` 仍无提交（`BetterDispenser\` 为未跟踪目录）。
