# LX04 Monitor 2.0 Beta 1

将小米小爱触屏音箱 LX04 用作 Windows 硬件监控副屏。适用 Windows 10/11 x64 和已开放 USB 调试的 LX04。参考设备为 Android 8.1、800 × 480、SP5.5 固件。未验证原厂系统。

**[下载 Windows x64 便携版](https://github.com/Ryzzzyz/-LX04-Monitor/releases/download/v2.0.0-beta.1/LX04-Monitor-v2.0.0-beta.1-Windows-x64.zip)** · [查看全部版本与校验文件](https://github.com/Ryzzzyz/-LX04-Monitor/releases)

![LX04 Monitor 控制台，使用示例数据](preview.png)

> 这是未签名的测试版。已在电脑端验证网页预览、CPU 负载和 NVIDIA 显卡采样。新版的 APK 安装和 USB 转发经过模拟测试，实机连接、CPU 测温和登录自启仍待验证。

## 第一次使用

1. 解压后把 LX04.exe 放到固定位置，双击运行。无需安装 Python、.NET 或 Android SDK。电脑上的 USB 驱动仍需能识别设备。
2. 用数据线连接一台已开启 USB 调试的 LX04，按音箱提示允许本机调试。多台 ADB USB 设备同时在线时，请先断开其他设备。
3. 没装面板时，点击「安装 / 更新面板」。内置 APK 1.1，使用 adb install -r，签名不一致时不会自动卸载。已安装时会自动打开面板。程序不会刷机、替换默认桌面或停用小爱。
4. 勾选「登录 Windows 后自动启动」即可在当前账户登录后启动到托盘。移动 EXE 前请取消勾选，移动后重新勾选。关闭窗口保留托盘，双击托盘图标重新打开，右键可以暂停、预览、更新面板或退出。
5. 浏览器预览使用本机回环地址。暂停传输仅断开程序自己的 USB 转发，电脑采样仍会继续。

## 从旧版升级

若窗口显示旧版或 59404 端口被占用，请在任务计划程序中结束旧的 LX04-USB-Panel，并在长期换用新版时禁用该任务。保留 LX04-Temperature 可继续使用原来的测温数据。不要同时运行 USB监控.cmd。回退时关闭新版自启并从托盘退出，再启用并运行原任务。

## 传感器

- CPU 使用率由 Windows 系统计时器提供。温度优先读本机已有 LX04 测温服务，其次通过 LibreHardwareMonitor 选择 Tctl/Tdie、CPU Package 或核心温度，未限制处理器型号。
- 若温度为空，可点「启用测温」，按 UAC 提示启动仅本次运行的管理员测温进程。该进程随主进程退出。部分硬件需自行安装 [PawnIO](https://pawnio.eu/) 并重启。自启不会自动授予管理员权限。无法获取有效温度时显示横线。
- GPU 指标使用 Windows 系统目录里的 nvidia-smi.exe，读取第一张 NVIDIA 显卡，支持小数温度。其他显卡暂无 GPU 数据。
- 音箱未收到首个样本时可能短暂显示旧 APK 内置的示例硬件名称。面板屏蔽返回键。按需用 ADB 的 HOME 键返回原桌面。

## 数据与移除

应用只向本机回环地址提供监控数据。ADB 检测到 LX04 的调试端口为 5555 时会尝试切回 USB 调试。请只在可信电脑上授权。程序不上传监控数据。

取消自启，右键托盘退出，删除 EXE 即可。ADB、许可说明和面板安装包缓存位于 %LOCALAPPDATA%\LX04Portable，.NET 可能在 %TEMP%\.net\LX04 下缓存原生库。ADB 服务可能与其他程序共用，退出时不会强制结束它。若需移除音箱端程序，请先确保有其他可用桌面，再在音箱应用管理中卸载「硬件监控」。
## 源码构建

准备 x64 Windows、.NET 9 SDK、Android Platform-Tools 和面板 APK。将 Platform-Tools 的 adb.exe、AdbWinApi.dll、AdbWinUsbApi.dll、NOTICE.txt 复制到 src，另将 LX04-Monitor.apk 放在 src。可从本项目的 Release 附件下载 APK，也可自行构建。

自行构建 APK 时设置 JAVA_HOME，在 android-build 下准备 ecj.jar、android-8.1.0/android.jar（API 27）和 android-13 目录（解压的 Windows Build Tools 33.0.2）。运行 build.ps1。请离线保管 local.p12 和 local.pass，签名不同无法直接覆盖安装。

在源码目录执行以下 PowerShell 命令，标准构建需要连接 NuGet。

```powershell
dotnet publish src/LX04.csproj -c Release -r win-x64 --self-contained true -o out
```

本次便携包在网络受限环境下用本机 .NET 9.0.2 和 SDK 9.0.200 的 HostModel 离线合并。offline-bundle.ps1 对应此环境，需要 PowerShell 7、完整 SDK、桌面运行库和已缓存的 NuGet 包。先运行下列命令，再执行该脚本。

```powershell
dotnet restore src/LX04.csproj -p:NuGetAudit=false -p:SelfContained=false -p:PublishSingleFile=false --source .
dotnet publish src/LX04.csproj --no-restore -c Release -p:SelfContained=false -p:PublishSingleFile=false -p:EnableCompressionInSingleFile=false -p:IncludeNativeLibrariesForSelfExtract=false -o stage
pwsh -File ./offline-bundle.ps1
```

以 --test 参数启动 EXE 可做离线自检，输出同名 .test.txt、.png 和 test-cache 文件夹。安装与转发使用模拟设备，温度通道使用临时共享内存。不会写入登录自启。
