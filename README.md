# 字选 FontDesk 3.3 预览 2

在 Windows 中浏览、试排、下载和切换字体。可以先用自己的文字对比字形，再决定把字体应用到当前账户还是所有账户。

[下载便携压缩包](dist/FontDesk-3.3.0-preview.2.zip) · [下载单文件程序](dist/FontDesk.exe) · [查看 SHA-256](dist/SHA256SUMS.txt)

需要 Windows 10 或 11 及 .NET Framework 4.8。退出已打开的字选，解压后运行 FontDesk.exe。新旧版本共享字体源和备份，不能同时运行。程序未进行代码签名。

本预览版使用 Windows 标准管理员授权处理全局映射。未包含 NSudo 运行库、外部 NSudo 启动入口或目标进程注入功能。原有主分支保持独立。

## 试排与收藏

- 在「本机字体」中按 Ctrl + F 搜索中文名或英文名，按 Esc 清空搜索。列表里的 Aa 展示本机字形。
- 点击预览文字直接编辑，拖动滑块调整字号。预览字号不会改变系统字号。「重置」只恢复示例文字和预览字号。
- 「界面对比」并排显示当前桌面图标字体和所选字体。点击星标收藏，可在搜索框下方开启「只看收藏」。
- 窗口使用浅蓝配色与自绘标题栏。最大化、最小化和还原交给 Windows，切换页面和打开字体源菜单遵循系统动画设置。

## 选择目标程序

在「本机字体」选中字体，点击右上角「选择目标程序…」。输入应用名筛选，或点「刷新」重新读取列表。刷新会保留原来选择的程序，列表不会自动选中第一项。

| 标记 | 操作 |
| --- | --- |
| 可应用 | 在已识别的应用配置中保存字体。再次选择同一应用可点「恢复原字体」 |
| 手动设置 | 复制所选字体名称，在支持自定义字体的程序内自行选择。字选不会改写这类应用的配置 |

直接设置支持已有默认 `settings.json` 的 [Windows Terminal](https://learn.microsoft.com/windows/terminal/customize-settings/profile-appearance) 和 [Visual Studio Code](https://code.visualstudio.com/docs/configure/settings)。前者调整 `profiles.defaults.font.face`，后者调整 `editor.fontFamily`。应用内更具体的配置可能优先。调整作用于共用该配置的窗口，不涉及进程注入，不会更改系统字体或要求管理员授权。

程序列表会合并相同名称的窗口，也会列出有可识别设置文件的应用。字选在 `%LOCALAPPDATA%\FontDesk\Applications` 单独保存字体值和恢复所需的记录。其他设置和注释会保留。如果字体已由其他程序改动，字选会停止写入并提示冲突。

## 导入与下载

可以拖入 TTF、OTF、TTC 文件或点击「导入字体」。在「在线字体」中可使用 HTTPS 文件直链、内置 Google Fonts 目录或自定义字体源。请使用可信来源并核对字体授权。

首次打开「默认配置」没有预置服务器地址。点击「浏览内置字体库」即可使用内置目录。点击「＋」添加新源，填写 HTTPS 字体清单地址或包含 fonts.json 的目录地址。下拉菜单可以切换已保存的源。

清单中的 url 支持相对路径。family 用来匹配已安装的字族。可选字段 sha256 应填写字体文件的 64 位十六进制 SHA-256。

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

## 应用与恢复

| 范围 | 效果 | 恢复 |
| --- | --- | --- |
| 当前账户 | 更改桌面图标、传统菜单和对话框等界面字体 | 「恢复原字体」读取首次切换前的备份 |
| 所有账户 | 经 Windows 管理员授权后更改常用字体的系统映射。仅安装在当前账户的字体可能需要安装到所有账户 | 「恢复映射」还原字选管理的全局映射与登记，保留已安装的字体文件 |

两个范围相互独立。全局设置中的「同时替换原字体登记」默认关闭，开启时会将部分原字族登记暂时置空，可能影响其他账户的显示。关闭该选项再应用会还原此前替换的登记。可单独选择是否发送刷新通知。部分应用需要重新启动或注销后才会生效，使用自带字体的应用可能不受影响。

收藏、字体源和账户字体备份位于 `%LOCALAPPDATA%\FontDesk`，导入的字体位于 `%LOCALAPPDATA%\Microsoft\Windows\Fonts`。全局映射备份位于 `HKLM\SOFTWARE\FontDesk\EnhancedFonts`。如检测到其他程序修改了受管理的映射，字选会报告冲突。

## 许可与署名

左下角「关于与许可」可离线阅读下列文档。便携压缩包也附有独立的 licenses 目录。

- [字体许可](assets/licenses/)涵盖内置目录中的站酷小薇体、马善政楷书与 Noto Sans SC。字体文件按需下载，内置目录固定到 Google Fonts 提交 `4662aa00aa3cbe69de11428b65ead922c2ab9683` 并校验 SHA-256。
- [NSudo 9.0 Preview 1 版权资料](assets/licenses/NSudo-9.0-Preview1/)与 [8.2 版权资料](assets/licenses/NSudo-8.2/)按版本保留了上游许可原文、贡献者名单和第三方声明。它们是历史与参考资料，安装包不含这两个运行库。第三方许可仅适用于相应作品。

## 构建与验证

使用 Windows PowerShell 和 .NET Framework 自带的 C# 编译器。运行以下命令可生成单文件程序、压缩包和校验清单。

~~~powershell
.\package.ps1
~~~

以下验证使用独立后台桌面和隔离的测试数据。测试覆盖切换与恢复、预览、收藏、字体源、许可页面、紧凑布局及原生窗口操作。不会写入实际全局字体设置。

~~~powershell
$test = Join-Path $env:TEMP 'FontDesk-verify.exe'
.\build.ps1 -Verify -Destination $test
.\tests\Run-BackgroundVerification.ps1 -Executable $test -Destination "$env:TEMP\FontDesk-ui" -Mode ui
.\tests\Run-BackgroundVerification.ps1 -Executable $test -Destination "$env:TEMP\FontDesk-native" -Mode native-window
~~~
