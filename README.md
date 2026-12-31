# KK_FreeDance

**1.0.13 · 初代 Koikatu 本体 · MMD Director 2.9.4**

在自由 H 场景按 **F8**，为一位角色播放本地 VMD 动作。可以单独加载表情、镜头和音频，播放时调整位置、速度与动态骨骼防抖。

KK_FreeDance 调用本机已安装的 MMD Director（MMDD）和 CharaAnime。它提供本体场景适配、播放面板和角色控制。**请先安装完整的 MMDD 2.9.4 环境**。仅支持 `Koikatu.exe`，未适配 KKS、CharaStudio 或 MMDD 3.x。

[安装与操作](INSTALL.md) · [构建与依赖检查](BUILDING.md) · [更新记录](CHANGELOG.md) · [第三方引用与许可](THIRD_PARTY_NOTICES.md)

## 第一次播放

1. 从 Releases 获取 `KK_FreeDance_1.0.13_Release.zip`，退出游戏，将压缩包内的 `BepInEx` 文件夹合并到游戏根目录。
2. 启动游戏，进入「游戏特典 → 自由 H」。人物载入后按 **F8**，选择舞者和动作 `.vmd`。
3. 点击「载入并播放」。再次按 **F8** 隐藏面板，按 **Ctrl + F8** 停止并恢复角色。

直接下载仓库源码的用户请先按[构建说明](BUILDING.md)编译 DLL。

## 播放控制

| 操作 | 默认快捷键或面板位置 |
| --- | --- |
| 显示或隐藏面板 | F8 |
| 暂停或继续 | Shift + F8 |
| 在 VMD 镜头与游戏相机间切换 | 左 Alt + F8，需要镜头轨道 |
| 停止并恢复 | Ctrl + F8 |
| 调整速度、音量、循环与进度 | 主面板，速度范围 0.25× 至 2× |
| 调整朝向、位移、镜头距离与自动贴地 | 位置与设置 |

## 1.0.13 的动态骨骼防抖

在 **F8 → 位置与设置 → 动态骨骼防抖** 切换。默认开启，播放中可随时切换并保存。它只控制当前舞者的物理更新，目标是减轻快速动作、跳帧或拖动进度时头发、衣摆与饰品的突然甩动。不同角色的骨骼链和碰撞体会影响效果。

这部分参考了 DevoLutioner 的 [MMD DynamicBone Stabilizer](https://github.com/DevoLutioner/MmdDynamicBoneStabilizer)。本体使用时无需另装工作室版。详见[版本、适配范围与许可状态](THIRD_PARTY_NOTICES.md)。

## 项目结构

| 入口 | 用途 |
| --- | --- |
| [Plugin.cs](src/Plugin.cs) 和 [Panel.cs](src/Panel.cs) | 插件入口、自由模式检测、快捷键与面板 |
| [InstalledDirector.cs](src/InstalledDirector.cs) | 检查依赖、创建 IronPython 环境、加载本机 MMDD |
| [DirectorBridge.py](src/DirectorBridge.py) | 对接 MMDD、VNGE 与 CharaAnime，编译时嵌入 DLL |
| [LivePose.cs](src/LivePose.cs) 和 [DancerIkScope.cs](src/DancerIkScope.cs) | 角色姿势同步与 IK 控制 |
| [DancePhysics.cs](src/DancePhysics.cs) | 当前舞者的物理解算顺序、跳转复位和退出恢复 |

项目只提供单人播放。多人编舞、场景树编辑、时间轴编辑与导出不在本插件范围内。仓库不含游戏文件、外部依赖 DLL、原版 MMDD 脚本、人物卡、动作或音乐。
