# Android 真机运行验证记录（2026-12-23）
> **历史记录（已废弃方案）**：文中 `PistonBlocks` 特性已按 PR #15 评审删除；当前实现与验收见 `tests/pr15-rework-verification.md`。


> 设备：HONOR PCT-AL10（Android 10 / SDK 29 / arm64-v8a）。宿主：SuAPI Android 2.5.10.3 适配 APK。测试世界由开发辅助 Mod `probes/SceneBuilder` 搭建；Mod 通过外部 `files/Mods` 加载。测试期间为绕过华为安装器账号验证，临时停用 `com.huawei.appmarket`（验证结束后恢复）；该临时措施不属于交付内容。

## 1. ProjectileHit（Phase 1/2）

- 探针：`ProjectileHitProbe.scmod` + `SceneBuilder.scmod`。
- 投掷物命中真实方块（种子 `value=0xAD`，`contents=173`，`seedType=0`，`owner=False`，坐标 `(-155,80,450)`，`face=4`）触发 `ProjectileHits.Hit`：
  - `enter #1 value=0xAD owner=False pos=(-155,80,450) face=4`
  - `hit #1 value=0xAD contents=173 seedType=0 owner=False pos=(-155,80,450) face=4 target=0x38A8 audits=0`
  - `plant ChangeCell readback=0x20013 expected=0x20013`（`contents=19` TallGrass、`data=8`，含光照位后为 `0x23413`）
  - `consumed projectile (ToRemove=1).`
- 盐硝投射物（`value=0x66`，`contents=102`）同样触发事件并可读取目标格：`hit #2/#3/#4 value=0x66 contents=102 ... target=0x38A8`。
- 调试期间曾因在托管代码内直接调用 `game->enter` 触发 SIGABRT；改为在 `hit_handler` 内先做 `RhpPInvoke/RhpPInvokeReturn` 转换后解决（见 `docs/android-nativeaot-notes.md` §5）。移除临时日志并重建最终宿主（`SuAPI.Apk` SHA256 `cc068463bb83fa62e51301c4d64c5e21316b193d8ba24bf84f04b9c1b173dbe2`）后重新冒烟，无崩溃、无 `SuAPI-ProjectileHit` 调试日志输出。

## 2. BetterDispenser F1 规则

- 加载 `BetterDispenser.scmod`（SHA256 `02948844...`）+ `SceneBuilder.scmod`，喂入种子与盐硝发射器槽位后读取场景报告：
  - 场景 A：`farmland=0x38A8 above=0x23413 dispenser=0x340D8`
    - 上方格 `0x23413`：`contents=19`（TallGrass）、`data=8`，即由种子投射物种出植物（基础值 `0x20013` 含光照位）。
    - 发射器空（`0x340D8`，槽位已消耗）。
  - 场景 B：中心 `(-148,80,450)` 及周围 3×3 耕地全部变为 `0x1BCA8`（中心 `0x1B8A8`）：
    - `contents=0xA8=168`（耕地），`data=6`（氮值字段 = 3），符合盐硝施肥规则。
- 注：探针未 Consume 盐硝投射物时同一次命中可重复触发多次；Mod 侧按计划在成功时 Consume。

## 3. PistonBlocks 携带容器（Phase 3/4，Android 真机）

- 场景 C2：活塞 `(-145,80,452)` 朝 +X，发射器 `(-144,80,452)`（`data=11`，direction=3/shoot=true），活塞上方开关 `(-145,81,452)` 初始 OFF（`0x23C8D`，face=4/on=false）。
- 通过 `adb backup` 取出并编辑 `Project.xml`，向坐标 `(-144,80,452)` 的 Dispenser 注入 `Slot0 Contents=173 Count=3` 后恢复；再启用开关（写入 `data=9`）。
- 运行结果（`SceneBuilder` REPORT C2）：
  - `x-146=0x3C00 x-145=0x27CED x-144=0x3C00 x-143=0x2C0D8 x-142=0x3C00 x-141=0x3C00 switch=0x2408D`
  - 活塞 `(-145,80,452)`：`contents=237`、`data=9`（extended=1）。
  - 原位置 `(-144,80,452)` 变空气；发射器移动到 `(-143,80,452)`：`contents=216`、`data=11`（朝向/模式保留）。
- 退出存档后解析 `Project.xml`：
  - 新坐标 `(-143,80,452)` 的 Dispenser：`Slot0 Contents=173 Count=2`。
  - `Pickables` 中另有 `Value=173 Count=1`，位置 `(-146.28607,67.00057,427.729)`：由于开关安装面连接路径包含 `(1,-1,0)` 邻居，旧位置发射器在被推动前被同时通电发射了一枚种子；`2（新槽位）+ 1（掉落可拾取种子）= 3`，物品守恒，`DropAllItems` 未外漏，新实体槽位由 `ComponentInventoryBase.Load` 钩子回填。
- 场景 C（旧场景，空容器）亦保持移动后稳定，无崩溃。

## 4. 尚未执行的运行验证

- PistonBlocks 其余矩阵：空/有物品推拉（多方向、长度、粘性回拉、非粘性、推链、受阻、箱子等仍不可推、电力时序稳定发射一次、连续推拉 20+ 守恒、存档重进、多 Mod 共享/卸载恢复）。
- ProjectileHit 其余：Pickable 不触发、非权威写入报错、多 Mod、OnUnload 恢复、联机。
- Windows 运行验证（已按同一机制加入 `RhpPInvoke/RhpPInvokeReturn` 转换，待 Windows 端运行）。
- Phase 5 `GameEffects` + FX 尚未实现。
