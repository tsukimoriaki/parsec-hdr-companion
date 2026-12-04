<div align="center">
  <img src="src/ParsecHdrCompanion/Assets/companion.svg" width="88" alt="Parsec HDR Companion 图标">
  <h1>Parsec HDR Companion</h1>
  <p>在开启 HDR 的 Windows 主机上，随 Parsec 连接和断开自动调节 SDR 内容亮度。</p>
  <p><a href="https://github.com/tsukimoriaki/parsec-hdr-companion/releases/latest"><strong>下载 Windows x64 便携版</strong></a> · <a href="README.en.md">English</a></p>
</div>

当主机开启 HDR 时，过高的 SDR 白电平可能会让 Parsec 画面显得过曝。助手在访客连接时应用你的亮度预设，最后一位访客断开后恢复连接前的亮度，或应用你指定的断开预设。整个过程保留 Windows HDR 设置。

<p align="center">
  <img src="docs/images/settings-zh.jpg" width="623" alt="简体中文设置窗口，显示 HDR 显示器、连接和断开亮度预设">
  <br><sub>设置界面，使用演示数据</sub>
</p>

## 快速开始

1. 在 [Releases](https://github.com/tsukimoriaki/parsec-hdr-companion/releases/latest) 下载 Windows x64 ZIP，解压到可写目录，运行 `ParsecHdrCompanion.exe`。请保留同目录的 DLL。
2. 选择已开启 HDR 的显示器。填写连接亮度，也可以先点「预览 5 秒」试一下效果。
3. 点「启用自动切换」。关闭设置窗口后，托盘会继续监听 Parsec。点红色的「暂停自动切换」可以停止自动调节并恢复当前会话的原始亮度。

## 功能

- **两个亮度预设。** 输入 0–100% 的整数，旁边实时显示理论 SDR 白电平。连接期间也可调整预设和目标显示器。
- **按会话恢复。** 等最后一位访客断开后再恢复。亮度写入前会保存恢复记录，以便助手重新启动时处理未完成的恢复。
- **轻量托盘。** 设置界面在独立进程中以软件渲染，关窗后结束该进程。支持简体中文、English、深色、浅色和跟随系统。
- **便携配置。** 设置与恢复记录保存在程序旁的 `data` 文件夹。登录自启可选，使用当前用户的 Windows `Run` 注册表项登记 EXE 路径。

## 日志与兼容性

程序在本机读取 Parsec 主机日志。首次选择路径时，它会检查 `%ProgramData%\Parsec\log.txt` 和 `%APPDATA%\Parsec\log.txt`。也可以暂停自动切换，在设置里手动选择日志。程序分析日志中的访客连断事件，调用 Windows 的显示配置接口调整 SDR 白电平。

Windows 11 x64 已实机验证。Windows 10 22H2 的 HDR 支持仍待实机验证。功能需要主机显示器已开启 HDR，并且 Parsec 能写入主机日志。

## 从源码构建

构建需要 .NET 10 SDK、Visual Studio 的「使用 C++ 的桌面开发」组件和 Windows SDK。发布包采用 Native AOT，运行时可直接解压使用。

```powershell
dotnet publish .\src\ParsecHdrCompanion\ParsecHdrCompanion.csproj -c Release -r win-x64 -p:PublishAot=true -o .\artifacts\win-x64
```

`tools/Test-Brightness.ps1` 可在独立测试目录用模拟 Parsec 日志和真实 HDR 屏幕验证亮度恢复。

这是一个独立的第三方工具。[第三方组件和许可](docs/THIRD-PARTY-NOTICES.md)
