# CoGPU 电脑配置采集工具

第 2 组 · [@yangziyi0528](https://github.com/yangziyi0528)

在参加实验的 Windows 10 或 11 电脑上打开[下载页](https://yangziyi0528.github.io/cogpu-class-submit/)，下载并双击 `CoGPU-Collect.exe`。工具先显示本次要提交的内容，6 秒后自动加密发送。在倒计时结束前关闭窗口或点「取消发送」即可取消。看到回执号表示收件电脑已经保存报告。

## 发送内容

- Windows 版本。
- 各显卡的型号和专用显存，以 MiB 记录。无法确认容量时显示「待确认」。
- 用于收件核对和重试去重的随机回执标识，每次启动重新生成。

显卡信息来自 Windows [DXGI 适配器枚举](https://learn.microsoft.com/windows/win32/api/dxgi/nf-dxgi-idxgifactory1-enumadapters1)和系统显示设备列表。已安装 NVIDIA 管理工具的机器优先使用其报告的显存总量。已知虚拟显示设备、软件适配器及共享系统内存不计入显卡容量。缺少驱动或设备被禁用时可能无法识别全部硬件。

打开网页或只下载文件不会提交数据。工具无需管理员权限，不安装服务，不设置开机启动。GitHub 只托管网页、程序、源代码、收件地址和公钥。工具先验证收件电脑的签名，再通过 Cloudflare 临时 HTTPS 通道发送加密报告。收件电脑离线时可在同一窗口重试，避免重复提交。

## 核对文件和构建

只需下载一个可执行文件。程序尚未进行代码签名，使用前可核对[文件的 SHA-256](CoGPU-Collect.exe.sha256)，或查看 [Windows 源代码](windows/)。在带 .NET Framework 4.8 的 64 位 Windows 电脑上，可从仓库根目录运行以下命令自行构建。

```powershell
.\windows\build.ps1
Get-FileHash -Algorithm SHA256 .\CoGPU-Collect.exe
```

校验文件对应此仓库发布的可执行文件。自行构建的二进制文件可能因编译器版本或时间戳而有差异。
