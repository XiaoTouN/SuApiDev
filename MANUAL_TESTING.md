# SuAPI 模组手动测试指南（通用）

> 适用范围：`suapi-mod-develop/<ModName>/` 下所有 SuAPI 模组的 Windows / Android 手动测试，以及 `repos/SurvivalcraftSuAPI/` 通用宿主 / SDK 扩展的特性验证。
> 硬性规范见 `AGENTS.md`。本文只描述操作流程与验收方法；测试辅助 Mod、探针与截图日志不得进入最终发布包。

## 0. 测试原则

- **先备份**：测试前备份游戏存档、设置与手机原有 Mods；只用测试世界或备份世界，不直接改用户正式存档。
- **可恢复**：测试结束后恢复原存档、移除测试 Mod/探针、恢复被临时停用的系统组件。
- **证据完整**：记录宿主版本、设备/系统、Mod 哈希、测试步骤、预期/实际结果、日志与截图路径；仅“构建成功”不能算运行验收通过。
- **不碰凭据**：不询问、不记录、不代替用户输入账号、密码、令牌；临时绕过安装器校验只能通过可恢复的系统设置调整完成。
- **先探针后主 Mod**：宿主/SDK 新特性先用 `probes/<Name>Probe/` 最小探针验证正向、反向与卸载恢复，再测正式 Mod。
- **无诊断残留**：开发期诊断日志测试后清除；最终 `.scmod` 不包含调试日志、测试辅助 Mod 或探针。

## 1. 测试前准备

### 1.1 构建产物

在对应仓库/工程目录执行：

```powershell
# 通用宿主 / SDK 改动后
pwsh -File repos\SurvivalcraftSuAPI\source\BuildModSdk.ps1
pwsh -File repos\SurvivalcraftSuAPI\source\BuildWindows.ps1
pwsh -File repos\SurvivalcraftSuAPI\source\BuildAndroid.ps1

# Mod / 探针
cd suapi-mod-develop\<ModName>\Mod
dotnet build -t:PackMod -p:SuAPINdk="D:\Android\ndk\r27d"
```

- 构建脚本要求输出目录**事先不存在**；重复构建前先把旧目录改名或移走。
- 同一 SDK 版本重新构建后，删除 NuGet 缓存再编译 Mod：
  ```powershell
  Remove-Item -Recurse -Force "$env:USERPROFILE\.nuget\packages\suapi.sdk\<版本号>"
  ```
  并确认 `dotnet nuget list source` 中的 `SuAPI` 源指向最新 `build\release\SDK`。
- 记录最终产物的 SHA256（SDK nupkg、Windows 宿主、Android APK、Mod `.scmod`、探针 `.scmod`）。

### 1.2 备份用户数据

- **Windows**：
  - 复制 `%LOCALAPPDATA%\Survivalcraft\Worlds` 与 `%LOCALAPPDATA%\Survivalcraft\Settings.xml` 到临时备份目录。
  - 记录 `repos\SurvivalcraftSuAPI\build\release\Windows\Mods\` 原内容（建议测试前为空）。
- **Android**：
  - 备份应用数据：
    ```bash
    adb backup -noapk -f backup.ab com.candyrufusgames.survivalcraft2su
    ```
    在手机上确认“备份我的数据”。
  - 备份手机原有外部 Mods：
    ```bash
    MSYS_NO_PATHCONV=1 adb pull /sdcard/Android/data/com.candyrufusgames.survivalcraft2su/files/Mods backup-mods
    ```
- **测试世界**：优先新建独立世界或使用已备份的专用测试世界；正式世界只读不写。

## 2. Windows 手动测试

### 2.1 部署 Mod

1. 把要测的 `.scmod` 复制到：
   `repos\SurvivalcraftSuAPI\build\release\Windows\Mods\`
2. 同一 `Identifier` 不能同时存在两个 `.scmod` 文件，否则加载会报 `Duplicate installed Mod Identifier`。
3. 只保留本次测试需要的 Mod/探针；测试辅助 Mod（场景搭建、诊断探针）不得随最终发布包交付。

### 2.2 启动并捕获 Mod 输出

- 直接双击 `SuAPI.exe` 可启动；需要查看 Mod 日志时，用重定向启动：
  ```powershell
  $root = 'D:\workspace\SuApiDev\repos\SurvivalcraftSuAPI\build\release\Windows'
  $out  = 'D:\workspace\SuApiDev\logs\win-out.log'
  $err  = 'D:\workspace\SuApiDev\logs\win-err.log'
  Start-Process -FilePath "$root\SuAPI.exe" -WorkingDirectory $root `
    -RedirectStandardOutput $out -RedirectStandardError $err
  ```
