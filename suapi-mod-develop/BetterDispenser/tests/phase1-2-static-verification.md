# Phase 1 / Phase 2 构建与静态验证记录（2026-12-22）

> 本记录只包含已完成并实际验证的步骤。**游戏内/Android 真机运行验证尚未执行**（Windows 需交互式进入世界放置耕地/发射器；Android `adb devices` 当前为空），对应验收项保持未勾选。

## 1. 环境

- `repos/SurvivalcraftSuAPI` 基线 HEAD `a19d17b`（SDK 0.3.8），本轮改动未提交（遵循工作区规则）。
- 工具：PowerShell 7（`pwsh`）、.NET SDK 10.0.405、Python 3.13、NDK r27d、MinGW-w64 GCC 16.2。
- NuGet 源 `SuAPI` 已由 `D:\workspace\sc2mod\suapi\sdk\[SuAPI]SDK`（0.3.8）改为 `build\release\SDK`（0.3.9）。
- 基线产物目录已保留：`build\release\SDK-baseline-0.3.8`、`Windows-baseline`、`Android-baseline`。

## 2. 构建结果

| 产物 | 结果 | 日志 |
|---|---|---|
| `build\release\SDK\SuAPI.SDK.0.3.9.nupkg`（SHA256 `8f400e0344be2558ca2c6fdd6043dae9a8ce916bb76373404f7b2f7aae8c513f`） | 成功 | `logs\build-sdk-0.3.9.log` |
| `build\release\Windows\SuAPI.GameBridge.dll`（含 `ProjectileHit` 宿主 C，`-Wall -Wextra -Werror` 通过） | 成功 | `logs\build-windows-0.3.9.log` |
| `build\release\Android\SuAPI.Apk`（SHA256 `E5E6F2D45CA1E0519800844FAEE14E36464BE0E36A9F7CD7A985D794475FEACF`，含 `projectile_android.c`，arm64 clang `-Wl,--no-undefined` 通过） | 成功 | `logs\build-android-0.3.9.log` |
| `probes\ProjectileHitProbe\bin\Release\[SuAPI]ProjectileHitProbe.scmod`（SHA256 `3497ecfe672f37e3f57a133a58d01355161be35f49a54adf17fa5f6cbe217145`） | 成功 | `logs\build-probe-projectilehit.log` |
| `Mod\bin\Release\[SuAPI]BetterDispenser.scmod`（副本 `dist\[SuAPI]BetterDispenser.scmod`） | 成功 | `logs\build-mod-f1.log` |

## 3. 静态校验

- 探针包 ZIP 结构：`ModInfo.xml`、`icon.png`、`Lib/Arm64/ProjectileHitProbe.so`、`Lib/X64/ProjectileHitProbe.dll`、`Content/`。
- 导出符号（双端）：`SuAPI_ModEntryV2`、`SuAPI_EventInvokeV1`、`SuAPI_LoadingAction`、`SuAPI_GameAdapterV1`、`SuAPI_ProjectileHitDispatchV1` 均存在（`package._android_exports` / `_windows_exports` 校验通过，`PackMod` 自身的必需导出检查也通过）。
- SDK 0.3.9 nupkg 内 `tools/Features.targets` 已为 `ProjectileHit` 生成 `<SuAPIExport Include="SuAPI_ProjectileHitDispatchV1" />` 与条件编译项；`catalog/features.tsv` bit 14、`contracts.tsv`、`events.tsv`、`members.tsv` 已补齐。
- Android 定位（`docs\android-nativeaot-notes.md`）：用 `scripts\android_rehydrate.py` 重放 `.hydrated`，确认 `Projectile` EEType `0x4204380`、`SubsystemBlockBehavior` EEType `0x41f7110`、其 vtable 槽 +0x100 基实现 `0x3267170`（16 字节空方法）与调用点 `0x33391e4` 寄存器约定（x0=behavior、x1/x2=CellFace、x3=WorldItem）；编译产物反汇编确认 `hit_handler(x0, x1, x2, x3)` 按该约定取参。
- Windows 旧 Mod 已实证 RVA：命中基实现 `0x2BA040`（前导 `C3 90×15`）、`Projectile` EEType `0x271D0E8`；字段 `Value@+0x10 / ToRemove@+0x18 / Owner@+0x38` 双端一致。

## 4. 尚未执行（需运行时/真机）

- 探针运行验证：事件触发、Pickable 不触发、`Consume` 后无掉落物、`ChangeCell` 生效、非权威端写失败报错、多 Mod 订阅、OnUnload 恢复。
- `Mod` F1 验收矩阵（plans §1.3）：8 种子、氮/湿润、目标占用、非顶面/非耕地、3×3 施肥、重复施肥、来源过滤、回归、存档、联机；Android 真机。
- Phase 5 FX 尚未实现（计划在 `GameEffects` 特性完成后接入）。

## 5. 运行方式（供下一步执行者）

1. Windows：把 `dist\[SuAPI]BetterDispenser.scmod`（或探针 `.scmod`）放入 `repos\SurvivalcraftSuAPI\build\release\Windows\Mods\`，运行 `SuAPI.exe`；按验收矩阵操作。探针日志输出到游戏日志（`ModLoader.Log`）。
2. Android：连接 ARM64 真机并安装正版 2.5.10.3，安装 `build\release\Android\SuAPI.Apk` 后导入同一个 `.scmod`。
