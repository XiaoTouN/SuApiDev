# Phase 5 GameEffects + Mod FX 验证记录（2026-12-23）
> **历史记录（已废弃方案）**：文中 `PistonBlocks` 特性已按 PR #15 评审删除；当前实现与验收见 `tests/pr15-rework-verification.md`。


## 1. 实现内容

- SuAPI 新特性 `GameEffects`（bit 16，`suapi_game_effects_adapter`）：
  - `GameEffects.cs`：`PlaySound(name, x, y, z, volume, minDistance=3, pitch=0)` 与 `SpawnDebris(blockValue, x, y, z, scale=1)`；C# 侧校验参数并调用 `world_adapter.c` 的 `suapi_game_effects_play_sound` / `suapi_game_effects_spawn_debris`。
  - `native/game_effects_adapter.c/.h`：按 Mod 登记 `feature_state("GameEffects")`，首模块安装/末模块卸载平台钩子；进入带分配预留的游戏作用域（`game->enter(..., true)`），用 `make_string` 构造名字字符串，失败时返回明确状态并抛 `InvalidOperationException`。
  - `native/game_effects_windows.c`：入口钩 `SubsystemProjectiles.Update 0x38DF20` 捕获 `rcx`；`PlaySound` 调 `0x2B7BE0`（保留原版网络特效链接，由原版同时本地播放+广播）；`SpawnDebris` 经 Blocks holder `0x2DA2298` 取块，调虚表 `+0x108`、`AddParticleSystem 0x37BE60` 与碎屑广播 `0x239960`。
  - `native/game_effects_android.c`：入口钩 `SubsystemProjectiles.Update 0x3338c40`（mmap stub 捕获 `x0` 后执行前导 4 条指令跳回 +16）；`PlaySound` 调 `0x3264730`；`SpawnDebris` 经 Blocks holder `0x3d18c48`、虚表 `+0x108`、`0x3327680`，并在主机有远程客户端时经 `0x330e730/0x31d36d0/0x330efe0` 广播碎屑 descriptor。
  - `catalog/features.tsv` bit16、`contracts.tsv`、`members.tsv`、`README.md`。
- Mod 侧：
  - `BetterDispenser.csproj` 当时启用 `ProjectileHit;PistonBlocks;GameEffects;GameControl`（整改后为 `ProjectileHit;MovingBlocks;GameEffects;GameControl` + `SuAPIHooks`）。
  - `BetterDispenserMod.cs` 硝石成功分支调用 `GameEffects.PlaySound("Audio/Impacts/Dirt", X, Y, Z, 0.5f, 3.0f, 0.0f)` 与 `GameEffects.SpawnDebris(hit.Value, X+0.5f, Y+1.5f, Z+0.5f, 1.25f)`；每次 FX 失败写入 `Console.Error` 且不破坏施肥/Consume。
  - `no_fx.flag` 路径：`<GameControls.StorageRoot()>/data/BetterDispenser/no_fx.flag`（Windows 为 `SuAPI 启动根目录\data\BetterDispenser\no_fx.flag`，与旧 Mod `runtimeRoot\data\<mod>\no_fx.flag` 等价；仅关闭 FX，首次施肥时惰性检查）。
- 探针：`probes/GameEffectsProbe/`（`ProjectileHit;GameEffects`），OnLoad 验证非法参数被拒绝，命中时执行两项特效并记录结果。

## 2. 构建结果

