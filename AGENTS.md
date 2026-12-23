# SuApiDev 工作区 — 智能体指南（初版 2026-12-22；通用 SuAPI 开发规范补充 2026-12-23）

本工作区用于开发《生存战争 2》（Survivalcraft 2.5）的 SuAPI 模组，以及按需扩展 SuAPI 宿主 / SDK。
生成依据：`repos/SurvivalcraftSuAPI`（API/SDK/宿主源码，当前 SDK 0.3.9；版本以 `source/sdk/template/` 与 `source/sdk/README.md` 为准）与 `repos/SuAPIMod`（官方示例）。

## 目录布局与职责

```
D:\workspace\SuApiDev\
├─ AGENTS.md / CLAUDE.md     本指南（CLAUDE.md 仅导入本文件）
├─ MANUAL_TESTING.md        双端手动测试通用流程
├─ suapi-mod-develop\        ★ Mod 制作目录 —— 新 Mod 全部放在这里，每个 Mod 一个子目录
└─ repos\                    独立仓库
   ├─ SurvivalcraftSuAPI\    SuAPI 宿主 / SDK / 工具链源码（自有 fork；通用特性扩展在此进行）
   └─ SuAPIMod\              官方 Mod 示例（只读参考；另含 site/、workers/，是网站与 Worker，不是 Mod）
```

