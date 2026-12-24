# 拆分为 4 个 PR 的交接文档

> 日期：2026-12-23
> 仓库：`D:\workspace\SuApiDev\repos\SurvivalcraftSuAPI`
> 当前分支：`feature/sdk-0.3.12-shared`（clean）

## 1. 已完成状态

### 1.1 原始完整分支（保留，未删除）

- 分支：`feature/sdk-0.3.9-extensions`
- 最新提交：`013200e`（修复 PR #12 评审问题并修复双端活塞携物问题）
- 该提交包含全部评审修复和最终 Android 活塞修复：
  - ItemProcessing / ItemAim / ItemDurability / PistonBlocks 评审修复
  - host_support 卸载失败保留资源
  - InventorySlotWidget 槽位范围校验和共享库存分派
  - GameEffects 更名 PlayRandomSound + GC 句柄
  - ProjectileHit 更名 ProjectileBehaviorHits + 按行为触发说明
  - PistonBlocks Android `AddPickable` RVA 修复（`0x3329f50`）
  - PistonBlocks 按活塞方块 `maxExtension` clamp 移动长度
  - 延迟读取 `ComponentBlockEntity` 坐标
  - 临时 `[DBG]` 日志已全部移除
- 已完成 PC/Android 真机验证；Android 最终 APK 已验证无崩溃、活塞配对正常。
- 根工作区仓库已提交 `76ef02f`（BetterDispenser 与探针同步 0.3.12 接口）。

### 1.2 upstream 状态

- 已执行 `git fetch upstream --prune`。
- `upstream/master` 当前为 `20148f9`（没有更新；原 `04245da` 已合并该提交）。
- 当前拆分的所有分支都以 `upstream/master`（`20148f9`）为起点。

### 1.3 已提交并推送的基础 PR 分支

- 分支：`feature/sdk-0.3.12-shared`
- 本地提交：`3964bc1`（新增共享宿主基础设施与 InventorySlotWidget 槽位读取）
- 已推送到 `origin`：`origin/feature/sdk-0.3.12-shared`
- **尚未创建 PR**。
- 内容：
  - `source/sdk/features/ContentRegistry.cs`
  - `source/sdk/actions/observer.h` + `source/sdk/actions/filters.h`（ActionObserver）
  - `source/sdk/features/host_support.h`
  - `source/sdk/features/game_layout.h`
  - `source/sdk/features/GameControl/native/bridge_observer.c`（共用库存接口分派）
  - `source/sdk/ui/Controls.cs`、`UiRuntime.cs`、`native/widget_tree.c`（InventorySlotWidget.SlotValue/SlotCount）
  - `source/sdk/world/native/world_access.c/.h`（宿主内部格子读写辅助）
  - `source/BuildModSdk.ps1`（ContentRegistry 共享编译条件）
  - `source/sdk/catalog/Generate.ps1`（0.3.12 since 分支）
  - `source/sdk/runtime/ModEntryRuntime.cs`（四个 partial release 声明/调用，未实现时 C# 允许）
  - `README.md`（泛化 0.3.12 说明、InventorySlotWidget 说明、示例包版本 0.3.12）
  - `catalog/contracts.tsv`（widget-tree 行）
  - `catalog/members.tsv`（仅 InventorySlotWidget.SlotValue/SlotCount 两行）
- 已验证：`BuildModSdk.ps1`、`BuildWindows.ps1`、`BuildAndroid.ps1` 全部退出码 0。

### 1.4 已删除但待重建的三个特性分支

为了重新调整共享文件插入位置以避免合并冲突，本地已删除以下三个分支（**未推送过**）：

- `feature/sdk-0.3.12-projectile-effects`
- `feature/sdk-0.3.12-piston-blocks`
- `feature/sdk-0.3.12-item-features`

此前这三个分支已各自构建通过，但直接从 base 提交末尾追加 README/contracts/features 会产生 merge 冲突（已用 `tmp-split-check` 验证冲突，随后 abort/删除）。需按下面第 2 节重新创建。

## 2. 剩余待完成工作

