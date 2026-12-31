# 第三方引用与致谢

KK_FreeDance 1.0.13 是面向初代 Koikatu 游戏本体的独立适配项目。感谢下列项目的作者和贡献者。下表中的版本来自本次测试环境。除明确检查的 MMDD 版本外，表中数字只记录测试组合，未据此推断最低版本。

## 防抖实现参考

- 项目为 DevoLutioner 的 [MMD DynamicBone Stabilizer](https://github.com/DevoLutioner/MmdDynamicBoneStabilizer)，版本 **1.2.2**。
- 参考提交为 [5b1b0a0a8444e7b117282107813adae0d6c7e188](https://github.com/DevoLutioner/MmdDynamicBoneStabilizer/tree/5b1b0a0a8444e7b117282107813adae0d6c7e188)，可查阅该版本的 [Plugin.cs](https://github.com/DevoLutioner/MmdDynamicBoneStabilizer/blob/5b1b0a0a8444e7b117282107813adae0d6c7e188/Plugin.cs) 和 [中文说明](https://github.com/DevoLutioner/MmdDynamicBoneStabilizer/blob/5b1b0a0a8444e7b117282107813adae0d6c7e188/README.zh-CN.md)。
- `src/DancePhysics.cs` 参考其姿势写入后的 DynamicBone / DynamicBone_Ver02 更新顺序、跳帧补偿、运动突变检测、Cloth 处理及裙骨碰撞处理。FreeDance 将这些逻辑接到本体当前舞者的播放周期，由 F8 面板控制。裙骨碰撞球仅在对应解算期间临时缩放。
- 上游插件面向 CharaStudio。FreeDance 无需加载该插件的 DLL，不扫描工作室中的全体角色。

该提交的文件树未见独立 LICENSE 文件，也未找到明确的再分发许可。本说明记录技术来源与作者署名，不代表上游授权、认可或维护此适配版。

## 运行时依赖

| 组件与来源 | 测试版本 | 使用范围 |
| --- | --- | --- |
| Koikatu / Unity | Unity 5.6.2f1 | 本体角色、场景、物理和 UI |
| [BepInEx](https://github.com/BepInEx/BepInEx) | 5.4.22.0 | 插件加载、配置、日志 |
| [HarmonyX](https://github.com/BepInEx/HarmonyX) | 0Harmony 2.9.0.0 | 方法补丁与物理解算调用 |
| [IllusionModdingAPI](https://github.com/IllusionMods/IllusionModdingAPI) · ManlyMarco / IllusionMods | KKAPI 1.42.1.1 | 本体 API、文件对话框、面板输入 |
| [MMD Director](https://www.patreon.com/posts/mmd-director-pv-55604378) · Countd360 | **2.9.4** | 原版 VMD 解析、骨骼定义、插值、表情与播放调度 |
| CharaAnime · Countd360 | 2.9.0.0 | 原版角色姿势控制与 IK，使用 MMDD 配套版本 |
| VN Game Engine · Keitaro-kun，以及 Countd360 的 VN 系列模块 | 43.1 | VNGE 接口、脚本支持与 vnsound 音频模块 |
| [Unity-Console](https://github.com/TheHologram/unity-console) · TheHologram | 随配套环境 | Console 目录、Unity Python 接口及配套组件 |
| [IronPython 2](https://github.com/IronLanguages/ironpython2) 和 [Dynamic Language Runtime](https://github.com/IronLanguages/dlr) | IronPython 2.7.7.0，Microsoft.Scripting 1.1.2.22 | 在独立的脚本引擎内运行桥接脚本 |
| [InputSimulator](https://github.com/michaelnoonan/inputsimulator) · Michael Noonan、VNHelper、NLayer | 随配套环境 | 供原版脚本环境加载的辅助程序集 |

MMDD 链接来自原版 `mmddirector.py` 的安装提示。VNGE 和 VN 音频模块的作者信息来自 `vngameengine.py` 和 `vnsound.py` 文件头。请使用与 MMDD 2.9.4 匹配的整套环境，项目主页提供的其他版本可能存在接口差异。

## 文件边界

`KK_FreeDance.dll` 唯一的内嵌资源为本项目的 `DirectorBridge.py`。播放时从本机加载 `CharaAnime.dll`、Console 组件和 MMDD 脚本。以下列表用于核对 `BepInEx/plugins/Console/` 内的直接依赖，仍需保留原版脚本间接导入的模块。

- Console 根目录需要 `Microsoft.Scripting.Metadata.dll`、`Microsoft.Scripting.Core.dll`、`Microsoft.Scripting.dll`、`Microsoft.Dynamic.dll`、`IronPython.dll`、`IronPython.Modules.dll`、`StdLib.dll`、`Unity.Python.Modules.dll`、`InputSimulator.dll`、`VNHelper.dll` 和 `NLayer.dll`。
- `Lib/` 下直接使用 `mmddirector.py`、`vmdlib.py`、`vmdlib_charastudio.ini`、`vngameengine.py`、`vnsound.py` 和 `extplugins.py`。

源代码包和插件安装包均不附带上述外部运行库、游戏程序集、原版脚本或演示素材。相关作品与商标归各自权利人所有，具体使用条件以各项目的许可及作者说明为准。此版本未声明统一的开源许可证。
