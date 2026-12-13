# VisualPing

[![CI](https://github.com/Shahabs2004/VisualPing/actions/workflows/ci.yml/badge.svg)](https://github.com/Shahabs2004/VisualPing/actions/workflows/ci.yml)
[![Release](https://github.com/Shahabs2004/VisualPing/actions/workflows/release.yml/badge.svg)](https://github.com/Shahabs2004/VisualPing/actions/workflows/release.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D6)](https://www.microsoft.com/windows)
[![License](https://img.shields.io/badge/license-not%20specified-lightgrey)](#license)

🌐 **语言：** [English](../../README.md) · [Persian (فارسی)](README.fa.md) · [Français](README.fr.md) · [中文](README.zh.md)

VisualPing 是一个 Windows 桌面工具，用于探测网络目标，并将每个样本显示为实时热力图。
每个 4x4 像素的单元格代表一个样本。单元格的颜色表示该样本的质量。

它支持五种探测：ping、TCP 连接、HTTPS、DNS 和抖动。
你可以同时运行多个图表，每个图表都有自己的探测和目标。

## 功能

- 一个热力图支持五种探测：ping、TCP、HTTPS、DNS、抖动。
- 同时运行多个图表。添加、删除、命名和排序图表。
- 四种布局：自动、水平、垂直、平铺。
- 点击图表打开其信息弹窗。弹窗显示目标、样本数量、成功率、丢包率和完整统计。
- 每个图表的设置对话框（间隔、超时、历史容量、HTTPS 阶段）。
- 从文本文件导入地址。将所有图表导出为一个 CSV 文件。
- 将所有设置保存和加载到 XML 文件。旧设置文件仍可加载。
- 纯显示模式：地图填满窗口，可以用鼠标拖动窗口。
- 自动启动、网格、始终置顶、像素大小、延迟阈值。
- 颜色图例跟随所选探测。

## 探测

| 探测 | 测量内容 | 热力图数值 |
| --- | --- | --- |
| Ping | 到主机的往返时间 | 往返时间 |
| TCP | 打开 TCP 连接的时间，然后 socket 关闭 | 连接时间 |
| HTTPS | DNS、TCP 连接、TLS 和首字节时间，然后是总计。发送 HEAD，若被拒绝则使用 GET。最多跟随两次重定向。 | 总计、DNS、TLS 或首字节（你选择） |
| DNS | 解析主机的时间。使用系统解析器，或向你输入的服务器发送 UDP 查询。 | 查询时间 |
| 抖动 | 以固定速率发送的小 UDP 数据包之间的时间间隔，加上发送丢包。用于 SIP 和 RTP 检查。 | 数据包之间的间隔 |

说明：

- 失败的探测会生成失败样本。运行继续。
- HTTPS 将非 2xx 状态报告为失败样本并显示状态码。
- 抖动探测发送普通 UDP 数据报。它不使用 RTP 头、回显服务器、STUN 或 NAT 测试。它只在 socket 报告错误时才看到丢包，例如端口关闭时。如需真实的通话质量，请指向 RTP 回显端点。
- 应用除了你输入的目标外，不会向任何地方发送数据。

## 颜色图例

地图下方的图例为当前探测命名颜色：

- 亮绿色：快。随着数值上升到超时时间，绿色渐变到深绿色。
- 红色：失败样本。
- 青蓝色：目标网络不可达（仅 ping）。
- 洋红色：目标主机不可达（仅 ping）。
- 黑色：空单元格。

对于抖动，绿色表示间隔接近所选间隔。第一个数据包还没有间隔，显示为准时。

对于按总时间着色的 HTTPS，刻度是超时时间的四倍，因为超时适用于 DNS、TCP 连接、TLS 和首字节中的每一个。

## 视图

- 地图填满左侧。颜色规则跟随所选探测。
- 右侧统计：样本数量、当前值、平均值、丢包率、时长，以及适合该探测的数值。
  - TCP：连接时间。
  - HTTPS：DNS、TCP 连接、TLS、首字节。
  - DNS：地址数量。
  - 抖动：平均间隔和丢包。
- 快速设置：间隔、超时、历史容量（100 到 50,000）、自动启动、网格、始终置顶。
- 双击地图切换到纯显示模式。在纯显示模式下，地图填满窗口，可以用鼠标拖动窗口。
- 探测选择器及其字段在底部栏。只显示所选探测的字段。
- 切换探测会清除内存中的历史，因此一个地图只保存一种样本。

## 多个图表

- 第一个图表是主图表。它驱动全局统计和主探测选择。
- 使用添加按钮添加更多图表。使用其删除按钮删除图表。主图表不能删除。
- 给图表命名。如果未设置名称，则显示目标。
- 按名称、IP 地址或探测类型排序图表。
- 每个图表都有自己的历史、探测和设置。
- 点击图表打开其信息弹窗。点击弹窗外部关闭它。

## 导入与导出

- 从文本文件导入地址。每行一个地址。以 `#` 开头的行和空行被忽略。
- 可选前缀设置探测类型：`ping:`、`tcp:`、`https:`、`dns:`、`jitter:`。无前缀时使用所选探测类型。
- `tcp` / `jitter`：主机或主机:端口（默认端口 80 和 5060）。
- `dns`：主机或主机,服务器。
- `https`：完整 URL。
- `ping`：主机。
- 追加 `| 名称` 给图表命名。
- `import-sample.txt` 随应用提供，展示格式。
- 将所有图表导出为一个 CSV 文件。CSV 每个样本一行：图表索引、目标、时间戳、类型、成功、延迟、DNS、连接、TLS、首字节、地址数量、状态码和错误。

## 设置

保存设置和加载设置会写入一个 XML 文件。保存这些键：

- `Address`、`IntervalMilliseconds`、`TimeoutMilliseconds`、`HistoryCapacity`、`AutoStart`、`ShowGrid`、`AlwaysOnTop`
- `LastProbe`、`HttpsColorMetric`
- `TcpHost`、`TcpPort`
- `HttpsUrl`
- `DnsHost`、`DnsServer`
- `JitterHost`、`JitterPort`

旧设置文件仍有效。没有新键的文件使用默认值加载。

## 构建

```sh
dotnet build -c Release
dotnet test tests/VisualPing.Tests/VisualPing.Tests.csproj -c Release
```

应用面向 Windows 的 .NET 10。从 Visual Studio 运行，或启动构建的 `VisualPing.exe`。

发布工作流（`.github/workflows/release.yml`）只发布 `VisualPing.csproj`。测试项目不包含在发布中。

## 测试

测试项目使用 xUnit。覆盖：

- 历史缓冲区和统计，
- 设置往返和旧设置文件，
- 每种探测的时间计算，
- 使用伪造传输的与重定向无关的样本构建，
- DNS 数据包格式。

测试只使用 `127.0.0.1`、`192.0.2.x`、`203.0.113.x` 和 `example.com` 作为占位符。`ManualNetworkTests.cs` 中的真实网络测试标记为 `Skip`，必须手动运行。

## CI 与发布

- `.github/workflows/ci.yml` 在每次 push 和 pull request 时构建和测试。
- `.github/workflows/release.yml` 在 tag push 时发布，或通过手动 dispatch 使用现有 tag 发布。
- 推送像 `v2.5.0` 这样的 tag 会触发包含三个 zip 文件的发布：多文件、单文件和自包含单文件。

## 许可证

本仓库未包含许可证文件。默认保留所有权利。重用前请联系作者。