# 第三方声明

| 项目 | 使用范围 | 文件 |
| --- | --- | --- |
| [AF-Media-Bar](https://github.com/af-desktop/AF-Media-Bar) | 网易云只读进度适配，浮光使用 C# 实现，涉及 src/CloudTime.cs | [MIT 声明](../licenses/AF-Media-Bar.txt) |
| [LyricsFloat](https://github.com/YuuLuoLuo/LyricsFloat) | 参考排版与交互行为，核对版本 17eee75。仓库不含该项目的代码树、插件或图标 | [上游许可备查](../licenses/LyricsFloat.txt) |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | 仅可选人声构建，本机验证使用 1.20.1 CPU x64 | [MIT 声明](../licenses/ONNX-Runtime.txt) |
| UVR-MDX-NET-Inst_HQ_3 | 可选人声估算模型，权重未随仓库或标准版分发 | 使用者自行确认权重来源、许可及适用范围 |

标准构建依赖操作系统的 WPF、Windows Forms、Windows 媒体会话和 .NET Framework。系统字体由 Windows 提供。图标由本项目的 tools/MakeIcon.cs 绘制。

联网服务是独立第三方服务。代码许可不包含服务使用权或返回内容的再分发权。发布可选构建前还需核实模型、运行时及其第三方通知等分发条件。
