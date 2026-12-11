# 字选 FontDesk

Windows 桌面字体切换器，当前版本为 2.1.0。

## 使用

打开 dist/FontDesk.exe。选择本机字体后点击「应用到系统」，首次切换会保存原始字体，可通过「恢复原字体」恢复。

字体设置作用于当前账户的桌面图标、传统菜单和对话框。应用可以使用自己的字体，部分已打开的窗口需要重新打开后刷新显示。

## 功能

- 搜索本机字体并编辑预览文字。
- 导入 TTF、OTF 和 TTC 字体文件，支持拖放和重复导入。
- 从 Google Fonts 内置字体库或 HTTPS 文件直链下载字体。
- 使用自定义字体清单，添加多个源并保存选择。
- 自绘下拉菜单、弹窗和页面过渡。
- 无系统标题栏的窗口，支持拖动、缩放、最大化、还原和最小化。
- 100% 不透明的窗口背景和浅蓝色操作控件。
- Win11 设置风格的卡片布局、像素滚动与短淡入淡出。
- Per-Monitor V2 高 DPI 适配、ClearType 和像素对齐。
- 增强字体映射，覆盖使用系统映射的第三方桌面应用。

导入的字体保存在当前用户的 %LOCALAPPDATA%\Microsoft\Windows\Fonts，字体源和原字体备份保存在 %LOCALAPPDATA%\FontDesk。

## 构建

运行需要 Windows 10/11 和 .NET Framework 4.8 或更高版本。构建脚本使用系统自带的 C# 编译器，在 PowerShell 中执行以下命令。

~~~powershell
.\build.ps1
~~~

也可以指定输出位置。

~~~powershell
.\build.ps1 -Destination C:\path\FontDesk.exe
~~~

源码位于 src/，构建资源位于 assets/。运行时无需联网加载界面资源。

## 自定义字体源

在「在线字体」点击「＋」，填写名称和 HTTPS 地址。目录地址会解析为该目录下的 fonts.json，也可以填写 JSON 清单的完整链接。

清单示例如下。url 支持相对清单地址解析，family 用于匹配本机已安装字体。sha256 字段可选，提供时须为字体文件的 64 位十六进制 SHA-256。

~~~json
{
  "fonts": [
    {
      "name": "示例字体",
      "family": "Example Font",
      "description": "示例字体说明",
      "url": "Example-Regular.ttf"
    }
  ]
}
~~~

默认配置的地址需要自行填写。当前仓库尚未配置 VPS 服务。

## 增强模式

选择已安装的字体，点击「增强应用…」。确认弹窗会说明覆盖范围、所有账户影响和管理员权限要求，随后 Windows 显示 UAC 授权。

增强模式配置 HKLM 下的 FontSubstitutes，涉及 MS Shell Dlg、Tahoma、Segoe UI、雅黑、宋体和黑体等常见字体。首次启用会保存原映射，后续切换会继续保留最初备份。若目标字体只安装在当前用户下，会先安装到所有用户。

点击「恢复映射」可以恢复增强模式启用前的映射。为所有用户安装的字体文件会继续保留。应用或恢复后，请重新打开应用，必要时注销后登录。

映射是否生效取决于应用使用的文字渲染方式。浏览器网页、Electron、游戏及使用内置字体的界面可能需要单独设置。增强映射用于扩大兼容桌面应用的覆盖范围，全系统所有文字统一替换仍取决于具体应用。[Windows 字体替换说明](https://learn.microsoft.com/en-us/globalization/fonts-layout/fonts)

备份及事务日志保存在 HKLM\SOFTWARE\FontDesk\EnhancedFonts。一次操作会回读校验，发生错误时回滚，进程中断后下次操作会恢复未完成的事务。检测到其他程序更改了增强模式管理的映射时，会先报告冲突。

## 验证

可以构建验证程序。

~~~powershell
.\build.ps1 -Verify -Destination "$env:TEMP\FontDesk-verify.exe"
& "$env:TEMP\FontDesk-verify.exe"
~~~

验证程序在内存中检查增强映射、重复切换、失败回滚、外部修改冲突和中断恢复。隐藏窗口检查覆盖导航、字体源选择、增强模式确认、高 DPI 和原生窗口表面，并在测试目录生成截图。

这些验证不会启用真实系统增强映射。真实管理员写入及第三方应用的覆盖效果需要在选定字体后自行启用确认。

2.1 的放大和还原使用约 145 毫秒的窗口快照变换，四角同时展开或收回。最小化使用约 170 毫秒的任务栏方向收缩和淡出。动画完成后关闭临时快照并显示原生窗口，静止界面维持高 DPI 清晰文字。测试验证了动画开始、缩放与淡出同时存在、结束回调以及快照清理，测试窗口在屏幕外运行。

## 第三方字体

内置在线目录引用 Google Fonts 仓库中的 ZCOOL XiaoWei、Ma Shan Zheng 和 Noto Sans SC，下载地址固定到提交 4662aa00aa3cbe69de11428b65ead922c2ab9683，下载后检查 SHA-256。

对应 SIL Open Font License 原文位于 assets/licenses/。字体在用户下载时获取。