目标：重新创建 3 个特性分支，每个都基于 `feature/sdk-0.3.12-shared`（`3964bc1`），**共享文件插入位置互不重叠**，然后依次推送并在 upstream 创建 4 个 PR。

> 源文件统一从完整分支 `013200e` 取：`git checkout 013200e -- <path>`。
> 注意仓库文本文件统一 CRLF：用 Python 写回时先 `replace('\r\n','\n')` 再 `'\n' -> '\r\n'`，否则 diff 会整文件变化。

### 2.1 分支 A：ProjectileHit + GameEffects

分支名：`feature/sdk-0.3.12-projectile-effects`

创建：
```bash
git checkout -b feature/sdk-0.3.12-projectile-effects feature/sdk-0.3.12-shared
git checkout 013200e -- \
  source/sdk/features/ProjectileHit \
  source/sdk/features/GameEffects \
  source/sdk/world/native/world_adapter.c
```

共享文件修改（从 `013200e` 对应文件抽取，但插入到不同位置）：

- `source/sdk/catalog/features.tsv`：文件末尾追加 `14 ProjectileHit` 和 `16 GameEffects` 两行。
- `source/sdk/catalog/events.tsv`：文件末尾追加 `SuAPI.ProjectileBehaviorHits.Hit` 行。
- `source/sdk/catalog/contracts.tsv`：把 `013200e` 中 `contract` 字段为 `ProjectileHit`、`GameEffects` 的行，插入到 base 的 `Shadows` 行之后（不要追加到末尾，避免与其它特性分支冲突；可自行微调 anchor 但需与其它分支错开）。
- `source/sdk/catalog/members.tsv`：
  - `contract == GameEffects` 的行插入到 `api/SuAPI.GameHooks\t` 行之前。
  - `contract == ProjectileHit` 的行插入到 `api/SuAPI.Routing.Cell\t` 行之前。
- `source/sdk/README.md`：
  - 表格行 `| \`ProjectileHit\` | ... |`、`| \`GameEffects\` | ... |` 插入到 `| \`TerrainSession\` |` 行之后。
  - `## 投射物命中` 与 `## 音效和方块碎屑` 两节（从 `013200e` README 提取）插入到 `## 自定义方法名` 之前。

构建验证：
```bash
pwsh -NoProfile -ExecutionPolicy Bypass -File source/BuildModSdk.ps1 -OutputFolder "D:\workspace\SuApiDev\repos\SurvivalcraftSuAPI\build\split-verify\sdk-pr2"
pwsh -NoProfile -ExecutionPolicy Bypass -File source/BuildWindows.ps1 -OutputFolder "D:\workspace\SuApiDev\repos\SurvivalcraftSuAPI\build\split-verify\win-pr2"
pwsh -NoProfile -ExecutionPolicy Bypass -File source/BuildAndroid.ps1 -OutputFolder "D:\workspace\SuApiDev\repos\SurvivalcraftSuAPI\build\split-verify\android-pr2"
```
（输出目录必须事先不存在；若已有旧目录先移除。）
提交：
```bash
git add -A
git commit -m "新增 ProjectileHit 与 GameEffects 特性"
```

### 2.2 分支 B：PistonBlocks

分支名：`feature/sdk-0.3.12-piston-blocks`

创建：
```bash
git checkout -b feature/sdk-0.3.12-piston-blocks feature/sdk-0.3.12-shared
git checkout 013200e -- source/sdk/features/PistonBlocks
```

共享文件修改：

- `source/sdk/catalog/features.tsv`：把 `15 PistonBlocks` 行插入到表头行 `bit\tname\tfactory` 之后（避免与分支 A/C 的末尾/中段插入冲突；bit 数值已显式编码，顺序不影响 `HostSources` 的数组下标初始化）。
- `source/sdk/catalog/contracts.tsv`：把 `PistonBlocks` 行插入到 base 的 `Circuit` 行之后。
- `source/sdk/catalog/members.tsv`：把 `contract == PistonBlocks` 的行插入到 `api/SuAPI.ProjectPhase\t` 行之前。
- `source/sdk/README.md`：
  - `| \`PistonBlocks\` | ... |` 行插入到 `| \`Shadows\` |` 行之后。
  - `## 活塞携带容器` 节插入到 `## 在布局前修改文字` 之前。

