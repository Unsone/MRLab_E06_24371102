# FoamLab · 大象牙膏虚拟实验

**Unity 实时三维交互与程序化泡沫仿真**　｜　赵开明 · 北京航空航天大学

[下载 Windows 体验版](https://github.com/Unsone/MRLab_E06_24371102/releases/latest)　·　[86 秒项目视频](https://github.com/Unsone/MRLab_E06_24371102/releases/download/v1.0.0/FoamLab-Overview.mp4)　·　[五屏视频](https://github.com/Unsone/MRLab_E06_24371102/releases/download/v1.0.0/FoamLab-CAVE.mp4)　·　[技术拆解](Docs/Engineering.md)　·　[构建与操作](Docs/README.md)　·　[English](Docs/English.md)

把一个课堂化学实验做成可反复操作的虚拟实验台。拿起烧杯，慢慢倾斜，液面保持水平。等液体越过杯沿，液柱才出现。加入酵母后，泡沫冲出瓶口、弯折回落，接触桌面后继续堆积和膨胀。

<p align="center"><img src="Docs/Portfolio/reaction.gif" width="720" alt="PC 实录，加入催化液后泡沫喷出、回落和堆积"></p>

**试一个对照实验**　先只加过氧化氢和酵母，观察产气。重置后先放洗洁精，再加同样两杯。第三次等反应开始后再加洗洁精。三次使用相同的反应逻辑，只有加料时机不同，最后留下的泡沫量也不同。

| 只产气 | 未加色素 | 加入色素 |
| :---: | :---: | :---: |
| ![仅产气](Docs/Portfolio/gas.png) | ![白色泡沫](Docs/Portfolio/white.png) | ![有色泡沫](Docs/Portfolio/dyed.png) |

三张图来自 Windows 自动化实验。可在程序中用不同加料顺序复现。[运行测试与几何误差](Docs/Validation.md)

## 我实现了什么

| 设计问题 | 实现 | 从这里读代码 |
| --- | --- | --- |
| 反应进行中还能否加料？ | 将拿取、提交和结束倾倒分离。按每步消耗量累计产气，晚加的洗洁精只能捕获之后生成的气体。 | [ExperimentSession](Assets/_Project/Scripts/Core/ExperimentSession.cs) |
| 手腕转过同样角度，为什么半杯水更难倒出？ | 在器皿局部空间求重力平面，用体积采样估计液位，比较液位和最低杯沿。 | [LiquidSurfaceMotion](Assets/_Project/Scripts/Experiment/LiquidSurfaceMotion.cs) |
| 如何让喷流变成一整堆泡沫？ | 用带体积的运动点处理喷射与接触，再用三维密度场和 Marching Tetrahedra 重建连续表面。 | [运动](Assets/_Project/Scripts/Experiment/ViscousFoam.cs) · [碰撞](Assets/_Project/Scripts/Experiment/FoamContacts.cs) · [网格](Assets/_Project/Scripts/Experiment/FoamSurfaceMesh.cs) |
| 如何把同一实验搬到不同设备？ | 桌面射线、Quest 近距抓取、CAVE 手柄输入分别适配，共享加料状态、反应进度和泡沫几何。 | [实验主控](Assets/_Project/Scripts/Experiment/ElephantToothpasteExperiment.cs) · [输入适配](Assets/_Project/Scripts/Interaction) |

## 演示

| 入口 | 操作方式 | 适合观察 |
| --- | --- | --- |
| Windows PC | 单击拿杯、点击瓶口倾倒、点击空位放杯，右键环绕 | 加料顺序、视角变化、反应全过程 |
| Quest 3S | 裸手近抓、手腕控流、食指触按 | MR 可移动实验台及独立面板，另提供固定台位版 |
| CAVE | 摇杆或 A/B 选杯，扳机倾倒 | 五面投影场景共享同一实验状态，另有键盘单屏预览 |

<p align="center"><img src="Docs/Portfolio/cave.gif" width="832" alt="CAVE 五视图同步预览，正面为主画面，右侧依次为左右后方和地面"></p>

上图为五路画面的合成预览。控制器事件接入、场景布局与实验逻辑在本项目中实现。设备追踪与离轴投影由 nSpace SDK 提供。现场屏幕拼接和追踪效果需要在对应设备验证。

## 从照片到实验台

| 单图生成后发现的问题 | Blender 修复后的内腔 | Unity 复用的烧杯 |
| :---: | :---: | :---: |
| ![原始锥形瓶剖面](Docs/HW02_对比图/flask_raw_section.png) | ![修复后的锥形瓶剖面](Docs/HW02_对比图/flask_final_section.png) | ![空心烧杯](Docs/HW02_对比图/beaker_section.png) |
| 假液面封住瓶身 | 打通内壁、修整瓶口 | 同一网格，四份独立试剂状态 |

在 AMD DirectML 上接入 Hunyuan3D 2.1 生成形状，保留原始网格、Blender 工程和 Unity FBX。交互根节点与可视网格分开，模型替换时保留杯口、碰撞体与试剂引用。[本地建模工具](SourceAssets/Models/Hunyuan3D/README.md) · [修复记录](Docs/HW02_建模清单与对比.md)

| 同机位白模 | 四级联阴影与 Cycles 路径追踪 |
| --- | --- |
| ![白模](RenderStudies/AdvancedLab/images/view02_white.png) | ![混合渲染](RenderStudies/AdvancedLab/images/view02_hybrid.png) |

这组图是独立的 [Blender 渲染研究](RenderStudies/AdvancedLab/README.md)。[离线流体实验](RenderStudies/PhysicsSimulation/final/simulation.mp4)用于观察玻璃器皿中的液体运动。Unity 实时版本采用重力平面、参数化液柱和程序化泡沫，兼顾交互响应与可读性。

## 开始运行

1. 无 Unity 环境可在 [Releases](https://github.com/Unsone/MRLab_E06_24371102/releases/latest) 下载 Windows 压缩包，完整解压后运行。
2. 开发使用 Unity **2022.3.62f3c1**、URP **14.0.12**、Input System **1.14.2**。用 Unity Hub 打开仓库根目录，等待依赖导入，打开 [PC 空间面板场景](Assets/_Project/Scenes/Test/95_PC_SpatialPanel.unity) 并点击 Play。
3. 在菜单选择 `MRLab → Release → Check rules` 检查反应与倾倒规则。测试覆盖四种试剂的 24 种排列、缺料与迟加、重置和瓶口对齐。

[构建矩阵与复现步骤](Docs/README.md) · [验证记录](Docs/Validation.md) · [第三方资源](Docs/ThirdPartyAssets.md)

项目源于虚拟现实基础应用技术课程。演示使用归一化反应物和可调视觉参数，不能用于推算真实化学实验的产率、剂量或安全条件。
