# Harbor Shell

Harbor Shell 是一个 Windows 原生的 **.NET 10 + WPF + SSH.NET** SSH 终端客户端，交互参考 Xshell，与 [Harbor 文件传输](https://github.com/RacingK93/harbor-transfer) 配套使用。界面与终端绘制均使用 WPF，不使用 Electron、WebView 或浏览器引擎。

## 直接运行

[**下载最新版本**](https://github.com/RacingK93/harbor-shell/releases/latest)

- [**Windows x64 安装版（推荐）**](https://github.com/RacingK93/harbor-shell/releases/download/v1.0.0/HarborShell-1.0.0-Windows-x64-Setup.exe)：自带 .NET，安装到当前用户，提供开始菜单快捷方式与卸载入口，无需管理员权限。卸载保留个人会话配置。
- [**Windows x64 免安装版**](https://github.com/RacingK93/harbor-shell/releases/download/v1.0.0/HarborShell-1.0.0-Windows-x64.exe)：自带 .NET，下载后直接运行，约 65 MB。
- [SHA256 校验文件](https://github.com/RacingK93/harbor-shell/releases/download/v1.0.0/SHA256SUMS.txt)。

支持 Windows 10/11 x64，无需安装 .NET SDK、Node.js 或 Python。普通用户下载上方 EXE 即可；GitHub 自动生成的 Source code 是源码包。发布文件在 GitHub Releases 分发，`release/` 不提交到源码仓库。

![Harbor Shell 工作区](docs/images/workspace.png)

第一次打开后点击「新建会话」，填写主机、端口、用户名和密码，或选择 OpenSSH 私钥。可以「仅保存」或「保存并连接」。首次连接需核对服务器指纹，指纹变化会单独警告。未记住密码的会话再次连接时需重新输入凭据。

在终端中直接键入命令，支持 Tab、方向键和 Ctrl+C；底部命令栏可以整行发送，并用 ↑/↓ 回看本次标签的历史。左侧每次双击可以打开独立连接，标签右键可重连/断开，× 或 Ctrl+W 关闭。

`Ctrl+Shift+C/V` 复制选区/粘贴，`Shift+PageUp/PageDown` 回看滚动历史，`Ctrl+滚轮` 调整字号。顶栏「Aa」修改字号与深浅终端主题，「更多」提供查找、导出终端文本和独立 SFTP 文件窗口。

## 已实现

- SSH 密码认证、OpenSSH 私钥认证、私钥口令。
- 多标签终端，会话树与分组、搜索、新建、编辑、复制、删除、断开、手动重连。
- 原生 WPF VT/xterm 终端：ANSI 颜色、256 色、光标移动、清屏、滚动区域、备用屏幕、中文双宽、方向键、功能键、Ctrl+C、Bracketed Paste、多行粘贴确认。
- 会话密码使用 Windows DPAPI 保存；SSH 服务器 SHA256 指纹首次确认并持久化。
- 终端文本搜索与导出，字号/深浅主题切换，命令历史。
- 独立 SFTP 文件窗口：目录浏览、上传、下载、取消、临时文件、同名文件保护。
- 可导入 Harbor 的 `settings-dotnet.json`，只导入 SFTP 连接信息，凭据需在本应用中重新填写。

## 构建与运行

需要 Windows 与 .NET 10 SDK。`scripts/build.ps1` 优先读取 `HARBOR_SHELL_DOTNET`，其次查找项目本地 SDK，最后使用系统 `dotnet`；本机开发环境也兼容旁边 Harbor 项目的 SDK。

```powershell
dotnet restore HarborShell.slnx
dotnet build HarborShell.slnx -c Release
dotnet run --project src/HarborShell
```

发布 Windows x64：

```powershell
powershell -ExecutionPolicy Bypass -File scripts/build.ps1
# 可选：需要 .NET 10 Desktop Runtime 的精简版
powershell -ExecutionPolicy Bypass -File scripts/build.ps1 -FrameworkDependent
# 安装包另需 NSIS 3
powershell -ExecutionPolicy Bypass -File scripts/build-installer.ps1 -MakeNsis 'C:\Program Files (x86)\NSIS\makensis.exe'
```

## 测试与数据

```powershell
dotnet run --project tests/HarborShell.Tests -c Release
# 原生 WPF 离屏布局/绘制检查，不控制桌面或连接真实服务器
dotnet run --project tests/HarborShell.Tests -c Release -- --render "$PWD/test-results"
# SSH/SFTP 回环协议测试：只有开发测试需要 Node.js 和 ssh2
npm --prefix tests install --ignore-scripts
node tests/protocol.cjs
```

本机协议测试可复用 `D:/lab/ftp/node_modules` 的 ssh2；其他机器按上述命令安装开发依赖。测试生成临时账号、私钥和 SSH 指纹，只监听 `127.0.0.1`。验证范围见 `VALIDATION.md`。

配置保存在 `%APPDATA%/harbor-shell/settings.json`，与 Harbor 文件传输软件独立。可用 `HARBOR_SHELL_DATA_DIR` 指定测试配置目录。记住密码时以当前 Windows 用户 DPAPI 加密密码和私钥口令；私钥只保存路径。未记住的密码、命令历史只保留在内存，不自动记录终端日志。手动导出文本可能包含服务器敏感输出，请自行选择保存位置。

## 当前范围

这是首版 SSH2 客户端，提供常用 ANSI/VT 控制序列与 `xterm-256color` PTY，不保证完整 xterm/Xshell 兼容。已验证命令通道与常见屏幕控制；Vim、top、tmux 等全屏应用尚未完成真实 Linux 系统兼容测试。调整窗口时不进行历史内容的重新折行。

未实现 SSH 跳板机、端口转发、自动重连、分屏、Telnet、串口、键盘交互/MFA 和会话同步。SFTP 目前仅支持单文件上传下载，不含目录递归、覆盖、断点续传或队列；取消在当前数据块或网络超时后生效，断网时远程临时 `.part` 文件可能需要人工清理。发布包尚未代码签名。

`tests/sftp-server.cjs` 复用参考项目的本机测试服务器，保留其 MIT 许可于 `LICENSE`。
