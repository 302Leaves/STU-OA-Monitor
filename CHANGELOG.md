# CHANGELOG

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.2.0] - 2027-01-01

### Added
- 加入鼠标悬停在消息上显示提示的功能
- 选中消息后按下回车键可以直接用默认浏览器打开消息
- 消息表单增加右键菜单，包含"使用默认浏览器打开"、"复制网页链接"、"复制标题"按钮
- 加入`docs`文件夹用于存放与`README.md`相关的文件

### Fixed
- 修复右键双击消息也能打开消息的错误

### Changed
- 引入`HandyControl`为 WPF 控件库，改善 UI 显示
- 消息表单始终填满窗口，使得消息表单的文字不会超出窗口
- 统一日志输出的模板，不再使用 ex.Message，而是使用ex
- 引入`Directory.Build.targets`，用于在发布后自动打包压缩包
- 更新`README.md`中部分功能的说明，并优化显示
- 显式指定`C#`版本为`14.0`

### Removed
- 禁用消息表格中双击表头对消息进行排序的功能
- 移除消息表格的水平滚动条

## [1.1.0] - 2026-12-19

### Added
- 设置窗口，加入爬取最近几天的设置选项
- 设置窗口中爬取的最早日期设置，加入日历便于选择日期
- 加入单实例启动判断
- 设置中加入修改检查间隔的滑动条
- 加入关于界面，包含版权信息与仓库链接
- 设置界面加入日志等级的设置，且即时生效
- 设置界面加入窗口设置选项（置顶、固定窗口大小、记录上次窗口的位置与大小）

### Fixed
- 修复`publish.ps1`中发布命令的错误
- 修复当主窗口最小化时，在托盘点击“显示”按钮时窗口不显示的问题
- 修复静态类使用日志输出时可能不被记录的问题

### Changed
- 加入`.editorconfig`并完善`.gitattributes`，用来统一管理文件风格
- 将依赖包的版本集中到`Directory.Packages.props`进行管理
- 加入`NuGet.Config`管理 NuGet 包
- 删除设置窗口，将设置界面并入到主窗口中
- 窗口名不再显示版本号，版本号转到关于界面显示
- 加入`Localization`用于管理 UI 文案
- 主窗口的居中显示由自动改为手动
- 为`Config`, `OaService`完善日志输出

### Removed
- 删除主窗口中的`隐藏到托盘`按钮
- 删除解析命令行参数功能

## [1.0.1] - 2026-12-02

### Fixed
- 修复在设置窗口中保存新配置无法即时生效的问题

### Changed
- 日志系统统一改用 `Microsoft.Extensions.Logging`（MEL）
- 使用 pubxml 统一进行打包策略管理
- 分别提供自包含与框架依赖的版本
- StuOaMonitor.Core 禁用 NuGet 打包
- `Directory.Build.props` 的 `<Version>` 成为唯一存储源，`Version.cs` 重构为版本只读器
- 为`SettingsWindow`加入日志输出
- 新消息检查统一使用`OaService`中的门控，确保同一时间不会有重复的检查操作
- 完善docstring
- 更换全新的程序图标，补齐多尺寸帧

## [1.0.0] - 2026-11-26

### Added
- GUI 窗口显示通知表单，支持双击通知的标题跳转到学校 OA 中该通知的页面
- GUI 设置窗口，允许设置爬取消息的最早日期
- 系统托盘常驻，支持左键显示窗口、右键菜单（显示 / 立即检查 / 退出）
- 发现新通知时弹出桌面通知，多条新消息自动合并为一条提示，支持单击系统通知打开 GUI 窗口
- 日志模块，支持 控制台 + 文件 打印，日志等级可通过命令行或配置指定
- 配置文件，持久化记录抓取最早日期与日志等级，缺失或损坏时自动回退默认值
- 本地汇总爬取到的消息，按日期生成静态 HTML 页面、元数据 JSON、索引
- 基于本地已爬取消息的 URL 集合与日期判断新消息
- 启动时基于本地已有 meta JSON 与 HTML 备份中检查本地旧消息是否缺失，并通过重新爬取进行修复
- 加入命令行参数，用于临时调试
- WPF 与 Core 解耦，Core 可以独立复用
- 支持 Windows 10 / 11，支持 x64 / x86 / ARM64，使用自包含发布，目标机器无需额外安装 .NET

[Unreleased]: https://github.com/302Leaves/STU-OA-Monitor/compare/v1.2.0...HEAD
[1.2.0]: https://github.com/302Leaves/STU-OA-Monitor/compare/v1.1.0...v1.2.0
[1.1.0]: https://github.com/302Leaves/STU-OA-Monitor/compare/v1.0.1...v1.1.0
[1.0.1]: https://github.com/302Leaves/STU-OA-Monitor/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/302Leaves/STU-OA-Monitor/releases/tag/v1.0.0
