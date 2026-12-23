# SuApiDev 工具与输入资产（Mod 开发专用）

本目录保存**仅用于 betterdispenser → SuAPI 迁移开发**的输入与材料；工具链本身安装在 D 盘其他位置，并通过
`repos/SurvivalcraftSuAPI/assets/` 下的 junction（已被 `.gitignore` 忽略）提供给构建脚本。

## 1. 本目录内容

| 路径 | 说明 | 校验 |
|---|---|---|
| `Survivalcraft 2_2.5.10.3.APK` | 原版 Android 2.5.10.3 APK（`Package.ps1` 要求的原始输入） | SHA256 `0A24D761157BFFC21143AB88A864DA131BE3F3CA5977827FBD7B629DA1319D22` ✓ |
| `inputs\20961CandyRufusGames.Survivalcraft2_2.5.45.0_x64__c7jxg4av36ap6\Survivalcraft.exe` | 原版 Windows 商店版 2.5.45.0 `Survivalcraft.exe`（`patch_game.py` 要求的原始输入） | SHA256 `6F7B425585AD579A3995B04C34E88444FF70C6AA5194D99CF1F5A8EE34896332` ✓ |
| `android-prepared\libSurvivalcraft.so` | 从 APK `lib/arm64-v8a/libSurvivalcraft.so` 原样提取（`game_link.py` 校验与 APK 内字节一致） | 64484048 字节 ✓ |
| `android-prepared\suapi-resources.json` | 由内嵌于 `libSurvivalcraft.so` 的 PK2 包（偏移 `0x5c6303`，794 条目 / 129 个 XML）按 `Prepare.cs map` 语义生成 | SHA256 `845D14D3BE49C64D6B3D3CA8E70D40F44078C347DC9D16B56572CFA12C631A2C` ✓（与 `Package.ps1` 期望一致） |
| `keys\communitylab.p12` | 本地自签名 APK 签名密钥（PKCS12，alias `communitylab`，RSA 2048，有效期 10000 天；**非官方发行原密钥**，仅自用 fork） | — |
| `keys\communitylab.dpapi` | `communitylab.p12` 口令的 Windows DPAPI（CurrentUser）密文，供 `Package.ps1` 解密使用 | — |
| `build-windows-smoke.log` | Windows 宿主基线构建冒烟日志（已通过，产物在 `repos\SurvivalcraftSuAPI\build\release\Windows\`） | — |
| `build-android-smoke.log` | Android 宿主基线构建冒烟日志（已通过，产物 `repos\SurvivalcraftSuAPI\build\release\Android\SuAPI.Apk`） | — |

> 如需取回 keystore 口令（当前 Windows 用户）：
> ```powershell
> $p=[IO.File]::ReadAllBytes('D:\workspace\SuApiDev\tools\keys\communitylab.dpapi')
> [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect($p,$null,'CurrentUser'))
> ```

## 2. 工具安装位置（D 盘）

| 工具 | 路径 | 备注 |
|---|---|---|
| PowerShell 7.7.1 | `D:\PowerShell\7\pwsh.exe` | 从官方 MSIX x64 包解出；已加入用户 PATH |
| .NET SDK 10.0.405 | `D:\dotnet` | 原有 |
| Python 3.13.9 | `D:\Python313` | 原有 |
| JDK 21 (21.0.12.1) | `D:\jdk-21` | 原有，`JAVA_HOME` 已设 |
| Android NDK r27d | `D:\Android\ndk\r27d` | 原有；用户环境变量 `ANDROID_NDK_ROOT` 已设 |
| Android SDK | `D:\Android\android-sdk` | 新装：`cmdline-tools/latest`、`platforms/android-37.0`、`build-tools/36.0.0`、`platform-tools`（`adb`）；已加入用户 PATH |
| MinGW-w64 GCC 16.2 (ucrt64) | `D:\msys64\ucrt64\bin\gcc.exe` | 原有；已将 `D:\msys64\ucrt64\bin` 加入用户 PATH（编译子进程需要该目录中的运行时 DLL） |
| MSVC 14.44.35207 | `D:\VS\BuildTools\VC\Tools\MSVC\14.44.35207` | 原有 |
| Windows SDK 10.0.26100.0 | `C:\Program Files (x86)\Windows Kits\10` | 原有 |
| Ghidra 12.2 | `D:\ghidra\ghidra_12.2_PUBLIC` | 原有，Android 偏移逆向用 |

## 3. `repos\SurvivalcraftSuAPI\assets\` 下的 junction 映射（gitignored）

| assets 路径 | 指向 |
|---|---|
| `toolchain\ndk` | `D:\Android\ndk\r27d\toolchains\llvm\prebuilt\windows-x86_64` |
| `toolchain\python` | `D:\Python313` |
| `toolchain\jdk21` | `D:\jdk-21` |
| `toolchain\mingw64` | `D:\msys64\ucrt64` |
| `toolchain\android-sdk` | `D:\Android\android-sdk` |
| `toolchain\dotnet10` | `D:\dotnet` |
| `toolchain\msvc\bin` | `D:\VS\BuildTools\VC\Tools\MSVC\14.44.35207\bin\Hostx64\x64` |
| `toolchain\msvc\lib\x64` | `D:\VS\BuildTools\VC\Tools\MSVC\14.44.35207\lib\x64` |
| `toolchain\windows-sdk\um\x64` | `C:\Program Files (x86)\Windows Kits\10\Lib\10.0.26100.0\um\x64` |
| `toolchain\windows-sdk\ucrt\x64` | `C:\Program Files (x86)\Windows Kits\10\Lib\10.0.26100.0\ucrt\x64` |
| `toolchain\nuget-cache` | `D:\nuget\packages` |
| `toolchain\native-pack-10.0.16` | `D:\nuget\packages\microsoft.netcore.app.runtime.nativeaot.android-arm64\10.0.16`（`SuAPI.AndroidHost.csproj` 的 `RuntimeRoot` 要求） |
| `toolchain\runtime.win-x64.microsoft.dotnet.ilcompiler.10.0.16` | `D:\nuget\packages\runtime.win-x64.microsoft.dotnet.ilcompiler\10.0.16`（`SuAPI.AndroidHost.csproj` 的 `IlcToolsPath` 要求） |
| `android-prepared` | `D:\workspace\SuApiDev\tools\android-prepared` |
| `keys` | `D:\workspace\SuApiDev\tools\keys` |
| `20961CandyRufusGames.Survivalcraft2_2.5.45.0_x64__c7jxg4av36ap6` | `D:\workspace\SuApiDev\tools\inputs\20961CandyRufusGames.Survivalcraft2_2.5.45.0_x64__c7jxg4av36ap6` |
| `Survivalcraft 2_2.5.10.3.apk`（文件） | `tools\Survivalcraft 2_2.5.10.3.APK` 的副本 |

## 4. 常用构建命令（新终端，PATH 已含 pwsh / ucrt64 / adb）

```powershell
$repo = 'D:\workspace\SuApiDev\repos\SurvivalcraftSuAPI'