| 产物 | SHA256 | 说明 |
|---|---|---|
| `build/release/SDK/SuAPI.SDK.0.3.9.nupkg` | `0f1c176f22d125b3ade6c2c707f27cc2d511b20825fd4464cabbd322659f9498` | 含 GameEffects（最终构建） |
| `build/release/Windows/SuAPI.GameBridge.dll` | `2746071fc7934e8c16ac284caee67720410351eb8a64d8de34aa304627927af3` | 双端构建日志见 `logs/build-windows-gameeffects.log` |
| `build/release/Android/SuAPI.Apk` | `d652e1b8982e2ecb0f583e235cd89aa767d6a3191012b0dbad4f7cc025c2551a` | 日志见 `logs/build-android-gameeffects.log` |
| `Mod/bin/Release/[SuAPI]BetterDispenser.scmod` | `0f5caa0cbbbdad9344f1243a91a18bb6d5dc133f9919b5cbdc593c58f6e059ff` | 最终构建（副本在 `dist/`）；日志见 `logs/build-mod-fx.log` |
| `probes/GameEffectsProbe/bin/Release/[SuAPI]GameEffectsProbe.scmod` | `c34bc3d487af1546ebf60a640693208d0a1be8788022f378f18fd82ba25cf1e6` | 最终构建；日志见 `logs/build-probe-gameeffects.log` |

## 3. Windows 运行验证（2.5.45.0）

- `GameEffectsProbe` + `SceneBuilder` 进入场景世界：
  - `invalid PlaySound rejected.` / `invalid SpawnDebris rejected.`
  - `fx #1..#6 ok at (-155,80,450)/(-148,80,449) value=0xAD/0x66 ...`（种子与盐硝命中均成功执行音效与碎屑，无异常/崩溃）。
- `BetterDispenser` + `SceneBuilder`，注入 B 发射器盐硝：
  - `REPORT B` 全部 3×3 耕地变为 `0x1BCA8`（中心 `0x1B8A8`），无 `[BetterDispenser]` 错误输出 → FX 调用不破坏 F1 逻辑。
- 创建 `release/Windows/data/BetterDispenser/no_fx.flag` 后重跑同一场景：`REPORT B` 仍为 `0x1BCA8/0x1B8A8`，无错误（FX 分支被开关跳过）；证据 `logs/windows-fx-nofx-output.txt`。
- 注：以上为单机运行，网络主机/客户端广播未执行。

## 4. Android 真机运行验证（2.5.10.3，HONOR PCT-AL10）

- 安装新 APK（SHA256 `d652e1b8…`），恢复测试世界备份并加载 `GameEffectsProbe`（同源重建前构建 `409045e8…`；最终构建 `c34bc3d4…` 已在 Windows 复测通过）+ `SceneBuilder`：
  - `invalid PlaySound rejected.` / `invalid SpawnDebris rejected.`
  - `fx #1..#6 ok at (-155,80,450)/(-148,80,449) value=0xAD/0x66 ...`，无 `Fatal signal`、无 `SuAPI-GameEffects` 错误 → Android 端 Update 捕获、PlayRandomSound 与碎屑粒子创建/AddParticleSystem 全部执行成功。
- 加载 `BetterDispenser` + `SceneBuilder`（含 GameControl/GameEffects）：
  - `REPORT A farmland=0x38A8 above=0x23413 dispenser=0x340D8`
  - `REPORT B` 全部 `0x1BCA8`（中心 `0x1B8A8`）
  - 无 `[BetterDispenser]` 错误输出，证明 Android 上 FX 分支与 `StorageRoot()` no_fx 检查均未抛异常。
- 截图：`logs/android-phase5.png`。
- 测试后已恢复手机外部 Mods 为原 TranslationMod 并重新启用 `com.huawei.appmarket`。

## 5. 尚未执行/后续

- 联机广播实测：需联机房主（装 Mod/探针）与原版客户端（未装 Mod）双端，验证客机可见音效/碎屑；当前仅验证单机本地路径与广播代码路径在无远程客户端时安全返回。
- Android 上创建 `no_fx.flag` 的实际文件开关测试（Windows 已验证）。
- `GameEffects` 多 Mod 共享/卸载后钩子恢复、非法/缺失子系统错误路径记录、既有示例 Mod 回归。
- 剩余 §1.3 完整矩阵（8 种子全部、活塞 §8.5 全项、联机/压测）与 Phase 6 发布。
