# 运行与复现

[项目首页](../README.md) · [技术设计](Engineering.md) · [验证记录](Validation.md) · [第三方资源](ThirdPartyAssets.md)

## 选择入口

完整课程包解压后，从工程根目录双击 [启动PC实验.cmd](../启动PC实验.cmd)。GitHub 源码包不含程序，可下载 [Windows 发布包](https://github.com/Unsone/MRLab_E06_24371102/releases/latest)。Windows 程序要与其数据目录、UnityPlayer.dll 和 MonoBleedingEdge 放在一起。

以下场景相对 `Assets/_Project/Scenes/`，程序相对 `Builds/Release/`。

| 目标 | 场景 | 程序 |
| --- | --- | --- |
| 桌面实验 | [Test/95_PC_SpatialPanel](../Assets/_Project/Scenes/Test/95_PC_SpatialPanel.unity) | PC/ElephantToothpaste.exe |
| Quest 3S 可定位台面 | [MR/01_MR_Main](../Assets/_Project/Scenes/MR/01_MR_Main.unity) | MR/ElephantToothpasteMR.apk |
| Quest 固定台位 | [VR/01_VR_Main](../Assets/_Project/Scenes/VR/01_VR_Main.unity) | VR/ElephantToothpasteVR.apk |
| 一隅千象五屏 | [CAVE/01_CAVE_Main](../Assets/_Project/Scenes/CAVE/01_CAVE_Main.unity) | CAVE/ElephantToothpasteCAVE.exe |
| 普通显示器预览 | [CAVE/02_CAVE_Preview](../Assets/_Project/Scenes/CAVE/02_CAVE_Preview.unity) | CAVE_Preview/CavePreview.exe |

### PC

左键点杯子，移动到锥形瓶并点击，自动倾倒后再点桌面空位。右键拖动环绕，中键平移，滚轮缩放。Home 恢复视角，Esc 取消拿取，R 重置。推荐首次按过氧化氢、洗洁精、食用色素、酵母催化液的顺序加料。观察反应后可尝试省略色素或洗洁精。

### Quest

本次 APK 均为 ARM64、最低 API 32、版本码 7。可定位 MR 版沿用历史包名 `com.Unsone.MRLab.E06.VR`，固定台位版使用 `com.Unsone.MRLab.E06.FixedVR`。优先体验 MR 版。设备需允许开发者调试和手部跟踪。

```powershell
adb devices
adb install -r Builds/Release/MR/ElephantToothpasteMR.apk
```

在头显中抓右侧青色把手调整台面，松手后触按「确认位置」。面板下方把手可独立移动面板。拿起烧杯靠近瓶口，手腕倾斜控制流量，扶正暂停。放杯时在桌面空位保持直立并短暂停留。「重置」保留台位，「重新定位」会清空进度。固定台位版直接进入操作。见 [器材清单](AssetList.md) 与 [MR 交互设计](ExperimentDesign.md)。

### CAVE

单屏预览用左右方向键选杯，Enter 倾倒，两秒内按两次 R 重置，Esc 退出。五屏部署需对应的 nSpace 设备和授权服务，详见 [控制器与投影配置](CAVE.md)。单屏预览不模拟真实追踪。

## 从源码构建

1. Windows 上安装 Unity **2022.3.62f3c1** 和 Windows Build Support。头显构建另需 Android Build Support、SDK、NDK 和 OpenJDK。
2. Unity Hub 打开含 Assets、Packages、ProjectSettings 的目录。首次导入需能访问 Unity 和 Meta 包源。使用 URP 14.0.12、Input System 1.14.2、OpenXR 1.14.3、Meta XR 205.0.0，具体见 [manifest](../Packages/manifest.json)。
3. 在 Build Settings 切换到目标平台。在编辑器菜单选 **MRLab → Release → Windows** 或 **Quest VR and MR**。入口 [LabRelease.cs](../Assets/_Project/Scripts/Utility/Editor/LabRelease.cs) 使用已保存场景，无需先生成场景。旧的 Build PC Demo Scene 和 Create experiment scene 用于重建原型，会改写场景，日常发布请用 Release 菜单。
4. Windows 默认生成 PC 和 CAVE 单屏版。若安装了课程提供的 `Packages/com.archifiction.nspace`，还会以 `MRLAB_NSPACE` 编译正式五屏版。公开源码不分发该 SDK。在 Unity 编辑器直接运行正式五屏场景时，先导入 SDK 并在 Standalone 的 Scripting Define Symbols 添加该符号。普通 PC 或单屏预览不需要它。

命令行可在工程根目录执行以下 PowerShell。首次导入可能需要几分钟。每条命令完成后再执行下一条。

```powershell
$unity = 'D:/UnityHub/Editor/2022.3.62f3c1/Editor/Unity.exe'
New-Item -ItemType Directory -Force Logs | Out-Null
& $unity -batchmode -quit -projectPath $PWD.Path -buildTarget Win64 -executeMethod MRLab.Editor.LabRelease.Desktop -logFile "$PWD/Logs/Windows.log" | Out-Null
& $unity -batchmode -quit -projectPath $PWD.Path -buildTarget Android -executeMethod MRLab.Editor.LabRelease.Headsets -logFile "$PWD/Logs/Quest.log" | Out-Null
```

各目标完成时写出 `LAB_PLAYER_PASS`，整组完成时写出 `LAB_RELEASE_PASS`。若没有课程插件，日志还会提示跳过五屏版。

## 原始资料

- [器皿清单及对比](HW02_建模清单与对比.md) · [烧杯](../SourceAssets/Models/Beaker_Empty_10cm/README.md) · [锥形瓶](../SourceAssets/Models/Erlenmeyer/README.md)
- [本地混元建模](../SourceAssets/Models/Hunyuan3D/README.md) 为可选工具。模型权重与 Python 环境按需安装，直接体验时使用工程自带的 FBX。
- [交互小作业](HW05_三维交互.md) · [离线渲染](../RenderStudies/AdvancedLab/README.md) · [仿真工程](../RenderStudies/PhysicsSimulation)
- 编号 21–25 的文件记录建模输入、算法结果和优化结果。早期验收日志、旧场景和历史文档保留当时的版本信息。正式入口以本页为准。
