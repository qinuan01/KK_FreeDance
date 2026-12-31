# KK_FreeDance 1.0.13 安装与操作

## 安装

适用于 Windows 上的初代 `Koikatu.exe`，游戏根目录指包含该文件的文件夹。

1. 确认本机已有 BepInEx 5、HarmonyX、KKAPI、Unity-Console / IronPython、VNGE、MMD Director **2.9.4** 和配套 CharaAnime。保留完整的 Console 和 Lib 目录。部分依赖即使只在工作室里使用过，本体播放也需要它们。
2. 退出游戏。如已装旧版，先把旧 DLL 和配置备份到插件目录以外。解压安装包，将 `BepInEx` 合并到游戏根目录。最终文件应为 `BepInEx\plugins\KK_FreeDance.dll`，只保留一份。
3. 重启游戏。进入「游戏特典 → 自由 H」，等待人物和地图加载完成，按 **F8**。

以下路径均相对游戏根目录。找不到文件时先检查是否多套了一层文件夹。

```text
BepInEx/
├── core/
│   ├── BepInEx.dll
│   └── 0Harmony.dll
└── plugins/
    ├── KK_FreeDance.dll
    ├── KKAPI.dll
    ├── CharaAnime.dll
    └── Console/
        ├── IronPython.dll
        ├── Microsoft.Scripting.dll
        └── Lib/
            ├── mmddirector.py
            ├── vmdlib.py
            ├── vmdlib_charastudio.ini
            ├── vngameengine.py
            ├── vnsound.py
            └── extplugins.py
```

上图只列常用排查位置。完整组件与来源见[第三方引用](THIRD_PARTY_NOTICES.md)。

## 选择与播放

- **舞者**　有多人时，用左右箭头选择一位。换人前点击「停止并恢复」。取消「只显示舞者」可让其他角色留在画面中。
- **动作**　选择有角色骨骼轨道的 `.vmd`，点击「载入并播放」。首次初始化脚本引擎需要一些时间。
- **表情与镜头**　默认读取动作文件中的对应轨道。也可以指定独立的 VMD 文件。音频可选本地 WAV、OGG 或 MP3。
- **调整**　位置、朝向和倍率可在播放中调整。更换文件、表情或镜头导入选项、骨骼定义后，请点击「重新载入」。骨骼定义默认使用 `vmdlib_charastudio.ini`，也能选择 `Console\Lib\mmdd\chara_*.ini`。
- **控制**　F8 显示或隐藏面板，Shift + F8 暂停或继续，左 Alt + F8 切换镜头，Ctrl + F8 停止并恢复。隐藏面板会继续播放。暂停时也可拖动进度。

## 防抖与配置

打开 **F8 → 位置与设置 → 动态骨骼防抖**。默认开启，切换后在下一帧生效。暂停时保持当前控制，跳转会清理旧姿势的物理速度。停止或离开场景时释放控制。开关只影响 FreeDance 的稳定器。

配置文件为 `BepInEx\config\local.kk.freedance.mmdd.cfg`。防抖对应 `[Player]` 下的 `DynamicBoneStabilizer`。如有快捷键冲突，退出游戏后检查 `[Controls]` 中的 `Panel`、`Pause` 和 `VMD Camera`。停止键始终为 Ctrl 加面板键。

## 常见问题

| 现象 | 检查方法 |
| --- | --- |
| F8 无响应 | 确认启动的是 Koikatu.exe，角色已进入自由 H。检查键位及 BepInEx 日志中的 `KK FreeDance`。 |
| 提示缺少原版组件 | 按报错路径检查 Console、Lib 和 CharaAnime 的位置。请从原作者的完整配套环境恢复缺失组件。 |
| 提示需要 MMDD 2.9.4 | 适配器检查 `mmddirector.py` 首行中的版本标记。请使用对应版本的完整文件，手改版本标记无法解决接口差异。 |
| 只有动作，没有镜头 | 确认存在镜头轨道，勾选「加载镜头」后重新载入，再切换「VMD 镜头」。 |
| 防抖未生效 | 播放中检查设置与日志中的 `DynamicBone Stabilizer ON`、`OFF` 或 `disabled`。初始化失败会关闭防抖并恢复原有物理。 |
| 仍有甩动 | 固定角色、服装、动作和时间点，分别开关防抖比较。反馈时附相关日志片段和复现秒数，先遮去个人路径。 |

卸载时退出游戏，移除 `BepInEx\plugins\KK_FreeDance.dll` 即可。可保留配置供以后使用。回退旧版时放回先前备份的 DLL。
