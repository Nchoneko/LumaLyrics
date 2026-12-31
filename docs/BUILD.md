# 构建与测试

## 标准版

使用 Windows x64、Windows PowerShell 5.1 或 PowerShell 7、.NET Framework 4.8 和 Windows 10/11 SDK 10.0.17763.0 以上版本。脚本自动选择已安装的最高版本 Windows.winmd，并调用 Framework64 自带的 csc.exe。源码使用与该编译器兼容的 C# 语法。无需修改本机脚本执行策略。

```powershell
.\build.ps1
.\build.ps1 -Test
```

第一条只构建，第二条构建并运行离线自检。请在可用的 Windows 图形会话中测试。测试可能短暂打开设置窗口，不会操作播放器。`-TestSmtc` 会额外读取实际 Windows 媒体会话。默认测试不要求登录播放器。测试失败会返回非零退出码，检查 `%TEMP%\LumaTests` 下最新目录的 `check.txt` 和 `test-work`。CI 只构建标准版。

版本号来自 `src/Luma.cs` 中的 `ReleaseVersion`。输出在 `artifacts` 下。可以用 `Get-FileHash .\artifacts\*.zip` 校验发布文件。不要将整个构建目录上传到 GitHub。

## 可选人声构建

需要 Visual Studio 2022 或 Build Tools 的 x64 C++ 工具链、Windows SDK，以及自行获得并有权使用的本地依赖。请在仓库外的同一个文件夹中放置以下文件。

- ONNX Runtime 1.20.1 Windows x64 CPU 版的 `onnxruntime.dll` 和 `voice/dependencies.sha256` 列出的四个头文件。
- UVR-MDX-NET-Inst_HQ_3 的对应权重，命名为 `voice.onnx`。输入与输出名称分别为 `input` 和 `output`，浮点张量形状为 `[1,4,3072,256]`。

```powershell
.\build.ps1 -VoiceDir 'D:\LumaDeps' -Test
```

构建脚本对照已测试的 SHA-256 清单检查文件，再从 `voice/worker.cpp` 编译辅助程序，最后将依赖嵌入本地 EXE。清单只能验证文件是否与已测试的副本相同。更新版本需独立检查来源、许可、接口和哈希。不要为了跳过校验直接接受未知文件的哈希。脚本不下载模型，也不会为此构建生成公开发行包。

`-Test` 验证的是界面和校准算法，不会启动真实回环采集或模型推理。

## 修改图标

在仓库根目录运行下列命令，随后重新构建。

```powershell
New-Item -ItemType Directory -Force artifacts | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:artifacts\MakeIcon.exe tools\MakeIcon.cs
.\artifacts\MakeIcon.exe
```
