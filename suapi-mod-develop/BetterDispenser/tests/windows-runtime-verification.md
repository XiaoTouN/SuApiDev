# Windows 运行验证记录（2026-12-23）
> **历史记录（已废弃方案）**：文中 `PistonBlocks` 特性已按 PR #15 评审删除；当前实现与验收见 `tests/pr15-rework-verification.md`。


> 环境：Windows 11，已安装 Microsoft Store 版 Survivalcraft 2 2.5.45.0；宿主为 `build/release/Windows/SuAPI.exe` + `SuAPI.GameBridge.dll`（SHA256 `ab3a17182400b6971ac52b9e451764711c984fda52dcb86f34ae92e0b7410479`）。测试前备份 `%LOCALAPPDATA%\Survivalcraft\Worlds` 与 `Settings.xml`，测试结束后已恢复；测试 Mod（`BetterDispenser.scmod`、`SceneBuilder.scmod`）仅临时复制到 `build/release/Windows/Mods`，结束后移除。

## 1. 启动与场景

- 通过 `SuAPI.exe` 启动游戏，主菜单与存档列表正常（截图 `logs/win-01-menu.png`、`logs/win-02-worlds.png`）。
- 进入 Creative 世界 `Bright Glade`（存档目录 `World1`），`SceneBuilder` 在坐标附近生成 A/B/C/C2 场景（首次运行时等待区块生成后成功；重试日志已从最终证据中剔除）。
- 为便于观察，将存档中玩家 `Body.Position` 调整到场景上方；进入后用鼠标视角得到场景俯视图（截图 `logs/win-13-look-test.png` 及放大裁剪 `logs/win-13-look-test-crop.png`）。

## 2. F1：ProjectileHit 回调 + BetterDispenser 规则

- 通过编辑 `World1/Project.xml` 向场景 A 发射器 `(-155,82,450)` 注入 `Slot0 Contents=173 Count=1`（种子），向场景 B 发射器 `(-148,82,450)` 注入 `Slot0 Contents=102 Count=1`（盐硝）。
- 重新进入世界后 `SceneBuilder` 输出：
  - `REPORT A farmland=0x38A8 above=0x23413 dispenser=0x340D8`
    - 上方格由 `0x3800` 变为 `0x23413`：`contents=19`（TallGrass）、`data=8`，即种子命中后成功种出植物；发射器 `0x340D8` 为空。
  - `REPORT B [ -1,-1]=0x1BCA8 [ 0,-1]=0x1BCA8 [ 1,-1]=0x1BCA8 [ -1,0]=0x1BCA8 [ 0,0]=0x1B8A8 [ 1,0]=0x1BCA8 [ -1,1]=0x1BCA8 [ 0,1]=0x1BCA8 [ 1,1]=0x1BCA8`
    - 3×3 耕地全部为 `data=6`（氮值=3），中心格含原光照位为 `0x1B8A8`。
- 该结果同时验证了 Windows 端 `ProjectileHit` 挂钩与 `RhpPInvoke/RhpPInvokeReturn`（`0xa82010/0xa82060`）转换、`ReadCell`、`ChangeCell` 与 `Consume` 在真实游戏线程中正常工作，进程无崩溃。

## 3. PistonBlocks：带物品推动

- 恢复测试前保存的场景存档，向 C2 发射器 `(-144,80,452)` 注入 `Slot0 Contents=173 Count=3`，并将玩家保持在场景附近使区块/electric 模拟处于加载状态；`SceneBuilder` 将 C2 开关 `(-145,81,452)` 置为 ON。
- 运行后 `SceneBuilder` 输出：
  - `REPORT C2 x-146=0x3C00 x-145=0x27CED x-144=0x23CEE x-143=0x2C0D8 x-142=0x3C00 x-141=0x3C00 switch=0x27C8D`
    - `(-145,80,452)` 活塞 `contents=237`、`data=9`（extended=1）；
    - `(-144,80,452)` 旧位置变为活塞头 `contents=238`；
    - `(-143,80,452)` 发射器 `contents=216`、`data=11`（朝向/模式保留）。
  - 结束世界后解析 `Project.xml`：`(-143,80,452)` 的 Dispenser `Slot0 Contents=173 Count=2`；`Pickables` 中另有一个 `Value=173 Count=1`（旧位置发射器在推动前被开关同一连接路径通电发射一枚种子）；`2 + 1 = 3` 守恒，`DropAllItems` 未造成额外掉落。
- 截图 `logs/win-16-aerial-after.png`（放大裁剪 `logs/win-16-aerial-after-crop.png`）可见活塞伸出、发射器移位；对照 `logs/win-13-look-test-crop.png` 为激活前状态。
- 独立 stdout 证据保存在 `logs/windows-runtime-output.txt`（最后一次加载的 `REPORT C2` 即推动后状态）。

## 4. 尚未执行的运行验证

- Windows：`ProjectileHitProbe` 的 Pickable 不触发/非权威写入报错/多 Mod/OnUnload；活塞完整 §8.5 矩阵（粘性回拉、非粘性、推链、受阻、箱子不可推、电力时序、连续 20+ 次、存档重进、多 Mod 卸载）、联机、压测。
- Android：同前（见 `tests/android-runtime-verification.md` §4）。
- Phase 5 `GameEffects` + FX 尚未实现。
