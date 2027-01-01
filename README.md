<!-- markdownlint-disable -->

<div align="center">
<img alt="LOGO" src="./docs/images/app.png" width="256" height="256" />

# STU-OA-Monitor

<br>
<div>
    <img alt=".NET" src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logoColor=white">
    <img alt="C#" src="https://img.shields.io/badge/C%23-12-239120?style=flat-square&logo=c-sharp&logoColor=white">
</div>
<div>
    <img alt="platform" src="https://img.shields.io/badge/platform-Windows_10_%7C_Windows_11-blue?style=flat-square">
</div>
<div>
    <img alt="license" src="https://img.shields.io/github/license/302Leaves/STU-OA-Monitor">
</div>

<!-- markdownlint-restore -->

汕头大学 OA 通知提醒助手

基于 .NET 10 + WPF 的 Windows 托盘应用

用来提醒你查收汕头大学 OA 新通知

</div>

## 功能特性

- 后台定时轮询汕头大学 OA 通知（默认 5 分钟），支持自定义查询间隔
- 新通知通过 Windows 10/11 系统 Toast 提醒，点击该通知则打开 WPF 窗口
- 可以只关注指定日期之后的通知，或者是最近几天的通知（默认只关注最近 3 天的），支持自定义
- 系统托盘常驻，关闭窗口自动隐藏到托盘

## 系统要求

- 操作系统：Windows 10/11
- 处理器：x64、x86、ARM64 架构

## 快速开始

1. 从[GitHub Releases](https://github.com/302Leaves/STU-OA-Monitor/releases)下载最新压缩包并解压到**有写权限的目录**（不要放在 `C:\Program Files`，程序需要在同级目录写配置和日志）。
2. 将电脑连接到**汕头大学校园网**或使用**汕头大学 WebVPN**。
3. 双击 `StuOaMonitor.exe` 启动。

## 常见问题

- 获取不到OA通知数据
  - 将电脑连接到**汕头大学校园网**或使用**汕头大学 WebVPN**，确保能访问 oa.stu.edu.cn。

## 贡献与反馈

- 欢迎提交 Issue 报告 Bug 或功能请求：[GitHub Issues](https://github.com/302Leaves/STU-OA-Monitor/issues)。
- 提交 Pull Request 前请确保代码能够被成功构建，并遵循项目编码风格。
  
## 隐私与免责声明

- 本工具仅访问汕头大学 OA 的公开通知列表页，不上传、不收集任何个人数据。
- 本项目为**非官方项目**，与汕头大学无关。
- 本工具仅供个人学习、查看通知使用，请勿用于高频批量请求 OA 站点。

## 许可

- 本项目采用 [MIT](LICENSE) 许可，仅覆盖本仓库中由作者编写的源代码。

## 致谢

### 参考项目

- 抓取与解析思路：[tszyihuang/STU-OA-Skill](https://github.com/tszyihuang/STU-OA-Skill)

### 第三方库

- 托盘与通知库：[HavenDV/H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon)
- WPF 控件库：[HandyOrg/HandyControl](https://github.com/HandyOrg/HandyControl)
