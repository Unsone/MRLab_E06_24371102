# 大象牙膏实验 · 一隅千象

## 先在电脑上试操作

启动 `Builds/Release/CAVE_Preview/CavePreview.exe`。默认选中第一杯，左右方向键切换，回车倾倒。用完的烧杯会回到原位，选中下一杯。两秒内按两次 R 重新实验，Esc 退出。单屏版使用固定相机，只检查操作、倾倒和反应，不能验证投影和追踪。

建议按过氧化氢溶液、洗洁精、食用色素、酵母催化液的顺序演示。也可以先加过氧化氢溶液和催化液，观察没有洗洁精时的气泡，再重置对比。

## 现场操作

将 `Builds/Release/CAVE` 整个目录部署到一隅千象环境。入口为 `ElephantToothpasteCAVE.exe`，保留同级 info.json、UnityPlayer.dll 和数据目录。使用课程提供的 DeveloperAssistant.exe 登录组织账号，按 SDK 文档第 5.1 节发布和提测。运行需要设备服务和现场标定，普通电脑请用单屏版。

| 手柄 | 操作 |
| --- | --- |
| 摇杆左右或 B / A | 上一杯 / 下一杯，跳过空杯 |
| 扳机 | 将选中试剂倒入锥形瓶，动画期间锁定操作 |
| MENU | 两秒内按两次重置，其他操作取消确认 |
| 摇杆按下 | SDK 手柄方向校准 |

## 实现与复现

Unity 2022.3.62f3c1，Windows x64，课程包 com.archifiction.nspace 1.2.0。场景位于 `Assets/_Project/Scenes/CAVE`。正式版 01_CAVE_Main 使用 NSpaceRoom，中心初值 (0, 1.25, -1.45) 米。用户转身观察，实验代码不覆盖 NSCameras 位姿。已停用 Character，避免重力拖动整个房间，保留同级 NSCameras。默认显示索引沿用预制件，底、前、左、右、后分别为 1、2、3、4、5，设备配置文件可覆盖默认索引。显示激活、追踪与离轴投影由 SDK 处理。02_CAVE_Preview 不加载设备预制件。

CaveExperiment 将手柄按下事件排队交给主线程。摇杆水平分量绝对值达到 0.6 切换一次，回到 0.3 以下解锁。空间面板显示试剂、加入数和反应进度。两版共用 ExperimentSession、LightweightPour 和 ViscousFoam，反应显示为教学模拟。

使用 [Release 构建入口](README.md) 打包现有场景。公开版不包含设备 SDK。正式版由课程工程内的 nSpace 1.2.0 和编译符号 MRLAB_NSPACE 启用。需要重新生成场景时才使用 CAVEBuild.Build，该方法会覆盖两个 CAVE 场景并写入旧版构建路径。请先备份手调布局。

## 现场验收待办

1. 确认五个方向画面与物理屏对应，移动头部检查桌边跨屏拼接和视差。需要调整时只移动 NSpaceRoom 整体。
2. 核对摇杆方向、单次触发、空杯跳过、倾倒防连按、重置超时和四杯复位。
3. 检查面板中文、杯口流线、泡沫峰值帧率、设备断开与重新启动。记录实际设备和测试结果。