# SDK nupkg → $repo\build\release\SDK\
pwsh -NoProfile -ExecutionPolicy Bypass -File "$repo\source\BuildModSdk.ps1"

# Windows 宿主（输出 build\release\Windows）
pwsh -NoProfile -ExecutionPolicy Bypass -File "$repo\source\BuildWindows.ps1"

# Android 宿主（输出 build\release\Android）
pwsh -NoProfile -ExecutionPolicy Bypass -File "$repo\source\BuildAndroid.ps1"
```

- 构建脚本默认参数现已通过 junction 全部就位，无需再传 `-Python` / `-MinGW` / `-WindowsLinkerDirectory` 等参数。
- 若在 Git Bash 中调用，先 `unset NoDefaultCurrentDirectoryInExePath`（避免 `vswhere` 等在当前目录查找失败）。

## 5. 尚未补齐 / 仍需人工处理

- **Android 真机**：`adb` 已安装，但当前未检测到已连接设备。真机验证需要一台 ARM64 Android 设备（安装正版 Survivalcraft 2 2.5.10.3）并开启 USB 调试。
- **旧版参考输入（仅 `catalog\Generate.ps1` 需要，不阻塞开发）**：`assets/SCOrigin2.5.10.0` 与旧 `Mod/` 基线仓库仍缺失；`members.tsv`/`events.tsv` 按计划走手工维护 fallback。