- 游戏自身日志位于 `build\release\Windows\Logs\Game.log`。
- 强制重新加载 Mod 前先完全退出游戏/启动器，再重新启动。

### 2.3 进入世界与触发用例

1. 主菜单 → **PLAY** → 选择测试世界 → **PLAY!** 进入世界。
2. 等待世界/区块加载完成，再执行测试操作。
3. 需要测试容器槽位（如发射器）时：
   - 在游戏内暂停 → **QUIT** 正常退出并落盘；
   - 确认进程已退出；
   - 修改 `Worlds\<世界目录>\Project.xml` 中对应 BlockEntity 实体的 `Slots`；
   - 重新启动并进入世界。
4. 可用 `probes/SceneBuilder` 等开发辅助 Mod 搭建固定坐标场景并输出 `REPORT ...` 数值；辅助 Mod 只用于测试，不进入 `dist/`。

### 2.4 观察与判定

- 检查重定向输出、`Game.log`：
  - `SuAPI-Mods: START ... result=Loaded.`
  - 探针/辅助 Mod 的预期输出（坐标、方块值、数量、状态码）
  - 不应出现未处理异常、宿主错误或进程崩溃。
- 检查游戏内实际表现并截图（画面、场景、界面、结果提示）；截图保存到对应 Mod 的 `logs/` 或 `tests/` 引用的路径。
- 需要重复测试同一世界时，退出游戏后恢复测试前存档备份，避免上次结果污染下次验证。

### 2.5 退出与清理

