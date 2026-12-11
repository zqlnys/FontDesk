# 字选 FontDesk

Windows 桌面字体切换器，当前版本为 3.0.0。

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
- 高级应用支持全局映射、可恢复的强制字体登记替换，以及指定进程的 Win32/GDI 控件字体替换。
- 独立选择是否刷新、管理员权限和可选的 NSudo 执行入口。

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

指定进程功能使用内嵌的 64 位原生组件。仓库包含组件源码、预编译 DLL 和 SHA-256 清单，构建时会检查源码与 DLL 的校验值。修改 native/ProcessFont.c 后，使用 Tiny C Compiler 0.9.27 win64 重新构建组件。

~~~powershell
.\build-native.ps1 -Compiler C:\path\tcc.exe
.\build.ps1
~~~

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

## 高级应用

选择已安装字体，点击「高级应用…」。配置完成后点击执行，才会应用更改。

- **全局**配置所有账户使用的 HKLM FontSubstitutes，涉及 MS Shell Dlg、Tahoma、Segoe UI、雅黑、宋体和黑体等常见字体，同时更新当前账户的传统界面字体。目标字体仅安装在当前用户下时，会先安装到所有用户。
- **强制替换原字体登记**将所管理原字族的字体登记置空，使映射有机会接管字体选择。保留原字体文件、目标字体的文件登记、符号与 Emoji 字族，并保存原始登记以供恢复。此项改变字体登记，不覆写受保护的字体文件。部分应用需重开，必要时注销后登录。
- **指定进程**列出当前账户的 64 位窗口进程。专用组件在目标进程内部创建字体并替换现有常规 Win32/GDI 文本控件的字体，支持恢复。组件随目标进程退出；后来创建的控件需要再次应用。
- **立即刷新生效字体**在全局模式下发送字体与设置变化通知，在指定进程模式下请求控件重绘。关闭后保存替换结果，等待应用后续绘制或重新加载；全局通知不能保证每个应用都重新加载字体。
- **执行权限**可选择普通权限、管理员 UAC，或选择现有的 NSudoLG.exe / NSudoLC.exe，使用其 TrustedInstaller 执行入口。NSudo 由用户自行提供。普通权限通常无法写入全局设置，失败原因会显示在操作结果中。

「恢复原字体或映射」按选定范围恢复。全局恢复包含强制登记、增强映射及当前账户已有备份；为所有用户安装的目标字体文件继续保留。指定进程恢复该组件保存的控件原字体。

指定进程当前支持传统 Win32/GDI 控件，DirectWrite、WPF、网页、游戏自绘和应用内置字体的效果取决于应用本身。NSudo 提供执行身份，字体覆盖范围仍由渲染方式决定。[Windows 字体替换说明](https://learn.microsoft.com/en-us/globalization/fonts-layout/fonts)

备份及事务日志保存在 HKLM\SOFTWARE\FontDesk\EnhancedFonts。写入会回读校验，失败时回滚，进程中断后下次操作会恢复未完成的事务。检测到其他程序更改了管理项时报告冲突。提权任务结果保存在 HKLM\SOFTWARE\FontDesk\JobResults。当前账户原始界面字体备份仍位于 %LOCALAPPDATA%\FontDesk。

## 验证

可以构建验证程序。

~~~powershell
.\build.ps1 -Verify -Destination "$env:TEMP\FontDesk-verify.exe"
& "$env:TEMP\FontDesk-verify.exe"
~~~

验证程序在内存中检查增强映射、重复切换、失败回滚、外部修改冲突和中断恢复，在临时 HKCU 测试键中检查强制字体登记替换及恢复。屏幕外窗口检查导航、字体源选择、高级选项、权限联动、高 DPI 和原生窗口表面，并生成截图。

tests/GdiFixture.c 提供自有后台测试进程。使用同一 Tiny C Compiler 编译后，可运行指定进程验证。

~~~powershell
& C:\path\tcc.exe -o "$env:TEMP\FontDeskGdiFixture.exe" tests\GdiFixture.c -luser32 -lgdi32
& "$env:TEMP\FontDesk-verify.exe" process "$env:TEMP\FontDeskGdiFixture.exe" "$env:TEMP\FontDeskGdiResult.txt"
~~~

进程验证检查 Arial 替换为 Georgia、关闭重绘仍能替换，以及恢复为 Arial。测试只操作自有测试进程和隔离登记键。真实全局管理员写入、NSudo 执行分支及具体第三方应用的覆盖效果尚未实机验证。

2.1 的放大和还原使用约 145 毫秒的窗口快照变换，四角同时展开或收回。最小化使用约 170 毫秒的任务栏方向收缩和淡出。动画完成后关闭临时快照并显示原生窗口，静止界面维持高 DPI 清晰文字。测试验证了动画开始、缩放与淡出同时存在、结束回调以及快照清理，测试窗口在屏幕外运行。

## 第三方字体

内置在线目录引用 Google Fonts 仓库中的 ZCOOL XiaoWei、Ma Shan Zheng 和 Noto Sans SC，下载地址固定到提交 4662aa00aa3cbe69de11428b65ead922c2ab9683，下载后检查 SHA-256。

对应 SIL Open Font License 原文位于 assets/licenses/。字体在用户下载时获取。
