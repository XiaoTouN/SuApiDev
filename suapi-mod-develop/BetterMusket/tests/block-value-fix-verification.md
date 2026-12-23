# BetterMusket 方块值负 int 修复验证记录（2026-12-23）

> 范围：`ItemProcessing` / `ItemAim` / `ItemDurability` 对 32 位方块值位模式的误判修复及 SDK 0.3.12 双端重建。

## 1. 问题与根因

- 现象：装火药只能装入 1 发（整堆拖入无效）；之后无法装入棉花/子弹；开火提示“先安装火药”。
- 根因：原版 BlockValue 为 32 位位模式，contents 占 bit 0..9、light 占 bit 10..13、18 bit item data 占 bit 14..31。高弹仓状态（如 9 发火药 `(9,0,0)`、`(9,9,0)`、`(9,9,9)` 及部分 `gp=8` 状态）的 data bit 17 置位，使 `int` 的 bit 31 为 1，在 C#/C 中表现为负数，但它是合法方块值。
- 此前 `ItemProcessing.Process`、`ItemAim`（C# 与 C 适配器）、`ItemDurability.SetDamage` 都把负 `int` 当作非法值/错误哨兵，导致处理/瞄准/耐久写回被拒绝。

## 2. 修复

- `ItemProcessing`：`Process` 返回值按原样 32 位位模式写入槽位，不再拒绝负 `int`；仍拒绝负容量和规则异常。
- `ItemAim`：`ViewValue` / `ExpectedWritebackValue` / `FinalValue` / `ProjectileValue` 按原样 32 位位模式参与写槽、比较与投射物替换，不再拒绝负值。
- `ItemDurability`：新增 `SuAPI_ItemDurabilitySetDamageV2(value, damage, &result)`，状态（1 成功/0 无规则/-1 错误）与 32 位方块值分离；保留 V1 导出兼容旧宿主，新宿主使用 V2。
- 更新 `source/sdk/README.md`、`source/sdk/catalog/contracts.tsv` 契约说明。

## 3. 构建产物（实际执行）

| 产物 | SHA256 |
|---|---|
| `repos/SurvivalcraftSuAPI/build/release/SDK/SuAPI.SDK.0.3.12.nupkg` | `b530041197233ae35e2b76e4cf850e3531cfedc5644871e8c196ff62eec8c462` |
| `repos/SurvivalcraftSuAPI/build/release/Windows/SuAPI.GameBridge.dll` | `5d1b18aed92786092e6b9bebfe6d24d02827b447d39a99329b43b0962090f508` |
| `repos/SurvivalcraftSuAPI/build/release/Android/SuAPI.Apk` | `00969fbc174ba3a96a17e2524934fdb6641e05893df96dd15e1113b882b46a92` |
| `suapi-mod-develop/BetterMusket/dist/[SuAPI]BetterMusket.scmod` | `dbea5c62cb9364fe38ad9f9854c96c6505acf63c2974c8b2741d63c11278818b` |

- SDK、Windows/Android 宿主、Mod 与三个探针均按 SuAPI 0.3.12 重新构建通过；Mod 导出符号含 `SuAPI_ItemDurabilitySetDamageV2`。
- Android 端真机加载日志：`START pid=16572 id=BetterMusket hash=dbea5c62... result=Loaded.`，`SCAN_COMPLETE loaded=2`，无宿主错误/Fatal。

## 4. 运行验证

- 用户已在 Windows（2.5.45.0）与 Android 真机（2.5.10.3）完成双端游戏内测试并通过（2026-12-23）；本轮未归档逐用例截图/日志。