- 游戏内 **Esc → Quit** 正常退出（不要直接强杀进程，否则存档可能不落盘）。
- 恢复 `%LOCALAPPDATA%\Survivalcraft\Worlds` 与 `Settings.xml` 备份。
- 移除 `build\release\Windows\Mods\` 中的测试 Mod/探针。
- 删除临时日志/测试存档副本（需要留证的内容整理到 `tests/` / `logs/`）。

## 3. Android 真机手动测试

以下以 SuAPI Android 包名 `com.candyrufusgames.survivalcraft2su` 为例；其他设备/环境按实际包名与路径调整。

### 3.1 安装测试 APK

```bash
adb install -r D:/workspace/SuApiDev/repos/SurvivalcraftSuAPI/build/release/Android/SuAPI.Apk
```

- 记录安装后的 `lastUpdateTime` 与 APK 哈希。
- 若系统安装器弹出风险/备案/账号验证提示：按设备界面正常确认；**不要在电脑端输入或记录用户账号密码**。
- 如设备安装器强制校验导致无法安装，可在用户设备上临时停用系统应用市场（例如华为设备）：
  ```bash
  adb shell pm disable-user --user 0 com.huawei.appmarket
  # 安装完成后必须恢复
  adb shell pm enable com.huawei.appmarket
  ```
- 安装失败 `INSTALL_FAILED_UPDATE_INCOMPATIBLE` 通常是签名不一致：确认备份后按需卸载旧包重装，注意会清空应用数据。

### 3.2 部署 Mod/探针

```bash
adb shell am force-stop com.candyrufusgames.survivalcraft2su
MSYS_NO_PATHCONV=1 adb shell rm -f /sdcard/Android/data/com.candyrufusgames.survivalcraft2su/files/Mods/*.scmod
MSYS_NO_PATHCONV=1 adb push "D:/path/[SuAPI]<ModName>.scmod" \
  /sdcard/Android/data/com.candyrufusgames.survivalcraft2su/files/Mods/<ModName>.scmod
MSYS_NO_PATHCONV=1 adb shell ls /sdcard/Android/data/com.candyrufusgames.survivalcraft2su/files/Mods/
```

- 所有带远程路径的 `adb shell`/`adb push` 都加 `MSYS_NO_PATHCONV=1`（Git Bash 会错误转换 `/sdcard/...`）。
- 同一 `Identifier` 不能放两个文件。
- 外部 Mods 复制/启动后会被 SuAPI 载入内部 `no_backup/SuAPI/Mods/`；修改外部 Mods 后需 `force-stop` 再启动才会重新加载。

### 3.3 准备测试世界与存档

- 进入/恢复测试世界：
  ```bash
  adb shell wm dismiss-keyguard
  adb restore backup.ab     # 手机上点击确认恢复
  ```
- 修改容器槽位的方法：
  1. 游戏内正常退出世界，`adb shell am force-stop com.candyrufusgames.survivalcraft2su`；
  2. 用 `adb backup` 取得最新备份；
  3. 解压备份内 `Documents/Worlds/<World>/Project.xml`，编辑对应实体 `Slots`；
  4. 重新打包备份（保留 `ANDROID BACKUP\n5\n1\nnone\n` 头 + zlib tar）并 `adb restore`；
  5. 重新启动进入世界验证。
- 不要修改手机上的正式存档；测试后恢复备份或删除测试世界。

### 3.4 启动与操作

```bash
adb logcat -c
adb shell monkey -p com.candyrufusgames.survivalcraft2su -c android.intent.category.LAUNCHER 1
```

- 启动后等待游戏主菜单加载；通过截图确定界面状态：
  ```bash
  adb exec-out screencap -p > logs/android-menu.png
  ```
- 需要精确坐标时：
  ```bash
  MSYS_NO_PATHCONV=1 adb shell uiautomator dump /data/local/tmp/ui.xml
  MSYS_NO_PATHCONV=1 adb shell cat /data/local/tmp/ui.xml
  ```
  或根据截图坐标使用：
  ```bash
  adb shell input tap <x> <y>
  ```
- 屏幕横竖屏切换时以截图/uiautomator 当时的坐标为准；失败时先截图确认当前界面，不要盲点。
- 进入测试世界，等待加载/场景就绪后执行用例；必要时截图保存证据。

### 3.5 读取日志与判定

```bash
adb logcat -d | grep -E "SuAPI-Mods|SuAPI-|DOTNET|Fatal signal|AndroidRuntime"
```

重点检查：

- `SuAPI-Mods: START pid=... id=<Id> hash=... result=Loaded.`
- 探针/Mod 的预期日志（坐标、数值、状态）
- 无 `Fatal signal 6 (SIGABRT)` / `SIGSEGV` / `AndroidRuntime` 异常
- 无宿主错误日志（如 `SuAPI-World`、`SuAPI-GameEffects` 等 Error 级输出）

可将关键日志摘录与截图路径写入 `suapi-mod-develop/<ModName>/tests/` 记录。

### 3.6 退出与清理

1. 游戏内暂停 → 退出世界（确保存档落盘），再：
   ```bash
   adb shell am force-stop com.candyrufusgames.survivalcraft2su
   ```
2. 清理测试 Mod/探针并恢复手机原 Mods：
   ```bash
   MSYS_NO_PATHCONV=1 adb shell rm -f /sdcard/Android/data/com.candyrufusgames.survivalcraft2su/files/Mods/*.scmod
   MSYS_NO_PATHCONV=1 adb push backup-mods/<原Mod>.scmod \
     /sdcard/Android/data/com.candyrufusgames.survivalcraft2su/files/Mods/<原Mod>.scmod
   ```
3. 恢复临时停用的系统组件：
   ```bash
   MSYS_NO_PATHCONV=1 adb shell pm enable com.huawei.appmarket
   MSYS_NO_PATHCONV=1 adb shell pm list packages -d
   ```
4. 如需恢复测试前存档：`adb restore` 原备份并确认。

## 4. 通用验收用例

按被测功能选择并记录结果：

| 类别 | 用例 |
|---|---|
| 加载 | 宿主安装/更新后 Mod 加载成功，`START ... result=Loaded.`，无重复 Identifier 错误 |
| 正向 | 事件触发、方块/地形变更、容器/槽位、物品数量、状态值符合设计 |
| 反向 | 非法参数、坐标越界、非权威世界、空槽位/错误方块、缺失依赖时明确报错/拒绝，不静默成功 |
| 生命周期 | `OnUnload` 后订阅解除、钩子恢复、功能回到原版；再次加载可用 |
| 多 Mod | 两个 Mod 同时使用同一特性时共享/隔离符合约定，无冲突崩溃 |
| 存档 | 正常退出重进后地形、容器物品、作物/数值状态保留 |
| 联机 | 房主装 Mod、未装 Mod 客户端的地形同步、物品守恒、音效/粒子广播可见（未测须明确标注） |
| 稳定性/性能 | 连续触发 20+/100+ 次无崩溃/泄漏/日志刷屏，帧率无明显下降 |
| 清理 | 测试后无残留探针、临时日志、调试输出、测试 Mod |

### SuAPI 宿主/SDK 新特性额外检查

- 使用 `probes/<Name>Probe/` 在 **Windows 与 Android 真机**都执行正向/反向/卸载恢复/多 Mod 用例。
- 验证宿主钩子在最后一个 Mod 卸载后恢复、重装后用同一二进制仍能工作。
- 确认旧宿主拒绝未知特性位号（`Unsupported SDK feature set`），旧 Mod 不受影响。
- 核对新增宿主 C 双端编译（`-Wall -Wextra -Werror`）、导出符号、Android 16 KiB 对齐与 `build\release\` 产物哈希。

## 5. 测试记录模板

每次正式验证建议在 `suapi-mod-develop/<ModName>/tests/<主题>.md` 记录：

```text
日期：
宿主 / SDK / Mod 哈希：
设备或系统（Windows 版本 / Android 机型与系统版本）：
测试世界与准备步骤（备份/注入/场景坐标）：
用例编号、输入、预期结果、实际结果、日志/截图路径：
未验证项（明确列出，不得默认通过）：
测试后清理状态（存档/Mods/系统组件/进程）：
```

证据文件放在 `tests/` 与 `logs/`；关键截图在报告中引用相对路径。最终交付前删除临时原始日志与测试辅助 Mod，只保留必要的验收记录。

## 6. 常见问题排查

| 现象 | 排查 |
|---|---|
| Mod 未加载 / `Duplicate installed Mod Identifier` | 检查 `Mods` 目录是否残留同名/同 Identifier 文件；重启前 `force-stop` |
| Windows 看不到 Mod 输出 | 是否用 `-RedirectStandardOutput` 启动；`Logs\Game.log` 是否只记录游戏自身日志 |
| Android 某次测试结果已被上次污染 | 退出并 `force-stop`，恢复测试前世界备份；或删除/恢复 `Project.xml` |
| `adb push`/`adb shell` 路径变成 `D:/Git/...` | 命令前加 `MSYS_NO_PATHCONV=1`，路径带空格加引号 |
| PowerShell 找不到含 `[SuAPI]` 的文件 | 使用 `-LiteralPath`；避免把 `[ ]` 当通配符 |
| 构建脚本失败提示输出目录已存在 | 先重命名/移走 `build\release\SDK`、`Windows`、`Android` 再重建 |
| Mod 仍使用旧 SDK/旧行为 | 删除 `~/.nuget/packages/suapi.sdk/<版本>`，确认 NuGet 源并重新执行 `PackMod` |
| 构建脚本报 `vswhere`/DLL 缺失 | Git Bash 中 `unset NoDefaultCurrentDirectoryInExePath`，确保 `D:\msys64\ucrt64\bin` 在 PATH |
| 强杀游戏后改动没保存 | 必须游戏内正常退出（Windows Esc → Quit；Android 暂停 → 退出）再编辑/恢复存档 |
| Android 安装器要求账号验证 | 不要代输入密码；可在设备上手动确认，或临时停用应用市场并在完成后恢复 |
| 出现 `Fatal signal 6 (SIGABRT)` | 查看 logcat 全量栈与宿主日志；检查是否在托管入口直接调用游戏作用域（NativeAOT 转换问题）、钩子前导校验/恢复、GC 作用域配对 |
| 截图显示黑屏/加载中 | 等待世界/区块完全载入后再截图；Android 先看 `screencap` 确认当前前台界面与方向 |
| 测得结果与预期不符 | 先排除存档污染/旧 Mod/旧 SDK/未重新加载；再核对坐标、方块值编码（`contents=value&0x3FF`、`data=value>>14`）与日志 |

## 7. 快速命令索引

```powershell
# 构建
pwsh -File repos\SurvivalcraftSuAPI\source\BuildModSdk.ps1
pwsh -File repos\SurvivalcraftSuAPI\source\BuildWindows.ps1
pwsh -File repos\SurvivalcraftSuAPI\source\BuildAndroid.ps1
dotnet build -t:PackMod -p:SuAPINdk="D:\Android\ndk\r27d"
```

```bash
# Android 常用
adb devices -l
adb install -r SuAPI.Apk
adb shell am force-stop com.candyrufusgames.survivalcraft2su
MSYS_NO_PATHCONV=1 adb shell ls /sdcard/Android/data/com.candyrufusgames.survivalcraft2su/files/Mods/
MSYS_NO_PATHCONV=1 adb push "D:/path/[SuAPI]Xxx.scmod" /sdcard/Android/data/com.candyrufusgames.survivalcraft2su/files/Mods/Xxx.scmod
adb logcat -c
adb shell monkey -p com.candyrufusgames.survivalcraft2su -c android.intent.category.LAUNCHER 1
adb exec-out screencap -p > shot.png
adb logcat -d | grep -E "SuAPI-Mods|SuAPI-|DOTNET|Fatal signal"
adb backup -noapk -f backup.ab com.candyrufusgames.survivalcraft2su
adb restore backup.ab
```

本工作区已有的辅助参考：
- `suapi-mod-develop/BetterDispenser/probes/SceneBuilder`（开发辅助场景 Mod，不进发布包）
- `suapi-mod-develop/BetterDispenser/scripts/windows_ui.ps1`（Windows 窗口焦点/点击/截图脚本参考）
- `suapi-mod-develop/BetterDispenser/tests/` 中的实际验证记录示例

