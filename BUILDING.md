# 构建 KK_FreeDance

使用 Windows PowerShell 5.1 或 PowerShell 7，以及 .NET Framework 4 自带的 `csc.exe`。从仓库根目录执行以下命令。游戏目录可包含空格和中文。脚本只读取本机引用，无需联网或向游戏目录写入文件。

## 检查环境

```powershell
$game = Read-Host '请输入包含 Koikatu.exe 的文件夹路径'
.\build.ps1 -GameRoot $game -CheckRuntime
```

`-CheckRuntime` 仅检查文件位置和 `mmddirector.py` 第一行的 `MMD Director v2.9.4` 标记。此模式不编译，不启动游戏，也无法检查全部脚本的间接依赖。完整安装要求见[安装指南](INSTALL.md)与[第三方引用](THIRD_PARTY_NOTICES.md)。

## 编译

```powershell
.\build.ps1 -GameRoot $game
```

也可以在当前终端设置 `$env:KK_GAME_ROOT = $game`，然后直接运行 `.\build.ps1`。显式指定的 `-GameRoot` 优先。

编译脚本从以下位置读取引用。缺失时会一次列出所有找不到的文件。

| 相对目录 | 引用 |
| --- | --- |
| `Koikatu_Data\Managed` | mscorlib、System、System.Core、Assembly-CSharp、Assembly-CSharp-firstpass、UnityEngine、UnityEngine.UI |
| `BepInEx\core` | BepInEx、0Harmony |
| `BepInEx\plugins` | KKAPI、CharaAnime |
| `BepInEx\plugins\Console` | IronPython、Microsoft.Dynamic、Microsoft.Scripting、Microsoft.Scripting.Core |

使用游戏附带的框架程序集编译 `src/*.cs`。`src/DirectorBridge.py` 按原始字节作为 `DirectorBridge.py` 资源嵌入。输出为 `build\KK_FreeDance.dll`。本机无需安装独立 Python。

## 验证与打包

```powershell
[Reflection.AssemblyName]::GetAssemblyName((Resolve-Path .\build\KK_FreeDance.dll).Path).FullName
Get-FileHash .\build\KK_FreeDance.dll -Algorithm SHA256
```

1.0.13 的程序集版本应为 `1.0.13.0`。旧版编译器会写入构建时间与模块标识，因此不同构建的 SHA256 可能不同。

建议用独立游戏副本检查载入、暂停、跳转、动态骨骼开关和停止恢复。准备 Release 时，只放入 `BepInEx/plugins/KK_FreeDance.dll` 及根目录的 `INSTALL.md`、`CHANGELOG.md`、`THIRD_PARTY_NOTICES.md`。不要打包本机的整个插件或配置目录。