构建验证：同分支 A，改用 `sdk-pr3 / win-pr3 / android-pr3`。
提交：`git commit -m "新增 PistonBlocks 活塞携带容器特性"`

> PistonBlocks 依赖 base 中的 `ActionObserver`、`game_layout.h`、`host_support.h`、`world_access`；不要把 GameEffects 或 Item 特性带进此分支。

### 2.3 分支 C：ItemProcessing + ItemAim + ItemDurability

分支名：`feature/sdk-0.3.12-item-features`

创建：
```bash
git checkout -b feature/sdk-0.3.12-item-features feature/sdk-0.3.12-shared
git checkout 013200e -- \
  source/sdk/features/ItemProcessing \
  source/sdk/features/ItemAim \
  source/sdk/features/ItemDurability
```

共享文件修改：

- `source/sdk/catalog/features.tsv`：把 `17 ItemProcessing`、`18 ItemAim`、`19 ItemDurability` 三行插入到 base 的 `10\tCircuit` 行之后（与分支 A 末尾、分支 B 表头后错开）。
- `source/sdk/catalog/contracts.tsv`：把 `contract` 为 `ItemProcessing`、`ItemAim`、`ItemDurability` 的行插入到 base 的 `TextInput` 行之后。
- `source/sdk/catalog/members.tsv`：把上述三 contract 的所有行（共 30 行）插入到 base 的 `api/Game.InventorySlotWidget.SlotValue\t` 行之前（base 文件末尾附近）。
- `source/sdk/README.md`：
  - 三个表格行插入到 `| \`TerrainMap\` |` 行之后。
  - `## 自定义物品装填`、`## 自定义物品瞄准`、`## 自定义物品耐久` 三节插入到 `## 订阅组件和子系统更新` 之前。

构建验证：同分支 A，改用 `sdk-pr4 / win-pr4 / android-pr4`。
提交：`git commit -m "新增 ItemProcessing、ItemAim 与 ItemDurability 特性"`

### 2.4 合并冲突自测（推送前建议执行）

从 base 创建临时分支并依次合并 A/B/C，确认无冲突且最终 tree 与 `013200e` 一致（除 README/catalog 行顺序可能因 anchor 不同而略有差异，可按需接受；若仍有冲突，检查是否两个分支改了同一文件同一锚点）：

```bash
git checkout -b tmp-split-check feature/sdk-0.3.12-shared
git merge --no-edit feature/sdk-0.3.12-projectile-effects
git merge --no-edit feature/sdk-0.3.12-piston-blocks
git merge --no-edit feature/sdk-0.3.12-item-features
git diff --stat 013200e
git checkout feature/sdk-0.3.12-shared
git branch -D tmp-split-check
```

### 2.5 推送分支

```bash
git push -u origin feature/sdk-0.3.12-shared
git push -u origin feature/sdk-0.3.12-projectile-effects
git push -u origin feature/sdk-0.3.12-piston-blocks
git push -u origin feature/sdk-0.3.12-item-features
```

### 2.6 创建 4 个 PR（CNB API）

凭据可由 Git credential helper 取得（不要把 token 打印/写入文件）：
```bash
TOKEN=$(printf 'protocol=https\nhost=cnb.cool\npath=xiaotou.space/SurvivalcraftSuAPI.git\n\n' \
  | git credential fill 2>/dev/null | sed -n 's/^password=//p')
```

Swagger 已确认接口：
- `POST https://api.cnb.cool/suceru/SuAPI/SurvivalcraftSuAPI/-/pulls`
- Header：`Authorization: Bearer $TOKEN`，`Content-Type: application/json`，`Accept: application/json`（或 `application/vnd.cnb.api+json`）
- Body 字段（`api.PullCreationForm`）：
  ```json
  {
    "title": "...",
    "body": "...",
    "head": "feature/sdk-0.3.12-shared",
    "head_repo": "xiaotou.space/SurvivalcraftSuAPI",
    "base": "master"
  }
  ```
