<p align="center"><img src="assets/Luma.png" width="88" alt="浮光歌词图标"></p>

# 浮光歌词 · Luma Lyrics

适用于 Windows 的桌面歌词浮窗。可以固定跟随网易云音乐、QQ 音乐或其他 Windows 媒体会话，将原文、译文和逐词高亮显示在其他窗口上方。

![字体与颜色设置，使用程序内置的示例文字](docs/style.png)

## 开始使用

在 [GitHub Releases](https://github.com/Nchoneko/LumaLyrics/releases/latest) 下载 Windows x64 标准版 EXE 直接运行，或下载含文档与许可的 ZIP 解压运行。要求 Windows 10 1809 或更高版本、Windows 11 x64，安装 .NET Framework 4.8。一般无需管理员权限。

1. 在播放器里播放音乐，左键单击托盘图标打开设置。
2. 在「播放与歌词源」选择播放器。首次安装默认关闭联网。可导入 UTF-8 LRC、增强 LRC 或 YRC，也可以主动开启联网匹配。
3. 在「字体与颜色」开启译文。译文来自带时间的文本，歌曲没有译文时可自行导入。无逐词时间戳时，按句长均匀高亮只是估算。
4. 解锁后可拖动词板。锁定时点击穿透，鼠标停留约一秒即可调出操作条。重新运行程序会打开已有实例的设置。
5. 进度不准时，先看「桌面歌词」显示的时间来源。播放器未提供时间轴时无法可靠跟随跳转。网易云用户可在「播放与歌词源」选择开启只读进度适配，详情见[隐私说明](docs/PRIVACY.md)。

在「通用与关于」可查看内置更新日志、打开项目主页、手动检查更新或启用自动检查。已有配置的用户首次启动新版时会看到本版更新日志，后续启动不重复弹出。确认后程序会校验新版 EXE、保留旧版备份并自动重启。更新沿用原文件名，以保留快捷方式和开机启动路径。实际版本以设置页为准。更新文档请重新下载 ZIP。

## 功能与限制

| 功能 | 说明 |
| --- | --- |
| 桌面排版 | 1–9 行、长句跟随或换行、旋转、封面色、独立轮廓和阴影 |
| 时间校准 | 全局与逐曲偏移。歌手和曲名完全相同的不同录音版本共用逐曲记录 |
| 刷新率 | 自动或 30、60、90、120 FPS 上限。静止内容按需更新 |
| 播放控制 | 依赖播放器开放的媒体权限。未开放跳转时进度条只读 |
| 游戏模式 | 可按前台进程或全屏状态触发。独占全屏可能遮住浮窗 |
| 音乐波形 | 可选的系统输出电平历史，不区分同时发声的应用 |

**标准版**包含歌词同步、手动校准和波形，不携带 ONNX Runtime 或模型。可选的人声自动校准仅供具备相应依赖的[本地构建](docs/BUILD.md)。本项目不附歌曲、商业歌词、音频样本或第三方播放器插件。

## 从源码构建

在安装了 Windows SDK 的 Windows x64 电脑上打开 PowerShell，进入仓库根目录。

```powershell
.\build.ps1 -Test
```

标准版无需下载 NuGet 包。输出位于 `artifacts`，包括 EXE、发行 ZIP 和 SHA-256 校验文件。构建依赖与测试选项见[构建说明](docs/BUILD.md)。

## 开发与许可

- [贡献指南](CONTRIBUTING.md) · [版本记录](CHANGELOG.md) · [代码审查](docs/REVIEW.md)
- [隐私说明](docs/PRIVACY.md) · [安全报告](SECURITY.md) · [第三方声明](docs/THIRD_PARTY.md)
- 自有代码采用 [Apache-2.0](LICENSE)。第三方部分保留原有许可和版权声明。感谢 [AF-Media-Bar](https://github.com/af-desktop/AF-Media-Bar) 的进度适配工作，以及 [LyricsFloat](https://github.com/YuuLuoLuo/LyricsFloat) 的交互设计参考。
