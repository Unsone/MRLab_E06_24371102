> 历史版本记录。当前正式入口及验收以 [MR 说明](README.md) 和 [MR 验收](MR验收.md) 为准。

# Quest 3S 电脑端准备

Unity 2022.3.62f3c1，Meta Core / Interaction Essentials / Interaction OVR 205.0.0，OpenXR 1.14.3。

已建立 Assets/_Project/Scenes/MR/00_MR_EnvironmentTest.unity，采用205官方 HandGrabExamples 的相机与交互 Rig，去除示例环境，设置 Underlay、透明相机背景及测试台。禁用射线、远距抓取及传送发起对象。此场景仅用于环境联调，尚无正式实验流程和抓取测试物。

Android 配置为 IL2CPP、ARM64、最低 API 32。编辑器配置与打包入口为 MRLab.Editor.MRSetup.BuildTest。正式 PC 场景仍可单独打开。

历史构建中的 Meta Operator D8 错误已通过使用发布构建解决；OpenXR loader 冲突已通过启用 MetaXRFeature 解决。旧环境测试 APK 已构建并成功安装，用户观察到黑色背景及白板；这不代表透视与实验交互验收通过。

当前已有 Quest 3S。正式开发转到实际实验 VR 版本，输出统一为 `Builds/VR`，不再把白板环境测试作为实验交付。新增近距离抓取、倾倒、可移动触按面板和实验台定位逻辑，并补齐项目的手追踪及透视能力声明。当前状态、参数和真机验收边界见 [VR 交互与测试](VR_交互与测试.md)。两种握姿仍需真人校准，手感与峰值性能仍需真机验证。
