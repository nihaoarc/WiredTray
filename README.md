# WiredTray · 网线状态

Windows 11 x64 的独立网线托盘图标。保留系统 Wi-Fi 图标，鼠标停在网线图标上就能看到实时下载、上传速度和两种连接的优先级。

**[下载 WiredTray.exe](https://github.com/nihaoarc/WiredTray/releases/latest/download/WiredTray.exe)**　·　[发布记录与 SHA-256 校验文件](https://github.com/nihaoarc/WiredTray/releases/latest)

悬停提示示例

```text
下载 12.6 MB/s   上传 328 KB/s
网线优先 · Wi-Fi 备用
```

## 使用

1. 把 `WiredTray.exe` 放在固定文件夹，双击运行。无需安装或管理员权限。
2. 如果任务栏没显示网线图标，点右下角的 **∧**，把图标拖到可见区域。
3. 悬停看网速，单击打开以太网设置。右键可以勾选 **登录时启动** 或退出。首次运行默认不开启自启。

网线断开后，图标右下角出现叉号。若 Wi-Fi 仍连接，提示会显示 Wi-Fi 的实时速度。图标跟随系统浅色、深色与高对比度设置。

## 读数含义

- **网速** 每秒采样一次，用所选网卡实际收发的字节数除以采样间隔。按 1024 进位，包含局域网流量。切换网卡、从休眠恢复或计数器重置后，会重新采样。
- **优先级** 比较已连接物理网卡的 IPv4 默认路由总跃点数，较低者优先。同类有多张网卡时选总跃点数最低的一张。有线和无线相同或都没有 IPv4 默认路由时，优先显示有线读数。
- **适用范围** 不汇总两张网卡的流量。VPN、指定网卡的应用、更具体的路由和 IPv6 可能使用其他路径。Hyper-V 虚拟交换机、网桥和网卡绑定等配置可能没有可比较的物理默认路由。

程序读取本机网卡状态、路由和流量计数，不发起测速请求，不收集网络名称，也不修改路由或断开网络。只有用户选择登录启动时才写入当前用户的启动项。

## 从源码构建

在 Windows 11 x64 上打开项目目录，使用系统自带的 .NET Framework 4.x C# 编译器。

```powershell
powershell.exe -NoProfile -File .\build.ps1 -Test
```

构建产物在 `dist\WiredTray.exe` 和 `dist\SHA256SUMS.txt`。可用 `Get-FileHash .\WiredTray.exe -Algorithm SHA256` 核对下载文件与同一版本的校验值。

## 移除

先右键取消 **登录时启动**，再退出程序，将 EXE 移入回收站即可。
