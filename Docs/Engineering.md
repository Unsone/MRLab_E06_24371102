# FoamLab 技术拆解

[项目首页](../README.md) · [复现指南](README.md) · [验证记录](Validation.md)

## 先看一次倾倒

一只杯子有四种相互独立的状态。手在什么位置、杯内还剩多少液体、反应是否已收到这一份试剂、网格现在画成什么样。把它们拆开，才能处理倒到一半扶正、反应中继续加料、空杯放回桌面等情况。

```mermaid
flowchart TD
    P["PC · 射线拾取"] --> A["自动对口与转杯"]
    C["CAVE · 手柄事件队列"] --> A
    H["Quest · 手部位姿"] --> B["辅助对口与手动转杯"]
    A --> L["重力平面 · 求最低杯沿和流量"]
    B --> L
    L --> D["更新杯内液面与液柱"]
    L --> E["按平台时机提交一份试剂"]
    E --> S["ExperimentSession · 消耗反应物"]
    S --> G["新增气体"]
    G -->|"有洗洁精"| F["泡沫运动点 · 体积与染色"]
    G -->|"无洗洁精"| O["仅产气"]
    F --> T["飞行、碰撞、落地、膨胀"]
    T --> V["密度场 · 障碍修正"]
    V --> M["四面体等值面 · Unity Mesh"]
```

### 交互层如何共享状态

- **PC**　[PCInteractionController](../Assets/_Project/Scripts/Interaction/PC/PCInteractionController.cs) 通过相机射线找到器皿。移动时与水平面求交，落杯时排除桌外、反应区及其他杯子的占位。[主控](../Assets/_Project/Scripts/Experiment/ElephantToothpasteExperiment.cs) 在首次实际出液时提交试剂，空杯保持在手，直到用户选择落点。
- **Quest**　[VRLabItem](../Assets/_Project/Scripts/Interaction/MR/VRLabItem.cs) 保存抓取偏移。进入辅助倾倒后保留手腕旋转，平移杯子让最低出液点对准瓶口。[VRExperimentController](../Assets/_Project/Scripts/Interaction/MR/VRExperimentController.cs) 分杯保存进度，扶正时停止出液，整杯倒完才提交。液量能连续预览，反应模型仍按份计量。
- **CAVE**　[CaveExperiment](../Assets/_Project/Scripts/Interaction/CAVE/CaveExperiment.cs) 把 SDK 回调转成命令，放入线程安全队列，在 Unity 主线程消费。摇杆横轴达到 0.6 触发切换，回到 0.3 以内才重新允许切换。手柄抖动不会在相邻帧反复选杯。

### 为什么杯身倾斜，液面仍然水平

[LiquidSurfaceMotion](../Assets/_Project/Scripts/Experiment/LiquidSurfaceMotion.cs) 用局部到世界矩阵的转置，把世界竖直方向表示成局部平面法向量。将容器内采样点投影到该法向量上，排序并按剩余液量插值取分位数。由此得到切割平面，裁剪原网格，并用交点封住液面。

设液面高于最低杯沿的世界高度为 h，单位为米。代码在 h 不超过 0.0002 时停流，超过时用 `min(1, sqrt(h / 0.015))` 得到相对流率。0.2 mm 的门槛抑制临界位置闪烁。这个量用于推进动画，不能换算为实测毫升数。

[LightweightPour](../Assets/_Project/Scripts/Experiment/LightweightPour.cs) 用两圈、每圈八个顶点构成可变粗细的直液柱。起点追随杯沿，终点伸入接收液面，避免透明瓶内出现断口。它只负责连接已对准的两个端点。自由飞溅、离开瓶口的洒落和全空间流体压力不在这个模型的求解范围内。

## 从反应量到可变形表面

[ExperimentSession.Tick](../Assets/_Project/Scripts/Core/ExperimentSession.cs) 将初始过氧化氢归一为 1。过氧化氢与催化液相遇后，先等待 1 秒，再按 `exp(-0.8 × 有效时间)` 衰减，反应计时达到 7 秒时收尾。相邻两步剩余量的差就是本步新产生的气体。仅在当时已有洗洁精的情况下增加泡沫，有色素时再记入染色份额。

