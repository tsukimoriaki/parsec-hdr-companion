## 简体中文

首个公开版本。Windows x64 便携程序会根据 Parsec 主机日志，在访客连接时切换目标 HDR 显示器的 SDR 白电平，并在最后一位访客离开后恢复亮度或应用断开预设。

- 支持简体中文和 English、深浅主题、亮度预览及登录自启。
- 托盘后台和设置界面独立运行。关闭设置窗口会结束界面进程。
- 已合入低分配量的日志读取方案，并验证日志轮转、截断和多访客连断。

解压后运行 `ParsecSdrAot.exe`，请保留同目录的 DLL。已在 Windows 11 x64 验证。Windows 10 22H2 的 HDR 兼容性仍待实机验证。

## English

First public release. The portable Windows x64 app uses the Parsec host log to apply an SDR white-level preset on an HDR display when a guest connects. After the last guest leaves, it restores the previous level or applies your disconnect preset.

- Includes English and Simplified Chinese, light and dark themes, brightness preview, and optional sign-in startup.
- The tray and settings run in separate processes. The settings process exits when its window closes.
- Includes the lower-allocation log reader, tested with log rotation, truncation, and multiple guests.

Extract the ZIP and run `ParsecSdrAot.exe`. Keep the DLLs in the same folder. Verified on Windows 11 x64. HDR compatibility on Windows 10 22H2 still needs hardware validation.