- **写入范围**：Mod 专属内容只改 `suapi-mod-develop\`；通用 SuAPI 宿主 / SDK 扩展只改 `repos\SurvivalcraftSuAPI\`；`repos\SuAPIMod\` 只读，不修改、不提交。任何 `git commit` / `git push` 都必须得到用户明确指令。
- 新 Mod 命名：工程目录 / 程序集 / 入口类 / `Identifier` 保持一致，如 `suapi-mod-develop\<ModName>\`。

## 参考入口（先读再写）

| 位置 | 内容 |
|---|---|
| `repos/SurvivalcraftSuAPI/source/sdk/README.md` | **SDK 使用总说明**（能力开关、各特性 API、事件、扩展示例）——动手前必读 |
| `repos/SurvivalcraftSuAPI/source/sdk/catalog/*.tsv` | 能力目录：`members.tsv`（成员，`origin=api` 为可用，`pending`/`missing` 未接入）、`events.tsv`、`contracts.tsv`、`ui-types.tsv`、`update-types.tsv`（`scheduled=1` 可订阅更新）、`features.tsv`、`native.tsv` |
| `repos/SurvivalcraftSuAPI/source/sdk/template/` | 最小工程模板（`ExampleMod.cs` / `.csproj` / `ModInfo.xml`） |
| `repos/SurvivalcraftSuAPI/source/sdk/build/SuAPI.SDK.props/.targets` | MSBuild 集成：`PackMod` 目标、能力开关、源文件自动包含规则 |
| `repos/SurvivalcraftSuAPI/source/sdk/features/`、`runtime/`、`ui/`、`updates/`、`world/` | 各特性的实际 SDK 实现，查 API 行为的最终依据 |
| `repos/SurvivalcraftSuAPI/source/BuildModSdk.ps1` | 从源码生成当前版本 `SuAPI.SDK.<版本>.nupkg`（输出到该仓库 `build/release/SDK/`） |
| `repos/SurvivalcraftSuAPI/AGENTS.md` | SuAPI 仓库自身的开发规则；仅修改 SDK/引擎时相关 |
| `MANUAL_TESTING.md` | Windows / Android 手动测试流程、备份恢复、日志/截图与清理要求 |

> 注意：SuAPI 仓库 `doc/` 目录被 `.gitignore` 忽略，本地克隆里可能不存在，以源码与 `sdk/README.md` 为准。

## 官方示例索引（`repos/SuAPIMod`）

| 示例 | 能力开关 | 演示重点 |
|---|---|---|
| `Demo` | `SuAPIWidgets` | 最小入门：主菜单屏幕扩展 + 自定义按钮 XML |
| `WatchMod` | `SuAPIWidgets` | `RegisterUpdateExtension<SubsystemGameWidgets>`，向 HUD 挂载面板 |
| `TranslationMod` | `SuAPIWidgets` | `Widgets.LabelPresenting` 修改界面文字 + 内嵌资源 |
| `RainWithoutDawn` | `SuAPIWorld` | `World.Updated` 读写天气/时间 |
| `TemperatureImmunity` | `SuAPIFeature=VitalStats`、`SuAPIUpdates` | 体温设定、`ComponentVitalStats`/`ComponentFlu` 更新扩展 |
| `ConsoleMod` | `SuAPIFeature=Console` | 游戏内控制台面板 |
| `CmdBridgeMod` | `SuAPIFeature=GameControl`、`SuAPIWidgets` | Windows 世界管理/联机控制、回环 JSON 桥 |
| `HeadlessRenderingMod` | `SuAPIFeature=GameControl`、`SuAPIWidgets` | Windows 无画面服务器（`<Startup><Windows>Headless</Windows></Startup>`） |
| `ServerGM` | `SuAPIWidgets`、`SuAPIHooks` | `GameHooks`、自定义 `SuAPIExport`（`SuAPI_GameActionV1`） |
| `SuMiniMap` | `SuAPIFeature=TerrainMap` | 地图视图与 `RectangleWidget` 渲染目标 |
| `SuChat` | `SuAPIFeature=Network;Audio;TextInput` | 联机频道、语音采集/流、输入法会话 |
| `SuUndergroundWorld` | `SuAPIFeature=TerrainSession` | 地形切换 / 实体持久化 / 世界生命周期 |
| `SuAPIShadows` | `SuAPIFeature=Shadows` | 自定义着色器与阴影管线 |
| `Channel` | `SuAPIFeature=Circuit` | 电路按钮子类型与模拟行为 |
| `CircuitAutoRouter` | `SuAPIFeature=Routing` | 按物品注册布线控制器 |
| `ControlAnimal` | `SuAPIFeature=ActorControl` | 动物控制 HUD 与操作 |
| `MemoryBankDrawMod` | `SuAPIFeature=MemoryEditor` | 扩展 `EditMemoryBankDialog` |

示例锁定的 SDK 版本不统一（0.3.3 / 0.3.6 / 0.3.8）。**新 Mod 一律引用当前 SDK（当前为 0.3.9，以 `source/sdk/template/ExampleMod.csproj` 为准）**；旧示例缺少的 API 以 `sdk/features/` 和 `catalog/` 为准。
`Channel/Reference`、`MemoryBankDrawMod/Reference` 是旧版参考源码目录，可用于核对行为，不要照搬其接入方式。

## 新建与打包 Mod（标准流程）

1. **建工程**：复制 `repos/SurvivalcraftSuAPI/source/sdk/template/`（或对照 `repos/SuAPIMod/Demo/`）到 `suapi-mod-develop\<ModName>\`，清掉模板自带的 `ExampleMod` 命名。
2. **工程必备文件**：
   - `<ModName>.csproj`：`<TargetFramework>net10.0</TargetFramework>`，`<PackageReference Include="SuAPI.SDK" Version="当前版本" />`（当前为 `0.3.9`）
   - `ModInfo.xml`（规则见下节）
   - `icon.png`（发布包图标）
   - `Content\`（界面/资源，`ContentRoot` 固定为 `Content`）
   - 入口类：顶级类实现 `IMod`，推荐继承 `ModBase`；`OnLoad(IModEventBus, IModInjector)` 注册、`OnUnload()` 解除注册
3. **按需启用能力开关**（写在 csproj 的 `PropertyGroup`，可组合）：
   - `<SuAPIWorld>true</SuAPIWorld>`：`World.Updated`、`Terrain` 等世界服务
   - `<SuAPIWidgets>true</SuAPIWidgets>`：屏幕/弹窗扩展、控件树操作、`Widgets.LabelPresenting`、`SuAPIWidgets` 相关 UI
   - `<SuAPIUpdates>true</SuAPIUpdates>`：`RegisterUpdateExtension<T>`；`SuAPIWidgets` 或 `GameControl` 会自动启用
   - `<SuAPIHooks>true</SuAPIHooks>`：`GameHooks`（`BeforeSimulation`、`Interact`、`WorldDrawing`、`ProjectLifecycle` 等）
   - `<SuAPIFeature>名称[;名称…]</SuAPIFeature>`：选特性，名称区分大小写，取值见 `catalog/features.tsv`：
     `InventoryHud`、`VitalStats`、`MemoryEditor`、`Routing`、`Console`、`ActorControl`、`GameControl`、`TerrainMap`、`Shadows`、`TerrainSession`、`Circuit`、`Network`、`Audio`、`TextInput`
   - 可选：`<SuAPIPackageName>…</SuAPIPackageName>` 指定产物文件名中的 Mod 名（包内库仍按 `Identifier` 命名）
4. **准备 SDK NuGet 源**（每机一次）：拿到含当前版本 `SuAPI.SDK.<版本>.nupkg` 的目录（官方 SDK 发行 ZIP，或本仓库运行 `source/BuildModSdk.ps1` 生成），然后：
   ```powershell
   dotnet nuget add source "<SDK目录，含 nupkg>" --name SuAPI
   ```
   保留 nuget.org（还原 .NET 10 NativeAOT 工具包）。
5. **构建 + 打包**（在工程目录执行）：
   ```powershell
   dotnet build -t:PackMod
   ```
   SDK 依次发布 `win-x64` 与 `android-arm64` 原生库，检查导出符号、ZIP 条目与 Android 16 KiB 对齐，输出 `bin\Release\[SuAPI]<名称>.scmod`。
   可选参数：`-p:SuAPINdk=<NDK目录>`（否则读 `ANDROID_NDK_ROOT` / `ANDROID_NDK_HOME`）、`-p:SuAPIOutput=<成品目录>`。
6. **安装测试**：Windows 把 `.scmod` 放到 SuAPI 启动器同级 `Mods\`；Android 在游戏内 Manage 导入或放到 SuAPI 的 `files/Mods/`。同一份 `.scmod` 双端通用。

### 构建环境要求

- .NET 10 SDK（当前工程 TFM 为 `net10.0`）
- Visual Studio C++ 链接工具 + Windows SDK
- Python 3.11+（`build.py` / `package.py` 打包脚本）
- Android NDK r27d，并设置 `ANDROID_NDK_ROOT`

## ModInfo.xml 规则（`package.py` 强校验）

```xml
<?xml version="1.0" encoding="UTF-8"?>
<Mod>
  <ModInfo>
    <Identifier>YourMod</Identifier>          <!-- [A-Za-z0-9][A-Za-z0-9._-]{0,127} -->
    <LocalizedName>                            <!-- 可选 -->
      <Text lang="en_US">Your Mod</Text>
      <Text lang="zh_CN">中文名</Text>
    </LocalizedName>
    <Version>1.0.0</Version>
    <APIVersion>0.3.0.0</APIVersion>
    <IsMergeLib>false</IsMergeLib>             <!-- 2.5 双端包必须为 false -->
    <Asset><ContentRoot>Content</ContentRoot></Asset>
  </ModInfo>
  <Dependencies />
</Mod>
```

- `<Version>` / `<APIVersion>` / `<IsMergeLib>` 必须**扁平**直接挂在 `<ModInfo>` 下，禁止嵌套写法；禁止 DTD。
- 可选 `<ShortCode>`（下载短码）与 `<LocalizedName>`。
- 包结构由 SDK 生成：`ModInfo.xml` 在 ZIP 根、`Content/`、`icon.png`、`Lib/Arm64/<Identifier>.so`、`Lib/X64/<Identifier>.dll`；`IsMergeLib=false` 表示分平台库。
- 禁止把 Engine / Survivalcraft / EntitySystem 等游戏程序集打入 Mod。
- **不要手工重打包**，也不要使用 `Compress-Archive`（反斜杠条目会导致 ModLoader 匹配失败）；需要可复现打包就用 `PackMod`。
- 平台/宿主条件：SDK 版本必须与配对的双端宿主一致（当前目标游戏版本 Windows 2.5.45.0 / Android 2.5.10.3），清单 `APIVersion` 为 `0.3.0.0`。

## SDK 编程要点

- 插件入口唯一：一个包一个顶级 `ModBase` 子类，SDK 依据 `ModInfo.xml` 生成名称、版本、依赖与原生入口。
- 常规模式：`OnLoad` 中订阅/注册并把令牌存字段，`OnUnload` 中释放/退订（`token?.Dispose()`、`-=`）。
- 事件：`events.SubscribeEvent(ModEvents.LoadingInitialize, handler, EventPriority.NORMAL)`、`ModEvents.FrameUpdate`、`ModEvents.CircuitAdded/Removed/Simulated`；`World.Updated`（`WorldUpdate` 仅在回调内有效，回调后宿主统一写回天气/时间）。
- 更新扩展：`events.RegisterUpdateExtension<T>(Name, host => new Xxx(host), EventPriority.NORMAL)`；`Update` 中允许原版执行需 `base.Update(dt)`，`AfterUpdate` 用 `InvocationResult.HostExecuted` 判断原版是否执行；同一 Mod 同类型+owner 只能登记一次；扩展内禁止 `async void`（编译报 `SUAPI003`）。
- UI 扩展：`RegisterScreenExtension<T>(name, owner, host => …)` / `RegisterDialogExtension<T>(…)`，在 `Attached` 挂载、`Detached` 清理；每个弹窗/视口独立实例。
- 特性 API 入口（详见 `sdk/README.md` 表格）：`ModNetwork`、`AudioCapture`/`AudioStream`、`TextInputSession`、`GameControls`/`GameSessions`、`InventoryHud.Register`、`VitalStats.SetTemperature`、`MemoryEditor.Register`、`ConsolePanel.Register`、`ActorControls.Register`、`Circuit.Register`、`RoutingTool.Register`、`TerrainMap.Register`、`ShadowPipeline.Register`、`TerrainSession.Register`。
- 自定义方法名：在顶级 `partial class` 中用 `[SuAPILink("Game.…")]` 声明 `static partial` 方法；签名不匹配报 `SUAPI002`。
- 查 API 顺序：`catalog/members.tsv`（`origin=api`）→ 对应 `sdk/features/<能力>/` 源码 → `repos/SuAPIMod` 中同类示例。

## 开发纪律

- **先读源码 / 目录再写代码**，不凭记忆臆造 API 或类型；所有代码以工程源码为准。
- 功能按设计完整实现，**禁止临时方案、静默兜底、失败当成功**；无法实现就明确失败并在日志中给出可定位的原因。唯一例外是用户明确批准的临时措施，必须在注释写明 `临时｜批准：<日期>｜移除条件：<条件>` 并尽快移除。
- 关键逻辑注释标注依据：`// Source: 文件名:类名.方法名`（与官方示例和 SDK 注释风格一致）。
- 诊断日志不得留在最终交付中；需要验证的日志自行清理后再打包。
- 不在被跟踪文件中写入设备地址、凭据、令牌、内网信息等私有数据。
- 文本文件统一 CRLF（与 SuAPI 仓库习惯一致）。
- Git：`suapi-mod-develop` 目前为空仓库、无提交。**未经用户明确指令，不执行 `git commit` / `git push`**；改完先汇报改动与构建产物路径，由用户决定下一步。
- 删除公开方法/类型后，全局搜索残留引用。

## 常见陷阱

- PowerShell 中 `[ ]` 是通配符：产物名含 `[SuAPI]`，对文件路径一律用 `-LiteralPath`；`curl` 涉及 `[]` 路径时加 `-g`。
- `SuAPIFeature` 取值**区分大小写**；`features.tsv` 与 `sdk/README.md` 为准。
- `InventoryHud`、`MemoryEditor`、`Console`、`ActorControl`、`Circuit`、`Routing`、`TextInput`、`TerrainMap` 会自动启用 `SuAPIWidgets`；`SuAPIWidgets`、`GameControl` 会自动启用 `SuAPIUpdates`（见 `SuAPI.SDK.targets`）。
- `SuAPIWorld`、`SuAPIWidgets`、`SuAPIHooks`、`SuAPIUpdates` 或任意 `SuAPIFeature` 会启用游戏适配器（`world_adapter.o`）；涉及 Windows 宿主专用接口（如 `GameControl.GameSessions`）时必须确认宿主版本支持。
- `ModInfo.xml` 是 `AdditionalFiles`，SDK 生成器会读取校验，改标识/版本后需重新构建。
- 双端为 NativeAOT 原生库（x64 PE `.dll` + ARM64 ELF `.so`），不要按旧版托管 DLL 思路排障；平台相关行为以宿主实际运行验证为准。

## SuAPI 模组开发规范与硬性要求（通用）

> 适用范围：所有 `suapi-mod-develop/<ModName>/` 下的 Mod，以及 `repos/SurvivalcraftSuAPI/` 中通用 SDK / 宿主扩展。下列条款为硬性要求；与局部文档冲突时，以更严格者为准。

### A. 归属、命名与目录

- **A1 归属**：Mod 专属代码、规则、资源、测试与说明只能放在 `suapi-mod-develop/<ModName>/`。不得写入 `repos/SuAPIMod/`（只读参考），不得把某个 Mod 的玩法规则、方块 ID、配方或文案写进 `repos/SurvivalcraftSuAPI/`（宿主扩展必须通用，见 D0）。
- **A2 命名一致**：工程目录、`.csproj` / `AssemblyName`、入口类、`ModInfo.xml` 的 `<Identifier>` 使用同一名称（`Identifier` 满足 `[A-Za-z0-9][A-Za-z0-9._-]{0,127}`）。一个包只能有一个顶级 `ModBase` 子类。
- **A3 标准目录**：`<ModName>/Mod/`（主工程，含 `Content/`、`icon.png`、`ModInfo.xml`）；`probes/`（每项独立工程，验证用探针，不编入主包）；`tests/`（验收记录）；`logs/`（构建与验收日志）；`docs/`（设计/交接/逆向依据）；`scripts/`（可选测试脚本）；`dist/`（仅最终 `.scmod`）。开发辅助 Mod（场景搭建、调试探针）不得进入 `dist/` 或发布包。
- **A4 修改边界**：只修改任务涉及的文件。删除公开方法/类型前全局搜索残留引用。未经用户明确指令不执行 `git commit` / `git push`。被跟踪文件不得写入设备地址、账号、密码、令牌、内网地址等私有数据。
- **A5 文本格式**：说明、源码、脚本统一 CRLF；禁止在最终交付包中残留诊断日志、临时测试文件或构建中间产物。

### B. 工程配置与打包（硬性）

- **B1 目标框架与 SDK**：Mod 工程固定 `<TargetFramework>net10.0</TargetFramework>`，`SuAPI.SDK` 版本必须与自建宿主版本成对；不得把 Engine / Survivalcraft / EntitySystem 等游戏程序集打入 Mod。
- **B2 能力开关**：`<SuAPIFeature>` 名称区分大小写，只启用实际需要的能力；注意 `SuAPIWidgets` / `SuAPIUpdates` / 特性间的自动启用关系（见 `SuAPI.SDK.targets`）。只能使用当前宿主 `features.tsv` 已声明且已实现的位号；使用新位号必须同时构建配对的 SDK 与双端宿主。
- **B3 ModInfo.xml**：`<Version>`、`<APIVersion>`、`<IsMergeLib>` 必须扁平挂在 `<ModInfo>` 下；双端包 `IsMergeLib=false`；`APIVersion` 为 `0.3.0.0`；`<Asset><ContentRoot>Content</ContentRoot></Asset>`；禁止 DTD / 嵌套写法；修改标识或版本后重新执行 `PackMod`。
- **B4 打包**：只使用 `dotnet build -t:PackMod`（内部 `build.py` / `package.py`）；禁止手工打包、禁止 `Compress-Archive`、禁止修改 ZIP 条目分隔符。产物必须包含 `ModInfo.xml`（ZIP 根）、`Content/`、`icon.png`、`Lib/Arm64/<Identifier>.so`、`Lib/X64/<Identifier>.dll`，并满足 Android 16 KiB 对齐与导出符号检查。
- **B5 构建环境**：`.NET 10 SDK`、VS C++ 链接工具 + Windows SDK、Python 3.11+、Android NDK r27d（`ANDROID_NDK_ROOT`）。Git Bash 调用 MSBuild 前 `unset NoDefaultCurrentDirectoryInExePath`，确保 `D:\msys64\ucrt64\bin` 在 PATH；PowerShell 路径含 `[` `]` 时使用 `-LiteralPath`。
- **B6 SDK 缓存**：`BuildModSdk.ps1`、`BuildWindows.ps1`、`BuildAndroid.ps1` 要求输出目录不存在（先改名/移走旧产物）。同一 SDK 版本重新构建后，必须清理 `~/.nuget/packages/suapi.sdk/<版本>` 并确认本机 NuGet 源 `SuAPI` 指向最新 `build/release/SDK`，否则 Mod 仍会用旧包编译。

### C. Mod 编码、生命周期与运行约束

- **C1 先读后写**：先读 `source/sdk/README.md`、`catalog/members.tsv`（`origin=api`）、对应 `sdk/features/<能力>/` 源码与同类官方示例，不得凭记忆臆造 API、事件名或字段；最终行为以源码为准。
- **C2 注册与注销**：在 `OnLoad` 订阅事件 / 注册能力并保存令牌；在 `OnUnload` 使用 `-=`、`Dispose()` 等完整解除。禁止静态字段持有订阅或游戏对象导致卸载后泄漏/重入。多 Mod 共存时只管理自己注册的资源。
- **C3 线程与生命周期**：SuAPI API 默认只在游戏线程调用；事件/回调与借用视图（`ref struct`、原始指针、回调上下文）只在实际回调期间有效，禁止缓存、跨线程或用于 `async`。更新扩展内禁止 `async void`（编译会报 `SUAPI003`）。不得在 `OnLoad` 调用可能要求游戏运行态/原生帧上下文的 API（如需要，推迟到首个游戏回调并在错误中显式报告）。
- **C4 完整实现、禁止兜底**：按设计完整实现功能，禁止临时方案、静默降级、Android 空桩、把失败当成功。无法实现或参数非法时必须抛出异常或返回明确错误并在错误输出中给出可定位信息。唯一例外是用户明确批准的临时措施，必须在代码注释写明 `临时｜批准：<日期>｜移除条件：<条件>` 并尽快移除。
- **C5 世界与参数校验**：写地形必须通过官方 API 并确认权威世界、坐标范围（如 Y 0..255）、区块/方块状态；读失败或写入失败按 API 契约处理，不得吞异常。只改必要的数据位，遵守“仅变化时写入”等语义。可选开关（如 `no_fx.flag`）只影响可选表现，不得影响核心逻辑；开关读取失败必须记录错误。
- **C6 错误处理**：回调处理函数应让核心状态修改与外层行为保持一致；仅对可恢复的可选副作用捕获异常并 `Console.Error.WriteLine` 报告，不得捕获所有异常后静默忽略。多 Mod 情况下单个处理函数异常不得阻断其它 Mod 的派发。
- **C7 日志纪律**：最终 Mod 不保留诊断日志、逐帧日志、旧式日志文件；只保留错误输出（`Console.Error` 或宿主日志）。开发期宿主诊断使用 `OutputDebugString` / logcat，验证完成立即移除。测试证据统一放 `tests/` 与 `logs/`，并在交付前清除临时日志。
- **C8 禁止 Mod 侧内存补丁**：Mod 不得自行修改游戏内存、打钩子或绕过 SDK 访问游戏对象；需要通用能力时在 `repos/SurvivalcraftSuAPI/` 实现通用特性（见 D 节），Mod 只保留规则与调用逻辑。关键逻辑注释标注 `// Source: 文件名:类名.方法名`。

### D. 扩展 SuAPI 源码（SDK / 宿主）准则

- **D0 通用性（硬性）**：对 `repos/SurvivalcraftSuAPI/` 的任何扩展（SDK API、宿主 C、钩子、平台绑定、目录/工具链）必须是**面向所有 Mod 的通用能力**，不得包含任何具体 Mod 的专属功能、规则、数据、名称、兼容分支或后门。
  - 允许加入宿主的只有：可被任意 Mod 复用的游戏底层能力、事件、查询与服务（例如投射物命中事件、可注册的活塞容器列表、通用音效/碎屑 API），以及使这些能力在 Windows / Android 正常工作的通用基础设施。
  - 禁止把某个 Mod 的方块/物品 ID、配方、数值公式、业务开关、Mod Identifier、特定存档结构、特定界面文案或仅服务单个 Mod 的快捷路径硬编码进宿主 / SDK / 特性；禁止宿主读取或依赖某个 Mod 的配置、数据目录来实现该 Mod 的玩法逻辑；禁止为某个 Mod 修改游戏行为而其他 Mod 无法复用或无法关闭。
  - 通用特性必须通过参数或注册接口表达差异（如注册方块 contents、传入回调与参数），命名、文档与契约保持中立；必须支持多 Mod 共享及卸载恢复，不得假设只有一个使用者。
  - 若需求确实必须在宿主层实现，应先抽象为通用机制；Mod 专属规则始终保留在 Mod 项目（`suapi-mod-develop/<ModName>/`）。交付前核对宿主 diff：不得出现特定 Mod 名称、特定 Mod 才使用的常量/规则/开关或专属分支。
- **D1 改动边界**：通用特性只加在 `repos/SurvivalcraftSuAPI/source/sdk/features/<Name>/`（以及必要的 `features.tsv`、`contracts.tsv`、`members.tsv`、`events.tsv`、`native.tsv`、`Generate.ps1`、`README.md`、模板/版本）。不改 `repos/SuAPIMod/`。涉及 `native_game_adapter.h` 核心 ABI 的修改必须优先避免；确需变更时同步提升宿主/SDK 版本并核对所有现有特性。
- **D2 新特性最小结构**：
  - C# API：`features/<Name>/<Name>.cs`，公开类型/成员添加到 `catalog/members.tsv`（`origin=api`）和 `contracts.tsv`；`README.md` 补用法；若含事件，补 `events.tsv`；`Generate.ps1` 的 `since` 分支按版本更新。
  - 宿主 C：`features/<Name>/native/<adapter>.h/.c` + 平台文件 `*_windows.c` / `*_android.c`（`HostSources.ps1` 自动收集，要求每个目标平台至少有一个 `.c`）；工厂函数在 `features.tsv` 声明并由 `host.c` 自动绑定。导出入口命名 `SuAPI_*V1`，在 SDK 模板/宿主导出检查中一致。
  - Mod 可调用 API：在 `sdk/world/native/world_adapter.c` 增加转发函数（`[DllImport("__Internal", EntryPoint="…")]` 对应符号），通过 `feature_state(<module>, "<Name>")` 读取宿主登记的状态表（例如 `struct suapi_<feature>_state`）；C# 侧做参数校验，C 侧再次校验并返回明确定义的状态码，失败抛异常。
  - 多 Mod 共享：使用 `start_module` / `stop_module` 做按模块状态（`calloc` + `feature_state` 槽位），钩子/全局表引用计数，首个模块安装、最后一个卸载；禁止把共享资源做成独占（除非明确是独占特性并在 `features.tsv`/host 规则中说明）。
- **D3 位号与版本**：`features.tsv` 位号只追加、永不重排/复用；新特性追加后递增版本（SDK/模板/生成器/宿主成对），旧宿主必须明确拒绝未知位号（`Unsupported SDK feature set`）。SDK 重建后必须改用新包重新构建 Mod 与探针。
- **D4 平台实现（双端）**：
  - 禁止 Android 空桩、`#ifdef` 静默跳过或仅 Windows 实现；不支持时必须显式失败并报告原因。双端游戏版本以 `tools/README.md` 校验哈希的原版输入为准（Windows 2.5.45.0、Android 2.5.10.3）。
  - 修补游戏代码前必须校验目标前导字节/指令序列并记录 RVA 来源；保存原始字节，卸载/停止时完整恢复；Windows 使用 `VirtualProtect` + `FlushInstructionCache`，Android 使用 `mprotect` + `__builtin___clear_cache` 并按 16 KiB 页对齐要求检查打包产物。
  - 不得与宿主既有补丁冲突：先查 `source/windows/patch_game.py`、`link_actions.py`、`action`/interaction hook 站点；已被占用的入口（例如 `DropAllItems` 的 action 站点）使用宿主内部 observer，不重复挂钩。
  - 逆向 Android 常量必须基于准备好的 `libSurvivalcraft.so`（`tools/android-prepared/`）与 `.hydrated` 重放脚本，使用 EEType / 字符串 / 调用点等至少两类证据交叉确认，并将全部 RVA、字段偏移、前导字节、调用约定记录到 `docs/android-nativeaot-notes.md`；Windows 常量同样记录。
- **D5 游戏运行时作用域、GC 与 NativeAOT 转换（硬性）**：
  - 调用游戏托管函数、读写游戏对象前必须通过 `services->enter(game->image, &scope, allocating)` / `leave` 成对进入/退出；只读用 `false`，需要分配（创建字符串、粒子、UI 等）用 `true` 并在失败时返回明确状态；禁止保留作用域外的原始游戏对象指针。`make_string` 必须在有效游戏作用域内调用。
  - 从**游戏托管代码**直接挂钩进入 C 时，线程仍处于游戏运行时的 managed/cooperative 状态：不得直接调用 `game->enter`（会触发 NativeAOT fail-fast/SIGABRT）。必须先做 managed→native 的 P/Invoke 转换再调用游戏函数：Windows `RhpPInvoke` `0xa82010` / `RhpPInvokeReturn` `0xa82060`（0x28 字节 transition frame）；Android `RhpPInvoke` `0x2b1f480` / `RhpPInvokeReturn` `0x2b1f4c0`（0x28 字节、16 字节对齐 frame）。转换前后必须配对，异常/提前返回也要恢复。
  - 需要在托管函数入口捕获子系统/对象指针时，使用 mmap/VirtualAlloc 的小型 trampoline：只保存寄存器/原前导指令并跳回原函数 + 长度，禁止破坏参数、栈和返回地址；恢复钩子时同时释放 trampoline。
  - 钩子回调必须尽量小且不分配；禁止在回调帧内做长时间工作或阻塞等待。Windows x64 / Android AArch64 的参数与浮点寄存器布局必须按实际反汇编核对，不得混用两套 ABI。
- **D6 构建与验证**：
  - 修改宿主 C 后至少以构建脚本的 `-Wall -Wextra -Werror` 通过 Windows/MSVC 与 Android clang 编译；新增导出/符号需核对 `SuAPI_*V1`、库导出表、ZIP 结构与 Android 对齐。构建脚本输出目录必须事先不存在。
  - 新特性必须先写最小探针 Mod（`probes/<Name>Probe/`）在**Windows 与 Android 真机**上运行验证：正向路径、非法/缺失参数、多 Mod 共享、`OnUnload` 后恢复、存档重进、以及与联机广播相关的用例。仅构建/静态检查通过不得宣称运行验收通过。
  - 宿主/SDK 改动后确认现有 SDK 特性与官方示例无回归；在 `tests/` 记录主机/设备、版本、输入场景、预期/实际、日志与截图路径。

### E. 测试、设备与数据安全

- **E1 测试隔离**：测试前备份游戏存档目录（如 `Worlds`、`Settings.xml`）与手机原有 Mods；测试仅在备份/独立世界进行；测试后恢复原始存档、移除测试 Mod/探针，并恢复被临时停用的系统组件（如应用市场）。
- **E2 模拟器/真机**：ADB 远程路径命令使用 `MSYS_NO_PATHCONV=1`，避免 Git Bash 路径转换；修改存档前先完全退出游戏；安装测试 APK 后记录哈希与安装时间；不询问、不记录、不替代用户输入账号密码；临时系统设置改动必须可恢复。
- **E3 证据记录**：验收记录放 `tests/`；关键截图（界面/场景/结果）放 `logs/` 并在报告中引用；日志中不得包含凭据或私有信息；最终发布包不得包含探针、测试辅助 Mod、调试日志或临时世界。

### F. 交付前硬性检查清单

- [ ] Mod 目录/命名/`ModInfo.xml`/`APIVersion`/`IsMergeLib=false`/`ContentRoot=Content` 合规；仅启用所需特性且与配对宿主版本一致。
- [ ] `dotnet build -t:PackMod` 退出码 0；最终 `.scmod` 已复制到 `dist/` 且哈希与 `bin/Release` 一致；探针与测试辅助 Mod 未进入 `dist/`。
- [ ] 代码无临时方案/空桩/静默兜底；无遗留诊断日志/逐帧日志；错误路径明确输出；关键逻辑有 Source 注释。
- [ ] 双端宿主/SDK/Mod/探针构建通过；新增宿主代码双端编译且已验证真实运行路径；关键地址/偏移/前导字节记录在 `docs/android-nativeaot-notes.md`。
- [ ] 宿主/SDK 扩展为通用能力：不含任何特定 Mod 的规则/ID/名称/开关/专属分支；Mod 专属逻辑只存在于 Mod 工程。
- [ ] 双端运行验收记录已写入 `tests/`（含正反路径/存档/卸载；联机功能需实测或明确标注未验证）；测试环境已清理恢复。
- [ ] 文档（README/交接/handover/变更记录）与构建脚本版本一致；CRLF 已统一；未执行任何未经用户明确指令的 `git commit` / `git push`。

## 待补充（后续迭代）

- `suapi-mod-develop` 的 `.gitignore` 与远程仓库配置。
- 若需在本工作区统一验证双端运行，补充宿主/模拟器/设备说明。