- 当前 `POST` 要求 token 含 `repo-pr:rw`；之前 `GET /pulls/12` 用该 token 已成功。
- PR #12 当前状态：`closed`（不是 open）。

建议 4 个 PR：

1. `feature/sdk-0.3.12-shared` → `master`
   - 标题：`新增共享宿主基础设施与 InventorySlotWidget 槽位读取`
   - 说明：ContentRegistry<T>、ActionObserver、共享宿主辅助、InventorySlotWidget.SlotValue/SlotCount；后续 3 个特性 PR 依赖本 PR，请优先合并。
2. `feature/sdk-0.3.12-projectile-effects` → `master`
   - 标题：`新增 ProjectileHit 与 GameEffects 特性`
   - 说明：ProjectileBehaviorHits.Hit 按行为派发；PlayRandomSound/SpawnDebris + 联机广播；依赖基础 PR。
3. `feature/sdk-0.3.12-piston-blocks` → `master`
   - 标题：`新增 PistonBlocks 活塞携带容器特性`
   - 说明：注册容器 contents、按世界/移动实例/源格/实际落点配对、超时/保存恢复；依赖基础 PR。
   - 注意：此分支文件来自 `013200e`，已包含 Android `AddPickable` RVA `0x3329f50`、`maxExtension` clamp、延迟读取坐标的最终修复。
4. `feature/sdk-0.3.12-item-features` → `master`
   - 标题：`新增 ItemProcessing、ItemAim 与 ItemDurability 特性`
   - 说明：三个物品规则特性；依赖基础 PR。

**重要**：三个特性分支都基于 `feature/sdk-0.3.12-shared` 的 `3964bc1`，而 PR 的 base 必须填目标仓库的 `master`。在基础 PR 合并前，三个特性 PR 的 diff 会同时包含 base 提交内容；PR body 里注明“基于基础 PR，请先合并基础 PR”。基础 PR 以 merge commit 合并后，特性 PR 的 diff 应自动只显示各自特性提交（若 CNB 使用 squash merge，则需把特性分支 rebase 到最新 `upstream/master` 后再推送）。

## 3. 构建/验证产物与清理

- 原始完整构建（review 修复 + Android 最终修复）已更新到：
  - `build/release/Android/SuAPI.Apk`（SHA256 `a2af834941190afc0c3c2ce67bcb53fe70da3ebd35868a9d3624aba9e41d6dfa`）
  - `build/release/Windows/SuAPI.GameBridge.dll`（`4889bc963e00e903d902727d2728270bcf3f9667063f7cda5bd470c7f8e327e7`）
  - `build/release/Windows/SuAPI.WindowsHost.dll`（`a02680a50a64d870e68e69f194cfbd0266e1cae28abb93e2862c5b8cb2d04d13`）
  - SDK 包未因最后的 PistonBlocks host 修复而变化（SDK 只看 C#/打包）。
- 拆分验证过程中生成过 `build/split-verify/`、`build/sdk-*`、`build/windows-build-*`、`build/android-*` 临时目录（均被 `.gitignore` 忽略）；交付前可删除。
- 当前根工作区 `suapi-mod-develop` 修改已提交（`76ef02f`），SDK 仓库原始分支 `feature/sdk-0.3.9-extensions` 提交为 `013200e`。
- 本次只要求提交 4 个 PR；不要 push 到 `upstream` 仓库，只需 push 到 `origin` 并通过 API 创建 PR。

## 4. 关键文件与依赖速查

- 完整参考树：`git show 013200e:<path>`
- 共享基础提交：`3964bc1`
- 原 upstream/master：`20148f9`
- 主工程构建脚本：`repos/SurvivalcraftSuAPI/source/BuildModSdk.ps1`、`BuildWindows.ps1`、`BuildAndroid.ps1`
- 构建输出目录必须不存在；同一 SDK 版本重建后清理 `~/.nuget/packages/suapi.sdk/0.3.12`
- 现有 upstream 上 PR #12 已 closed；不要在 PR #12 上继续提交。