| 阶段 | 数据如何变化 | 代码入口 |
| --- | --- | --- |
| 喷出 | 目标体积减去已发射体积，按新增量计算喷速，把这批体积分给连续运动点 | [ViscousFoam.Emit](../Assets/_Project/Scripts/Experiment/ViscousFoam.cs) |
| 回落 | 运动点受重力影响，接近锥形瓶时投影到瓶身外侧，依据支撑高度落地 | [ProjectFlask / Support](../Assets/_Project/Scripts/Experiment/FoamContacts.cs) |
| 堆积 | 空间分桶查找邻近点，松弛重叠，随落地时间降低移动能力 | [Settle / RelaxContacts](../Assets/_Project/Scripts/Experiment/FoamContacts.cs) |
| 膨胀 | 各段独立计时，3.5 秒内目标体积最多增至 1.35 倍。半径乘体积倍率的立方根 | [UpdateExpansion](../Assets/_Project/Scripts/Experiment/ViscousFoam.cs) |
| 成面 | 沿柱补样、构建密度场、标记固体并修正边界，再重建动态网格 | [FoamVolumeSurface.Rebuild](../Assets/_Project/Scripts/Experiment/FoamVolumeSurface.cs) |

**为什么要把运动与表面分开？** 单独画球会让喷流像一串珠子，直接拉伸一个网格又很难表现接触后的合并。这里让运动点携带体积，用相邻点的密度共同决定外表面。每个立方格拆成六个四面体，在跨越阈值的边上插值。相邻三角形复用边交点，密度梯度提供法线。白色与染色三角形分别写入两个子网格。

[FoamSurfaceMesh.Extract](../Assets/_Project/Scripts/Experiment/FoamSurfaceMesh.cs) 同时累计三角形有向体积。[FoamMeasurements](../Assets/_Project/Scripts/Experiment/FoamMeasurements.cs) 提供体积、连通性和落地形态指标。运动点累计的目标体积与离散网格包围的体积会有偏差，这正是需要测量的误差。

## 两个真机交互问题

**移动桌子，杯子穿过去。** 定位阶段，刚体模拟和父节点移动可能同时改变杯子的位置。现在确认前将器材设为运动学对象、关闭碰撞和抓取，在 LateUpdate 恢复记录的局部位姿。确认后同步物理变换，重新启用交互。见 [SetPhase](../Assets/_Project/Scripts/Interaction/MR/VRExperimentController.cs) 和 [SetTableLocked](../Assets/_Project/Scripts/Interaction/MR/VRLabItem.cs)。

**抓住就被判定为放回。** 杯底刚被拿起时本来就在桌面附近。先要求抬高超过 6 cm，再检查落点、倾角、移动速度和稳定时间。满足条件持续 0.25 秒后才扶正放下，并检查其他容器占位。左右手握姿拆开匹配，避免将两只手的模板当作同一只手的尺寸样本。

## 资产与渲染

用 [AMD 适配层](../SourceAssets/Models/Hunyuan3D/amd_backend.py) 接入预训练形状模型。透明器皿原图中的液面会生成水平隔板，单看轮廓不容易发现。通过剖面检查和 Blender 修复后，[PCInteractionUpgrade](../Assets/_Project/Scripts/Utility/Editor/PCInteractionUpgrade.cs) 将可视网格挂到器材根节点下，保持碰撞和交互引用。

[离线渲染脚本](../RenderStudies/AdvancedLab/scripts/render_lab.py) 把 0.1–24 m 视锥按 4、7、12 m 划分，在四个区间生成阴影贴图，再在 Cycles 材质中合成。用锁定相机的白模对照，分辨投影、材质和透光效果。Unity 使用 URP。仓库保留的 FLIP 试验和离线 Blender 烘焙不承担这次实时倾倒。
