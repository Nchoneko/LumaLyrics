# GitHub 发布清单

1. 使用这个源码目录作为仓库根目录。审核 LICENSE、NOTICE、licenses、自有代码归属和第三方服务使用条件。请勿把原开发工作区整体上传。
2. 确认目标仓库为 [Nchoneko/LumaLyrics](https://github.com/Nchoneko/LumaLyrics)。若使用私密漏洞报告，在仓库设置中启用该功能。
3. 在本地检查 `git status --short`、`git diff --cached --stat` 和 `git ls-files`。确认不含用户设置、完整歌词、模型、测试日志、个人截图、旧安装包及其他项目源码。
4. 运行 `.\build.ps1 -TestSmtc -Installer` 和 `.\tools\verify.ps1`。核对安装包、便携版 EXE、标准版 ZIP 和 SHA-256 摘要。首次发布前在干净的普通权限 Windows 账户试运行。
5. 由维护者核对 Git 身份、远程仓库与可见性，再提交并推送。GitHub Actions 工作流仅编译和自检，未设置自动发布。
6. 在通过检查的提交上建立与 ReleaseVersion 一致的版本标签，例如 `v0.0.12`。创建草稿，上传安装包、标准版单文件 EXE 和 ZIP，逐项比对 GitHub 返回的 SHA-256 摘要后发布为最新稳定版。自动更新需要稳定标签 `v主.次.补丁`、同版本 `Luma-主.次.补丁.exe` 和 GitHub API 返回的 SHA-256 digest，复制 CHANGELOG 对应条目。不要附带 voice-local 文件夹、模型或旧版 EXE。

若下载的是无 Git 历史的源码 ZIP，先解压并进入有 README.md 的目录，运行 `git init -b main`，再运行 `git add .`。审核文件列表后再提交。
