# Windows 客户端

使用 .NET 9 SDK 构建 Windows x64 单文件程序。请先按[项目构建说明](../README.md#源码构建)准备 Platform-Tools 和面板 APK。

- `Program.cs` 管理控制台、托盘与登录自启。
- `Sensors.cs` 采集 CPU 和显卡数据。
- `Link.cs` 负责 USB 连接、本地预览和面板安装。
- `Tests.cs` 提供离线自检。
